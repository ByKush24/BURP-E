// SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE.Editor
{
    internal sealed class BurpeWorldIndirectWindow : EditorWindow
    {
        private const string ShaderPath="Packages/com.bykush.burpe/Runtime/Shaders/BurpeWorldIndirect.shader";
        private Camera previewCamera;
        private BurpeWorldIndirect diagnostic;
        private Scene scope;
        private RenderTexture output;
        private Texture2D fixture;
        private string status="Capture an eligible scene or run the controlled world-indirect validation.";
        private bool invalid,live;

        [MenuItem("Tools/BURP-E/Diagnostics/Open World Indirect Preview")]
        private static void Open()=>GetWindow<BurpeWorldIndirectWindow>("World Indirect").Show();

        private void OnGUI()
        {
            previewCamera=(Camera)EditorGUILayout.ObjectField("Camera (defaults to Scene View)",previewCamera,typeof(Camera),true);
            live=EditorGUILayout.ToggleLeft("Live preview",live);
            if(GUILayout.Button("Capture active scene"))Capture();
            EditorGUILayout.HelpBox(status,invalid?MessageType.Error:MessageType.Info);
            Texture preview=fixture?fixture:output;
            if(preview&&!invalid)
            {
                var rect=GUILayoutUtility.GetAspectRect((float)preview.width/preview.height);
                EditorGUI.DrawPreviewTexture(rect,preview,null,ScaleMode.ScaleToFit);
            }
        }

        private void OnInspectorUpdate()
        {
            if(live)Capture();
        }

        private void Capture()
        {
            if(fixture){DestroyImmediate(fixture);fixture=null;}
            var scene=SceneManager.GetActiveScene();
            try
            {
                var camera=previewCamera?previewCamera:SceneView.lastActiveSceneView?.camera;
                if(!camera)throw new InvalidOperationException("Open a Scene View or assign a camera.");
                if(diagnostic==null||!scope.Equals(scene))
                {
                    diagnostic?.Dispose();
                    diagnostic=null;
                    diagnostic=new BurpeWorldIndirect(LoadShader(),scene);
                    scope=scene;
                }
                if(!output)output=CreateTarget();
                invalid=!diagnostic.Render(camera,output);
                status=invalid?diagnostic.Failure:
                    $"Indirect only · {diagnostic.SurfaceDrawCount} submeshes · light capture {(diagnostic.LastCaptureRebuilt?"rebuilt":"reused")}";
            }
            catch(Exception ex){invalid=true;status=ex.Message;}
            Repaint();
        }

        private void OnDisable()
        {
            diagnostic?.Dispose();
            diagnostic=null;
            if(output){output.Release();DestroyImmediate(output);}
            if(fixture)DestroyImmediate(fixture);
        }

        private static Shader LoadShader()=>AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);

        private static RenderTexture CreateTarget()
        {
            var target=new RenderTexture(256,192,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {name="BURP-E indirect-only output",hideFlags=HideFlags.HideAndDontSave};
            if(target.Create())return target;
            DestroyImmediate(target);
            throw new InvalidOperationException("Could not allocate the indirect preview target.");
        }

        [MenuItem("Tools/BURP-E/Diagnostics/Run World Indirect Validation")]
        private static void Validate()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run the controlled editor fixture outside Play Mode.");
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            Material neutral=null,panelMaterial=null;
            RenderTexture target=null;
            Texture2D readback=null;
            Texture2D verified=null;
            try
            {
                SceneManager.SetActiveScene(scene);
                var lit=Shader.Find("Universal Render Pipeline/Lit");
                var openPbr=Shader.Find("ByKush/OpenPBR Realtime");
                Require(lit&&openPbr,"URP Lit and OpenPBR are required for this fixture.");
                neutral=new Material(lit);
                panelMaterial=new Material(openPbr);
                neutral.SetColor("_BaseColor",new Color(.85f,.85f,.85f));
                panelMaterial.SetColor("_BaseColor",new Color(.9f,.08f,.05f));

                CreateBox("Neutral floor",new Vector3(0,-.09f,1f),new Vector3(3.8f,.18f,4.2f),neutral);
                CreateBox("Neutral cube",new Vector3(-.65f,.3f,1.25f),Vector3.one*.6f,neutral);
                var panel=CreateBox("Off-camera bounce source",new Vector3(2.18f,1.05f,1f),new Vector3(.18f,2.1f,3.6f),panelMaterial);
                var light=new GameObject("Dynamic world light").AddComponent<Light>();
                light.type=LightType.Directional;
                light.lightmapBakeType=LightmapBakeType.Realtime;
                light.useColorTemperature=false;
                light.intensity=3f;
                light.transform.rotation=Quaternion.LookRotation(new Vector3(.82f,-.55f,.1f));
                var camera=new GameObject("Inspection camera").AddComponent<Camera>();
                camera.enabled=false;
                camera.orthographic=true;
                camera.orthographicSize=1.22f;
                camera.aspect=4f/3f;
                camera.transform.position=new Vector3(0,3.6f,-4.5f);
                camera.transform.LookAt(new Vector3(0,0,1f));
                Require(!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),panel.bounds),
                    "The bounce source must be completely outside the camera frustum.");

                target=CreateTarget();
                readback=new Texture2D(target.width,target.height,TextureFormat.RGBAFloat,false,true);
                using var prototype=new BurpeWorldIndirect(LoadShader(),scene,24);
                bool cameraTargetRejected=false;
                camera.targetTexture=target;
                try {prototype.Render(camera,target);}
                catch(ArgumentException) {cameraTargetRejected=true;}
                finally {camera.targetTexture=null;}
                Require(cameraTargetRejected,"The isolated diagnostic accepted the camera's output target.");

                Vector3 Capture()
                {
                    Require(prototype.Render(camera,target),prototype.Failure);
                    var old=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=target;
                        readback.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                    }
                    finally {RenderTexture.active=old;}
                    var pixels=readback.GetPixels();
                    var total=Vector3.zero;
                    int count=0;
                    foreach(var pixel in pixels)
                    {
                        Require(float.IsFinite(pixel.r)&&float.IsFinite(pixel.g)&&float.IsFinite(pixel.b),"Nonfinite indirect output.");
                        if(pixel.a<.5f)continue;
                        total+=new Vector3(pixel.r,pixel.g,pixel.b);
                        count++;
                    }
                    Require(count>pixels.Length/3,"Too little visible receiver coverage.");
                    return total/count;
                }

                var red=Capture();
                Require(prototype.LastCaptureRebuilt&&red.x>red.y*2f&&red.x>.002f,$"Missing red offscreen bounce: {red}.");
                var snapshot=readback.GetPixels();

                var repeat=Capture();
                Require(!prototype.LastCaptureRebuilt&&(red-repeat).sqrMagnitude<1e-10f,"Identical input changed or rebuilt the light capture.");
                var repeatedPixels=readback.GetPixels();
                for(int i=0;i<snapshot.Length;i++)
                    Require(snapshot[i].Equals(repeatedPixels[i]),$"Identical input changed pixel {i}.");

                verified=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false,false)
                    {name="BURP-E verified world indirect",hideFlags=HideFlags.HideAndDontSave};
                // Apply the same preview exposure to all channels. Assertions use untouched HDR output.
                const float previewExposure=5f;
                for(int i=0;i<snapshot.Length;i++)
                {
                    var c=snapshot[i];
                    float r=c.r*previewExposure,g=c.g*previewExposure,b=c.b*previewExposure;
                    snapshot[i]=c.a>.5f?new Color(r/(1+r),g/(1+g),b/(1+b),1f).gamma:
                        new Color(.065f,.075f,.09f);
                }
                verified.SetPixels(snapshot);
                verified.Apply();

                var originalCamera=camera.transform.position;
                camera.transform.position+=Vector3.right*.04f;
                Capture();
                Require(!prototype.LastCaptureRebuilt,"Camera movement invalidated the world light capture.");
                camera.transform.position=originalCamera;
                var originalDirection=light.transform.rotation;
                light.transform.rotation=Quaternion.LookRotation(new Vector3(-.82f,-.55f,.1f));
                var relit=Capture();
                Require(prototype.LastCaptureRebuilt&&relit.x<red.x*.65f,$"Changing the world light direction retained the original bounce: {relit}.");
                light.transform.rotation=originalDirection;
                panelMaterial.SetColor("_BaseColor",new Color(.07f,.83f,.1f));
                var green=Capture();
                Require(prototype.LastCaptureRebuilt&&green.y>green.x*2f&&green.y>.002f,$"Offscreen material edit did not update bounce: {green}.");
                light.intensity=0;
                var dark=Capture();
                Require(dark.sqrMagnitude<1e-10f,"Indirect output retained old light after its intensity reached zero.");
                panelMaterial.SetColor("_EmissionColor",new Color(0f,.7f,.03f));
                var emissive=Capture();
                Require(emissive.y>.002f&&emissive.y>emissive.x*4f,$"Missing offscreen emissive contribution: {emissive}.");
                panel.transform.position+=Vector3.right*2.5f;
                var moved=Capture();
                Require(prototype.LastCaptureRebuilt&&moved.y<emissive.y*.7f,$"Moving the emitter did not change its spatial contribution: {moved}.");
                DestroyImmediate(panel.gameObject);
                Require(Capture().sqrMagnitude<1e-10f,"Removed emitter left stale lighting.");

                // Re-register a geometry class the source cannot capture and verify failure.
                var unsupported=new GameObject("Unsupported line renderer").AddComponent<LineRenderer>();
                Require(!prototype.Render(camera,target)&&!string.IsNullOrEmpty(prototype.Failure),
                    "An unsupported active renderer produced a valid result.");
                DestroyImmediate(unsupported.gameObject);
                Require(Capture().sqrMagnitude<1e-10f,"Recovery after an invalid capture failed.");
                var path=Path.Combine(Application.dataPath,"../Library/BURP-E/world-indirect-fixture.png");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path,verified.EncodeToPNG());
                Debug.Log($"BURP-E world indirect PASS: offscreen red {red.x:F5}, edited green {green.y:F5}, " +
                    $"emissive {emissive.y:F5}, moved emissive {moved.y:F5}; zero after removal. Preview: {Path.GetFullPath(path)}");

                if(!Application.isBatchMode)
                {
                    var window=GetWindow<BurpeWorldIndirectWindow>("World Indirect");
                    if(window.fixture)DestroyImmediate(window.fixture);
                    window.fixture=verified;verified=null;
                    window.invalid=false;window.live=false;
                    window.status="Verified fixture · the red bounce source is outside the camera view.";
                    window.Show();
                }
            }
            finally
            {
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
                if(target){target.Release();DestroyImmediate(target);}
                if(readback)DestroyImmediate(readback);
                if(verified)DestroyImmediate(verified);
                if(neutral)DestroyImmediate(neutral);
                if(panelMaterial)DestroyImmediate(panelMaterial);
            }
        }

        private static Renderer CreateBox(string label,Vector3 position,Vector3 scale,Material material)
        {
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name=label;box.transform.position=position;box.transform.localScale=scale;
            var renderer=box.GetComponent<Renderer>();
            renderer.sharedMaterial=material;
            return renderer;
        }

        private static void Require(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }
    }
}
