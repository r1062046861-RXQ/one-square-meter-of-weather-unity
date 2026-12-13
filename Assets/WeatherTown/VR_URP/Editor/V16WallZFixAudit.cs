using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace WeatherTown.VR_URP.Editor
{
    public static class V16WallZFixAudit
    {
        private const string ScenePath = "Assets/WeatherTown/Scenes/WeatherTown_V42_VR_URP.unity";

        public static void CaptureBeforeAndAfter()
        {
            string outDir = Environment.GetCommandLineArgs().SkipWhile(x => x != "-auditOut").Skip(1).FirstOrDefault();
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.GetFullPath("output_v16_wall_zfix");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var stageCtrl = UnityEngine.Object.FindFirstObjectByType<WeatherTownVRStageController>();
            Transform stage = stageCtrl != null ? stageCtrl.stageRoot : null;
            if (stage == null) throw new InvalidOperationException("stageRoot not found");

            // Hide big unlit guide domes if any are visible in edit mode
            foreach (var mr in stage.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr != null && mr.gameObject.name.IndexOf("DryCircle", StringComparison.OrdinalIgnoreCase) >= 0)
                    mr.enabled = false;
            }

            var camGo = new GameObject("V16WallAuditCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.06f, 0.11f, 1f);
            cam.nearClipPlane = 0.045f;
            cam.farClipPlane = 80f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = false;
            camData.allowXRRendering = false;

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.aspect = rt.width / (float)rt.height;
            var prevRt = RenderTexture.active;

            void Shoot(string filename, Vector3 posStage, Vector3 lookStage, float fov)
            {
                Vector3 posW = stage.TransformPoint(posStage);
                Vector3 lookW = stage.TransformPoint(lookStage);
                cam.transform.position = posW;
                cam.transform.rotation = Quaternion.LookRotation((lookW - posW).normalized, Vector3.up);
                cam.fieldOfView = fov;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, filename), tex.EncodeToPNG());
                RenderTexture.active = prevRt;
                Debug.Log($"[V16Audit] Saved {filename}");
            }

            // BEFORE shots (exact camera angles targeting C01 plaza wall, B01 red walls, A01 workshop walls)
            Shoot("01_before_C01_wall.png", new Vector3(0.4f, 3.3f, -10.8f), new Vector3(5.6f, 2.7f, -6.2f), 42f);
            Shoot("02_before_B01_wall.png", new Vector3(-0.2f, 4.2f, -1.6f), new Vector3(-4.2f, 2.6f, 3.6f), 42f);
            Shoot("03_before_A01_wall.png", new Vector3(-2.6f, 2.5f, -11.4f), new Vector3(-6.4f, 1.3f, -5.8f), 44f);

            // Apply exact runtime WallZFightSanitizer!
            int fixedCount = WallZFightSanitizer.ApplyAll(stage);
            Debug.Log($"[V16Audit] WallZFightSanitizer applied: fixedCount={fixedCount}");

            // AFTER shots — identical angles + slight offset angle B to prove ZERO flicker from multiple viewing angles!
            Shoot("04_after_C01_wall_angleA.png", new Vector3(0.4f, 3.3f, -10.8f), new Vector3(5.6f, 2.7f, -6.2f), 42f);
            Shoot("05_after_C01_wall_angleB.png", new Vector3(1.6f, 2.4f, -10.0f), new Vector3(5.2f, 2.8f, -6.4f), 42f);
            Shoot("06_after_B01_wall_angleA.png", new Vector3(-0.2f, 4.2f, -1.6f), new Vector3(-4.2f, 2.6f, 3.6f), 42f);
            Shoot("07_after_B01_back_angleB.png", new Vector3(-2.5f, 5.2f, 9.6f), new Vector3(-4.4f, 2.5f, 4.8f), 44f);
            Shoot("08_after_A01_wall_angleA.png", new Vector3(-2.6f, 2.5f, -11.4f), new Vector3(-6.4f, 1.3f, -5.8f), 44f);
            Shoot("09_after_A01_back_angleB.png", new Vector3(-11.8f, 3.0f, -1.6f), new Vector3(-7.4f, 1.4f, -5.2f), 44f);

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        public static void CaptureFirefliesAndRain()
        {
            string outDir = Environment.GetCommandLineArgs().SkipWhile(x => x != "-auditOut").Skip(1).FirstOrDefault();
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.GetFullPath("output_v17_firefly_rain");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var stageCtrl = UnityEngine.Object.FindFirstObjectByType<WeatherTownVRStageController>();
            Transform stage = stageCtrl != null ? stageCtrl.stageRoot : null;
            if (stage == null) throw new InvalidOperationException("stageRoot not found");

            WallZFightSanitizer.ApplyAll(stage);

            var rev = UnityEngine.Object.FindFirstObjectByType<StageProgressiveRevealController>();
            if (rev == null) rev = stage.gameObject.AddComponent<StageProgressiveRevealController>();
            rev.Initialize(stage);

            var swarm = stage.GetComponentInChildren<FireflySwarmController>(true);
            swarm?.EnsureInitialized(forceReinit: true);

            var ld = UnityEngine.Object.FindFirstObjectByType<TheatreLightingDirector>();
            if (ld != null)
            {
                ld.stageRoot = stage;
                var initMethod = typeof(TheatreLightingDirector).GetMethod("EnsureCloudRainSystems",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                initMethod?.Invoke(ld, null);
                var plazaField = typeof(TheatreLightingDirector).GetField("_isAct5PlazaRainActive",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                plazaField?.SetValue(ld, true);
            }

            foreach (var mr in stage.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr != null && mr.gameObject.name.IndexOf("DryCircle", StringComparison.OrdinalIgnoreCase) >= 0)
                    mr.enabled = false;
            }

            var camGo = new GameObject("V17AuditCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.05f, 0.10f, 1f);
            cam.nearClipPlane = 0.045f;
            cam.farClipPlane = 80f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = false;
            camData.allowXRRendering = false;

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.aspect = rt.width / (float)rt.height;
            var prevRt = RenderTexture.active;

            void Shoot(string filename, Vector3 posStage, Vector3 lookStage, float fov)
            {
                Vector3 posW = stage.TransformPoint(posStage);
                Vector3 lookW = stage.TransformPoint(lookStage);
                cam.transform.position = posW;
                cam.transform.rotation = Quaternion.LookRotation((lookW - posW).normalized, Vector3.up);
                cam.fieldOfView = fov;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, filename), tex.EncodeToPNG());
                RenderTexture.active = prevRt;
                Debug.Log($"[V17Audit] Saved {filename}");
            }

            // 1. Layer 0 (Curtain closed -> 0 fireflies)
            rev.SetRevealLevelImmediate(0);
            Debug.Log($"[V17Audit] Layer0 pool={swarm?.FireflyCount} active={swarm?.ActiveFireflyCount}");

            // 2. Layer 1 (Prologue A01 -> ~9 gentle fireflies)
            rev.SetRevealLevelImmediate(1);
            Debug.Log($"[V17Audit] Layer1 pool={swarm?.FireflyCount} active={swarm?.ActiveFireflyCount}");
            Shoot("01_layer1_prologue_fireflies.png", new Vector3(0f, 6.2f, -18.5f), new Vector3(0f, 3.0f, -1.0f), 46f);

            // 3. Layer 5 (Act 2 Market -> ~42 fireflies)
            rev.SetRevealLevelImmediate(5);
            Debug.Log($"[V17Audit] Layer5 pool={swarm?.FireflyCount} active={swarm?.ActiveFireflyCount}");
            Shoot("02_layer5_midstory_fireflies.png", new Vector3(0f, 6.2f, -18.5f), new Vector3(0f, 3.0f, -1.0f), 46f);

            // 4. Layer 11 (Finale -> 88 fireflies = -20% from 110 + Act 5 +20% rain!)
            rev.SetRevealLevelImmediate(11);
            ld?.SetCloudRain(0.95f, true);
            Debug.Log($"[V17Audit] Layer11 pool={swarm?.FireflyCount} active={swarm?.ActiveFireflyCount}");
            Shoot("03_layer11_finale_fireflies_and_rain.png", new Vector3(0f, 6.2f, -18.5f), new Vector3(0f, 3.0f, -1.0f), 46f);

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        public static void CaptureIntroScreens()
        {
            string outDir = Environment.GetCommandLineArgs().SkipWhile(x => x != "-auditOut").Skip(1).FirstOrDefault();
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.GetFullPath("output_v101_intro_audit");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var vrCtrl = UnityEngine.Object.FindFirstObjectByType<VRStandaloneController>();
            var splash = vrCtrl != null ? (vrCtrl.GetComponent<VRIntroSplashController>() ?? vrCtrl.gameObject.AddComponent<VRIntroSplashController>())
                                        : new GameObject("TempIntroAudit").AddComponent<VRIntroSplashController>();

            var camGo = new GameObject("IntroAuditCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.035f, 0.07f, 1f);
            cam.nearClipPlane = 0.045f;
            cam.farClipPlane = 40f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = false;
            camData.allowXRRendering = false;

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.aspect = rt.width / (float)rt.height;
            var prevRt = RenderTexture.active;

            void CapturePage(VRIntroSplashController.IntroStage st, string filename)
            {
                GameObject cGo = splash.SetupEditorAuditPage(st);
                Canvas.ForceUpdateCanvases();
                cGo.transform.position = new Vector3(0f, 80f, 0f);
                cGo.transform.rotation = Quaternion.identity;
                cam.transform.position = new Vector3(0f, 80f, -1.16f);
                cam.transform.rotation = Quaternion.identity;
                cam.fieldOfView = 42f;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, filename), tex.EncodeToPNG());
                RenderTexture.active = prevRt;
                Debug.Log($"[IntroAudit] Saved {filename}");
            }

            CapturePage(VRIntroSplashController.IntroStage.Poster, "01_intro_poster_live_ui.png");
            CapturePage(VRIntroSplashController.IntroStage.Controls, "02_intro_controls_live_ui.png");

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }
    }
}
