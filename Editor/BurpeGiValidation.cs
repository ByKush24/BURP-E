// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Profiling;
using Object=UnityEngine.Object;

namespace ByKush.BURPE.Editor
{
    internal static class BurpeGiValidation
    {
        private const string Folder="Assets/Development/Testing/Rendering/BURP-E";
        private const string ScenePath=Folder+"/BURP-E GI.unity";
        private const string RendererPath=Folder+"/BURP-E Deferred Plus.asset";
        private const string ShaderPath="Packages/com.bykush.burpe/Runtime/Shaders/BurpeWorldIndirect.shader";

        [MenuItem("Tools/BURP-E/Diagnostics/Profile GI Test Scene (Play Mode)")]
        private static void Profile()
        {
            if(!EditorApplication.isPlaying||SceneManager.GetActiveScene().path!=ScenePath)
                throw new InvalidOperationException("Open the BURP-E GI test scene and enter Play Mode first.");
            var camera=Camera.main;
            var light=RenderSettings.sun?RenderSettings.sun:Object.FindAnyObjectByType<Light>();
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var feature=renderer?.rendererFeatures.Find(f=>f is BurpeGiFeature) as BurpeGiFeature;
            Require(camera&&light&&feature&&feature.EnableGi,"The test camera, directional light and enabled feature are required.");
            var previousTarget=camera.targetTexture;
            var orientation=light.transform.rotation;
            var target=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            camera.targetTexture=target;
            bool priorProfiler=Profiler.enabled;
            bool priorGpu=Profiler.GetAreaEnabled(ProfilerArea.GPU);
            Profiler.enabled=true;
            Profiler.SetAreaEnabled(ProfilerArea.GPU,true);
            BurpeGiFeature.SetGpuTimingRecording(true);
            var capture=new List<float>();var visibility=new List<float>();
            var movingGather=new List<float>();var cachedGather=new List<float>();
            int frames=0,lastFrame=Time.frameCount;

            void Stop()
            {
                EditorApplication.update-=Tick;
                BurpeGiFeature.SetGpuTimingRecording(false);
                Profiler.SetAreaEnabled(ProfilerArea.GPU,priorGpu);
                Profiler.enabled=priorProfiler;
                if(camera)camera.targetTexture=previousTarget;
                if(light)light.transform.rotation=orientation;
                target.Release();Object.Destroy(target);
            }

            void Tick()
            {
                if(!EditorApplication.isPlaying||!camera||!light){Stop();return;}
                if(lastFrame==Time.frameCount)return;
                lastFrame=Time.frameCount;
                frames++;
                var ms=BurpeGiFeature.GpuMilliseconds;
                if(frames<=100)
                {
                    light.transform.rotation=Quaternion.AngleAxis(Mathf.Sin(frames*.14f)*5f,Vector3.up)*orientation;
                    if(frames>35)
                    {
                        AddTime(capture,ms.x);AddTime(visibility,ms.y);AddTime(movingGather,ms.z);
                    }
                }
                else if(frames>130)AddTime(cachedGather,ms.z);
                if(frames<190)return;
                long attachments=feature.AttachmentBytes,tracked=feature.TrackedTextureBytes;
                Stop();
                Debug.Log($"BURP-E 1920×1080 GPU timing · median ms (samples): RSM {Median(capture)}, visibility {Median(visibility)}, " +
                    $"moving gather {Median(movingGather)}, cached gather {Median(cachedGather)} · " +
                    $"attachments {attachments} bytes, Unity tracked textures {tracked} bytes · {feature.Status}");
            }

            EditorApplication.update+=Tick;
        }

        private static void AddTime(List<float> samples,float time)
        {
            if(time>0f&&float.IsFinite(time))samples.Add(time);
        }

        private static string Median(List<float> samples)
        {
            if(samples.Count==0)return "unavailable (0)";
            samples.Sort();
            return $"{samples[samples.Count/2]:F3} ({samples.Count})";
        }

        [MenuItem("Tools/BURP-E/Diagnostics/Create or Open GI Test Scene")]
        private static void OpenDemo()
        {
            CheckSavedScenes();
            int index=Renderer(out _);
            if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var surface=MaterialAsset("Neutral",false,new Color(.85f,.85f,.85f));
                var emitter=MaterialAsset("Emitter",true,new Color(.88f,.08f,.035f));
                var blocker=MaterialAsset("Wall",false,Color.black);
                Build(index,surface,emitter,blocker,out _,out _,out _,out _);
                Require(EditorSceneManager.SaveScene(scene,ScenePath),"Could not save the GI test scene.");
            }
            else EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        }

        [MenuItem("Tools/BURP-E/Diagnostics/Run Integrated GI Validation")]
        private static void Validate()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run the integrated fixture outside Play Mode.");
            CheckSavedScenes();
            int index=Renderer(out var feature);
            var prior=EditorSceneManager.GetSceneManagerSetup();
            bool wasEnabled=feature.EnableGi;
            bool preserveAmbient=feature.PreserveNativeAmbient;
            float priorIntensity=feature.Intensity;
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            var pbr=Shader.Find("ByKush/OpenPBR Realtime");
            Require(lit&&pbr,"Both Lit and OpenPBR are required for the validation fixture.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var neutral=new Material(lit);neutral.SetColor("_BaseColor",new Color(.85f,.85f,.85f));
            var colored=new Material(pbr);colored.SetColor("_BaseColor",new Color(.88f,.08f,.035f));
            var black=new Material(lit);black.SetColor("_BaseColor",Color.black);
            var target=new RenderTexture(384,288,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var read=new Texture2D(384,288,TextureFormat.RGBAFloat,false,true);
            try
            {
                Build(index,neutral,colored,black,out var camera,out var light,out var panel,out var wall);
                camera.enabled=false;
                Require(target.Create(),"Could not allocate the validation target.");
                Require(!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),panel.GetComponent<Renderer>().bounds),
                    "Bounce source must be outside the camera frustum.");
                Vector3 Capture()
                {
                    RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=target});
                    var old=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=target;
                        read.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                    }
                    finally{RenderTexture.active=old;}
                    var pixels=read.GetPixels();
                    var sum=Vector3.zero;
                    for(int i=0;i<pixels.Length;i++)
                    {
                        var px=pixels[i];
                        Require(float.IsFinite(px.r)&&float.IsFinite(px.g)&&float.IsFinite(px.b),"Invalid integrated GI pixel.");
                        sum+=new Vector3(px.r,px.g,px.b);
                    }
                    return sum/pixels.Length;
                }

                feature.PreserveNativeAmbient=false;
                feature.EnableGi=false;
                // The first request initializes the temporary camera and URP resources.
                Capture();
                var without=Capture();
                feature.EnableGi=true;feature.Intensity=1;
                var red=Capture();
                Require(feature.LastCaptureRebuilt&&red.x-without.x>.003f&&red.x-without.x>(red.y-without.y)*2f,
                    $"Missing integrated offscreen red bounce. Native {without:F5}, enabled {red:F5}. {feature.Status}");
                SaveImage(read,"integrated-gi.png");
                var stable=Capture();
                Require(!feature.LastCaptureRebuilt&&(stable-red).sqrMagnitude<1e-7f,"The same scene changed or rebuilt the RSM.");

                colored.SetColor("_BaseColor",new Color(.07f,.85f,.1f));
                var green=Capture();
                Require(feature.LastCaptureRebuilt&&green.y>red.y+.003f,"Live material color failed to update the world bounce.");
                light.intensity=0;
                var dark=Capture();
                Require(dark.sqrMagnitude<1e-6f,"Old lighting survived light intensity zero.");

                // Emit with the direct light off so this isolates receiver-to-source visibility.
                colored.SetColor("_EmissionColor",new Color(.7f,.015f,.01f));
                var open=Capture();
                Require(open.x>.004f,"Off-camera emission did not light the receiver.");
                wall.SetActive(true);
                feature.BypassVisibilityForValidation=true;
                var unoccluded=Capture();
                feature.BypassVisibilityForValidation=false;
                var blocked=Capture();
                Require(!feature.LastCaptureRebuilt&&unoccluded.x>.003f&&blocked.x<unoccluded.x*.45f,
                    $"Thin-wall secondary visibility insufficient: bypass={unoccluded.x:F6}, blocked={blocked.x:F6}.");
                SaveImage(read,"integrated-gi-wall.png");
                wall.SetActive(false);
                panel.transform.position+=Vector3.right*2f;
                var moved=Capture();
                Require(feature.LastCaptureRebuilt&&moved.x<open.x*.8f,"Moving offscreen geometry did not change its contribution.");
                panel.SetActive(false);
                Require(Capture().sqrMagnitude<1e-6f,"A removed emitter still contributes.");

                // Only the neutral plane remains: no bounce between coplanar points.
                GameObject.Find("Neutral block").SetActive(false);
                light.intensity=2;
                var directPlusNoBounce=Capture();
                long payloadBytes=feature.AttachmentBytes,trackedBytes=feature.TrackedTextureBytes;
                feature.EnableGi=false;
                var direct=Capture();
                Require(direct.sqrMagnitude>.01f&&(direct-directPlusNoBounce).sqrMagnitude<2e-7f,
                    $"Native direct parity failed: {direct:F5} vs {directPlusNoBounce:F5}.");

                // Prove ownership rather than additive composition: native ambient changes with
                // the feature off and is replaced by zero BURP-E diffuse on the eligible plane.
                light.intensity=0;
                var probe=new SphericalHarmonicsL2();
                probe.AddAmbientLight(new Color(.4f,.4f,.4f));
                RenderSettings.ambientMode=AmbientMode.Custom;
                RenderSettings.ambientProbe=probe;
                var nativeAmbient=Capture();
                feature.EnableGi=true;
                var owned=Capture();
                Require(nativeAmbient.sqrMagnitude>.005f&&owned.sqrMagnitude<1e-6f,
                    $"Diffuse replacement failed: native {nativeAmbient:F5}, enabled {owned:F5}.");
                feature.EnableGi=false;
                Require((Capture()-nativeAmbient).sqrMagnitude<1e-7f,"Disabling did not restore native ambient.");
                Debug.Log($"BURP-E integrated GI PASS · offscreen red {red.x-without.x:F5} · thin wall {unoccluded.x:F5} → {blocked.x:F5} · " +
                    $"native direct {direct.x:F5}/{directPlusNoBounce.x:F5} · native ambient {nativeAmbient.x:F5} → {owned.x:F5} · " +
                    $"384×288 attachments {payloadBytes} bytes, Unity tracked {trackedBytes} bytes.");
            }
            finally
            {
                feature.BypassVisibilityForValidation=false;
                feature.EnableGi=wasEnabled;feature.Intensity=priorIntensity;feature.PreserveNativeAmbient=preserveAmbient;
                target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(read);
                Object.DestroyImmediate(neutral);Object.DestroyImmediate(colored);Object.DestroyImmediate(black);
                EditorSceneManager.RestoreSceneManagerSetup(prior);
            }
        }

        private static int Renderer(out BurpeGiFeature feature)
        {
            Require(BurpeGiFeature.BridgeInstalled,"Install the exact URP bridge using Tools~/install-urp-gi-bridge.mjs.");
            var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Require(pipeline,"An active URP asset is required.");
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if(!renderer)
            {
                renderer=ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.renderingMode=RenderingMode.DeferredPlus;
                AssetDatabase.CreateAsset(renderer,RendererPath);
                feature=ScriptableObject.CreateInstance<BurpeGiFeature>();feature.name="BURP-E Diffuse GI";
                var data=new SerializedObject(feature);
                data.FindProperty("worldIndirectShader").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
                data.FindProperty("geometryLayers").intValue=-1;
                data.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.AddObjectToAsset(feature,renderer);
                renderer.rendererFeatures.Add(feature);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature,out string _,out long localId);
                var map=new SerializedObject(renderer);
                var features=map.FindProperty("m_RendererFeatureMap");
                features.arraySize=1;features.GetArrayElementAtIndex(0).longValue=localId;
                map.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(renderer);
                AssetDatabase.SaveAssets();
            }
            else feature=renderer.rendererFeatures.Find(f=>f is BurpeGiFeature) as BurpeGiFeature;
            Require(feature,"The dedicated renderer asset has no BURP-E feature.");
            var serialized=new SerializedObject(pipeline);
            var renderers=serialized.FindProperty("m_RendererDataList");
            for(int i=0;i<renderers.arraySize;i++)
                if(renderers.GetArrayElementAtIndex(i).objectReferenceValue==renderer)return i;
            int index=renderers.arraySize++;
            renderers.GetArrayElementAtIndex(index).objectReferenceValue=renderer;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return index;
        }

        private static Material MaterialAsset(string label,bool openPbr,Color color)
        {
            var path=$"{Folder}/{label}.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material)return material;
            material=new Material(Shader.Find(openPbr?"ByKush/OpenPBR Realtime":"Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor",color);
            AssetDatabase.CreateAsset(material,path);
            return material;
        }

        private static void Build(int renderer,Material neutral,Material colored,Material black,
            out Camera camera,out Light light,out GameObject panel,out GameObject wall)
        {
            RenderSettings.ambientMode=AmbientMode.Custom;
            RenderSettings.ambientProbe=new SphericalHarmonicsL2();
            RenderSettings.skybox=null;
            RenderSettings.reflectionIntensity=0;
            RenderSettings.fog=false;
            Box("Neutral floor",new Vector3(0,-.09f,1),new Vector3(3.8f,.18f,4.2f),neutral);
            Box("Neutral block",new Vector3(-.65f,.3f,1.25f),Vector3.one*.6f,neutral);
            panel=Box("Offscreen emitter",new Vector3(2.18f,1.05f,1),new Vector3(.18f,2.1f,3.6f),colored);
            wall=Box("Thin wall",new Vector3(1.75f,.92f,1),new Vector3(.045f,1.84f,3.8f),black);
            wall.SetActive(false);
            light=new GameObject("Directional light").AddComponent<Light>();
            light.type=LightType.Directional;light.lightmapBakeType=LightmapBakeType.Realtime;
            light.intensity=3;light.useColorTemperature=false;light.shadows=LightShadows.None;
            light.transform.rotation=Quaternion.LookRotation(new Vector3(.32f,-.95f,.05f));
            camera=new GameObject("GI test camera").AddComponent<Camera>();
            camera.tag="MainCamera";camera.orthographic=true;camera.orthographicSize=1.18f;camera.aspect=4f/3f;
            camera.nearClipPlane=.1f;camera.farClipPlane=50;camera.allowMSAA=false;camera.allowHDR=true;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.transform.position=new Vector3(0,3.6f,-4.5f);
            camera.transform.LookAt(new Vector3(0,0,1));
            camera.GetUniversalAdditionalCameraData().SetRenderer(renderer);
        }

        private static GameObject Box(string label,Vector3 p,Vector3 s,Material m)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name=label;go.transform.position=p;go.transform.localScale=s;
            go.GetComponent<MeshRenderer>().sharedMaterial=m;
            return go;
        }

        private static void SaveImage(Texture2D read,string file)
        {
            var image=new Texture2D(read.width,read.height,TextureFormat.RGBA32,false);
            try
            {
                var pixels=read.GetPixels();
                for(int i=0;i<pixels.Length;i++)
                {
                    var p=pixels[i];
                    pixels[i]=new Color(p.r/(1+p.r),p.g/(1+p.g),p.b/(1+p.b),1).gamma;
                }
                image.SetPixels(pixels);image.Apply();
                string dir=Path.Combine(Application.dataPath,"../Library/BURP-E");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir,file),image.EncodeToPNG());
            }
            finally{Object.DestroyImmediate(image);}
        }

        private static void CheckSavedScenes()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);
                Require(!scene.isDirty&&!string.IsNullOrEmpty(scene.path),"Save the current scene setup before starting this fixture.");
            }
        }

        private static void Require(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }
    }
}
