using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ByKush.BURPE
{
    public static class BurpeRadianceTools
    {
        [MenuItem("Tools/BURP-E/Create World Lighting Test Scene")]
        private static void CreateTestScene()
        {
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var shader=Shader.Find("ByKush/OpenPBR Realtime");
            if(shader==null){Debug.LogError("Install OpenPBR Realtime to create the reference scene.");return;}
            var folder=AssetDatabase.GenerateUniqueAssetPath("Assets/BurpeLightingTest");
            AssetDatabase.CreateFolder("Assets",System.IO.Path.GetFileName(folder));
            Scene scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Material Make(string name,Color color,float metal,float rough)
            {
                var m=new Material(shader){name=name};
                m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",metal);m.SetFloat("_Roughness",rough);
                foreach(string mode in new[]{"_BaseMode","_MetalMode","_RoughMode","_NormalMode","_AOMode","_EmissionMode"})
                    if(m.HasProperty(mode))m.SetFloat(mode,2);
                foreach(string active in new[]{"_BaseActive","_MetalActive","_RoughActive","_NormalActive","_AOActive","_EmissionActive"})
                    if(m.HasProperty(active))m.SetFloat(active,0);
                AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m;
            }
            GameObject Box(string name,Vector3 p,Vector3 scale,Material m)
            {
                var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=name;o.transform.position=p;o.transform.localScale=scale;
                o.GetComponent<Renderer>().sharedMaterial=m;return o;
            }
            var camera=new GameObject("Reference Camera").AddComponent<Camera>();
            camera.tag="MainCamera";camera.transform.position=new Vector3(0,1.5f,-7);camera.nearClipPlane=.05f;
            var light=new GameObject("Sun").AddComponent<Light>();light.type=LightType.Directional;
            light.transform.rotation=Quaternion.Euler(50,-30,0);light.intensity=1.5f;light.shadows=LightShadows.Soft;
            var mirror=Make("Mirror",Color.white,1,0);
            Box("Mirror",new Vector3(0,1.5f,2),new Vector3(6,3,.1f),mirror);
            Box("Green cube - behind camera",new Vector3(1,1.5f,-9),Vector3.one*1.5f,Make("Green",Color.green,0,.8f));
            Box("Orange cube - visible",new Vector3(-2,0.75f,-2),Vector3.one*1.5f,Make("Orange",new Color(1,.35f,.04f),0,.8f));
            Box("Floor",new Vector3(0,-.1f,-3),new Vector3(18,.2f,18),Make("Floor",Color.gray,0,.8f));
            for(int i=0;i<6;i++)
            {
                var ball=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name="Roughness "+i/5f;ball.transform.position=new Vector3(-2.5f+i,.5f,.4f);
                ball.GetComponent<Renderer>().sharedMaterial=Make("Roughness_"+i,Color.white,1,i/5f);
            }
            var world=new GameObject("BURP-E World").AddComponent<BurpeWorldScene>();
            EditorSceneManager.SaveScene(scene,folder+"/WorldLightingTest.unity");
            BurpeWorldBaker.Bake(world);
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Selection.activeGameObject=world.gameObject;
            Debug.Log("BURP-E reference scene: one green cube behind camera, one orange cube in view. Use WorldAlbedo debug with screen refinement disabled.");
        }
    }
}
