using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ByKush.BURPE
{
    public static class BurpeRadianceTools
    {
        [MenuItem("Tools/BURP-E/Create Realtime Radiance Volume")]
        private static void CreateVolume()
        {
            var go=new GameObject("BURP-E Realtime Radiance Volume");
            Undo.RegisterCreatedObjectUndo(go,"Create BURP-E radiance volume");
            if(SceneView.lastActiveSceneView!=null) go.transform.position=SceneView.lastActiveSceneView.pivot;
            var probe=Undo.AddComponent<ReflectionProbe>(go);
            probe.mode=ReflectionProbeMode.Realtime;
            probe.refreshMode=ReflectionProbeRefreshMode.EveryFrame;
            probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution=128;
            probe.hdr=true;
            probe.boxProjection=true;
            probe.size=new Vector3(20,10,20);
            probe.intensity=1;
            Selection.activeGameObject=go;
            Debug.Log("BURP-E: realtime radiance volume created. Position and resize it to contain the test area and camera. Capture updates are time-sliced.");
        }
    }
}
