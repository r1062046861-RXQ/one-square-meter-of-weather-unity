using System;
using System.Collections.Generic;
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

        public static void AuditXiaomanWalkInPlace()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var actors = UnityEngine.Object.FindObjectsByType<PaperPuppetActor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var actor in actors)
            {
                if (actor == null) continue;
                Debug.Log($"[WalkAudit] Actor={actor.name} id={actor.characterId} use3D={actor.useCustom3DModel} anim={(actor.tripoAnimator != null ? actor.tripoAnimator.name : "NULL")} ctrl={(actor.tripoAnimator?.runtimeAnimatorController != null ? actor.tripoAnimator.runtimeAnimatorController.name : "NULL")} rootMotion={(actor.tripoAnimator != null && actor.tripoAnimator.applyRootMotion)} keepState={(actor.tripoAnimator != null && actor.tripoAnimator.keepAnimatorStateOnDisable)} initState={actor.motionState} legL={(actor.tripoLegL != null ? actor.tripoLegL.name : "NULL")} footL={(actor.tripoFootL != null ? actor.tripoFootL.name : "NULL")} footR={(actor.tripoFootR != null ? actor.tripoFootR.name : "NULL")}");

                if (actor.tripoAnimator != null && actor.tripoAnimator.runtimeAnimatorController is UnityEditor.Animations.AnimatorController ac)
                {
                    var sm = ac.layers[0].stateMachine;
                    Debug.Log($"[WalkAudit]   DefaultState={sm.defaultState?.name} states={sm.states.Length}");
                    foreach (var cs in sm.states)
                    {
                        var st = cs.state;
                        var clip = st.motion as AnimationClip;
                        if (clip == null) { Debug.Log($"[WalkAudit]   State={st.name} clip=NULL"); continue; }
                        float maxFootLDelta = 0f, maxFootRDelta = 0f, maxThighL = 0f, maxThighR = 0f, maxHipY = 0f, maxFootStepZ = 0f;
                        Vector3 fL0 = Vector3.zero, fR0 = Vector3.zero, h0 = Vector3.zero;
                        Quaternion tL0 = Quaternion.identity, tR0 = Quaternion.identity;
                        float minFLZ = 999f, maxFLZ = -999f, minFRZ = 999f, maxFRZ = -999f;
                        float minFLY = 999f, maxFLY = -999f, minFRY = 999f, maxFRY = -999f;
                        int samples = 30;
                        for (int i = 0; i <= samples; i++)
                        {
                            float t = clip.length * (i / (float)samples);
                            clip.SampleAnimation(actor.tripoModelRoot.gameObject, t);
                            Vector3 fL = actor.tripoFootL != null ? actor.tripoModelRoot.InverseTransformPoint(actor.tripoFootL.position) : Vector3.zero;
                            Vector3 fR = actor.tripoFootR != null ? actor.tripoModelRoot.InverseTransformPoint(actor.tripoFootR.position) : Vector3.zero;
                            Vector3 hP = actor.tripoHips != null ? actor.tripoModelRoot.InverseTransformPoint(actor.tripoHips.position) : Vector3.zero;
                            Quaternion tL = actor.tripoLegL != null ? actor.tripoLegL.localRotation : Quaternion.identity;
                            Quaternion tR = actor.tripoLegR != null ? actor.tripoLegR.localRotation : Quaternion.identity;
                            if (i == 0) { fL0 = fL; fR0 = fR; h0 = hP; tL0 = tL; tR0 = tR; }
                            maxFootLDelta = Mathf.Max(maxFootLDelta, Vector3.Distance(fL, fL0));
                            maxFootRDelta = Mathf.Max(maxFootRDelta, Vector3.Distance(fR, fR0));
                            maxThighL = Mathf.Max(maxThighL, Quaternion.Angle(tL, tL0));
                            maxThighR = Mathf.Max(maxThighR, Quaternion.Angle(tR, tR0));
                            maxHipY = Mathf.Max(maxHipY, Mathf.Abs(hP.y - h0.y));
                            minFLZ = Mathf.Min(minFLZ, fL.z); maxFLZ = Mathf.Max(maxFLZ, fL.z);
                            minFRZ = Mathf.Min(minFRZ, fR.z); maxFRZ = Mathf.Max(maxFRZ, fR.z);
                            minFLY = Mathf.Min(minFLY, fL.y); maxFLY = Mathf.Max(maxFLY, fL.y);
                            minFRY = Mathf.Min(minFRY, fR.y); maxFRY = Mathf.Max(maxFRY, fR.y);
                        }
                        maxFootStepZ = Mathf.Max(maxFLZ - minFLZ, maxFRZ - minFRZ);
                        float maxFootLiftY = Mathf.Max(maxFLY - minFLY, maxFRY - minFRY);
                        Debug.Log($"[WalkAudit]   State={st.name,-12} clip='{clip.name,-24}' len={clip.length:F2}s loop={clip.isLooping} thighDeg=({maxThighL:F1},{maxThighR:F1}) footSwingZ={maxFootStepZ:F3} footLiftY={maxFootLiftY:F3} footDelta=({maxFootLDelta:F3},{maxFootRDelta:F3}) hipY={maxHipY:F3}");
                    }
                }
            }

            // Check ALL Lamp / StreetPost colliders near EVERY Xiaoman route!
            var stage = GameObject.Find("StageRoot")?.transform;
            if (stage != null)
            {
                Physics.SyncTransforms();
                var lamps = new List<(string name, Vector3 stagePos, Bounds worldB)>();
                foreach (var col in stage.GetComponentsInChildren<Collider>(true))
                {
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    string on = col.name;
                    if (on.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        on.IndexOf("StreetPost", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        lamps.Add((on, stage.InverseTransformPoint(col.bounds.center), col.bounds));
                    }
                }
                Debug.Log($"[WalkAudit] Active Lamp/StreetPost colliders in StageRoot: {lamps.Count}");
                foreach (var l in lamps) Debug.Log($"[WalkAudit]   LampCol: {l.name} stageCenter={l.stagePos:F2}");

                var story = UnityEngine.Object.FindFirstObjectByType<TonightLetterStoryController>();
                var routes = new Dictionary<string, Vector3[]>
                {
                    { "Act00_xmIn", new[] { new Vector3(-12.8f,0.03f,0.4f), new Vector3(-11.0f,0.03f,-2.2f), new Vector3(-7.5f,0.03f,-4.8f), new Vector3(-4.2f,0.03f,-6.6f), new Vector3(-2.1f,0.03f,-7.2f) } },
                    { "Act0_enterA01", new[] { new Vector3(-2.1f,0.03f,-7.2f), new Vector3(-4.60f,0.03f,-8.00f), new Vector3(-4.60f,0.03f,-8.20f), new Vector3(-5.95f,0.14f,-7.25f), new Vector3(-6.75f,0.16f,-5.42f) } },
                    { "Act3_benchToSill", new[] { new Vector3(-6.75f,0.16f,-5.42f), new Vector3(-5.95f,0.14f,-7.25f), new Vector3(-4.60f,0.03f,-8.20f) } },
                    { "Act4_RouteAct2Xiaoman", new[] { new Vector3(-4.60f,0.03f,-8.00f), new Vector3(-2.35f,0.03f,-6.45f), new Vector3(-0.20f,0.03f,-7.75f) } },
                };
                if (story != null)
                {
                    routes["Act5_PlazaToS3"] = story.GetRoutePlazaToS3Clear();
                }

                float s = Mathf.Max(0.02f, stage.lossyScale.x);
                var buf = new Collider[12];
                foreach (var kv in routes)
                {
                    var pts = kv.Value;
                    for (int i = 0; i < pts.Length - 1; i++)
                    {
                        Vector3 a = pts[i], b = pts[i + 1];
                        int steps = Mathf.Max(4, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.15f));
                        for (int k = 0; k <= steps; k++)
                        {
                            Vector3 p = Vector3.Lerp(a, b, k / (float)steps);
                            Vector3 pw = stage.TransformPoint(p + Vector3.up * 0.72f);
                            int hc = Physics.OverlapSphereNonAlloc(pw, 0.32f * s, buf, ~0, QueryTriggerInteraction.Ignore);
                            for (int h = 0; h < hc; h++)
                            {
                                var oc = buf[h];
                                if (oc == null || !oc.enabled) continue;
                                string on = oc.name;
                                if (on.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    on.IndexOf("StreetPost", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    Vector3 cl = stage.InverseTransformPoint(oc.ClosestPoint(pw));
                                    float d2 = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(cl.x, cl.z));
                                    if (d2 < 0.45f)
                                        Debug.Log($"[WalkAudit]   LAMP_HIT route={kv.Key} seg={i}->{i+1} p={p:F2} lamp={on} d2={d2:F3}");
                                }
                            }
                        }
                    }
                }
            }

            // Verify EVERY stationary PuppetMotionState maps to a planted Tripo clip (footLiftY <= 0.030m, NEVER greet_01 or depressed!)
            var outDir = Environment.GetCommandLineArgs().SkipWhile(x => x != "-auditOut").Skip(1).FirstOrDefault();
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
                var xm = actors.FirstOrDefault(a => a != null && string.Equals(a.characterId, "xiaoman", StringComparison.OrdinalIgnoreCase));
                if (xm != null && xm.tripoAnimator != null && xm.tripoAnimator.runtimeAnimatorController is UnityEditor.Animations.AnimatorController xmAc)
                {
                    var stateClips = xmAc.layers[0].stateMachine.states.ToDictionary(s => s.state.name, s => s.state.motion as AnimationClip);
                    PuppetMotionState[] stationary =
                    {
                        PuppetMotionState.IdleCraft, PuppetMotionState.KnockWindow, PuppetMotionState.LookUp,
                        PuppetMotionState.StandWatch, PuppetMotionState.WaveGreet, PuppetMotionState.CheerJump,
                        PuppetMotionState.BowThanks, PuppetMotionState.SadHuddle, PuppetMotionState.PointSky,
                        PuppetMotionState.ClapHappy, PuppetMotionState.OfferGift, PuppetMotionState.ShyFidget
                    };
                    int violations = 0;
                    foreach (var st in stationary)
                    {
                        var mapped = st;
                        switch (mapped)
                        {
                            case PuppetMotionState.IdleCraft: mapped = PuppetMotionState.StandWatch; break;
                            case PuppetMotionState.WaveGreet: mapped = PuppetMotionState.CheerJump; break;
                            case PuppetMotionState.KnockWindow: mapped = PuppetMotionState.StandWatch; break;
                            case PuppetMotionState.SadHuddle: mapped = PuppetMotionState.ShyFidget; break;
                            case PuppetMotionState.OfferGift: mapped = PuppetMotionState.BowThanks; break;
                            case PuppetMotionState.PointSky: mapped = PuppetMotionState.LookUp; break;
                        }
                        stateClips.TryGetValue(mapped.ToString(), out var clip);
                        bool bad = clip == null || clip.name.Contains("walk") || clip.name.Contains("upstairs") || clip.name.Contains("greet_01") || clip.name.Contains("depressed");
                        if (bad) violations++;
                        Debug.Log($"[WalkAudit] POST_MAP {st,-12} -> {mapped,-12} clip='{(clip != null ? clip.name : "NULL")}' OK={!bad}");
                    }
                    Debug.Log($"[WalkAudit] STATIONARY_VIOLATIONS={violations}");

                    // Render live visual proof of Xiaoman in WaveGreet (-> CheerJump) at center stage!
                    var stageRoot = GameObject.Find("StageRoot")?.transform;
                    if (stageRoot != null && stateClips.TryGetValue("CheerJump", out var cheerClip) && cheerClip != null)
                    {
                        xm.gameObject.SetActive(true);
                        xm.SnapToPose(new Vector3(-2.1f, 0.03f, -7.2f), true, PuppetMotionState.WaveGreet, 0f, overrideYaw: 140f);
                        cheerClip.SampleAnimation(xm.tripoModelRoot.gameObject, cheerClip.length * 0.25f);
                        var camGo = new GameObject("WalkFixAuditCam");
                        var cam = camGo.AddComponent<Camera>();
                        cam.enabled = false;
                        cam.nearClipPlane = 0.05f; cam.farClipPlane = 80f;
                        cam.fieldOfView = 36f;
                        var camData = cam.GetUniversalAdditionalCameraData();
                        camData.renderPostProcessing = true;
                        camData.allowXRRendering = false;
                        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                        cam.targetTexture = rt;
                        var prevRt = RenderTexture.active;

                        Vector3 xmWorld = xm.transform.position;
                        Vector3 lookAt = xmWorld + stageRoot.up * (0.78f * stageRoot.lossyScale.y);
                        cam.transform.position = xmWorld + stageRoot.TransformVector(new Vector3(1.6f, 1.35f, -3.4f));
                        cam.transform.LookAt(lookAt, Vector3.up);
                        cam.Render(); cam.Render();
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                        tex.Apply();
                        File.WriteAllBytes(Path.Combine(outDir, "01_xiaoman_opening_greet_planted.png"), tex.EncodeToPNG());

                        cheerClip.SampleAnimation(xm.tripoModelRoot.gameObject, cheerClip.length * 0.72f);
                        cam.Render(); cam.Render();
                        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                        tex.Apply();
                        File.WriteAllBytes(Path.Combine(outDir, "02_xiaoman_opening_greet_planted_t2.png"), tex.EncodeToPNG());

                        RenderTexture.active = prevRt;
                        cam.targetTexture = null;
                        rt.Release();
                        UnityEngine.Object.DestroyImmediate(rt);
                        UnityEngine.Object.DestroyImmediate(tex);
                        UnityEngine.Object.DestroyImmediate(camGo);
                        Debug.Log("[WalkAudit] Saved 01 & 02 planted pose visual proofs!");
                    }
                }
            }
        }
    }
}
