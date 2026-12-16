using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace WeatherTown
{
    public enum StoryAct
    {
        Act1_Opening = 1,
        Act2_BorrowSun = 2,
        Act3_Imbalance = 3,
        Act4_LetGo = 4,
        Act5_OneSqm = 5,
        Finale_Blackout = 6
    }

    public struct MultiplayerWeatherAuthority
    {
        public string sunMasterPlayerId;
        public string rainMasterPlayerId;
        public float sharedDryRadiusBonus;
    }

    public class WeatherTownStoryDirector : MonoBehaviour
    {
        [Header("Core Systems")]
        public WeatherTownVRStageController stageController;
        public TheatreLightingDirector lightingDirector;
        public ProceduralAudioSynth audioSynth;
        public Transform stageRoot;
        public Transform modelRoot;
        public Transform xrOriginRoot;
        public Transform mainCameraTransform;

        [Header("Normalized Pivots & Actors")]
        public PaperPuppetActor xiaoman;
        public PaperPuppetActor xiaoxia;
        public Transform sharedUmbrellaPivot;
        public WeatherPropInteractable sunProp;
        public WeatherPropInteractable cloud1Prop;
        public WeatherPropInteractable cloud2Prop;
        public WeatherPropInteractable cloud3Prop;
        public WeatherPropInteractable moonProp;
        public WeatherPropInteractable balloonWestProp;
        public WeatherPropInteractable balloonEastProp;
        public WeatherPropInteractable umbrella1Prop;
        public WeatherPropInteractable umbrella2Prop;
        public WeatherPropInteractable umbrella3Prop;
        public Transform clockTowerNode;

        [Header("Sandbox & Story Mode")]
        public bool storyModeEnabled = false;

        [Header("Multiplayer Extension Hook")]
        public MultiplayerWeatherAuthority multiplayerAuthority = new MultiplayerWeatherAuthority
        {
            sunMasterPlayerId = "Player1_Sun",
            rainMasterPlayerId = "Player2_Rain",
            sharedDryRadiusBonus = 0f
        };
        public event Action<Vector3> OnSunActorMoved;
        public event Action<int, Vector3> OnCloudActorMoved;

        [Header("Runtime Telemetry")]
        public StoryAct currentAct = StoryAct.Act1_Opening;
        public float actElapsed;
        public float sunCover;
        public float overExposureTimer;

        private float _act1StageTimer;
        private bool _act1SwitchedToDiorama;
        private bool _act1WindowKnocked;
        private float _act1PeekHoldTimer;
        private bool _act1NotePeekedOut;

        private float _sunUngrabbedTimer;
        private float _act2DemoTimer;
        private float _pluckCooldown;
        private int _pluckStep;
        private bool _sunGrabbedOnce;

        private bool _act4JoinedOnBridge;
        private bool _act4EnteredPlaza;

        private bool _act5Parted;
        private bool _finaleUmbrellaCaught;
        private float _finaleWaitTimer;
        private float _finaleEndTimer;
        private bool _desktopPeekActive;
        private Vector3 _desktopSavedCamOffsetWorld;
        private float _desktopSavedPitch;
        private float _desktopSavedYaw;

        private InputAction _secondaryBtnAction;
        private Transform _propsContainerParent;
        private Transform _coPlayerUmbrella;
        private bool _initialDesktopFreeSpawnDone;

        private bool IsDesktopFreeCameraLocked => !XRSettings.isDeviceActive && WeatherTownUserSettings.ViewMode == CameraViewMode.FreeRoam;

        // Default resting positions for sky props (captured or canonical)
        private static readonly Vector3 SunRestPos = new Vector3(7.326f, 9.0f, 3.60f);
        private static readonly Vector3 MoonRestPos = new Vector3(-1.80f, 9.245f, 0.20f);
        private static readonly Vector3 MoonShovedPos = new Vector3(13.50f, 9.50f, 2.00f);
        private static readonly Vector3[] CloudRestPositions =
        {
            new Vector3(-6.40f, 7.795f, 0.207f),
            new Vector3(-8.00f, 8.659f, 3.609f),
            new Vector3(-4.40f, 9.197f, 3.602f)
        };
        private static readonly Vector3[] CloudFrontWestPositions =
        {
            new Vector3(-5.80f, 7.60f, -4.60f),
            new Vector3(-3.10f, 8.20f, -3.50f),
            new Vector3(-7.40f, 8.40f, -1.20f)
        };
        private static readonly Vector3[] CloudAllTownPositions =
        {
            new Vector3(-4.20f, 8.20f, -3.20f),
            new Vector3(0.40f, 8.70f, 4.20f),
            new Vector3(4.60f, 8.40f, -0.40f)
        };
        private static readonly Vector3 BalloonWestRest = new Vector3(-9.60f, 8.52f, -0.83f);
        private static readonly Vector3 BalloonEastRest = new Vector3(9.60f, 8.43f, -0.83f);
        private static readonly Vector3 Umbrella1Rest = new Vector3(-7.31f, 5.45f, -5.28f);

        private void Awake()
        {
            EnsureRigReferences();
        }

        private void OnEnable()
        {
            _secondaryBtnAction = new InputAction("StoryAdvanceFallback", InputActionType.Button);
            _secondaryBtnAction.AddBinding("<XRController>{LeftHand}/secondaryButton");
            _secondaryBtnAction.AddBinding("<XRController>{RightHand}/secondaryButton");
            _secondaryBtnAction.performed += HandleSecondaryButton;
            _secondaryBtnAction.Enable();

            if (sunProp != null)
            {
                sunProp.OnGrabStarted += HandleSunGrabStarted;
                sunProp.OnGrabEnded += HandleSunGrabEnded;
            }
            if (umbrella1Prop != null)
            {
                umbrella1Prop.OnGrabStarted += HandleFinaleUmbrellaCaught;
                umbrella1Prop.OnHoverCaught += HandleFinaleUmbrellaCaught;
            }
        }

        private void OnDisable()
        {
            if (_secondaryBtnAction != null)
            {
                _secondaryBtnAction.performed -= HandleSecondaryButton;
                _secondaryBtnAction.Disable();
                _secondaryBtnAction.Dispose();
                _secondaryBtnAction = null;
            }
            if (sunProp != null)
            {
                sunProp.OnGrabStarted -= HandleSunGrabStarted;
                sunProp.OnGrabEnded -= HandleSunGrabEnded;
            }
            if (umbrella1Prop != null)
            {
                umbrella1Prop.OnGrabStarted -= HandleFinaleUmbrellaCaught;
                umbrella1Prop.OnHoverCaught -= HandleFinaleUmbrellaCaught;
            }
        }

        public void EnsureRigReferences()
        {
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;
            if (xrOriginRoot == null && stageController != null) xrOriginRoot = stageController.xrOriginRoot;
            if (mainCameraTransform == null && Camera.main != null) mainCameraTransform = Camera.main.transform;
            if (lightingDirector == null) lightingDirector = FindFirstObjectByType<TheatreLightingDirector>();
            if (audioSynth == null) audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            if (modelRoot == null && stageRoot != null)
            {
                modelRoot = stageRoot.Find("WeatherTown_v24_VR");
            }
            _propsContainerParent = modelRoot != null ? modelRoot : stageRoot;

            if (clockTowerNode == null && modelRoot != null)
            {
                clockTowerNode = FindChildStartsWith(modelRoot, "06c_Building_D01");
            }

            if (xiaoman == null && modelRoot != null)
            {
                var xm = FindChildStartsWith(modelRoot, "10a_Char_Xiaoman") ?? FindChildStartsWith(modelRoot, "Pivot_10a_Char_Xiaoman");
                if (xm != null)
                {
                    if (xm.name.StartsWith("Pivot_", StringComparison.Ordinal)) xm = xm.GetChild(0);
                    Transform piv = StagePivotNormalizer.EnsurePivot(stageRoot, xm, StagePivotKind.BottomCenter);
                    xiaoman = piv.GetComponent<PaperPuppetActor>() ?? piv.gameObject.AddComponent<PaperPuppetActor>();
                    xiaoman.stageRoot = stageRoot;
                }
            }
            if (xiaoxia == null && modelRoot != null)
            {
                var xx = FindChildStartsWith(modelRoot, "10b_Char_Xiaoxia") ?? FindChildStartsWith(modelRoot, "Pivot_10b_Char_Xiaoxia");
                if (xx != null)
                {
                    if (xx.name.StartsWith("Pivot_", StringComparison.Ordinal)) xx = xx.GetChild(0);
                    Transform piv = StagePivotNormalizer.EnsurePivot(stageRoot, xx, StagePivotKind.BottomCenter);
                    xiaoxia = piv.GetComponent<PaperPuppetActor>() ?? piv.gameObject.AddComponent<PaperPuppetActor>();
                    xiaoxia.stageRoot = stageRoot;
                }
            }
            if (sharedUmbrellaPivot == null && modelRoot != null)
            {
                var um = FindChildStartsWith(modelRoot, "10c_Prop_SharedUmbrella") ?? FindChildStartsWith(modelRoot, "Pivot_10c_Prop_SharedUmbrella");
                if (um != null)
                {
                    if (um.name.StartsWith("Pivot_", StringComparison.Ordinal)) um = um.GetChild(0);
                    sharedUmbrellaPivot = StagePivotNormalizer.EnsurePivot(stageRoot, um, StagePivotKind.HandleBottom);
                }
            }

            sunProp = EnsureWeatherProp(sunProp, "12d_Sky_Sun_Astrolabe", true, true);
            cloud1Prop = EnsureWeatherProp(cloud1Prop, "12a_Sky_Cloud_West1", false, true);
            cloud2Prop = EnsureWeatherProp(cloud2Prop, "12b_Sky_Cloud_West2", false, true);
            cloud3Prop = EnsureWeatherProp(cloud3Prop, "12c_Sky_Cloud_West3", false, true);
            moonProp = EnsureWeatherProp(moonProp, "12e_Sky_Crescent_Moon", false, true);
            balloonWestProp = EnsureWeatherProp(balloonWestProp, "12f_Sky_Balloon_West", false, true);
            balloonEastProp = EnsureWeatherProp(balloonEastProp, "12g_Sky_Balloon_East", false, true);
            umbrella1Prop = EnsureWeatherProp(umbrella1Prop, "12h_Sky_Umbrella_1", false, true);
            umbrella2Prop = EnsureWeatherProp(umbrella2Prop, "12i_Sky_Umbrella_2", false, true);
            umbrella3Prop = EnsureWeatherProp(umbrella3Prop, "12j_Sky_Umbrella_3", false, true);

            if (lightingDirector != null)
            {
                lightingDirector.stageController = stageController;
                lightingDirector.stageRoot = stageRoot;
                lightingDirector.mainCameraTransform = mainCameraTransform;
                lightingDirector.sunPivot = sunProp != null ? sunProp.transform : null;
                lightingDirector.cloud1Pivot = cloud1Prop != null ? cloud1Prop.transform : null;
                lightingDirector.cloud2Pivot = cloud2Prop != null ? cloud2Prop.transform : null;
                lightingDirector.cloud3Pivot = cloud3Prop != null ? cloud3Prop.transform : null;
                lightingDirector.clockTowerNode = clockTowerNode;
                lightingDirector.umbrellaFinalePivot = umbrella1Prop != null ? umbrella1Prop.transform : null;
                lightingDirector.moonPivot = moonProp != null ? moonProp.transform : null;
                if (modelRoot != null)
                {
                    var beams = FindChildStartsWith(modelRoot, "04b_Stage_Spot_Beams");
                    if (beams != null) lightingDirector.stageSpotBeamsRenderer = beams.GetComponent<MeshRenderer>();
                    var amb = FindChildStartsWith(modelRoot, "12k_Sky_Ambient_Props");
                    if (amb != null) lightingDirector.skyAmbientPropsObj = amb.gameObject;
                }
                lightingDirector.EnsureInitialized();
            }
        }

        private WeatherPropInteractable EnsureWeatherProp(WeatherPropInteractable current, string prefix, bool isSun, bool showRope)
        {
            if (current != null) return current;
            if (modelRoot == null) return null;
            Transform node = FindChildStartsWith(modelRoot, prefix) ?? FindChildStartsWith(modelRoot, "Pivot_" + prefix);
            if (node == null) return null;
            if (node.name.StartsWith("Pivot_", StringComparison.Ordinal)) node = node.GetChild(0);

            Transform piv = StagePivotNormalizer.EnsurePivot(stageRoot, node, StagePivotKind.Center);
            var wp = piv.GetComponent<WeatherPropInteractable>() ?? piv.gameObject.AddComponent<WeatherPropInteractable>();
            wp.stageRoot = stageRoot;
            wp.propId = prefix;
            wp.createRopeLine = showRope;
            wp.useSoftEllipsoidClamp = isSun;
            return wp;
        }

        private static Transform FindChildStartsWith(Transform root, string prefix)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return t;
            }
            return null;
        }

        public void RegisterCoPlayerUmbrella(Transform coPlayerUmbrellaRoot)
        {
            _coPlayerUmbrella = coPlayerUmbrellaRoot;
            multiplayerAuthority.sharedDryRadiusBonus = coPlayerUmbrellaRoot != null ? 0.55f : 0f;
        }

        public void NotifyMultiplayerSunMoved(Vector3 localPos)
        {
            if (sunProp != null) sunProp.StageLocalPosition = localPos;
            OnSunActorMoved?.Invoke(localPos);
        }

        public void NotifyMultiplayerCloudMoved(int cloudIndex, Vector3 localPos)
        {
            WeatherPropInteractable[] cs = { cloud1Prop, cloud2Prop, cloud3Prop };
            if (cloudIndex >= 0 && cloudIndex < cs.Length && cs[cloudIndex] != null)
            {
                cs[cloudIndex].StageLocalPosition = localPos;
                OnCloudActorMoved?.Invoke(cloudIndex, localPos);
            }
        }

        private void Start()
        {
            if (!Application.isPlaying) return;
            EnsureRigReferences();
            if (stageController != null)
            {
                // Stage scale transitions follow user/VR toggle cleanly
                stageController.manualHotkeyScaleEnabled = true;
            }
            if (!storyModeEnabled)
            {
                EnterStoryFreeSandboxMode(immediateScale: true);
                Debug.Log($"[WeatherTownStoryDirector] Runtime started in Story-Free Sandbox Mode (XR={XRSettings.isDeviceActive}).");
                return;
            }
            BeginAct(StoryAct.Act1_Opening, immediateScale: true);
            Debug.Log($"[WeatherTownStoryDirector] Runtime started cleanly (XR={XRSettings.isDeviceActive}, Act={currentAct}).");
        }

        public void EnterStoryFreeSandboxMode(bool immediateScale = true)
        {
            EnsureRigReferences();
            _desktopPeekActive = false;

            if (xiaoman != null)
            {
                xiaoman.StopRoute();
                xiaoman.gameObject.SetActive(true);
                foreach (var col in xiaoman.GetComponents<Collider>()) col.enabled = false;
                if (xiaoman.poseCards != null)
                {
                    for (int i = 0; i < xiaoman.poseCards.Count; i++)
                    {
                        var cardObj = xiaoman.poseCards[i] != null ? xiaoman.poseCards[i].cardObject : null;
                        var mr = cardObj != null ? cardObj.GetComponent<MeshRenderer>() : null;
                        if (mr != null)
                        {
                            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                            mr.receiveShadows = true;
                        }
                    }
                }
                // P0-04 Fix: In Standalone VR quiet boot, DO NOT spoil the glowing sun-umbrella climax in center plaza!
                // Place Xiaoman quietly at A01 workshop bench with unlit umbrella resting at side; keep PC desktop baseline intact.
                if (XRSettings.isDeviceActive)
                {
                    xiaoman.SnapToPose(new Vector3(-5.85f, 0.03f, -5.50f), true, PuppetMotionState.StandWatch, 0.2f, 28f, "xm_idle");
                    if (sharedUmbrellaPivot != null)
                    {
                        sharedUmbrellaPivot.gameObject.SetActive(true);
                        foreach (var mr in sharedUmbrellaPivot.GetComponentsInChildren<MeshRenderer>(true))
                            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                        ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, false);
                        xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                        xiaoman.SetUmbrellaDroop(0.38f);
                    }
                }
                else
                {
                    xiaoman.SnapToPose(new Vector3(-1.28f, 0.02f, -6.25f), true, PuppetMotionState.StandWatch, 0.2f, -12f, "xm_shelter");
                    if (sharedUmbrellaPivot != null)
                    {
                        sharedUmbrellaPivot.gameObject.SetActive(true);
                        foreach (var mr in sharedUmbrellaPivot.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                        }
                        ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                        xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                        xiaoman.SetUmbrellaDroop(0f);
                    }
                }
            }
            if (xiaoxia != null)
            {
                xiaoxia.StopRoute();
                xiaoxia.gameObject.SetActive(true);
                foreach (var col in xiaoxia.GetComponents<Collider>()) col.enabled = false;
                if (xiaoxia.poseCards != null)
                {
                    for (int i = 0; i < xiaoxia.poseCards.Count; i++)
                    {
                        var cardObj = xiaoxia.poseCards[i] != null ? xiaoxia.poseCards[i].cardObject : null;
                        var mr = cardObj != null ? cardObj.GetComponent<MeshRenderer>() : null;
                        if (mr != null)
                        {
                            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                            mr.receiveShadows = true;
                        }
                    }
                }
                if (XRSettings.isDeviceActive)
                    xiaoxia.SnapToPose(new Vector3(4.85f, 0.03f, -6.25f), false, PuppetMotionState.StandWatch, 1.25f, -35f, "xx_idle");
                else
                    xiaoxia.SnapToPose(new Vector3(-0.18f, 0.02f, -6.08f), false, PuppetMotionState.StandWatch, 1.45f, 14f, "xx_shelter");
            }

            if (stageController != null)
            {
                if (!IsDesktopFreeCameraLocked || !_initialDesktopFreeSpawnDone)
                {
                    _initialDesktopFreeSpawnDone = true;
                    stageController.ApplyMode(StageScaleMode.DioramaTable, immediateScale);
                }
                stageController.SetRayInteractorsVisible(true);
            }

            WeatherPropInteractable[] allSkyProps =
            {
                sunProp, cloud1Prop, cloud2Prop, cloud3Prop, moonProp,
                balloonWestProp, balloonEastProp, umbrella1Prop, umbrella2Prop, umbrella3Prop
            };
            for (int i = 0; i < allSkyProps.Length; i++)
            {
                var p = allSkyProps[i];
                if (p == null) continue;
                p.gameObject.SetActive(true);
                p.transform.localScale = p.propId.StartsWith("12d_Sky_Sun", StringComparison.Ordinal)
                    ? Vector3.one * 0.56f
                    : (p.propId.StartsWith("12e_Sky_Crescent", StringComparison.Ordinal) ? Vector3.one * 1.25f : Vector3.one);
                p.enableHandHoverCatch = false;
                p.SetInteractive(true);
                p.SetHighlightCue(false);
                p.SetExternalSwayOverride(false);
                var phys = p.GetComponent<PhysicsHangingProp>();
                if (phys != null)
                {
                    phys.ResetToRest();
                }
            }

            lightingDirector?.ApplySandboxStageLighting();
            lightingDirector?.SetHeroCenterFillPosition(new Vector3(-0.75f, 3.35f, -6.35f));
            audioSynth?.SetAmbienceMix(0.08f, 0.0f, 0.05f, 0.0f);
        }

        private void HandleSecondaryButton(InputAction.CallbackContext _)
        {
            if (!storyModeEnabled) return;
            TriggerActFallbackAdvance();
        }

        private void HandleSunGrabStarted(WeatherPropInteractable prop)
        {
            if (!storyModeEnabled) return;
            _sunGrabbedOnce = true;
            _sunUngrabbedTimer = 0f;
        }

        private void HandleSunGrabEnded(WeatherPropInteractable prop)
        {
            if (!storyModeEnabled) return;
            _sunUngrabbedTimer = 0f;
        }

        private void HandleFinaleUmbrellaCaught(WeatherPropInteractable prop)
        {
            if (!storyModeEnabled) return;
            if (currentAct != StoryAct.Act5_OneSqm || _finaleUmbrellaCaught) return;
            CatchFinaleUmbrella();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (!storyModeEnabled) return;
            HandleDesktopDebugHotkeys();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            actElapsed += dt;

            switch (currentAct)
            {
                case StoryAct.Act1_Opening:
                    UpdateAct1(dt);
                    break;
                case StoryAct.Act2_BorrowSun:
                    UpdateAct2(dt);
                    break;
                case StoryAct.Act3_Imbalance:
                    UpdateAct3(dt);
                    break;
                case StoryAct.Act4_LetGo:
                    UpdateAct4(dt);
                    break;
                case StoryAct.Act5_OneSqm:
                    UpdateAct5(dt);
                    break;
                case StoryAct.Finale_Blackout:
                    UpdateFinale(dt);
                    break;
            }
        }

        private void HandleDesktopDebugHotkeys()
        {
            if (XRSettings.isDeviceActive) return; // #8 Disable legacy PC keyboard debug hotkeys (E/Q/Enter/F1-F6) in VR
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f1Key.wasPressedThisFrame) BeginAct(StoryAct.Act1_Opening, true);
            else if (kb.f2Key.wasPressedThisFrame) BeginAct(StoryAct.Act2_BorrowSun, true);
            else if (kb.f3Key.wasPressedThisFrame) BeginAct(StoryAct.Act3_Imbalance, true);
            else if (kb.f4Key.wasPressedThisFrame) BeginAct(StoryAct.Act4_LetGo, true);
            else if (kb.f5Key.wasPressedThisFrame) BeginAct(StoryAct.Act5_OneSqm, true);
            else if (kb.f6Key.wasPressedThisFrame) ApplyActSnapshot(6);
            else if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.AdvanceStory)) TriggerActFallbackAdvance();
            else if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.WindowPeek)) ToggleDesktopWindowPeek();
            else if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleShutter))
            {
                bool cur = lightingDirector != null && lightingDirector.IsA01ShutterClosed;
                lightingDirector?.SetA01ShutterClosed(!cur, snapImmediate: false);
            }
            else if (kb.pKey.wasPressedThisFrame)
            {
                string nextXm = xiaoman != null ? xiaoman.CycleNextDebugPose() : "";
                string nextXx = xiaoxia != null ? xiaoxia.CycleNextDebugPose() : "";
                Debug.Log($"[WeatherTownStoryDirector] Debug Pose Cycle -> XM={nextXm}, XX={nextXx}");
            }
        }

        private void ToggleDesktopWindowPeek()
        {
            if (XRSettings.isDeviceActive || mainCameraTransform == null || stageRoot == null) return;
            var deskCam = mainCameraTransform.GetComponent<DesktopPreviewCamera>();
            if (deskCam != null && WeatherTownUserSettings.ViewMode == CameraViewMode.TrackOrbit)
            {
                deskCam.SetViewMode(CameraViewMode.FreeRoam, true);
            }

            if (_desktopPeekActive)
            {
                _desktopPeekActive = false;
                if (xrOriginRoot != null)
                {
                    xrOriginRoot.position = _desktopSavedCamOffsetWorld;
                }
                if (deskCam != null)
                {
                    deskCam.SetPitchYaw(_desktopSavedPitch, _desktopSavedYaw);
                }
                return;
            }

            _desktopPeekActive = true;
            if (xrOriginRoot != null) _desktopSavedCamOffsetWorld = xrOriginRoot.position;
            if (deskCam != null)
            {
                var py = deskCam.GetPitchYaw();
                _desktopSavedPitch = py.pitch;
                _desktopSavedYaw = py.yaw;
            }

            Vector3 targetLocal = currentAct == StoryAct.Act3_Imbalance
                ? new Vector3(6.14f, 3.48f, -6.71f)
                : lightingDirector.NoteAnchorStageLocal;
            Vector3 targetWorld = stageRoot.TransformPoint(targetLocal);
            Vector3 viewFromWorld = currentAct == StoryAct.Act3_Imbalance
                ? stageRoot.TransformPoint(new Vector3(5.60f, 3.88f, -9.20f))
                : stageRoot.TransformPoint(new Vector3(-7.65f, 1.85f, -9.35f));
            if (xrOriginRoot != null)
            {
                Vector3 camEyeOffset = mainCameraTransform.position - xrOriginRoot.position;
                xrOriginRoot.position = viewFromWorld - camEyeOffset;
            }
            if (deskCam != null)
            {
                deskCam.LookAtWorldPoint(targetWorld);
            }
            else
            {
                mainCameraTransform.rotation = Quaternion.LookRotation((targetWorld - viewFromWorld).normalized, Vector3.up);
            }
        }

        public void TriggerActFallbackAdvance()
        {
            if (!storyModeEnabled) return;
            switch (currentAct)
            {
                case StoryAct.Act1_Opening:
                    BeginAct(StoryAct.Act2_BorrowSun, false);
                    break;
                case StoryAct.Act2_BorrowSun:
                    BeginAct(StoryAct.Act3_Imbalance, false);
                    break;
                case StoryAct.Act3_Imbalance:
                    BeginAct(StoryAct.Act4_LetGo, false);
                    break;
                case StoryAct.Act4_LetGo:
                    BeginAct(StoryAct.Act5_OneSqm, false);
                    break;
                case StoryAct.Act5_OneSqm:
                    if (!_finaleUmbrellaCaught) CatchFinaleUmbrella();
                    else BeginAct(StoryAct.Finale_Blackout, false);
                    break;
                case StoryAct.Finale_Blackout:
                    BeginAct(StoryAct.Act1_Opening, true);
                    break;
            }
        }

        public void BeginAct(StoryAct act, bool immediateScale)
        {
            if (!storyModeEnabled)
            {
                EnterStoryFreeSandboxMode(immediateScale);
                return;
            }
            EnsureRigReferences();
            if (xiaoman != null) foreach (var col in xiaoman.GetComponents<Collider>()) col.enabled = true;
            if (xiaoxia != null) foreach (var col in xiaoxia.GetComponents<Collider>()) col.enabled = true;
            currentAct = act;
            actElapsed = 0f;
            _desktopPeekActive = false;

            switch (act)
            {
                case StoryAct.Act1_Opening:
                    SetupAct1(immediateScale);
                    break;
                case StoryAct.Act2_BorrowSun:
                    SetupAct2(immediateScale);
                    break;
                case StoryAct.Act3_Imbalance:
                    SetupAct3(immediateScale);
                    break;
                case StoryAct.Act4_LetGo:
                    SetupAct4(immediateScale);
                    break;
                case StoryAct.Act5_OneSqm:
                    SetupAct5(immediateScale);
                    break;
                case StoryAct.Finale_Blackout:
                    SetupFinale();
                    break;
            }
        }

        private void ResetSkyPropsToDefault()
        {
            SetPropAnchor(sunProp, SunRestPos, false, true);
            SetPropAnchor(cloud1Prop, CloudRestPositions[0], false, true);
            SetPropAnchor(cloud2Prop, CloudRestPositions[1], false, true);
            SetPropAnchor(cloud3Prop, CloudRestPositions[2], false, true);
            SetPropAnchor(moonProp, MoonRestPos, false, true);
            SetPropAnchor(balloonWestProp, BalloonWestRest, false, true);
            SetPropAnchor(balloonEastProp, BalloonEastRest, false, true);
            SetPropAnchor(umbrella1Prop, Umbrella1Rest, false, true);
            if (umbrella1Prop != null)
            {
                umbrella1Prop.transform.localScale = Vector3.one;
                umbrella1Prop.enableHandHoverCatch = false;
            }
            // Reset sun scale, sky ambiance & dark-box stage state (NEVER switch to jarring daytime cyan!)
            lightingDirector?.SetFinaleCanopyMaterialActive(false);
            if (sharedUmbrellaPivot != null)
            {
                ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, false);
            }
        }

        private void SetPropAnchor(WeatherPropInteractable prop, Vector3 stageLocalPos, bool interactive, bool ropeVisible)
        {
            if (prop == null) return;
            prop.StageLocalPosition = stageLocalPos;
            prop.transform.localRotation = Quaternion.identity;
            prop.SetInteractive(interactive);
            prop.SetRopeVisible(ropeVisible);
            prop.SetHighlightCue(false);
            prop.SetExternalSwayOverride(false);
        }

        private static readonly Vector3[] RouteAct1Xiaoxia =
        {
            new Vector3(-4.95f, 2.50f,  1.68f),
            new Vector3(-5.27f, 1.47f,  0.05f),
            new Vector3(-5.68f, 0.03f, -2.05f),
            new Vector3(-4.40f, 0.03f, -3.20f),
            new Vector3(-3.00f, 0.03f, -4.80f),
            new Vector3(-2.80f, 0.03f, -6.80f),
            new Vector3(-3.65f, 0.03f, -8.35f)
        };

        private static readonly Vector3[] RouteAct2Xiaoman =
        {
            new Vector3(-4.60f, 0.03f, -8.00f),
            new Vector3(-2.35f, 0.03f, -6.15f),
            new Vector3(-0.20f, 0.03f, -6.50f)
        };

        private static readonly Vector3[] RouteLowerToS3 =
        {
            new Vector3(-0.40f, 0.03f,  -8.40f),
            new Vector3( 0.25f, 0.03f,  -9.85f),
            new Vector3( 0.95f, 0.03f, -11.05f),
            new Vector3( 2.85f, 0.03f, -11.20f),
            new Vector3( 4.85f, 0.03f, -10.95f),
            new Vector3( 6.10f, 0.03f, -10.15f),
            new Vector3( 7.60f, 0.03f,  -9.05f),
            new Vector3( 8.95f, 0.03f,  -8.35f),
            new Vector3( 9.65f, 0.03f,  -7.85f),
            new Vector3( 9.70f, 0.03f,  -6.95f),
            new Vector3( 9.22f, 0.03f,  -6.15f)
        };

        private static readonly Vector3[] RouteEastClimbS3ToS4 =
        {
            new Vector3(9.22f, 0.03f, -6.15f),
            new Vector3(8.72f, 0.78f, -5.10f),
            new Vector3(8.42f, 1.40f, -4.18f),
            new Vector3(8.62f, 1.40f, -3.85f),
            new Vector3(8.05f, 1.40f, -3.15f),
            new Vector3(7.45f, 1.40f, -2.55f),
            new Vector3(7.25f, 1.40f, -1.65f),
            new Vector3(7.22f, 1.40f, -0.75f),
            new Vector3(7.14f, 1.56f, -0.39f),
            new Vector3(6.70f, 2.18f,  0.45f),
            new Vector3(6.37f, 2.64f,  1.08f),
            new Vector3(5.93f, 2.84f,  1.68f)
        };

        private static readonly Vector3[] RouteBridgeToS5 =
        {
            new Vector3( 6.00f, 2.83f, 1.55f),
            new Vector3( 5.57f, 2.88f, 2.00f),
            new Vector3( 5.32f, 2.95f, 2.50f),
            new Vector3( 4.65f, 2.86f, 3.15f),
            new Vector3( 4.38f, 2.83f, 3.65f),
            new Vector3( 4.18f, 2.83f, 4.20f),
            new Vector3( 3.65f, 2.83f, 4.75f),
            new Vector3( 3.25f, 2.83f, 5.65f),
            new Vector3( 2.55f, 2.83f, 6.45f),
            new Vector3( 1.55f, 2.83f, 6.95f),
            new Vector3( 0.55f, 2.83f, 7.05f),
            new Vector3(-0.10f, 2.83f, 6.85f),
            new Vector3(-0.75f, 2.83f, 6.82f),
            new Vector3(-1.45f, 2.83f, 6.55f),
            new Vector3(-1.90f, 2.83f, 6.68f)
        };

        private static Vector3[] ConcatRoutes(params Vector3[][] segments)
        {
            var list = new System.Collections.Generic.List<Vector3>(32);
            for (int s = 0; s < segments.Length; s++)
            {
                var seg = segments[s];
                if (seg == null) continue;
                for (int i = 0; i < seg.Length; i++)
                {
                    if (list.Count == 0 || (list[list.Count - 1] - seg[i]).sqrMagnitude > 1e-4f)
                    {
                        list.Add(seg[i]);
                    }
                }
            }
            return list.ToArray();
        }

        private static Vector3[] BuildAct4XiaomanRoute() => ConcatRoutes(
            RouteLowerToS3,
            RouteEastClimbS3ToS4,
            new[] { new Vector3(6.00f, 2.83f, 1.55f), new Vector3(5.05f, 2.83f, 2.25f) }
        );

        private static Vector3[] BuildAct5XiaoxiaRoute() => ConcatRoutes(
            RouteLowerToS3,
            RouteEastClimbS3ToS4,
            RouteBridgeToS5,
            new[] { new Vector3(-2.16f, 2.97f, 6.81f), new Vector3(-2.82f, 3.48f, 7.14f), new Vector3(-3.47f, 3.98f, 7.48f), new Vector3(-3.80f, 4.18f, 7.65f) }
        );

        public (string name, Vector3[] pts)[] GetAuditRoutes()
        {
            return new (string, Vector3[])[]
            {
                ("Act1_XX", RouteAct1Xiaoxia),
                ("Act2_XM", RouteAct2Xiaoman),
                ("Act2_XX", ConcatRoutes(new[] { new Vector3(-3.65f, 0.03f, -8.35f) }, RouteLowerToS3)),
                ("Act3_XX", RouteEastClimbS3ToS4),
                ("Act4_XM", ConcatRoutes(new[] { new Vector3(-0.20f, 0.03f, -6.50f) }, BuildAct4XiaomanRoute())),
                ("Act4_BridgeToS5", RouteBridgeToS5),
                ("Act5_XX", ConcatRoutes(new[] { new Vector3(-0.78f, 0.03f, -8.06f) }, BuildAct5XiaoxiaRoute()))
            };
        }

        // =====================================================================
        // ACT 1: OPENING
        // =====================================================================
        private void SetupAct1(bool immediateScale)
        {
            ResetSkyPropsToDefault();
            _act1StageTimer = 0f;
            _act1SwitchedToDiorama = !immediateScale ? false : false;
            _act1WindowKnocked = false;
            _act1PeekHoldTimer = 0f;
            _act1NotePeekedOut = false;

            if (stageController != null)
            {
                if (IsDesktopFreeCameraLocked)
                {
                    if (!_initialDesktopFreeSpawnDone)
                    {
                        _initialDesktopFreeSpawnDone = true;
                        stageController.ApplyMode(StageScaleMode.DioramaTable, true);
                    }
                    stageController.SetRayInteractorsVisible(true);
                }
                else
                {
                    stageController.ApplyMode(StageScaleMode.TheatreAudience, true);
                    stageController.SetRayInteractorsVisible(false);
                }
            }

            lightingDirector?.SetCloudRain(0f);
            lightingDirector?.SetSunBeam(0f, SunRestPos, Vector3.zero);
            lightingDirector?.UpdateCurledPages(0f);
            lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 0f);
            lightingDirector?.SetDryOneSqmCircleAlpha(0f);
            lightingDirector?.UpdateNoteSlipState(0f);
            lightingDirector?.SetFinaleFrozenRainState(false, 0f);
            lightingDirector?.UpdateClockHands(300f, 0f);
            lightingDirector?.ApplyActLighting(1, 0f);

            xiaoman?.DetachUmbrella(_propsContainerParent, new Vector3(-5.95f, 0.94f, -5.78f));
            xiaoman?.SnapToPose(new Vector3(-6.68f, 0.44f, -5.72f), true, PuppetMotionState.IdleCraft, 0.2f, -14f, "xm_craft");
            if (sharedUmbrellaPivot != null)
            {
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, sharedUmbrellaPivot, new Vector3(-5.95f, 0.94f, -5.78f));
                sharedUmbrellaPivot.localScale = Vector3.one * 0.56f;
                sharedUmbrellaPivot.localRotation = Quaternion.Euler(68f, 22f, -12f);
                ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
            }
            lightingDirector?.SetA01ShutterClosed(false, snapImmediate: true);

            // 小夏站在 A01 工坊门窗外雨中，沿清晰室外石板巷绕过 A01 来到门外，严禁穿墙或进屋！
            xiaoxia?.SnapToPose(new Vector3(-4.95f, 2.50f, 1.68f), false, PuppetMotionState.StandWatch);
            xiaoxia?.SetRoute(RouteAct1Xiaoxia, 1.35f, () =>
            {
                _act1WindowKnocked = true;
                xiaoxia.TriggerKnock();
                audioSynth?.PlayPaperRustle(xiaoxia.transform.position, 0.55f);
            });

            audioSynth?.SetAmbienceMix(0.46f, 0f, 0f, 0f);
        }

        private void UpdateAct1(float dt)
        {
            _act1StageTimer += dt;
            if (!_act1SwitchedToDiorama && _act1StageTimer >= 5.0f)
            {
                _act1SwitchedToDiorama = true;
                if (!IsDesktopFreeCameraLocked)
                {
                    lightingDirector?.FadeBlinkAndExecute(0.28f, 0.35f, () =>
                    {
                        if (stageController != null)
                        {
                            stageController.ApplyMode(StageScaleMode.DioramaTable, true);
                            stageController.SetRayInteractorsVisible(true);
                        }
                        lightingDirector?.ApplyActLighting(1, 0f);
                    });
                }
            }

            if (_act1WindowKnocked && mainCameraTransform != null && stageRoot != null)
            {
                Vector3 noteWorld = stageRoot.TransformPoint(lightingDirector.NoteAnchorStageLocal);
                float dist = Vector3.Distance(mainCameraTransform.position, noteWorld);
                if (dist < 0.55f)
                {
                    _act1PeekHoldTimer += dt;
                    if (_act1PeekHoldTimer >= 0.8f)
                    {
                        audioSynth?.PlayPluckNote(2, noteWorld, 0.55f);
                        BeginAct(StoryAct.Act2_BorrowSun, false);
                        return;
                    }
                }
            }

            // 12s soft fallback: gentle breeze flutters corner of the sunny note out of A01 window
            if (_act1StageTimer >= 12.0f)
            {
                _act1NotePeekedOut = true;
                float p = Mathf.Clamp01((_act1StageTimer - 12.0f) / 1.5f);
                lightingDirector?.UpdateNoteSlipState(p);
                if (_act1StageTimer == 12.0f || (!_act1NotePeekedOut))
                {
                    audioSynth?.PlayPaperRustle(stageRoot.TransformPoint(lightingDirector.NoteAnchorStageLocal), 0.4f);
                }
                if (_act1StageTimer >= 15.5f)
                {
                    BeginAct(StoryAct.Act2_BorrowSun, false);
                }
            }
        }

        // =====================================================================
        // ACT 2: BORROW SUN
        // =====================================================================
        private void SetupAct2(bool immediateScale)
        {
            ResetSkyPropsToDefault();
            _sunGrabbedOnce = false;
            _act2DemoTimer = 0f;
            _pluckCooldown = 0f;
            sunCover = 0f;
            overExposureTimer = 0f;

            if (stageController != null && !IsDesktopFreeCameraLocked)
            {
                stageController.ApplyMode(StageScaleMode.DioramaTable, immediateScale);
                stageController.SetRayInteractorsVisible(true);
            }

            sunProp?.SetInteractive(true);
            sunProp?.SetHighlightCue(true);

            // Place clouds on west front street with gentle rain
            cloud1Prop?.SetExternalSwayOverride(true);
            cloud2Prop?.SetExternalSwayOverride(true);
            cloud3Prop?.SetExternalSwayOverride(true);
            if (cloud1Prop != null) cloud1Prop.StageLocalPosition = CloudFrontWestPositions[0];
            if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudFrontWestPositions[1];
            if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudFrontWestPositions[2];

            lightingDirector?.SetCloudRain(0.75f);
            lightingDirector?.UpdateNoteSlipState(0f);
            lightingDirector?.ApplyActLighting(2, 0f);
            audioSynth?.SetAmbienceMix(0.16f, 0.36f, 0f, 0f);

            xiaoxia?.SnapToPose(new Vector3(-3.65f, 0.03f, -8.35f), true, PuppetMotionState.WalkFlat);
            xiaoxia?.SetRoute(RouteLowerToS3, 1.15f);

            if (sharedUmbrellaPivot != null && xiaoman != null)
            {
                xiaoman.SnapToPose(new Vector3(-4.60f, 0.03f, -8.00f), true, PuppetMotionState.WalkFlat);
                xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                xiaoman.SetUmbrellaDroop(0f);
                xiaoman.SetRoute(RouteAct2Xiaoman, 0.85f);
            }
        }

        private void UpdateAct2(float dt)
        {
            if (sunProp == null || xiaoxia == null) return;

            Vector3 sunPos = sunProp.StageLocalPosition;
            Vector3 xxPos = xiaoxia.StageLocalPos;
            float distXZ = Vector2.Distance(new Vector2(sunPos.x, sunPos.z), new Vector2(xxPos.x, xxPos.z));
            sunCover = 1f - Mathf.SmoothStep(1.8f, 5.5f, distXZ);

            if (sunProp.IsGrabbed)
            {
                sunProp.SetHighlightCue(false);
                OnSunActorMoved?.Invoke(sunPos);
                _pluckCooldown -= dt;
                if (sunProp.GrabSpeed > 0.35f && _pluckCooldown <= 0f)
                {
                    audioSynth?.PlayPluckNote(_pluckStep++, sunProp.transform.position, Mathf.Clamp(sunProp.GrabSpeed * 0.25f, 0.25f, 0.65f));
                    _pluckCooldown = 0.22f;
                }
            }
            else if (!_sunGrabbedOnce)
            {
                _act2DemoTimer += dt;
                // 22s soft fallback: fly-bar guides sun halfway toward town square to invite participation
                if (_act2DemoTimer > 22.0f)
                {
                    float u = Mathf.Clamp01((_act2DemoTimer - 22.0f) / 4.0f);
                    sunProp.SetExternalSwayOverride(true);
                    sunProp.StageLocalPosition = Vector3.Lerp(SunRestPos, new Vector3(2.8f, 8.6f, -3.5f), u);
                }
            }

            // Repel clouds subtly when sun brightens street
            if (cloud1Prop != null) cloud1Prop.StageLocalPosition = Vector3.Lerp(CloudFrontWestPositions[0], new Vector3(-9.2f, 8.4f, 2.0f), sunCover * 0.65f);
            if (cloud2Prop != null) cloud2Prop.StageLocalPosition = Vector3.Lerp(CloudFrontWestPositions[1], new Vector3(-7.6f, 8.9f, 4.4f), sunCover * 0.65f);
            if (cloud3Prop != null) cloud3Prop.StageLocalPosition = Vector3.Lerp(CloudFrontWestPositions[2], new Vector3(-9.5f, 9.2f, 3.8f), sunCover * 0.65f);

            lightingDirector?.SetSunBeam(sunCover, sunPos, xxPos + Vector3.up * 0.8f);
            lightingDirector?.SetCloudRain(Mathf.Lerp(0.45f, 0.0f, sunCover));
            lightingDirector?.ApplyActLighting(2, sunCover);

            if (xiaoman != null)
            {
                xiaoman.speedMultiplier = Mathf.Clamp(1.0f - sunCover, 0.02f, 1.0f);
                xiaoman.SetUmbrellaDroop(sunCover);
                if (!xiaoman.IsMovingOnRoute && sunCover > 0.35f)
                {
                    xiaoman.motionState = PuppetMotionState.LookUp;
                }
            }

            if (sunCover > 0.45f)
            {
                overExposureTimer += dt;
                if (overExposureTimer >= 8.0f)
                {
                    BeginAct(StoryAct.Act3_Imbalance, false);
                }
            }
            else if (actElapsed > 36.0f && !xiaoxia.IsMovingOnRoute)
            {
                BeginAct(StoryAct.Act3_Imbalance, false);
            }
        }

        // =====================================================================
        // ACT 3: IMBALANCE
        // =====================================================================
        private void SetupAct3(bool immediateScale)
        {
            if (stageController != null && !IsDesktopFreeCameraLocked)
            {
                stageController.ApplyMode(StageScaleMode.DioramaTable, immediateScale);
                stageController.SetRayInteractorsVisible(true);
            }

            _sunUngrabbedTimer = 0f;
            sunProp?.SetInteractive(true);
            sunProp?.SetExternalSwayOverride(false);
            if (sunProp != null && sunCover < 0.4f)
            {
                sunProp.StageLocalPosition = new Vector3(5.8f, 8.8f, -1.2f);
            }

            if (xiaoman != null)
            {
                if (sharedUmbrellaPivot != null) xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                xiaoman.SnapToPose(new Vector3(-0.20f, 0.03f, -6.50f), true, PuppetMotionState.LookUp);
                xiaoman.SetUmbrellaDroop(1.0f);
            }

            if (xiaoxia != null)
            {
                xiaoxia.SnapToPose(new Vector3(9.22f, 0.03f, -6.15f), false, PuppetMotionState.WalkStair);
                xiaoxia.SetRoute(RouteEastClimbS3ToS4, 0.85f);
            }

            moonProp?.SetExternalSwayOverride(true);
            lightingDirector?.SetCloudRain(0.08f);
            audioSynth?.SetAmbienceMix(0.0f, 0.06f, 0.0f, 0.48f);
        }

        private void UpdateAct3(float dt)
        {
            float ramp = Mathf.Clamp01(actElapsed / 4.5f);
            lightingDirector?.ApplyActLighting(3, ramp);
            lightingDirector?.UpdateCurledPages(ramp);

            // Shove crescent moon off-stage if sun keeps dragging high
            if (moonProp != null)
            {
                float shove = sunProp != null && sunProp.IsGrabbed ? Mathf.Clamp01(0.45f + ramp * 0.55f) : ramp * 0.75f;
                moonProp.StageLocalPosition = Vector3.Lerp(MoonRestPos, MoonShovedPos, shove);
            }

            // Clock hands spin wildly at 540 deg/s
            lightingDirector?.UpdateClockHands(actElapsed * 120f, actElapsed * 540f);

            if (sunProp != null && xiaoxia != null)
            {
                lightingDirector?.SetSunBeam(1.0f, sunProp.StageLocalPosition, xiaoxia.StageLocalPos + Vector3.up * 0.8f);
            }

            // Gradual puppet freeze after climbing S4
            if (xiaoxia != null && !xiaoxia.IsMovingOnRoute)
            {
                xiaoxia.motionState = PuppetMotionState.Frozen;
            }
            if (xiaoman != null && actElapsed > 3.5f)
            {
                xiaoman.motionState = PuppetMotionState.Frozen;
            }

            if (sunProp == null || !sunProp.IsGrabbed)
            {
                _sunUngrabbedTimer += dt;
            }
            else
            {
                _sunUngrabbedTimer = 0f;
            }

            // Let go for 1.2s, or 18s fallback pulley gentle retraction
            if (_sunUngrabbedTimer >= 1.2f || actElapsed >= 18.0f)
            {
                BeginAct(StoryAct.Act4_LetGo, false);
            }
        }

        // =====================================================================
        // ACT 4: LET GO (0.45x Audience Observation)
        // =====================================================================
        private void SetupAct4(bool immediateScale)
        {
            _act4JoinedOnBridge = false;
            _act4EnteredPlaza = false;

            if (clockTowerNode != null)
            {
                audioSynth?.PlayClockBell(clockTowerNode.position, 0.85f);
            }

            if (IsDesktopFreeCameraLocked)
            {
                lightingDirector?.ApplyActLighting(4, 0f);
            }
            else
            {
                lightingDirector?.FadeBlinkAndExecute(0.28f, 0.35f, () =>
                {
                    if (stageController != null)
                    {
                        stageController.ApplyMode(StageScaleMode.TheatreAudience, true);
                        stageController.SetRayInteractorsVisible(false);
                    }
                    lightingDirector?.ApplyActLighting(4, 0f);
                });
            }

            if (sunProp != null)
            {
                sunProp.SetInteractive(false);
                sunProp.SetHighlightCue(false);
                sunProp.SetExternalSwayOverride(false);
                sunProp.StageLocalPosition = SunRestPos;
            }
            if (moonProp != null)
            {
                moonProp.SetExternalSwayOverride(false);
                moonProp.StageLocalPosition = MoonRestPos;
            }

            if (cloud1Prop != null) cloud1Prop.StageLocalPosition = CloudAllTownPositions[0];
            if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudAllTownPositions[1];
            if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudAllTownPositions[2];

            lightingDirector?.UpdateCurledPages(0f);
            lightingDirector?.SetSunBeam(0f, SunRestPos, Vector3.zero);
            lightingDirector?.SetCloudRain(1.0f);
            lightingDirector?.UpdateClockHands(330f, 0f);
            audioSynth?.SetAmbienceMix(0.0f, 0.58f, 0.48f, 0.0f);

            // Xiaoxia waits sheltered/pausing on BR1 mid bridge
            xiaoxia?.SnapToPose(new Vector3(5.55f, 2.83f, 2.00f), false, PuppetMotionState.StandWatch);

            if (xiaoman != null)
            {
                if (sharedUmbrellaPivot != null) xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(-0.22f, 0.58f, 0.02f));
                xiaoman.speedMultiplier = 1.0f;
                xiaoman.SetUmbrellaDroop(0f);
                xiaoman.SnapToPose(new Vector3(-0.20f, 0.03f, -6.50f), true, PuppetMotionState.WalkFlat);
                xiaoman.SetRoute(BuildAct4XiaomanRoute(), 2.60f, OnXiaomanReachedBridgeMid);
            }
        }

        private static Vector3[] SliceRoute(Vector3[] src, int startIdx, int count)
        {
            var dst = new Vector3[count];
            Array.Copy(src, startIdx, dst, 0, count);
            return dst;
        }

        private void OnXiaomanReachedBridgeMid()
        {
            _act4JoinedOnBridge = true;
            // Walk together across BR1 & along north-east Clock Plaza lane to S5 without touching fountain/benches
            xiaoman?.SetRoute(SliceRoute(RouteBridgeToS5, 1, RouteBridgeToS5.Length - 2), 1.15f, () => _act4EnteredPlaza = true);
            xiaoxia?.SetRoute(SliceRoute(RouteBridgeToS5, 1, RouteBridgeToS5.Length - 1), 1.15f);
        }

        private void UpdateAct4(float dt)
        {
            if (xiaoman != null)
            {
                lightingDirector?.UpdateBridgeLamps(xiaoman.StageLocalPos, true);
                if (sharedUmbrellaPivot != null)
                {
                    ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, _act4JoinedOnBridge);
                    if (_act4JoinedOnBridge && stageRoot != null)
                    {
                        Vector3 bridgeCenter = stageRoot.TransformPoint(0.5f * (xiaoman.StageLocalPos + (xiaoxia != null ? xiaoxia.StageLocalPos : xiaoman.StageLocalPos)));
                        lightingDirector?.SetSunnyDryMaskWorld(bridgeCenter, 1.45f * stageRoot.lossyScale.x, 1.0f);
                    }
                }
            }
            if (_act4EnteredPlaza && actElapsed > 16f)
            {
                BeginAct(StoryAct.Act5_OneSqm, false);
            }
        }

        // =====================================================================
        // ACT 5: ONE SQUARE METER + PLAYER FINALE
        // =====================================================================
        private void SetupAct5(bool immediateScale)
        {
            _act5Parted = false;
            _finaleUmbrellaCaught = false;
            _finaleWaitTimer = 0f;

            if (stageController != null && !IsDesktopFreeCameraLocked)
            {
                stageController.ApplyMode(StageScaleMode.TheatreAudience, immediateScale);
                stageController.SetRayInteractorsVisible(false);
            }

            if (balloonWestProp != null) balloonWestProp.StageLocalPosition = new Vector3(-9.60f, 10.20f, -0.83f);
            if (balloonEastProp != null) balloonEastProp.StageLocalPosition = new Vector3(9.60f, 10.20f, -0.83f);
            if (moonProp != null) moonProp.StageLocalPosition = MoonRestPos;
            lightingDirector?.UpdateClockHands(360f, 0f);
            lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 1.0f);
            lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
            lightingDirector?.SetCloudRain(0.85f);
            lightingDirector?.ApplyActLighting(5, 0f);
            audioSynth?.SetAmbienceMix(0.18f, 0.45f, 0.32f, 0f);

            if (xiaoman != null)
            {
                xiaoman.speedMultiplier = 1f;
                xiaoman.SetUmbrellaDroop(0f);
                if (sharedUmbrellaPivot != null)
                {
                    xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                    ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                }
                // 第五幕《一平方米》核心法则：伞必须撑开在两人头顶、才有一平方米干暖石板与外围降雨；绝不合伞躺地！
                xiaoman.SnapToPose(new Vector3(-1.55f, 0.03f, -8.00f), true, PuppetMotionState.StandWatch, 0.2f, 12f, "xm_shelter");
            }
            if (xiaoxia != null)
            {
                xiaoxia.speedMultiplier = 1f;
                xiaoxia.SnapToPose(new Vector3(-0.78f, 0.03f, -8.06f), false, PuppetMotionState.StandWatch, 0.5f, -14f, "xx_tail_wrap");
            }

            if (umbrella1Prop != null)
            {
                umbrella1Prop.SetExternalSwayOverride(false);
                umbrella1Prop.StageLocalPosition = Umbrella1Rest;
            }
        }

        private void UpdateAct5(float dt)
        {
            if (!_act5Parted && actElapsed >= 4.0f)
            {
                _act5Parted = true;
                xiaoxia?.SetRoute(BuildAct5XiaoxiaRoute(), 1.85f);
            }

            // Descend floating sky umbrella 12h toward viewer's hand at 7.5s
            if (!_finaleUmbrellaCaught && actElapsed >= 7.5f && umbrella1Prop != null && mainCameraTransform != null)
            {
                umbrella1Prop.SetExternalSwayOverride(true);
                umbrella1Prop.SetRopeVisible(false);
                umbrella1Prop.SetInteractive(true);
                umbrella1Prop.enableHandHoverCatch = true;
                umbrella1Prop.SetHighlightCue(true);

                Vector3 camFwdFlat = Vector3.ProjectOnPlane(mainCameraTransform.forward, Vector3.up).normalized;
                if (camFwdFlat.sqrMagnitude < 0.01f) camFwdFlat = Vector3.forward;
                Vector3 camRight = Vector3.Cross(Vector3.up, camFwdFlat).normalized;
                Vector3 targetHandWorld = mainCameraTransform.position + camFwdFlat * 0.38f + camRight * 0.24f + Vector3.down * 0.22f;

                umbrella1Prop.transform.position = Vector3.Lerp(umbrella1Prop.transform.position, targetHandWorld, Mathf.Clamp01(dt * 2.2f));
                float tScale = Mathf.Lerp(umbrella1Prop.transform.localScale.x, 1.35f, Mathf.Clamp01(dt * 2.5f));
                umbrella1Prop.transform.localScale = Vector3.one * tScale;

                _finaleWaitTimer += dt;
                if (_finaleWaitTimer >= 8.0f)
                {
                    CatchFinaleUmbrella();
                }
            }

            if (_finaleUmbrellaCaught && umbrella1Prop != null && mainCameraTransform != null)
            {
                Vector3 overheadWorld = mainCameraTransform.position + mainCameraTransform.forward * 0.25f + Vector3.up * 0.62f;
                umbrella1Prop.transform.position = Vector3.Lerp(umbrella1Prop.transform.position, overheadWorld, Mathf.Clamp01(dt * 3.5f));
                umbrella1Prop.transform.localRotation = Quaternion.Slerp(umbrella1Prop.transform.localRotation, Quaternion.Euler(-14f, -12f, 0f), Mathf.Clamp01(dt * 3.5f));
                float canopyScale = Mathf.Lerp(umbrella1Prop.transform.localScale.x, 1.85f, Mathf.Clamp01(dt * 3.5f));
                umbrella1Prop.transform.localScale = Vector3.one * canopyScale;

                _finaleWaitTimer += dt;
                if (_finaleWaitTimer >= 6.5f)
                {
                    BeginAct(StoryAct.Finale_Blackout, false);
                }
            }
        }

        private void CatchFinaleUmbrella()
        {
            if (_finaleUmbrellaCaught) return;
            _finaleUmbrellaCaught = true;
            _finaleWaitTimer = 0f;

            if (umbrella1Prop != null)
            {
                umbrella1Prop.SetHighlightCue(false);
                umbrella1Prop.enableHandHoverCatch = false;
                umbrella1Prop.SetExternalSwayOverride(true);
                umbrella1Prop.SetRopeVisible(false);
                lightingDirector?.EnsureFinaleFrozenRain(umbrella1Prop.transform);
                lightingDirector?.SetFinaleFrozenRainState(true, 1.0f, false);
                lightingDirector?.ApplyActLighting(6, 0f, 0f);
                audioSynth?.PlayUmbrellaPop(umbrella1Prop.transform.position, 0.85f);
            }
            audioSynth?.SetAmbienceMix(0.35f, 0.12f, 0.25f, 0f);
        }

        private void SetupFinale()
        {
            _finaleEndTimer = 0f;
            if (umbrella1Prop != null)
            {
                audioSynth?.PlayUmbrellaPop(umbrella1Prop.transform.position, 0.90f);
            }
            lightingDirector?.ApplyActLighting(6, 0f, 0.92f);
            audioSynth?.SetAmbienceMix(0.55f, 0.0f, 0.0f, 0.0f);
        }

        private void UpdateFinale(float dt)
        {
            _finaleEndTimer += dt;
        }

        public void ApplySunInsideMaterialToUmbrella(Transform umbrellaRoot, bool litSun)
        {
            lightingDirector?.SetSharedUmbrellaSunInside(umbrellaRoot, litSun);
        }

        // =====================================================================
        // DETERMINISTIC BATCHMODE SNAPSHOT API (6 STORYBOARD VERIFICATION SHOTS)
        // =====================================================================
        public void ApplyActSnapshot(int shotIndex)
        {
            EnsureRigReferences();
            ResetSkyPropsToDefault();
            lightingDirector?.SetBlinkVeilAlpha(0f);
            if (xiaoxia != null) xiaoxia.transform.localScale = Vector3.one;
            // All acts except non-umbrella shots show the wide oiled-paper sun umbrella cleanly
            if (sharedUmbrellaPivot != null) sharedUmbrellaPivot.gameObject.SetActive(true);
            lightingDirector?.SetAct4GripPaw(sharedUmbrellaPivot, false);
            lightingDirector?.SetUmbrellaRimDrops(false, Vector3.zero);
            lightingDirector?.SetTailScarfOverlay(false, Vector3.zero, 0f);

            switch (shotIndex)
            {
                case 1: // Act 1: 深夜孤灯 A01 开放工坊 — 仅孤灯照亮桌后 xm_craft 与桌上彩绘太阳伞，小夏在冷色室外雨街远候
                    stageController?.ApplyMode(StageScaleMode.DioramaTable, false);
                    if (sunProp != null)
                    {
                        sunProp.gameObject.SetActive(false);
                    }
                    if (moonProp != null) moonProp.transform.localScale = Vector3.one * 1.25f;
                    lightingDirector?.ApplyActLighting(1, 0f);
                    lightingDirector?.SetA01ShutterClosed(false, true);
                    lightingDirector?.SetCloudRain(0f, true);
                    lightingDirector?.SetSunBeam(0f, SunRestPos, Vector3.zero);
                    lightingDirector?.UpdateCurledPages(0f);
                    lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(0f);
                    lightingDirector?.UpdateNoteSlipState(0f);
                    lightingDirector?.SetFinaleFrozenRainState(false, 0f);
                    lightingDirector?.UpdateClockHands(300f, 0f);

                    xiaoman?.DetachUmbrella(_propsContainerParent, new Vector3(-5.95f, 0.94f, -5.78f));
                    xiaoman?.SnapToPose(new Vector3(-6.68f, 0.44f, -5.72f), true, PuppetMotionState.IdleCraft, 0.2f, -14f, "xm_craft");
                    if (sharedUmbrellaPivot != null)
                    {
                        // Large half-finished open yellow sun umbrella tilted directly toward camera on desk right side revealing painted sun inside next to brush!
                        StagePivotNormalizer.SetStageLocalPosition(stageRoot, sharedUmbrellaPivot, new Vector3(-5.95f, 0.94f, -5.78f));
                        sharedUmbrellaPivot.localScale = Vector3.one * 0.56f;
                        sharedUmbrellaPivot.localRotation = Quaternion.Euler(68f, 22f, -12f);
                        ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                    }
                    // Xiaoxia stands OUTDOORS in cool midnight street well outside warm A01 doorway!
                    xiaoxia?.SnapToPose(new Vector3(-3.65f, 0.03f, -8.35f), false, PuppetMotionState.KnockWindow, 0.2f, 18f, "xx_wait_rain");
                    break;

                case 2: // Act 2: 深普鲁士夜雨剧场（严禁白昼蓝天与天上太阳抢戏！）— 小夏拎箱行进街中，小满垂伞立于暖光池中凝望，天顶机械悬线柔光照下
                    stageController?.ApplyMode(StageScaleMode.DioramaTable, false);
                    Vector3 sunPos2 = new Vector3(1.65f, 8.20f, -3.80f);
                    Vector3 xxPos2 = new Vector3(1.95f, 0.03f, -5.85f);
                    if (sunProp != null)
                    {
                        // Strict rule: zero daytime/glowing sky sun stealing spotlight from the painted umbrella sun!
                        sunProp.gameObject.SetActive(false);
                    }
                    if (moonProp != null) moonProp.transform.localScale = Vector3.one * 1.25f;
                    if (cloud1Prop != null) cloud1Prop.StageLocalPosition = CloudFrontWestPositions[0];
                    if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudFrontWestPositions[1];
                    if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudFrontWestPositions[2];

                    lightingDirector?.ApplyActLighting(2, 0.72f);
                    lightingDirector?.SetA01ShutterClosed(true, true);
                    lightingDirector?.SetCloudRain(0.35f, true);
                    lightingDirector?.SetSunBeam(0.75f, sunPos2, xxPos2 + Vector3.up * 0.9f);
                    lightingDirector?.UpdateCurledPages(0f);
                    lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(0f);
                    lightingDirector?.UpdateNoteSlipState(0f);
                    lightingDirector?.SetFinaleFrozenRainState(false, 0f);
                    lightingDirector?.UpdateClockHands(320f, 120f);

                    xiaoxia?.SnapToPose(xxPos2, true, PuppetMotionState.WalkFlat, 0.55f, 14f, "xx_walk_2");
                    if (xiaoman != null)
                    {
                        xiaoman.SnapToPose(new Vector3(-2.35f, 0.03f, -6.15f), true, PuppetMotionState.LookUp, 0.2f, -14f, "xm_raise");
                        if (sharedUmbrellaPivot != null) xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, -0.025f));
                        xiaoman.SetUmbrellaDroop(0.68f);
                        ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                    }
                    break;

                case 3: // Act 3: 夜间过曝失衡 — 冷琥珀/褪色高反差前街，C01 卷纸与疯转钟针，无夜晚发光太阳抢镜，小满僵立仰望
                    stageController?.ApplyMode(StageScaleMode.DioramaTable, false);
                    Vector3 sunPos3 = new Vector3(3.40f, 8.20f, -4.20f);
                    Vector3 xxPos3 = new Vector3(5.65f, 1.43f, -3.20f);
                    if (sunProp != null)
                    {
                        sunProp.gameObject.SetActive(false);
                    }
                    if (moonProp != null)
                    {
                        moonProp.StageLocalPosition = MoonShovedPos;
                        moonProp.transform.localScale = Vector3.one * 1.25f;
                    }

                    lightingDirector?.ApplyActLighting(3, 1.0f);
                    lightingDirector?.SetA01ShutterClosed(true, true);
                    lightingDirector?.SetCloudRain(0.15f, true);
                    lightingDirector?.SetSunBeam(0.85f, sunPos3, new Vector3(3.6f, 0.4f, -5.8f));
                    lightingDirector?.UpdateCurledPages(1.0f);
                    lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(0f);
                    lightingDirector?.UpdateNoteSlipState(0f);
                    lightingDirector?.SetFinaleFrozenRainState(false, 0f);
                    lightingDirector?.UpdateClockHands(135f, 245f);

                    xiaoxia?.SnapToPose(new Vector3(2.15f, 0.03f, -5.70f), true, PuppetMotionState.WalkFlat, 0.25f, -16f, "xx_walk_2");
                    if (xiaoman != null)
                    {
                        xiaoman.SnapToPose(new Vector3(-2.55f, 0.03f, -6.20f), true, PuppetMotionState.Frozen, 0f, -14f, "xm_raise");
                        if (sharedUmbrellaPivot != null) xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, -0.025f));
                        xiaoman.SetUmbrellaDroop(0.92f);
                        ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                    }
                    break;

                case 4: // Act 4: BR1 拱桥撑伞追上 — 暖桥灯、伞底手绘发光太阳清晰可见、小满略前双面孔零遮挡、小夏尾巴温柔贴肩
                    stageController?.ApplyMode(StageScaleMode.TheatreAudience, false);
                    if (sunProp != null)
                    {
                        sunProp.gameObject.SetActive(false);
                    }
                    if (moonProp != null) moonProp.transform.localScale = Vector3.one * 1.25f;
                    if (cloud1Prop != null) cloud1Prop.StageLocalPosition = CloudAllTownPositions[0];
                    if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudAllTownPositions[1];
                    if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudAllTownPositions[2];

                    lightingDirector?.ApplyActLighting(4, 0f);
                    lightingDirector?.SetCloudRain(1.0f, true);
                    lightingDirector?.SetSunBeam(0f, SunRestPos, Vector3.zero);
                    lightingDirector?.UpdateCurledPages(0f);
                    lightingDirector?.UpdateBridgeLamps(new Vector3(5.15f, 2.83f, 2.40f), true, 1.0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(0f);
                    lightingDirector?.UpdateNoteSlipState(0f);
                    lightingDirector?.SetFinaleFrozenRainState(false, 0f);
                    lightingDirector?.UpdateClockHands(350f, 0f);

                    Vector3 xmBridgePos = new Vector3(5.00f, 2.83f, 2.12f);
                    Vector3 xxBridgePos = new Vector3(5.68f, 2.83f, 2.21f);
                    if (xiaoman != null)
                    {
                        xiaoman.SnapToPose(xmBridgePos, true, PuppetMotionState.StandWatch, 0.4f, -10f, "xm_shelter");
                        xiaoman.SetWetShoulder(0.88f);
                        if (sharedUmbrellaPivot != null)
                        {
                            xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, -0.025f));
                            sharedUmbrellaPivot.localScale = new Vector3(1.18f, 0.96f, 1.18f);
                            sharedUmbrellaPivot.localRotation = Quaternion.Euler(26f, 6f, -6f);
                            ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                        }
                        xiaoman.SetUmbrellaDroop(0f);
                    }
                    xiaoxia?.SnapToPose(xxBridgePos, false, PuppetMotionState.StandWatch, 0.9f, 8f, "xx_tail_wrap");
                    lightingDirector?.SetUmbrellaRimDrops(true, new Vector3(5.22f, 4.42f, 2.08f));
                    lightingDirector?.SetTailScarfOverlay(true, xmBridgePos, -10f);
                    if (stageRoot != null)
                    {
                        Vector3 bMid = stageRoot.TransformPoint(new Vector3(5.35f, 2.83f, 2.15f));
                        lightingDirector?.SetSunnyDryMaskWorld(bMid, 1.48f * stageRoot.lossyScale.x, 1.0f);
                    }
                    break;

                case 5: // Act 5: 《一平方米》— 伞撑开在两人头顶发光太阳点题！先启干圈清伞内雨丝，外圈悬停雨珠+毛边干暖石板+高位绕肩狐尾
                    stageController?.ApplyMode(StageScaleMode.TheatreAudience, false);
                    if (sunProp != null)
                    {
                        sunProp.gameObject.SetActive(false);
                    }
                    if (moonProp != null) moonProp.transform.localScale = Vector3.one * 1.25f;
                    if (cloud1Prop != null) cloud1Prop.StageLocalPosition = CloudAllTownPositions[0];
                    if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudAllTownPositions[1];
                    if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudAllTownPositions[2];
                    if (balloonWestProp != null) balloonWestProp.StageLocalPosition = new Vector3(-9.60f, 10.20f, -0.83f);
                    if (balloonEastProp != null) balloonEastProp.StageLocalPosition = new Vector3(9.60f, 10.20f, -0.83f);

                    lightingDirector?.ApplyActLighting(5, 0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
                    lightingDirector?.SetCloudRain(1.0f, true);
                    lightingDirector?.SetSunBeam(0f, SunRestPos, Vector3.zero);
                    lightingDirector?.UpdateBridgeLamps(Vector3.zero, false, 1.0f);
                    lightingDirector?.SetFinaleFrozenRainState(false, 0f);
                    lightingDirector?.UpdateClockHands(360f, 0f);

                    if (xiaoman != null)
                    {
                        xiaoman.SnapToPose(new Vector3(-1.50f, 0.03f, -8.08f), true, PuppetMotionState.StandWatch, 0.2f, -10f, "xm_shelter");
                        xiaoman.SetWetShoulder(0.92f);
                        if (sharedUmbrellaPivot != null)
                        {
                            xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, -0.025f));
                            sharedUmbrellaPivot.localScale = new Vector3(1.22f, 0.98f, 1.22f);
                            sharedUmbrellaPivot.localRotation = Quaternion.Euler(26f, 6f, -6f);
                            ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                        }
                        xiaoman.SetUmbrellaDroop(0f);
                    }
                    xiaoxia?.SnapToPose(new Vector3(-0.82f, 0.03f, -7.99f), false, PuppetMotionState.StandWatch, 0.5f, 8f, "xx_tail_wrap");
                    lightingDirector?.SetUmbrellaRimDrops(true, new Vector3(-1.26f, 1.72f, -8.02f));
                    lightingDirector?.SetTailScarfOverlay(true, new Vector3(-1.50f, 0.03f, -8.08f), -10f);
                    break;

                case 6: // Act 5 Finale: 手绘发光太阳 16 骨油纸大伞悬于观众席视角上方 + 悬停玻璃雨丝 + 暖剧场十字树全镇 + 珍珠弯月
                    stageController?.ApplyMode(StageScaleMode.TheatreAudience, false);
                    if (sunProp != null) sunProp.gameObject.SetActive(true);
                    if (cloud1Prop != null) cloud1Prop.StageLocalPosition = new Vector3(-7.60f, 7.20f, -2.80f);
                    if (cloud2Prop != null) cloud2Prop.StageLocalPosition = CloudAllTownPositions[1];
                    if (cloud3Prop != null) cloud3Prop.StageLocalPosition = CloudAllTownPositions[2];
                    if (balloonWestProp != null) balloonWestProp.StageLocalPosition = new Vector3(-9.60f, 10.20f, -0.83f);
                    if (balloonEastProp != null) balloonEastProp.StageLocalPosition = new Vector3(9.60f, 10.20f, -0.83f);
                    if (moonProp != null)
                    {
                        moonProp.StageLocalPosition = new Vector3(-6.20f, 8.35f, -0.50f);
                        moonProp.transform.localScale = Vector3.one * 1.38f;
                    }

                    lightingDirector?.ApplyActLighting(6, 0f, 0f);
                    lightingDirector?.SetDryOneSqmCircleAlpha(0f);
                    lightingDirector?.SetCloudRain(0.85f, true);
                    lightingDirector?.UpdateClockHands(360f, 0f);

                    if (xiaoman != null)
                    {
                        xiaoman.SnapToPose(new Vector3(-1.20f, 0.03f, -7.85f), true, PuppetMotionState.StandWatch, 0.2f, 14f, "xm_shelter");
                        if (sharedUmbrellaPivot != null)
                        {
                            xiaoman.AttachUmbrella(sharedUmbrellaPivot, new Vector3(0.42f, 1.05f, 0.08f));
                            ApplySunInsideMaterialToUmbrella(sharedUmbrellaPivot, true);
                        }
                        xiaoman.SetUmbrellaDroop(0f);
                    }
                    xiaoxia?.SnapToPose(new Vector3(-3.75f, 4.18f, 7.65f), false, PuppetMotionState.StandWatch, 0.3f, -12f, "xx_walk_2");

                    if (umbrella1Prop != null)
                    {
                        umbrella1Prop.SetExternalSwayOverride(true);
                        umbrella1Prop.SetRopeVisible(false);
                        umbrella1Prop.transform.position = new Vector3(0.04f, 2.52f, -6.58f);
                        umbrella1Prop.transform.localRotation = Quaternion.Euler(-30f, -6f, 0f);
                        umbrella1Prop.transform.localScale = Vector3.one * 1.46f;
                        lightingDirector?.EnsureFinaleFrozenRain(umbrella1Prop.transform);
                        lightingDirector?.SetFinaleFrozenRainState(true, 1.0f, true);
                    }
                    break;
            }

            if (stageRoot != null)
            {
                stageController?.UpdatePhotometricLights();
            }
        }
    }
}
