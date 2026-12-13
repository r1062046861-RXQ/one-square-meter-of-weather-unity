using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WeatherTown.VR_URP.Editor
{
    public static class V15PolishVisualAudit
    {
        private const string ScenePath = "Assets/WeatherTown/Scenes/WeatherTown_V42_VR_URP.unity";

        public static void CaptureAll()
        {
            string outDir = Environment.GetCommandLineArgs().SkipWhile(x => x != "-auditOut").Skip(1).FirstOrDefault();
            if (string.IsNullOrEmpty(outDir))
                outDir = Path.GetFullPath("output_v15_audit");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var stageCtrl = UnityEngine.Object.FindFirstObjectByType<WeatherTownVRStageController>();
            Transform stage = stageCtrl != null ? stageCtrl.stageRoot : null;
            if (stage == null) throw new InvalidOperationException("stageRoot not found");

            // 1. Run real DisableBrokenSquareContactShadows on every PaperPuppetActor (matches Awake() at runtime!)
            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var puppets = UnityEngine.Object.FindObjectsByType<PaperPuppetActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int disabledShadows = 0;
            foreach (var p in puppets)
            {
                var m = typeof(PaperPuppetActor).GetMethod("DisableBrokenSquareContactShadows", flags);
                m?.Invoke(p, null);
                foreach (var mr in p.GetComponentsInChildren<MeshRenderer>(true))
                    if (mr != null && mr.gameObject.name.IndexOf("ContactShadow", StringComparison.OrdinalIgnoreCase) >= 0 && !mr.enabled)
                        disabledShadows++;
            }
            Debug.Log($"[V15Audit] Puppets checked={puppets.Length} disabledContactShadows={disabledShadows}");

            // Setup D3D11 URP inspection camera
            var camGo = new GameObject("V15AuditCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.14f, 1f);
            cam.nearClipPlane = 0.01f;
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

            void Shoot(string filename, Vector3 posW, Vector3 lookW, float fov)
            {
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
                Debug.Log($"[V15Audit] Saved {filename}");
            }

            // Shot 1: Close-up of Xiaoman & Xiaoxia's feet on plaza cobblestones (verify ZERO dark square shadow!)
            if (puppets.Length >= 2)
            {
                Vector3 xm = stage.TransformPoint(new Vector3(-1.3f, 0.02f, -6.2f));
                Vector3 xx = stage.TransformPoint(new Vector3(0.1f, 0.02f, -6.1f));
                puppets[0].transform.position = xm;
                puppets[1].transform.position = xx;
                Vector3 mid = (xm + xx) * 0.5f;
                Shoot("01_puppets_feet_no_square.png",
                    stage.TransformPoint(new Vector3(-0.6f, 2.35f, -10.8f)),
                    mid + Vector3.up * 0.06f, 40f);
            }

            // Shot 2: Exercise EXACT VR boot order (EnsureStoryRuntimeResources -> CacheBuildingBounds pre-hide -> HideAllImmediate -> RevealAll -> SetBeacon on B01, C01, A01, D01)
            var story = UnityEngine.Object.FindFirstObjectByType<TonightLetterStoryController>();
            if (story != null)
            {
                typeof(TonightLetterStoryController).GetField("_stageRoot", flags)?.SetValue(story, stage);
                typeof(TonightLetterStoryController).GetMethod("EnsureStoryRuntimeResources", flags)?.Invoke(story, null);
                var rev = typeof(TonightLetterStoryController).GetField("_stageReveal", flags)?.GetValue(story) as StageProgressiveRevealController;
                rev?.HideAllImmediate();
                rev?.SetAllRevealedImmediate();

                var boundsList = typeof(TonightLetterStoryController).GetField("_cachedBuildingBoundsStage", flags)?.GetValue(story) as System.Collections.ICollection;
                Debug.Log($"[V15Audit] Pre-hide cached full-scale buildings count={(boundsList != null ? boundsList.Count : -1)}");

                // Test Act 1 B01, C01, Act 2 A01 cord, Act 5 D01 Clocktower guide arrows!
                story.SetAuditDemoGuideBeacon(new Vector3(-4.55f, 3.65f, 2.75f), 1.15f, 0); // B01
                story.SetAuditDemoGuideBeacon(new Vector3(6.35f, 3.45f, -5.80f), 1.15f, 1); // C01
                story.SetAuditDemoGuideBeacon(new Vector3(-5.47f, 1.85f, -7.79f), 1.05f, 2); // A01 exterior cord
                story.SetAuditDemoGuideBeacon(new Vector3(0.094f, 6.65f, 7.75f), 1.25f, 3); // D01 Clocktower dial

                Shoot("02_guide_arrows_roof_clear.png",
                    stage.TransformPoint(new Vector3(0.0f, 10.5f, -20.5f)),
                    stage.TransformPoint(new Vector3(0.2f, 4.8f, 0.5f)), 46f);
            }

            // Shot 3: Render the new VR World-Space Menu (with Music & Voice independent volume rows!)
            var vrCtrl = UnityEngine.Object.FindFirstObjectByType<VRStandaloneController>();
            if (vrCtrl != null)
            {
                typeof(VRStandaloneController).GetMethod("EnsureReferences", flags)?.Invoke(vrCtrl, null);
                typeof(VRStandaloneController).GetMethod("EnsureVrMenuBuilt", flags)?.Invoke(vrCtrl, null);
                var menuGo = typeof(VRStandaloneController).GetField("_menuGo", flags)?.GetValue(vrCtrl) as GameObject;
                if (menuGo != null)
                {
                    menuGo.SetActive(true);
                    typeof(VRStandaloneController).GetMethod("RefreshVrMenuLabels", flags)?.Invoke(vrCtrl, new object[] { true });
                    Canvas.ForceUpdateCanvases();
                    menuGo.transform.position = new Vector3(0f, 50f, 0f);
                    menuGo.transform.rotation = Quaternion.identity;
                    Shoot("03_vr_menu_audio_sliders.png",
                        new Vector3(0f, 50f, -1.18f),
                        new Vector3(0f, 50f, 0f), 46f);
                }
            }

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }
    }
}
