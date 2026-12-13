using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WeatherTown
{
    public static partial class RearAudit
    {
        public static void Shots()
        {
            Transform stage = Stage();
            string dir=Path.Combine(Output,"renders");
            Directory.CreateDirectory(dir);
            var camera=new GameObject("Rear audit camera").AddComponent<Camera>();
            camera.enabled=false;
            // XR is disabled on this offscreen camera through URP camera data below.
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.075f,.092f,.15f);
            camera.useOcclusionCulling=false;
            camera.nearClipPlane=.007f;
            camera.farClipPlane=20f;
            camera.allowHDR=false;
            camera.allowMSAA=true;
            var extra=camera.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing=false;
            extra.allowXRRendering=false;
            var rt=new RenderTexture(3200,2000,24,RenderTextureFormat.ARGB32);
            var frame=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            camera.targetTexture=rt;
            camera.aspect=rt.width/(float)rt.height;
            var prev=RenderTexture.active;
            var fill=new GameObject("Temporary inspection key").AddComponent<Light>();
            fill.type=LightType.Directional;
            fill.shadows=LightShadows.None;
            fill.color=new Color(1f,.94f,.83f);
            fill.intensity=.84f;
            fill.transform.rotation=stage.rotation*Quaternion.Euler(47f,24f,0);
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.65f,.68f,.79f);
            void Save(string name,Vector3 at,Vector3 focus,float fov)
            {
                camera.transform.position=stage.TransformPoint(at);
                camera.transform.rotation=Quaternion.LookRotation(stage.TransformPoint(focus)-camera.transform.position,stage.up);
                camera.fieldOfView=fov;
                if (name == "01_overview") camera.Render();
                camera.Render();
                RenderTexture.active=rt;
                frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                frame.Apply();
                File.WriteAllBytes(Path.Combine(dir,name+".png"),frame.EncodeToPNG());
                RenderTexture.active=prev;
                Debug.Log($"REAR_PNG {name}");
            }
            // Only hide the flying props in the inspection view, above the architectural sections.
            foreach (var mr in stage.GetComponentsInChildren<MeshRenderer>())
            {
                var local=stage.InverseTransformPoint(mr.bounds.center);
                if (local.y>8.4f && (mr.name.Contains("Sky") || mr.name.Contains("Cloud") ||
                    mr.name.Contains("Crane") || mr.name.Contains("Star") || mr.name.Contains("Plane") ||
                    mr.name.Contains("Moon") || mr.name.Contains("Hanging"))) mr.enabled=false;
            }
            Save("01_overview",new Vector3(1.2f,15.8f,-9.1f),new Vector3(1.3f,3.05f,4.05f),52f);
            Save("02_A04",new Vector3(-4.16f,4.71f,7.26f),new Vector3(-7.04f,4.74f,7.56f),52f);
            Save("03_C03",new Vector3(7.47f,4.82f,3.97f),new Vector3(10.26f,4.95f,6.15f),51f);
            Save("04_east",new Vector3(6.42f,13.74f,-2.26f),new Vector3(7.45f,1.92f,-1.48f),51f);
            Save("05_clock",new Vector3(.83f,12.22f,2.21f),new Vector3(.43f,3.36f,5.95f),49f);
            Save("06_BR2",new Vector3(3.03f,9.02f,1.75f),new Vector3(6.5f,4.06f,6.42f),47f);
            Save("07_reverse",new Vector3(-.45f,13.2f,12.03f),new Vector3(1.25f,2.7f,5.49f),59f);
            Save("08_S3",new Vector3(11.19f,5.24f,-7.56f),new Vector3(8.53f,1.41f,-3.58f),54f);
            Save("09_forest",new Vector3(-3.79f,8.21f,11.48f),new Vector3(-2.5f,5.36f,7.26f),57f);
            camera.targetTexture=null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(fill.gameObject);
        }
    }
}
