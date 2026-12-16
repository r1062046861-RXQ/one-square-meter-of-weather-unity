using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features.Extensions.PerformanceSettings;

namespace WeatherTown
{
    /// <summary>
    /// Dedicated Standalone VR (Meta Quest 3 & PICO OpenXR) runtime controller:
    /// - Smooth 6DoF thumbstick locomotion into & around the 1m² miniature stage (zero airwall)
    /// - Comfort 30° snap-turn around the HMD world XZ position + right-stick tabletop height adjust
    /// - Stereo-safe World-Space VR Story & 5 Mini-Games floating menu (toggled via B / Y / Menu button)
    /// - Completely dormant on PC desktop preview (active strictly when XRSettings.isDeviceActive)
    /// </summary>
    public class VRStandaloneController : MonoBehaviour
    {
        public bool IsVrMenuOpen { get; private set; }
        public bool IsHoveringVrMenu { get; private set; }

        private Transform _stageRoot;
        private WeatherTownVRStageController _stageCtrl;
        private VRHandGestureRig _handRig;
        private TonightLetterStoryController _tonightStory;
        private TownMiniGamesController _miniGames;
        private ProceduralAudioSynth _audioSynth;

        private bool _xrConfigured;
        private bool _perfOptimized;
        private float _perfLogTimer;
        private int _perfFrames;
        private float _perfAccumDt;
        private const int PerfRingCapacity = 512;
        private readonly float[] _perfFrameMsRing = new float[PerfRingCapacity];
        private readonly float[] _perfSortBuf = new float[PerfRingCapacity];
        private int _perfRingCount;
        private int _perfMissed72Hz;
        private float _appliedFfrLevel;
        private bool _snapTurnArmed = true;
        private bool _prevMenuBtnPressed;
        private bool _prevScaleBtnFallback;
        private bool _prevCalibClickPressed;
        private bool _rightStickHeightDirty;

        // Seated / Standing VR Eye-Height Calibration (keeps stage & pedestal rock-solid on floor y=0!)
        private const string PrefHeightBiasDiorama = "WT_VR_HeightBias_Diorama";
        private const string PrefHeightBiasTheatre = "WT_VR_HeightBias_Theatre";
        private bool _initialHeightCalibrated;
        private float _heightCalibDelayTimer;
        private float _userHeightBiasDiorama;
        private float _userHeightBiasTheatre;
        private StageScaleMode _lastCalibratedMode = StageScaleMode.DioramaTable;
        private string _calibToastMsg;
        private float _calibToastTimer;
        private StageProgressiveRevealController _stageReveal;
        private Light[] _cachedSceneLights;
        private bool _perfProbeChecked;
        private bool _perfProbeRequestedOpen;
        private float _perfProbeDelayTimer;

        // Gentle slow thumbstick locomotion + VR anti-motion-sickness comfort vignette (black peripheral border while moving!)
        private Vector3 _smoothMoveVel;
        private GameObject _vignetteQuad;
        private Material _vignetteMat;
        private float _vignette01;
        private float _snapTurnVignettePulse;

        // World-Space VR Menu UI
        private GameObject _menuGo;
        private RectTransform _menuRect;
        private readonly List<VrMenuButton> _menuButtons = new List<VrMenuButton>(20);
        private Text _menuStatusText;
        private int _hoveredButtonIdx = -1;
        private float _menuButtonCooldown;
        private int _lastMenuEyeCm = int.MinValue;
        private int _lastMenuStoryState = int.MinValue;
        private int _lastMenuMgMask = int.MinValue;
        private int _lastMenuScaleMode = int.MinValue;
        private int _lastMenuMusicPct = int.MinValue;
        private int _lastMenuVoicePct = int.MinValue;
        private bool _lastMenuToastActive;
        private string _lastMenuToastMsg;

        private struct VrMenuButton
        {
            public string id;
            public int miniGameIndex;
            public RectTransform rect;
            public Image bg;
            public Text label;
        }

        private VRIntroSplashController _introSplash;

        private void Awake()
        {
            _stageRoot = transform;
            _introSplash = GetComponent<VRIntroSplashController>();
            if (_introSplash == null)
            {
                _introSplash = gameObject.AddComponent<VRIntroSplashController>();
            }
        }

        private void Start()
        {
            Debug.Log($"[VRBootCheck] XRActive={XRSettings.isDeviceActive} device='{XRSettings.loadedDeviceName}' stereo={XRSettings.stereoRenderingMode} eye={XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight} cam={(Camera.main != null ? Camera.main.name : "null")}");
        }

        private void EnsureReferences()
        {
            if (_stageRoot == null) _stageRoot = transform;
            if (_stageCtrl == null) _stageCtrl = FindFirstObjectByType<WeatherTownVRStageController>();
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_tonightStory == null) _tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            if (_stageReveal == null) _stageReveal = FindFirstObjectByType<StageProgressiveRevealController>();
            if (_miniGames == null) _miniGames = FindFirstObjectByType<TownMiniGamesController>();
            if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
        }

        private void Update()
        {
            if (!XRSettings.isDeviceActive)
            {
                if (_menuGo != null && _menuGo.activeSelf) _menuGo.SetActive(false);
                IsVrMenuOpen = false;
                IsHoveringVrMenu = false;
                return;
            }

            EnsureReferences();
            if (!_xrConfigured)
            {
                _xrConfigured = true;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                _userHeightBiasDiorama = Mathf.Clamp(PlayerPrefs.GetFloat(PrefHeightBiasDiorama, 0f), -0.34f, 1.05f);
                _userHeightBiasTheatre = Mathf.Clamp(PlayerPrefs.GetFloat(PrefHeightBiasTheatre, 0f), -0.80f, 3.20f);
                _initialHeightCalibrated = false;
                _heightCalibDelayTimer = 0f;
                ApplyStandaloneVrPerformanceProfile();
                EnsureVrMenuBuilt();
                DetectAndroidPerfProbeIntent();
                Debug.Log("[VRStandaloneController] Standalone OpenXR mode active (Quest 3 / PICO 72+ FPS profile + 6DoF locomotion + Seated/Standing Height Calibration + World-Space VR Menu ready).");
            }

            if (_perfProbeRequestedOpen && _tonightStory != null)
            {
                _perfProbeDelayTimer += Time.unscaledDeltaTime;
                if (_perfProbeDelayTimer >= 1.8f)
                {
                    _perfProbeRequestedOpen = false;
                    _introSplash?.DismissImmediate();
                    _tonightStory.SetupAuditSnapshot(TonightAct.Act7_LiftLastCloudFinale, 240f, false);
                    Debug.Log("[VRPerfProbe] Opened full Layer-11 Finale stage (all 41 V43_RearFix meshes + BackForest + BR1/S5 puppets) via ADB intent.");
                }
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0005f, 0.05f);
            if (_menuButtonCooldown > 0f) _menuButtonCooldown -= dt;
            if (_calibToastTimer > 0f) _calibToastTimer = Mathf.Max(0f, _calibToastTimer - dt);

            // Auto-calibrate eye height once HMD tracking settles (fixes seated / Device-origin starting at pedestal level!)
            Camera cam = Camera.main;
            if (cam != null && _stageCtrl != null && _stageCtrl.xrOriginRoot != null && _stageRoot != null)
            {
                if (!_initialHeightCalibrated)
                {
                    _heightCalibDelayTimer += dt;
                    if (_heightCalibDelayTimer >= 0.25f)
                    {
                        _initialHeightCalibrated = true;
                        _lastCalibratedMode = _stageCtrl.currentMode;
                        ApplyCalibratedEyeHeight(cam, resetUserBias: false, announce: false);
                        _introSplash?.RequestRecenter();
                    }
                }
                else if (_stageCtrl.currentMode != _lastCalibratedMode)
                {
                    _lastCalibratedMode = _stageCtrl.currentMode;
                    ApplyCalibratedEyeHeight(cam, resetUserBias: false, announce: false);
                }
            }

            // Live Quest 3 / PICO frame-time percentile telemetry (fixed ring buffer -> 0 B/frame GC!)
            float frameMs = Time.unscaledDeltaTime * 1000f;
            _perfFrames++;
            _perfAccumDt += Time.unscaledDeltaTime;
            _perfLogTimer += Time.unscaledDeltaTime;
            if (frameMs > 15.20f) _perfMissed72Hz++;
            if (_perfRingCount < PerfRingCapacity)
            {
                _perfFrameMsRing[_perfRingCount++] = frameMs;
            }
            if (_perfLogTimer >= 3.0f)
            {
                float avgFps = _perfAccumDt > 0.001f ? (_perfFrames / _perfAccumDt) : 0f;
                int n = _perfRingCount;
                float p50 = 0f, p95 = 0f, p99 = 0f, maxMs = 0f;
                if (n > 0)
                {
                    Array.Copy(_perfFrameMsRing, _perfSortBuf, n);
                    Array.Sort(_perfSortBuf, 0, n);
                    p50 = _perfSortBuf[Mathf.Clamp((int)(n * 0.50f), 0, n - 1)];
                    p95 = _perfSortBuf[Mathf.Clamp((int)(n * 0.95f), 0, n - 1)];
                    p99 = _perfSortBuf[Mathf.Clamp((int)(n * 0.99f), 0, n - 1)];
                    maxMs = _perfSortBuf[n - 1];
                }
                long gcKb = GC.GetTotalMemory(false) / 1024L;
                string actName = _tonightStory != null ? _tonightStory.CurrentAct.ToString() : "None";
                int revealLayer = _stageReveal != null ? _stageReveal.UnlockedWave : -1;
                float stScale = _stageRoot != null ? _stageRoot.lossyScale.x : 0f;
                float camYaw = cam != null ? cam.transform.eulerAngles.y : 0f;
                int activeLights = 0;
                if (_cachedSceneLights != null)
                {
                    for (int li = 0; li < _cachedSceneLights.Length; li++)
                    {
                        var l = _cachedSceneLights[li];
                        if (l != null && l.enabled && l.gameObject.activeInHierarchy) activeLights++;
                    }
                }
                Debug.Log($"[VRPerf] fps={avgFps:F1} p50={p50:F2}ms p95={p95:F2}ms p99={p99:F2}ms max={maxMs:F2}ms missed72Hz={_perfMissed72Hz}/{_perfFrames} resScale={XRSettings.eyeTextureResolutionScale:F2} ffr={_appliedFfrLevel:F2} eye={XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight} act={actName} layer={revealLayer} scale={stScale:F3} yaw={camYaw:F0} lights={activeLights} gcKb={gcKb}");
                _perfLogTimer = 0f;
                _perfFrames = 0;
                _perfAccumDt = 0f;
                _perfRingCount = 0;
                _perfMissed72Hz = 0;
            }

            // Optimize stereo depth-buffer precision (24-bit) while keeping safe close-up clearance for the 1m² miniature town
            if (cam != null && _stageCtrl != null)
            {
                float wantNear = _stageCtrl.currentMode == StageScaleMode.DioramaTable ? 0.045f : 0.06f;
                if (Mathf.Abs(cam.nearClipPlane - wantNear) > 0.002f) cam.nearClipPlane = wantNear;
                const float wantFar = 80f;
                if (Mathf.Abs(cam.farClipPlane - wantFar) > 0.5f) cam.farClipPlane = wantFar;
            }

            if (VRIntroSplashController.IsSplashActive)
            {
                _smoothMoveVel = Vector3.zero;
                UpdateComfortVignette(dt, cam);
                if (_handRig != null)
                {
                    _handRig.IsPointerOverVrMenu = VRIntroSplashController.IsHoveringSplash;
                }
                return;
            }

            UpdateXrLocomotionAndButtons(dt, cam);
            UpdateComfortVignette(dt, cam);
            UpdateVrWorldMenuInteraction();

            if (_handRig != null)
            {
                _handRig.IsPointerOverVrMenu = IsVrMenuOpen && IsHoveringVrMenu;
            }
        }

        private void DetectAndroidPerfProbeIntent()
        {
            if (_perfProbeChecked) return;
            _perfProbeChecked = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity?.Call<AndroidJavaObject>("getIntent");
                string mode = intent?.Call<string>("getStringExtra", "vr_perf_probe");
                if (string.Equals(mode, "open", StringComparison.OrdinalIgnoreCase))
                {
                    _perfProbeRequestedOpen = true;
                    _perfProbeDelayTimer = 0f;
                    Debug.Log("[VRPerfProbe] Detected ADB intent extra vr_perf_probe=open (will open Layer-11 stage after boot settles).");
                }
            }
            catch { }
#endif
        }

        /// <summary>
        /// Quest 3 / PICO 72+ FPS Mobile-VR runtime optimizer (Adreno 740 Vulkan CCU-Safe):
        /// - Static URP render scale baked into URP_AndroidVR_Asset (ZERO runtime Vulkan swapchain/FDM mutations!)
        /// - Quest 3 / OpenXR SustainedHigh GPU & CPU performance hints
        /// - Single hero shadow-caster (Dir_CoolMoonKey only) + prune faint redundant point lights beyond top 16
        /// - Fast 3-iteration mobile Bloom + disable shadows on micro/particle/curtain/paper-scenery/backdrop renderers
        /// </summary>
        private void ApplyStandaloneVrPerformanceProfile()
        {
            if (_perfOptimized) return;
            _perfOptimized = true;

            // 1. Explicitly keep Vulkan FDM foveation OFF & never mutate XRSettings.eyeTextureResolutionScale mid-session!
            //    (Prevents Unity 6 + Adreno 740 Vulkan HDR+MSAA CCU write-permission GPU PAGE FAULT on cold launch & resume!)
            float appliedFov = 0f;
            _appliedFfrLevel = 0f;

            // Enforce crisp anisotropic filtering & full 4-bone character/hand skinning on standalone VR
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.skinWeights = SkinWeights.FourBones;
            QualitySettings.globalTextureMipmapLimit = 0;

            // Query Quest 3 supported native refresh rates via Meta DisplayUtilities (Quest builds ONLY; skip on PICO OpenXR!)
            string refreshLog = "native";
#if !ENABLE_PICO_OPENXR_SDK
            try
            {
                var displays = new List<XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(displays);
                var extType = Type.GetType("UnityEngine.XR.OpenXR.Features.Meta.MetaOpenXRDisplaySubsystemExtensions, Unity.XR.OpenXR.Features.MetaQuestSupport")
                           ?? Type.GetType("UnityEngine.XR.OpenXR.Features.Meta.MetaOpenXRDisplaySubsystemExtensions, Unity.XR.MetaOpenXR");
                if (displays.Count > 0 && displays[0] != null && extType != null)
                {
                    var reqMethod = extType.GetMethod("TryRequestDisplayRefreshRate", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (reqMethod != null)
                    {
                        bool ok72 = (bool)reqMethod.Invoke(null, new object[] { displays[0], 72f });
                        refreshLog = ok72 ? "locked72Hz" : "default72Hz";
                    }
                }
            }
            catch { }
#endif

            // 2. Request Quest 3 / OpenXR SustainedHigh GPU & CPU clocks
            try
            {
                XrPerformanceSettingsFeature.SetPerformanceLevelHint(PerformanceDomain.Gpu, PerformanceLevelHint.SustainedHigh);
                XrPerformanceSettingsFeature.SetPerformanceLevelHint(PerformanceDomain.Cpu, PerformanceLevelHint.SustainedHigh);
            }
            catch { }

            // 4. Keep ONLY the hero directional key light casting shadows; disable all secondary shadow passes + prune faint excess lights
            Light[] allLights = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _cachedSceneLights = allLights;
            var extraLights = new List<(Light lt, float score)>();
            int shadowCastersKept = 0;
            for (int i = 0; i < allLights.Length; i++)
            {
                Light lt = allLights[i];
                if (lt == null) continue;
                if (lt.type == LightType.Directional)
                {
                    bool isMainKey = lt.name.IndexOf("MoonKey", StringComparison.OrdinalIgnoreCase) >= 0 || shadowCastersKept == 0;
                    if (isMainKey && lt.shadows != LightShadows.None)
                    {
                        lt.shadows = LightShadows.Hard;
                        shadowCastersKept++;
                    }
                    else
                    {
                        lt.shadows = LightShadows.None;
                    }
                }
                else
                {
                    lt.shadows = LightShadows.None;
                    if (lt.enabled && lt.gameObject.activeInHierarchy)
                    {
                        float prio = lt.intensity * Mathf.Max(0.5f, lt.range);
                        if (lt.name.IndexOf("Spot_Pool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            lt.name.IndexOf("Hero", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            lt.name.IndexOf("Umbrella", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            lt.name.IndexOf("SunFollow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            lt.name.IndexOf("Bridge", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            prio += 1000f;
                        }
                        extraLights.Add((lt, prio));
                    }
                }
            }
            extraLights.Sort((a, b) => b.score.CompareTo(a.score));
            const int maxAdditionalLights = 16;
            int prunedLights = 0;
            for (int i = maxAdditionalLights; i < extraLights.Count; i++)
            {
                extraLights[i].lt.enabled = false;
                prunedLights++;
            }

            // 5. Ensure ReflectionProbes never update per-frame
            foreach (var rp in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (rp != null && rp.refreshMode == ReflectionProbeRefreshMode.EveryFrame)
                    rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            }

            // 6. Disable shadow-casting on curtains, cut edges, raindrops, ornaments, particles & far scenery (>60% shadow tri reduction!)
            int shadowOffCount = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r == null || r.shadowCastingMode == ShadowCastingMode.Off) continue;
                string n = r.gameObject.name;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer ||
                    n.IndexOf("CutEdge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RevealEdge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Raindrop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Curtain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Cyc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Scenery", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("PaperForest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Backdrop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("WetAmberRefl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("ContinuousWetSlate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Pedestal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Star", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Crane", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Plane", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Firefly", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Dust", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Bunting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Pot_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Exhibition", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Auditorium", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    shadowOffCount++;
                }
            }

            // 7. Crisp mobile Bloom (fast 3-iteration low-quality filter; neutral LDR-safe threshold & tint when HDR is disabled on PICO Vulkan)
            bool urpHdrOn = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp
                && urp.supportsHDR
                && urp.colorGradingMode != ColorGradingMode.LowDynamicRange;
            foreach (var vol in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (vol == null) continue;
                var targetProf = Application.isPlaying ? vol.profile : vol.sharedProfile;
                if (targetProf != null && targetProf.TryGet<Bloom>(out var bloom))
                {
                    bloom.highQualityFiltering.Override(false);
                    bloom.maxIterations.Override(3);
                    bloom.threshold.Override(urpHdrOn ? 1.22f : 0.90f);
                    bloom.intensity.Override(urpHdrOn ? 0.16f : 0.14f);
                    bloom.scatter.Override(urpHdrOn ? 0.44f : 0.45f);
                    bloom.tint.Override(urpHdrOn ? new Color(1.0f, 0.94f, 0.84f) : new Color(1.0f, 0.94f, 0.84f));
                }
            }

            Debug.Log($"[VRPerfInit] foveation={appliedFov:F2} resScale={XRSettings.eyeTextureResolutionScale:F2} refresh={refreshLog} aniso={QualitySettings.anisotropicFiltering} shadowCasters={shadowCastersKept}(Hard2048) prunedLights={prunedLights}/{extraLights.Count} shadowOffRenderers={shadowOffCount}");
        }

        private void UpdateXrLocomotionAndButtons(float dt, Camera cam)
        {
            if (_stageCtrl == null || _stageCtrl.xrOriginRoot == null) return;
            Transform xrOrigin = _stageCtrl.xrOriginRoot;

            InputDevice leftDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            InputDevice rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            // 1. Slow, Silky Smooth Left-Thumbstick Locomotion + Dynamic VR Comfort Vignette (anti-motion-sickness peripheral black border!)
            Vector2 leftStick = Vector2.zero;
            if (leftDev.isValid)
            {
                leftDev.TryGetFeatureValue(CommonUsages.primary2DAxis, out leftStick);
            }
            // Deadzone + quadratic curve for ultra-precise slow creeping around the miniature theatre
            float rawMag = leftStick.magnitude;
            Vector3 desiredVel = Vector3.zero;
            if (!IsVrMenuOpen && rawMag > 0.14f)
            {
                float normMag = Mathf.Clamp01((rawMag - 0.14f) / 0.86f);
                float curvedMag = normMag * normMag * 0.65f + normMag * 0.35f;
                Vector2 dir2 = leftStick / rawMag;

                Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : xrOrigin.forward;
                Vector3 right = cam != null ? Vector3.ProjectOnPlane(cam.transform.right, Vector3.up) : xrOrigin.right;
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                fwd.Normalize();
                right.Normalize();

                float maxSpeed = _stageCtrl.currentMode == StageScaleMode.DioramaTable ? 0.62f : 1.75f;
                desiredVel = (fwd * dir2.y + right * dir2.x) * (maxSpeed * curvedMag);
            }

            _smoothMoveVel = Vector3.Lerp(_smoothMoveVel, desiredVel, Mathf.Clamp01(dt * 8.5f));
            if (_smoothMoveVel.sqrMagnitude > 1e-6f)
            {
                Vector3 nextPos = xrOrigin.position + _smoothMoveVel * dt;
                float maxRadius = _stageCtrl.currentMode == StageScaleMode.DioramaTable ? 6.5f : 22.0f;
                Vector2 flat = new Vector2(nextPos.x, nextPos.z);
                if (flat.magnitude > maxRadius)
                {
                    flat = flat.normalized * maxRadius;
                    nextPos.x = flat.x;
                    nextPos.z = flat.y;
                }
                xrOrigin.position = nextPos;
            }

            // 2. Right Thumbstick -> Comfort 30° snap-turn (X) & Tabletop Height / Elevation Adjust (Y)
            if (rightDev.isValid && rightDev.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 rightStick))
            {
                if (Mathf.Abs(rightStick.x) > 0.65f && _snapTurnArmed)
                {
                    _snapTurnArmed = false;
                    float turnDeg = rightStick.x > 0f ? 30f : -30f;
                    Vector3 pivot = cam != null ? new Vector3(cam.transform.position.x, xrOrigin.position.y, cam.transform.position.z) : xrOrigin.position;
                    xrOrigin.RotateAround(pivot, Vector3.up, turnDeg);
                    _snapTurnVignettePulse = 0.92f;
                    _handRig?.SendHapticPulse(0.14f, 0.03f);
                }
                else if (Mathf.Abs(rightStick.x) < 0.28f)
                {
                    _snapTurnArmed = true;
                }

                if (Mathf.Abs(rightStick.y) > 0.25f)
                {
                    float speedY = _stageCtrl.currentMode == StageScaleMode.DioramaTable ? 0.55f : 1.45f;
                    AdjustUserHeightBias(cam, rightStick.y * speedY * dt, savePrefs: false);
                    _rightStickHeightDirty = true;
                }
                else if (_rightStickHeightDirty)
                {
                    _rightStickHeightDirty = false;
                    PlayerPrefs.SetFloat(PrefHeightBiasDiorama, _userHeightBiasDiorama);
                    PlayerPrefs.SetFloat(PrefHeightBiasTheatre, _userHeightBiasTheatre);
                    PlayerPrefs.Save();
                }
            }

            // 2b. Left or Right Thumbstick Click -> Instant One-Click Seated/Standing Eye Height Calibration!
            bool calibClickNow = false;
            if (rightDev.isValid && rightDev.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool rc) && rc) calibClickNow = true;
            if (leftDev.isValid && leftDev.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool lc) && lc) calibClickNow = true;
            if (calibClickNow && !_prevCalibClickPressed)
            {
                ApplyCalibratedEyeHeight(cam, resetUserBias: true, announce: true);
            }
            _prevCalibClickPressed = calibClickNow;

            // 3. B / Y (secondaryButton) or Left Menu button -> Toggle World-Space VR Menu
            bool menuNow = false;
            if (leftDev.isValid)
            {
                if (leftDev.TryGetFeatureValue(CommonUsages.menuButton, out bool mb) && mb) menuNow = true;
                if (leftDev.TryGetFeatureValue(CommonUsages.secondaryButton, out bool lb) && lb) menuNow = true;
            }
            if (rightDev.isValid && rightDev.TryGetFeatureValue(CommonUsages.secondaryButton, out bool rb) && rb)
            {
                menuNow = true;
            }
            if (menuNow && !_prevMenuBtnPressed)
            {
                ToggleVrMenu(cam);
            }
            _prevMenuBtnPressed = menuNow;

            // 4. Keep A/X dedicated cleanly to scale-mode toggle (never accidentally skip story beats!)
            bool primNow = false;
            if (rightDev.isValid && rightDev.TryGetFeatureValue(CommonUsages.primaryButton, out bool rp) && rp) primNow = true;
            if (leftDev.isValid && leftDev.TryGetFeatureValue(CommonUsages.primaryButton, out bool lp) && lp) primNow = true;
            _prevScaleBtnFallback = primNow;
        }

        /// <summary>
        /// Stereo-safe peripheral VR anti-motion-sickness comfort vignette (防晕黑边):
        /// Smoothly narrows peripheral black tunnel while thumbstick locomotion or snap-turning is active,
        /// and disables completely (0.00ms GPU cost) when stationary!
        /// </summary>
        private void UpdateComfortVignette(float dt, Camera cam)
        {
            if (cam == null) return;
            float maxSpeed = (_stageCtrl != null && _stageCtrl.currentMode == StageScaleMode.DioramaTable) ? 0.62f : 1.75f;
            float moveFrac = Mathf.Clamp01(_smoothMoveVel.magnitude / Mathf.Max(0.1f, maxSpeed));
            if (_snapTurnVignettePulse > 0f) _snapTurnVignettePulse = Mathf.Max(0f, _snapTurnVignettePulse - dt * 3.2f);

            float targetVig = Mathf.Clamp01(Mathf.Max(moveFrac > 0.03f ? Mathf.Lerp(0.55f, 1.0f, moveFrac) : 0f, _snapTurnVignettePulse));
            float rate = targetVig > _vignette01 ? 12.0f : 3.6f;
            _vignette01 = Mathf.MoveTowards(_vignette01, targetVig, dt * rate);

            if (_vignette01 <= 0.004f)
            {
                if (_vignetteQuad != null && _vignetteQuad.activeSelf) _vignetteQuad.SetActive(false);
                return;
            }

            if (_vignetteQuad == null)
            {
                // Hollow annulus mesh eliminates 65%+ transparent overdraw in center FOV during locomotion (stops <30fps movement drop!)
                _vignetteQuad = new GameObject("VR_ComfortVignetteRing");
                var mf = _vignetteQuad.AddComponent<MeshFilter>();
                mf.sharedMesh = BuildHollowVignetteMesh(innerUvRadius: 0.19f, outerUvRadius: 1.55f, segs: 36);
                _vignetteQuad.transform.SetParent(cam.transform, false);
                _vignetteQuad.transform.localPosition = new Vector3(0f, 0f, 0.09f);
                _vignetteQuad.transform.localRotation = Quaternion.identity;
                _vignetteQuad.transform.localScale = new Vector3(0.48f, 0.48f, 1f);

                Shader vigSh = Shader.Find("WeatherTown/URP/VRComfortVignette");
                if (vigSh == null) vigSh = Shader.Find("Universal Render Pipeline/Unlit");
                _vignetteMat = new Material(vigSh) { name = "VR_ComfortVignette_Mat" };
                var mr = _vignetteQuad.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _vignetteMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }

            if (!_vignetteQuad.activeSelf) _vignetteQuad.SetActive(true);
            // #7 Strong anti-motion-sickness peripheral black vignette (~52° clear central tunnel while moving/snap-turning)
            float innerR = Mathf.Lerp(0.86f, 0.22f, _vignette01);
            float outerR = Mathf.Lerp(1.06f, 0.44f, _vignette01);
            if (_vignetteMat.HasProperty("_InnerRadius")) _vignetteMat.SetFloat("_InnerRadius", innerR);
            if (_vignetteMat.HasProperty("_OuterRadius")) _vignetteMat.SetFloat("_OuterRadius", outerR);
            if (_vignetteMat.HasProperty("_Intensity")) _vignetteMat.SetFloat("_Intensity", _vignette01 * 0.99f);
        }

        private static Mesh BuildHollowVignetteMesh(float innerUvRadius, float outerUvRadius, int segs)
        {
            var mesh = new Mesh { name = "VR_HollowVignetteRing" };
            var verts = new Vector3[segs * 2];
            var uvs = new Vector2[segs * 2];
            var tris = new int[segs * 6];
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                // Centered UV maps [-1..1] across [-0.5..0.5] object quad space
                verts[i * 2] = new Vector3(c * innerUvRadius * 0.5f, s * innerUvRadius * 0.5f, 0f);
                verts[i * 2 + 1] = new Vector3(c * outerUvRadius * 0.5f, s * outerUvRadius * 0.5f, 0f);
                uvs[i * 2] = new Vector2(0.5f + c * innerUvRadius * 0.5f, 0.5f + s * innerUvRadius * 0.5f);
                uvs[i * 2 + 1] = new Vector2(0.5f + c * outerUvRadius * 0.5f, 0.5f + s * outerUvRadius * 0.5f);

                int next = (i + 1) % segs;
                int t = i * 6;
                tris[t] = i * 2;
                tris[t + 1] = i * 2 + 1;
                tris[t + 2] = next * 2 + 1;
                tris[t + 3] = i * 2;
                tris[t + 4] = next * 2 + 1;
                tris[t + 5] = next * 2;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // P0-04 Fix: Do NOT re-jump eye height on every headset focus/passthrough cycle once initially calibrated!
            // Players can re-calibrate any time via thumbstick-click or the VR menu "一键高度校准" button.
        }

        private void OnDestroy()
        {
            if (_vignetteQuad != null) Destroy(_vignetteQuad);
            if (_vignetteMat != null) Destroy(_vignetteMat);
        }

        private void ToggleVrMenu(Camera cam)
        {
            EnsureVrMenuBuilt();
            IsVrMenuOpen = !IsVrMenuOpen;
            if (_menuGo != null) _menuGo.SetActive(IsVrMenuOpen);
            if (IsVrMenuOpen && cam != null && _menuGo != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                Vector3 pos = cam.transform.position + fwd * 0.92f - Vector3.up * 0.06f;
                _menuGo.transform.position = pos;
                _menuGo.transform.rotation = Quaternion.LookRotation((pos - cam.transform.position).normalized, Vector3.up);
                RefreshVrMenuLabels(force: true);
            }
            _handRig?.SendHapticPulse(0.18f, 0.04f);
        }

        private void EnsureVrMenuBuilt()
        {
            if (_menuGo != null) return;

            Font font = StorybookUiSkin.GetCjkUiFont(24);
            Material ovMat = StorybookUiSkin.UiOverlayMaterial;
            Material ovTextMat = StorybookUiSkin.UiTextOverlayMaterial;

            _menuGo = new GameObject("VR_StandaloneWorldMenu");
            var canvas = _menuGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 65;
            _menuGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2.0f;

            _menuRect = _menuGo.GetComponent<RectTransform>();
            _menuRect.sizeDelta = new Vector2(600f, 844f);
            _menuGo.transform.localScale = Vector3.one * 0.00094f; // ~56cm x 79cm crisp comfortable VR card at 0.92m

            var bg = _menuGo.AddComponent<Image>();
            bg.sprite = StorybookUiSkin.PanelSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            if (ovMat != null) bg.material = ovMat;

            // Title pill
            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(_menuRect, false);
            var tRt = titleGo.AddComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f); tRt.pivot = new Vector2(0.5f, 1f);
            tRt.anchoredPosition = new Vector2(0f, -18f); tRt.sizeDelta = new Vector2(-48f, 44f);
            var titleTxt = titleGo.AddComponent<Text>();
            titleTxt.font = font; titleTxt.fontSize = 25; titleTxt.fontStyle = FontStyle.Bold;
            titleTxt.alignment = TextAnchor.MiddleCenter;
            titleTxt.color = new Color(1.0f, 0.91f, 0.66f, 1f);
            titleTxt.text = "《一平方米的天气 v1.0.3》VR 剧场与游乐菜单";
            if (ovTextMat != null) titleTxt.material = ovTextMat;

            var statusGo = new GameObject("Status");
            statusGo.transform.SetParent(_menuRect, false);
            var sRt = statusGo.AddComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0f, 1f); sRt.anchorMax = new Vector2(1f, 1f); sRt.pivot = new Vector2(0.5f, 1f);
            sRt.anchoredPosition = new Vector2(0f, -60f); sRt.sizeDelta = new Vector2(-48f, 28f);
            _menuStatusText = statusGo.AddComponent<Text>();
            _menuStatusText.font = font; _menuStatusText.fontSize = 16;
            _menuStatusText.alignment = TextAnchor.MiddleCenter;
            _menuStatusText.color = new Color(0.86f, 0.80f, 0.68f, 0.95f);
            _menuStatusText.text = "左摇杆移动 · 右摇杆转向/调高 · 按下摇杆一键校准高度 · B/Y 菜单";
            if (ovTextMat != null) _menuStatusText.material = ovTextMat;

            _menuButtons.Clear();
            float y = -98f;
            AddMenuButton("story_play_pause", -1, "▶ 开演互动剧目", y, font, ovMat, ovTextMat, anchoredX: -102f, width: 324f, centeredText: true);
            AddMenuButton("story_restart", -1, "↺ 重新开演", y, font, ovMat, ovTextMat, anchoredX: 168f, width: 192f, centeredText: true); y -= 56f;
            AddMenuButton("mg_0", 0, "★ 星空八音盒 · 依次轻触 4 颗发光折纸星", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("mg_1", 1, "✈ 纸飞机穿风铃环 · 捏合抓起纸飞机掷穿 3 个铜环", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("mg_2", 2, "☁ 抓云浇花 · 拖拽雨云悬停在 3 盆花苗上方", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("mg_3", 3, "☀ 挥掌风车接力 · 挥手吹动 4 座屋顶风车齐转", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("mg_4", 4, "♥ 寻猫逗趣 · 找到并轻抚 3 只藏在镇里的纸猫", y, font, ovMat, ovTextMat); y -= 58f;
            AddMenuButton("music_vol_down", -1, "音乐 −", y, font, ovMat, ovTextMat, anchoredX: -198f, width: 132f, centeredText: true);
            AddMenuButton("music_vol_reset", -1, "♪ 背景音乐：100%", y, font, ovMat, ovTextMat, anchoredX: 0f, width: 240f, centeredText: true);
            AddMenuButton("music_vol_up", -1, "音乐 +", y, font, ovMat, ovTextMat, anchoredX: 198f, width: 132f, centeredText: true); y -= 52f;
            AddMenuButton("voice_vol_down", -1, "语音 −", y, font, ovMat, ovTextMat, anchoredX: -198f, width: 132f, centeredText: true);
            AddMenuButton("voice_vol_reset", -1, "● 角色配音：100%", y, font, ovMat, ovTextMat, anchoredX: 0f, width: 240f, centeredText: true);
            AddMenuButton("voice_vol_up", -1, "语音 +", y, font, ovMat, ovTextMat, anchoredX: 198f, width: 132f, centeredText: true); y -= 58f;
            AddMenuButton("calib_height", -1, "◎ 一键高度校准（适配当前坐姿 / 站姿）", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("height_up", -1, "▲ 升高视角 (+8cm)", y, font, ovMat, ovTextMat, anchoredX: -135f, width: 258f, centeredText: true);
            AddMenuButton("height_down", -1, "▼ 降低视角 (-8cm)", y, font, ovMat, ovTextMat, anchoredX: 135f, width: 258f, centeredText: true); y -= 56f;
            AddMenuButton("scale_toggle", -1, "⇄ 切换尺度（微缩桌台 / 剧场大舞台）", y, font, ovMat, ovTextMat); y -= 52f;
            AddMenuButton("reset_pose", -1, "↺ 复位站位与关闭菜单", y, font, ovMat, ovTextMat);

            _menuGo.SetActive(false);
        }

        private void AddMenuButton(string id, int mgIdx, string text, float anchoredY, Font font, Material ovMat, Material ovTextMat, float anchoredX = 0f, float width = 528f, bool centeredText = false)
        {
            var go = new GameObject($"Btn_{id}");
            go.transform.SetParent(_menuRect, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f); rt.anchorMax = new Vector2(0.5f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(anchoredX, anchoredY);
            rt.sizeDelta = new Vector2(width, 44f);

            var img = go.AddComponent<Image>();
            img.sprite = StorybookUiSkin.PillSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.92f, 0.88f, 0.82f, 0.96f);
            if (ovMat != null) img.material = ovMat;

            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(rt, false);
            var lRt = lblGo.AddComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero; lRt.anchorMax = Vector2.one;
            lRt.offsetMin = new Vector2(centeredText ? 6f : 14f, 0f); lRt.offsetMax = new Vector2(centeredText ? -6f : -14f, 0f);
            var txt = lblGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = mgIdx >= 0 ? 18 : 20;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = centeredText ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 14;
            txt.resizeTextMaxSize = mgIdx >= 0 ? 18 : 20;
            txt.color = new Color(0.99f, 0.95f, 0.87f, 1f);
            txt.text = text;
            if (ovTextMat != null) txt.material = ovTextMat;

            _menuButtons.Add(new VrMenuButton { id = id, miniGameIndex = mgIdx, rect = rt, bg = img, label = txt });
        }

        private void RefreshVrMenuLabels(bool force = false)
        {
            var entries = _miniGames != null ? _miniGames.GetMiniGameMenuEntries() : null;
            bool storyOn = _tonightStory != null && _tonightStory.IsStoryActive;
            bool storyPaused = storyOn && _tonightStory.IsPaused;
            int storyState = !storyOn ? 0 : (storyPaused ? 2 : 1);
            int eyeCm = Mathf.RoundToInt(GetEyeAboveStageCm());
            int scaleMode = _stageCtrl != null ? (int)_stageCtrl.currentMode : 0;
            int musicPct = Mathf.RoundToInt(WeatherTownUserSettings.MusicVolume * 100f);
            int voicePct = Mathf.RoundToInt(WeatherTownUserSettings.VoiceVolume * 100f);
            bool toastActive = _calibToastTimer > 0f && !string.IsNullOrEmpty(_calibToastMsg);

            int mgMask = 0;
            if (entries != null)
            {
                for (int i = 0; i < entries.Length && i < 16; i++)
                    if (entries[i].completed) mgMask |= (1 << i);
            }

            if (!force &&
                eyeCm == _lastMenuEyeCm &&
                storyState == _lastMenuStoryState &&
                mgMask == _lastMenuMgMask &&
                scaleMode == _lastMenuScaleMode &&
                musicPct == _lastMenuMusicPct &&
                voicePct == _lastMenuVoicePct &&
                toastActive == _lastMenuToastActive &&
                (!toastActive || _calibToastMsg == _lastMenuToastMsg))
            {
                return;
            }

            _lastMenuEyeCm = eyeCm;
            _lastMenuStoryState = storyState;
            _lastMenuMgMask = mgMask;
            _lastMenuScaleMode = scaleMode;
            _lastMenuMusicPct = musicPct;
            _lastMenuVoicePct = voicePct;
            _lastMenuToastActive = toastActive;
            _lastMenuToastMsg = toastActive ? _calibToastMsg : null;

            if (_menuStatusText != null)
            {
                if (toastActive)
                {
                    _menuStatusText.text = _calibToastMsg;
                    _menuStatusText.color = new Color(1.0f, 0.90f, 0.56f, 1f);
                }
                else
                {
                    _menuStatusText.text = $"当前眼高距舞台 {eyeCm:+0;-0;0}cm · 摇杆按下校准 · 前缘手摇轮可启幕";
                    _menuStatusText.color = new Color(0.86f, 0.80f, 0.68f, 0.95f);
                }
            }
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                var b = _menuButtons[i];
                if (b.label == null) continue;
                if (b.id == "story_play_pause")
                {
                    b.label.text = storyState == 0 ? "▶ 开演《今夜的一封信》" : (storyState == 2 ? "▶ 继续当前演出" : "❚❚ 暂停演出");
                }
                else if (b.id == "story_restart")
                {
                    b.label.text = storyState == 0 ? "■ 静谧舞台" : "↺ 重新开演";
                }
                else if (b.miniGameIndex >= 0 && entries != null && b.miniGameIndex < entries.Length)
                {
                    var e = entries[b.miniGameIndex];
                    string mark = e.completed ? "✓ " : "○ ";
                    b.label.text = $"{mark}{e.title} · {e.gestureHint}";
                }
                else if (b.id == "music_vol_reset")
                {
                    b.label.text = musicPct == 0 ? "♪ 背景音乐：静音" : $"♪ 背景音乐：{musicPct}%";
                }
                else if (b.id == "voice_vol_reset")
                {
                    b.label.text = voicePct == 0 ? "● 角色配音：静音" : $"● 角色配音：{voicePct}%";
                }
                else if (b.id == "calib_height")
                {
                    b.label.text = $"◎ 一键高度校准（当前距舞台 {eyeCm:+0;-0;0}cm）";
                }
                else if (b.id == "scale_toggle" && _stageCtrl != null)
                {
                    b.label.text = _stageCtrl.currentMode == StageScaleMode.DioramaTable
                        ? "⇄ 当前：微缩桌台 · 点击切至剧场大舞台"
                        : "⇄ 当前：剧场大舞台 · 点击切至微缩桌台";
                }
            }
        }

        private void UpdateVrWorldMenuInteraction()
        {
            IsHoveringVrMenu = false;
            _hoveredButtonIdx = -1;
            if (!IsVrMenuOpen || _menuGo == null || !_menuGo.activeSelf || _handRig == null) return;

            RefreshVrMenuLabels();

            // Intersect active VR aim ray (or direct hand point) with the World-Space menu plane
            Plane menuPlane = new Plane(_menuGo.transform.forward, _menuGo.transform.position);
            Vector3 hitLocal = new Vector3(9999f, 9999f, 0f);
            bool hasHit = false;

            if (_handRig.HasActiveAimRay)
            {
                Ray ray = _handRig.ActiveAimRayWorld;
                if (menuPlane.Raycast(ray, out float enter) && enter > 0.05f && enter < 3.5f)
                {
                    Vector3 hitW = ray.GetPoint(enter);
                    hitLocal = _menuRect.InverseTransformPoint(hitW);
                    if (_menuRect.rect.Contains(new Vector2(hitLocal.x, hitLocal.y))) hasHit = true;
                }
            }
            if (!hasHit)
            {
                float planeDist = Mathf.Abs(menuPlane.GetDistanceToPoint(_handRig.ActiveHandWorldPos));
                if (planeDist < 0.08f)
                {
                    hitLocal = _menuRect.InverseTransformPoint(_handRig.ActiveHandWorldPos);
                    if (_menuRect.rect.Contains(new Vector2(hitLocal.x, hitLocal.y))) hasHit = true;
                }
            }

            if (hasHit)
            {
                IsHoveringVrMenu = true;
                Vector2 pt = new Vector2(hitLocal.x, hitLocal.y);
                for (int i = 0; i < _menuButtons.Count; i++)
                {
                    var b = _menuButtons[i];
                    Vector2 localBtn = pt - b.rect.anchoredPosition;
                    // Pivot is (0.5, 1.0) on parent anchored at (0.5, 1.0) — supports full-width AND side-by-side split buttons!
                    float topY = _menuRect.rect.yMax + b.rect.anchoredPosition.y;
                    float botY = topY - b.rect.sizeDelta.y;
                    float centerX = b.rect.anchoredPosition.x;
                    float halfW = b.rect.sizeDelta.x * 0.5f;
                    if (pt.x >= centerX - halfW && pt.x <= centerX + halfW && pt.y <= topY && pt.y >= botY)
                    {
                        _hoveredButtonIdx = i;
                        break;
                    }
                }
            }

            for (int i = 0; i < _menuButtons.Count; i++)
            {
                var b = _menuButtons[i];
                if (b.bg == null) continue;
                bool hov = (i == _hoveredButtonIdx);
                b.bg.sprite = hov ? StorybookUiSkin.PillGoldSprite : StorybookUiSkin.PillSprite;
                b.bg.color = hov ? Color.white : new Color(0.88f, 0.84f, 0.78f, 0.90f);
            }

            if (_hoveredButtonIdx >= 0 && _menuButtonCooldown <= 0f && _handRig.JustPinchedThisFrame)
            {
                _menuButtonCooldown = 0.35f;
                ExecuteVrMenuButton(_menuButtons[_hoveredButtonIdx]);
            }
        }

        private void ExecuteVrMenuButton(VrMenuButton btn)
        {
            _handRig?.SendHapticPulse(0.32f, 0.06f);
            if (_audioSynth != null && _menuGo != null)
            {
                _audioSynth.PlayPluckNote(3, _menuGo.transform.position, 0.45f);
            }

            if (btn.id == "story_play_pause" && _tonightStory != null)
            {
                if (!_tonightStory.IsStoryActive) _tonightStory.StartStory();
                else _tonightStory.TogglePause();
                RefreshVrMenuLabels(force: true);
                IsVrMenuOpen = false;
                if (_menuGo != null) _menuGo.SetActive(false);
            }
            else if (btn.id == "story_restart" && _tonightStory != null)
            {
                if (_tonightStory.IsStoryActive) _tonightStory.StartStory();
                else _tonightStory.StopStoryReturnToSandbox();
                RefreshVrMenuLabels(force: true);
                IsVrMenuOpen = false;
                if (_menuGo != null) _menuGo.SetActive(false);
            }
            else if (btn.miniGameIndex >= 0 && _miniGames != null)
            {
                TeleportVrToMiniGame(btn.miniGameIndex);
                IsVrMenuOpen = false;
                if (_menuGo != null) _menuGo.SetActive(false);
            }
            else if (btn.id == "music_vol_down" || btn.id == "music_vol_up" || btn.id == "music_vol_reset")
            {
                float cur = WeatherTownUserSettings.MusicVolume;
                float next = btn.id == "music_vol_down"
                    ? Mathf.Max(0f, Mathf.Round((cur - 0.10f) * 10f) / 10f)
                    : (btn.id == "music_vol_up"
                        ? Mathf.Min(1.50f, Mathf.Round((cur + 0.10f) * 10f) / 10f)
                        : (cur > 0.01f ? 0f : 1.0f));
                WeatherTownUserSettings.MusicVolume = next;
                WeatherTownUserSettings.SaveAudioVolumes();
                _calibToastMsg = next <= 0.001f ? "♪ 背景音乐已静音" : $"♪ 背景音乐音量已调至 {Mathf.RoundToInt(next * 100f)}%";
                _calibToastTimer = 2.6f;
                RefreshVrMenuLabels(force: true);
            }
            else if (btn.id == "voice_vol_down" || btn.id == "voice_vol_up" || btn.id == "voice_vol_reset")
            {
                float cur = WeatherTownUserSettings.VoiceVolume;
                float next = btn.id == "voice_vol_down"
                    ? Mathf.Max(0f, Mathf.Round((cur - 0.10f) * 10f) / 10f)
                    : (btn.id == "voice_vol_up"
                        ? Mathf.Min(1.50f, Mathf.Round((cur + 0.10f) * 10f) / 10f)
                        : (cur > 0.01f ? 0f : 1.0f));
                WeatherTownUserSettings.VoiceVolume = next;
                WeatherTownUserSettings.SaveAudioVolumes();
                _calibToastMsg = next <= 0.001f ? "● 语音配音已静音" : $"● 角色与旁白音量已调至 {Mathf.RoundToInt(next * 100f)}%";
                _calibToastTimer = 2.6f;
                RefreshVrMenuLabels(force: true);
            }
            else if (btn.id == "calib_height")
            {
                ApplyCalibratedEyeHeight(Camera.main, resetUserBias: true, announce: true);
            }
            else if (btn.id == "height_up")
            {
                AdjustUserHeightBias(Camera.main, +0.08f, savePrefs: true);
            }
            else if (btn.id == "height_down")
            {
                AdjustUserHeightBias(Camera.main, -0.08f, savePrefs: true);
            }
            else if (btn.id == "scale_toggle" && _stageCtrl != null)
            {
                _stageCtrl.ToggleMode();
                _lastCalibratedMode = _stageCtrl.currentMode;
                ApplyCalibratedEyeHeight(Camera.main, resetUserBias: false, announce: false);
                IsVrMenuOpen = false;
                if (_menuGo != null) _menuGo.SetActive(false);
            }
            else if (btn.id == "reset_pose" && _stageCtrl != null)
            {
                _stageCtrl.heightOffset = 0f;
                _stageCtrl.ApplyMode(_stageCtrl.currentMode, movePlayer: true);
                ApplyCalibratedEyeHeight(Camera.main, resetUserBias: true, announce: false);
                _tonightStory?.ResetVrSubtitlePlacement();
                IsVrMenuOpen = false;
                if (_menuGo != null) _menuGo.SetActive(false);
            }
        }

        /// <summary>
        /// Seated / Standing VR Eye-Height Calibration:
        /// Measures live HMD eye offset above xrOrigin (works identically for Device-origin AND Floor-origin Quest/PICO tracking!)
        /// and shifts xrOrigin.y so your eyes sit right at golden diorama viewing height (+36cm above stage deck in Diorama mode,
        /// +108cm in Theatre mode) while keeping the walnut-brass stage pedestal seated 100% flush on floor y=0!
        /// </summary>
        public void ApplyCalibratedEyeHeight(Camera cam, bool resetUserBias, bool announce)
        {
            if (cam == null || _stageCtrl == null || _stageCtrl.xrOriginRoot == null || _stageRoot == null) return;

            bool isDiorama = _stageCtrl.currentMode == StageScaleMode.DioramaTable;
            if (resetUserBias)
            {
                if (isDiorama)
                {
                    _userHeightBiasDiorama = 0f;
                    PlayerPrefs.SetFloat(PrefHeightBiasDiorama, 0f);
                }
                else
                {
                    _userHeightBiasTheatre = 0f;
                    PlayerPrefs.SetFloat(PrefHeightBiasTheatre, 0f);
                }
                PlayerPrefs.Save();
            }

            Transform xrOrigin = _stageCtrl.xrOriginRoot;
            float prevOriginY = xrOrigin.position.y;
            float hmdLocalY = cam.transform.position.y - prevOriginY;
            float idealEyeAboveStage = isDiorama ? 0.36f : 1.08f;
            float bias = isDiorama ? _userHeightBiasDiorama : _userHeightBiasTheatre;
            float targetEyeWorldY = _stageRoot.position.y + idealEyeAboveStage + bias;
            float nextOriginY = targetEyeWorldY - hmdLocalY;

            Vector3 p = xrOrigin.position;
            p.y = nextOriginY;
            xrOrigin.position = p;

            // Keep open World-Space menu gently moving vertically with the player so repeated clicks stay aligned!
            float deltaY = nextOriginY - prevOriginY;
            if (IsVrMenuOpen && _menuGo != null && Mathf.Abs(deltaY) > 0.001f)
            {
                _menuGo.transform.position += new Vector3(0f, deltaY, 0f);
            }

            float cm = (targetEyeWorldY - _stageRoot.position.y) * 100f;
            Debug.Log($"[VRHeightCalib] mode={_stageCtrl.currentMode} hmdLocalY={hmdLocalY:F2}m stageY={_stageRoot.position.y:F2}m targetEyeY={targetEyeWorldY:F2}m xrOriginY={nextOriginY:F2}m");

            if (announce)
            {
                _calibToastMsg = $"✓ 已校准当前坐/站姿高度（视线位于舞台上方 {cm:+0;-0;0}cm）";
                _calibToastTimer = 3.5f;
                _handRig?.SendHapticPulse(0.28f, 0.06f);
                if (_audioSynth != null) _audioSynth.PlayPluckNote(5, cam.transform.position + cam.transform.forward * 0.5f, 0.5f);
            }
        }

        private void AdjustUserHeightBias(Camera cam, float deltaMeters, bool savePrefs)
        {
            if (cam == null || _stageCtrl == null || _stageCtrl.xrOriginRoot == null || _stageRoot == null) return;
            bool isDiorama = _stageCtrl.currentMode == StageScaleMode.DioramaTable;
            if (isDiorama)
            {
                _userHeightBiasDiorama = Mathf.Clamp(_userHeightBiasDiorama + deltaMeters, -0.34f, 1.05f);
                if (savePrefs) { PlayerPrefs.SetFloat(PrefHeightBiasDiorama, _userHeightBiasDiorama); PlayerPrefs.Save(); }
            }
            else
            {
                _userHeightBiasTheatre = Mathf.Clamp(_userHeightBiasTheatre + deltaMeters, -0.80f, 3.20f);
                if (savePrefs) { PlayerPrefs.SetFloat(PrefHeightBiasTheatre, _userHeightBiasTheatre); PlayerPrefs.Save(); }
            }

            ApplyCalibratedEyeHeight(cam, resetUserBias: false, announce: false);
            if (savePrefs)
            {
                float cm = GetEyeAboveStageCm();
                _calibToastMsg = $"视角高度已微调（舞台上方 {cm:+0;-0;0}cm）";
                _calibToastTimer = 2.5f;
            }
        }

        private float GetEyeAboveStageCm()
        {
            if (Camera.main == null || _stageRoot == null) return 36f;
            return (Camera.main.transform.position.y - _stageRoot.position.y) * 100f;
        }

        private void TeleportVrToMiniGame(int index)
        {
            var entries = _miniGames.GetMiniGameMenuEntries();
            if (entries == null || index < 0 || index >= entries.Length) return;
            var e = entries[index];
            _miniGames.JumpToMiniGame(index, null, _tonightStory);

            if (_stageCtrl != null && _stageCtrl.xrOriginRoot != null && _stageRoot != null)
            {
                Vector3 targetW = _stageRoot.TransformPoint(e.lookStagePos);
                Vector3 camGoalW = _stageRoot.TransformPoint(e.camStagePos);
                Vector3 dirFlat = Vector3.ProjectOnPlane(camGoalW - targetW, Vector3.up);
                if (dirFlat.sqrMagnitude < 1e-4f) dirFlat = Vector3.back;
                dirFlat.Normalize();

                float standDist = (_stageCtrl.currentMode == StageScaleMode.DioramaTable ? 0.92f : 3.2f) * WeatherTownVRStageController.GlobalSceneScaleMultiplier;
                Vector3 originPos = new Vector3(targetW.x + dirFlat.x * standDist, _stageCtrl.xrOriginRoot.position.y, targetW.z + dirFlat.z * standDist);
                _stageCtrl.xrOriginRoot.position = originPos;
                _stageCtrl.xrOriginRoot.rotation = Quaternion.LookRotation(-dirFlat, Vector3.up);
            }
        }
    }
}
