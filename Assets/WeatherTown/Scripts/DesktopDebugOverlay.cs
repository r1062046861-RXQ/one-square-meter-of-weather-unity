using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    public class DesktopDebugOverlay : MonoBehaviour
    {
        public WeatherTownStoryDirector storyDirector;
        public TonightLetterStoryController tonightStory;
        public VRHandGestureRig vrHandRig;
        public WeatherTownVRStageController stageController;
        public DesktopPreviewCamera previewCamera;
        public ProceduralAudioSynth audioSynth;
        public ObserverCharacterController observerController;
        public bool showOverlay = true;

        private GUIStyle _cardStyle;
        private GUIStyle _panelStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _keysStyle;
        private GUIStyle _btnStyle;
        private GUIStyle _btnActiveStyle;
        private GUIStyle _btnDangerStyle;
        private GUIStyle _noticeStyle;
        private GUIStyle _sliderHStyle;
        private GUIStyle _sliderThumbStyle;

        private Texture2D _bgTex;
        private Texture2D _panelTex;
        private Texture2D _pillTex;
        private Texture2D _btnNormalTex;
        private Texture2D _btnHoverTex;
        private Texture2D _btnActiveTex;
        private Texture2D _btnDangerTex;
        private Texture2D _sliderBgTex;
        private Texture2D _sliderThumbTex;
        private Font _cjkFont;

        private Volume _globalVolume;
        private bool _settingsOpen;
        private int _settingsTab;
        private Vector2 _cameraScrollPos;
        private Vector2 _keyScrollPos;
        private Vector2 _lightScrollPos;
        private GameAction? _rebindingAction;
        private bool _skipRebindInputThisFrame;
        private float _quitConfirmTimer;
        private string _noticeMessage = "";
        private float _noticeTimer;

        private string _smokeCapturePath;
        private float _smokeCaptureTimer;
        private bool _smokeCaptured;

        private string _trackCapturePath;
        private string _settingsAudioCapturePath;
        private string _settingsKeysCapturePath;
        private string _freeCamLockCapturePath;
        private string _collisionVerifyPath;
        private string _v30VerifyPath;
        private string _puppetFramePath;
        private string _lightingVerifyPath;
        private string _lightingUiVerifyPath;
        private string _c01CloseVerifyPath;
        private string _s3ClimbVerifyPath;
        private string _beamsVerifyPath;
        private string _physicsVerifyPath;
        private string _ambientLifeVerifyPath;
        private string _ambientCloseVerifyPath;
        private string _ambientT2VerifyPath;
        private string _treeCloseVerifyPath;
        private string _realismCloseVerifyPath;
        private string _heroCloseVerifyPath;
        private string _clockCloseVerifyPath;
        private string _clockCloseT2VerifyPath;
        private string _curtainCloseVerifyPath;
        private string _theatreWideVerifyPath;
        private string _theatreRearVerifyPath;
        private string _theatreCeilingVerifyPath;
        private string _dioramaRoomVerifyPath;
        private string _observer3PVerifyPath;
        private string _observer1PVerifyPath;
        private string _observerTown3PVerifyPath;
        private string _observerTown1PVerifyPath;
        private string _hudSettingsVerifyPath;
        private string _hudHiddenVerifyPath;
        private string _hdrpComparisonOutDir;
        private string _storyActsOutDir;
        private string _livingWorldOutDir;
        private bool _livingWorldStarted;
        private string _handsAndBaseOutDir;
        private bool _handsAndBaseStarted;
        private string _rehearsalVideoOutPath;
        private bool _rehearsalVideoStarted;
        private float _autoTestTimer;
        private bool _trackSetupDone;
        private bool _trackCaptured;
        private bool _audioCaptured;
        private bool _keysCaptured;
        private bool _freeBaselineRecorded;
        private bool _freeLockVerified;
        private bool _collisionTested;
        private bool _v30Verified;
        private bool _puppetSetupDone;
        private bool _puppetCaptured;
        private bool _lightingAuditStarted;
        private bool _lightingUiCaptured;
        private bool _c01CloseStarted;
        private bool _s3ClimbStarted;
        private bool _beamsAuditStarted;
        private bool _physicsAuditStarted;
        private bool _physicsAuditDone;
        private bool _beamsAuditDone;
        private bool _ambientAuditStarted;
        private bool _ambientAuditDone;
        private bool _theatreAuditStarted;
        private bool _theatreAuditDone;
        private bool _observerAuditStarted;
        private bool _observerAuditDone;
        private bool _hudBranchAuditStarted;
        private bool _hdrpComparisonStarted;
        private bool _storyActsStarted;
        private Vector3 _puppetSavedXrPos;
        private float _puppetSavedPitch;
        private float _puppetSavedYaw;
        private Vector3 _freeBaselinePos;
        private Quaternion _freeBaselineRot = Quaternion.identity;

        private void Awake()
        {
            // P0-05 Mobile-VR hygiene: disable PC debug overlay & OnGUI completely on standalone XR headsets (0ms / 0 GC)!
            if (XRSettings.isDeviceActive)
            {
                showOverlay = false;
                enabled = false;
                return;
            }

            if (storyDirector == null) storyDirector = FindFirstObjectByType<WeatherTownStoryDirector>();
            if (tonightStory == null) tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            if (vrHandRig == null) vrHandRig = FindFirstObjectByType<VRHandGestureRig>();
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (previewCamera == null) previewCamera = FindFirstObjectByType<DesktopPreviewCamera>();
            if (audioSynth == null) audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            if (observerController == null) observerController = FindFirstObjectByType<ObserverCharacterController>();
            _globalVolume = FindFirstObjectByType<Volume>();

            WeatherTownUserSettings.EnsureLoaded();
            WeatherTownUserSettings.IsSettingsOpen = false;
            WeatherTownUserSettings.IsRebinding = false;

            if (!Application.isEditor)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 120;
                bool hasCliRes = false;
                string[] rawArgs = Environment.GetCommandLineArgs();
                for (int ri = 0; ri < rawArgs.Length; ri++)
                {
                    if (string.Equals(rawArgs[ri], "-screen-width", StringComparison.OrdinalIgnoreCase))
                    {
                        hasCliRes = true;
                        break;
                    }
                }
                if (!hasCliRes && (Screen.width < 1920 || Screen.height < 1080))
                {
                    Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
                }
            }

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-captureSmokeFrame" && !string.IsNullOrEmpty(args[i + 1]))
                    _smokeCapturePath = args[i + 1];
                else if (args[i] == "-captureTrackFrame" && !string.IsNullOrEmpty(args[i + 1]))
                    _trackCapturePath = args[i + 1];
                else if (args[i] == "-captureSettingsAudio" && !string.IsNullOrEmpty(args[i + 1]))
                    _settingsAudioCapturePath = args[i + 1];
                else if (args[i] == "-captureSettingsKeys" && !string.IsNullOrEmpty(args[i + 1]))
                    _settingsKeysCapturePath = args[i + 1];
                else if (args[i] == "-verifyFreeCamLock" && !string.IsNullOrEmpty(args[i + 1]))
                    _freeCamLockCapturePath = args[i + 1];
                else if (args[i] == "-verifyCollision" && !string.IsNullOrEmpty(args[i + 1]))
                    _collisionVerifyPath = args[i + 1];
                else if (args[i] == "-verifyV30" && !string.IsNullOrEmpty(args[i + 1]))
                    _v30VerifyPath = args[i + 1];
                else if (args[i] == "-verifyPuppetFrame" && !string.IsNullOrEmpty(args[i + 1]))
                    _puppetFramePath = args[i + 1];
                else if (args[i] == "-verifyLighting" && !string.IsNullOrEmpty(args[i + 1]))
                    _lightingVerifyPath = args[i + 1];
                else if (args[i] == "-verifyLightingUi" && !string.IsNullOrEmpty(args[i + 1]))
                    _lightingUiVerifyPath = args[i + 1];
                else if (args[i] == "-verifyC01Close" && !string.IsNullOrEmpty(args[i + 1]))
                    _c01CloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyS3Climb" && !string.IsNullOrEmpty(args[i + 1]))
                    _s3ClimbVerifyPath = args[i + 1];
                else if (args[i] == "-verifyBeams" && !string.IsNullOrEmpty(args[i + 1]))
                    _beamsVerifyPath = args[i + 1];
                else if (args[i] == "-verifyPhysics" && !string.IsNullOrEmpty(args[i + 1]))
                    _physicsVerifyPath = args[i + 1];
                else if (args[i] == "-verifyAmbientLife" && !string.IsNullOrEmpty(args[i + 1]))
                    _ambientLifeVerifyPath = args[i + 1];
                else if (args[i] == "-verifyAmbientClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _ambientCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyAmbientT2" && !string.IsNullOrEmpty(args[i + 1]))
                    _ambientT2VerifyPath = args[i + 1];
                else if (args[i] == "-verifyTreeClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _treeCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyRealismClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _realismCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyHeroClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _heroCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyClockClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _clockCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyClockCloseT2" && !string.IsNullOrEmpty(args[i + 1]))
                    _clockCloseT2VerifyPath = args[i + 1];
                else if (args[i] == "-verifyCurtainClose" && !string.IsNullOrEmpty(args[i + 1]))
                    _curtainCloseVerifyPath = args[i + 1];
                else if (args[i] == "-verifyTheatreWide" && !string.IsNullOrEmpty(args[i + 1]))
                    _theatreWideVerifyPath = args[i + 1];
                else if (args[i] == "-verifyTheatreRear" && !string.IsNullOrEmpty(args[i + 1]))
                    _theatreRearVerifyPath = args[i + 1];
                else if (args[i] == "-verifyTheatreCeiling" && !string.IsNullOrEmpty(args[i + 1]))
                    _theatreCeilingVerifyPath = args[i + 1];
                else if (args[i] == "-verifyDioramaRoom" && !string.IsNullOrEmpty(args[i + 1]))
                    _dioramaRoomVerifyPath = args[i + 1];
                else if (args[i] == "-verifyObserver3P" && !string.IsNullOrEmpty(args[i + 1]))
                    _observer3PVerifyPath = args[i + 1];
                else if (args[i] == "-verifyObserver1P" && !string.IsNullOrEmpty(args[i + 1]))
                    _observer1PVerifyPath = args[i + 1];
                else if (args[i] == "-verifyObserverTown3P" && !string.IsNullOrEmpty(args[i + 1]))
                    _observerTown3PVerifyPath = args[i + 1];
                else if (args[i] == "-verifyObserverTown1P" && !string.IsNullOrEmpty(args[i + 1]))
                    _observerTown1PVerifyPath = args[i + 1];
                else if (args[i] == "-verifyHudSettings" && !string.IsNullOrEmpty(args[i + 1]))
                    _hudSettingsVerifyPath = args[i + 1];
                else if (args[i] == "-verifyHudHidden" && !string.IsNullOrEmpty(args[i + 1]))
                    _hudHiddenVerifyPath = args[i + 1];
                else if (args[i] == "-verifyHdrpComparison" && !string.IsNullOrEmpty(args[i + 1]))
                    _hdrpComparisonOutDir = args[i + 1];
                else if (args[i] == "-verifyStoryActs" && !string.IsNullOrEmpty(args[i + 1]))
                    _storyActsOutDir = args[i + 1];
                else if (args[i] == "-verifyLivingWorld" && !string.IsNullOrEmpty(args[i + 1]))
                    _livingWorldOutDir = args[i + 1];
                else if (args[i] == "-verifyHandsAndBase" && !string.IsNullOrEmpty(args[i + 1]))
                    _handsAndBaseOutDir = args[i + 1];
                else if (args[i] == "-recordRehearsalVideo" && !string.IsNullOrEmpty(args[i + 1]))
                    _rehearsalVideoOutPath = args[i + 1];
            }
        }

        private void OnDisable()
        {
            WeatherTownUserSettings.IsSettingsOpen = false;
            WeatherTownUserSettings.IsRebinding = false;
        }

        private void SetSettingsOpen(bool open)
        {
            // Settings Center permanently removed; keep tuned state locked.
            _settingsOpen = false;
            WeatherTownUserSettings.IsSettingsOpen = false;
            WeatherTownUserSettings.IsRebinding = false;
            _rebindingAction = null;
        }

        private void SetNotice(string msg, float duration = 2.8f)
        {
            _noticeMessage = msg;
            _noticeTimer = duration;
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive) return;

            if (previewCamera == null) previewCamera = FindFirstObjectByType<DesktopPreviewCamera>();
            if (audioSynth == null) audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            float udt = Time.unscaledDeltaTime;
            if (_noticeTimer > 0f) _noticeTimer = Mathf.Max(0f, _noticeTimer - udt);
            if (_quitConfirmTimer > 0f) _quitConfirmTimer = Mathf.Max(0f, _quitConfirmTimer - udt);

            HandleCliVerificationCaptures(udt);

            var kb = Keyboard.current;
            if (kb == null) return;

            if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleTopLeftHudVisibility))
            {
                WeatherTownUserSettings.HideTopLeftHud = !WeatherTownUserSettings.HideTopLeftHud;
            }
        }

        private void HandleCliVerificationCaptures(float udt)
        {
            if (!string.IsNullOrEmpty(_smokeCapturePath) && !_smokeCaptured)
            {
                _smokeCaptureTimer += udt;
                if (_smokeCaptureTimer >= 8.0f)
                {
                    _smokeCaptured = true;
                    StartCoroutine(CaptureEndOfFramePng(_smokeCapturePath, "SmokeFrameCapture", _smokeCaptureTimer));
                }
            }

            bool hasV27Tests = !string.IsNullOrEmpty(_trackCapturePath) ||
                               !string.IsNullOrEmpty(_settingsAudioCapturePath) ||
                               !string.IsNullOrEmpty(_settingsKeysCapturePath) ||
                               !string.IsNullOrEmpty(_freeCamLockCapturePath) ||
                               !string.IsNullOrEmpty(_collisionVerifyPath) ||
                               !string.IsNullOrEmpty(_v30VerifyPath) ||
                               !string.IsNullOrEmpty(_puppetFramePath) ||
                               !string.IsNullOrEmpty(_lightingVerifyPath) ||
                               !string.IsNullOrEmpty(_lightingUiVerifyPath) ||
                               !string.IsNullOrEmpty(_c01CloseVerifyPath) ||
                               !string.IsNullOrEmpty(_s3ClimbVerifyPath) ||
                               !string.IsNullOrEmpty(_beamsVerifyPath) ||
                               !string.IsNullOrEmpty(_physicsVerifyPath) ||
                               !string.IsNullOrEmpty(_ambientLifeVerifyPath) ||
                               !string.IsNullOrEmpty(_heroCloseVerifyPath) ||
                               !string.IsNullOrEmpty(_clockCloseVerifyPath) ||
                               !string.IsNullOrEmpty(_curtainCloseVerifyPath) ||
                               !string.IsNullOrEmpty(_theatreWideVerifyPath) ||
                               !string.IsNullOrEmpty(_theatreRearVerifyPath) ||
                               !string.IsNullOrEmpty(_theatreCeilingVerifyPath) ||
                               !string.IsNullOrEmpty(_dioramaRoomVerifyPath) ||
                               !string.IsNullOrEmpty(_observer3PVerifyPath) ||
                               !string.IsNullOrEmpty(_observer1PVerifyPath) ||
                               !string.IsNullOrEmpty(_observerTown3PVerifyPath) ||
                               !string.IsNullOrEmpty(_observerTown1PVerifyPath) ||
                               !string.IsNullOrEmpty(_hudSettingsVerifyPath) ||
                               !string.IsNullOrEmpty(_hudHiddenVerifyPath) ||
                               !string.IsNullOrEmpty(_hdrpComparisonOutDir) ||
                               !string.IsNullOrEmpty(_storyActsOutDir) ||
                               !string.IsNullOrEmpty(_livingWorldOutDir) ||
                               !string.IsNullOrEmpty(_handsAndBaseOutDir) ||
                               !string.IsNullOrEmpty(_rehearsalVideoOutPath);
            if (!hasV27Tests) return;

            _autoTestTimer += udt;

            if (!string.IsNullOrEmpty(_collisionVerifyPath) && !_collisionTested && _autoTestTimer >= 2.6f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _collisionTested = true;
                SetSettingsOpen(false);
                var savedVmCol = WeatherTownUserSettings.ViewMode;
                observerController?.SetAuditHidden(true);
                WeatherTownUserSettings.EnableCameraCollision = true;
                previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);

                Transform sr = stageController.stageRoot;
                Transform xr = previewCamera.xrOriginRoot;
                Transform camT = Camera.main.transform;
                Vector3 savedXrPos = xr.position;
                var savedPy = previewCamera.GetPitchYaw();

                int validColliders = 0;
                foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                {
                    if (c != null && c.enabled && !c.isTrigger && c.GetComponentInParent<WeatherPropInteractable>() == null && (xr == null || !c.transform.IsChildOf(xr)))
                        validColliders++;
                }
                Debug.Log($"[ColliderAudit] activeStaticColliders={validColliders}");

                Vector3 camOffset = camT.position - xr.position;

                // 1. Floor impact check
                Vector3 fStartW = sr.TransformPoint(new Vector3(-1.0f, 3.2f, -7.2f));
                xr.position = fStartW - camOffset;
                bool hitFloor = previewCamera.MoveFreeCameraWithCollision(sr.TransformVector(new Vector3(0f, -6.0f, 0f)));
                string fHitName = previewCamera.LastHitColliderName;
                Vector3 fEndL = sr.InverseTransformPoint(camT.position);
                float floorDrop = 3.2f - fEndL.y;
                bool floorBlocked = hitFloor && floorDrop > 1.5f && fEndL.y > 0.1f && fEndL.y < 1.2f;

                // 2. Room boundary impact check
                xr.position = new Vector3(0f, 1.8f, -12.0f) - camOffset;
                bool hitBound = previewCamera.MoveFreeCameraWithCollision(new Vector3(0f, 0f, -5.0f));
                string bHitName = previewCamera.LastHitColliderName;
                float boundEndZ = camT.position.z;
                bool boundaryBlocked = hitBound && boundEndZ < -12.8f && boundEndZ >= -13.6f;

                // 3. Building wall direct ramming check (stop right in front of B04 illuminated stall facade)
                Vector3 wStartW = sr.TransformPoint(new Vector3(0.5f, 1.35f, -9.0f));
                Vector3 wLookW = sr.TransformPoint(new Vector3(0.5f, 1.35f, -4.5f));
                xr.position = wStartW - camOffset;
                previewCamera.LookAtWorldPoint(wLookW);
                bool hitWall = previewCamera.MoveFreeCameraWithCollision(sr.TransformVector(new Vector3(0f, 0f, 6.0f)));
                string wHitName = previewCamera.LastHitColliderName;
                Vector3 wEndL = sr.InverseTransformPoint(camT.position);
                float wallAdvance = wEndL.z - (-9.0f);
                bool wallBlocked = hitWall && wallAdvance > 1.2f && wEndL.z < -4.2f;

                bool pass = validColliders >= 25 && floorBlocked && wallBlocked && boundaryBlocked;
                Debug.Log($"[CollisionAudit] PASS={pass} colliders={validColliders} floor={floorBlocked}(endY={fEndL.y:F2},drop={floorDrop:F2},hit={fHitName}) wall={wallBlocked}(endZ={wEndL.z:F2},adv={wallAdvance:F2},hit={wHitName}) bound={boundaryBlocked}(endZ={boundEndZ:F2},hit={bHitName})");

                StartCoroutine(CaptureEndOfFramePng(_collisionVerifyPath, "CollisionCapture", _autoTestTimer, () =>
                {
                    xr.position = savedXrPos;
                    previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
                    previewCamera.SetViewMode(savedVmCol, true);
                    observerController?.SetAuditHidden(false);
                }));
            }

            if (!string.IsNullOrEmpty(_v30VerifyPath) && !_v30Verified && _autoTestTimer >= 3.4f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _v30Verified = true;
                SetSettingsOpen(false);
                var savedVmV30 = WeatherTownUserSettings.ViewMode;
                observerController?.SetAuditHidden(true);
                WeatherTownUserSettings.EnableCameraCollision = true;
                previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);

                Transform sr = stageController.stageRoot;
                Transform xr = previewCamera.xrOriginRoot;
                Transform camT = Camera.main.transform;
                Vector3 savedXrPos = xr.position;
                var savedPy = previewCamera.GetPitchYaw();

                Vector3 p0 = camT.position;
                previewCamera.DollyFreeCamera(0.25f);
                float dollyIn = Vector3.Distance(p0, camT.position);

                xr.position = savedXrPos;
                Vector3 p1 = camT.position;
                previewCamera.DollyFreeCamera(-0.25f);
                float dollyOut = Vector3.Distance(p1, camT.position);

                xr.position = savedXrPos;
                Vector3 p2 = camT.position;
                previewCamera.ElevateFreeCamera(0.22f);
                float ascend = Vector3.Distance(p2, camT.position);

                xr.position = savedXrPos;
                Vector3 p3 = camT.position;
                previewCamera.ElevateFreeCamera(-0.22f);
                float descend = Vector3.Distance(p3, camT.position);

                xr.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);

                bool camPass = dollyIn > 0.10f && dollyOut > 0.10f && ascend > 0.10f && descend > 0.10f;
                Debug.Log($"[FreeCamControlAudit] PASS={camPass} dollyIn={dollyIn:F3} dollyOut={dollyOut:F3} ascend={ascend:F3} descend={descend:F3}");

                if (!storyDirector.storyModeEnabled)
                {
                    LogStorySandboxAudit();
                    StartCoroutine(CaptureEndOfFramePng(_v30VerifyPath, "V30HudCapture", _autoTestTimer, () =>
                    {
                        previewCamera.SetViewMode(savedVmV30, true);
                        observerController?.SetAuditHidden(false);
                    }));
                }
                else
                {
                    Physics.SyncTransforms();
                float act1XmY = storyDirector.xiaoman != null ? storyDirector.xiaoman.StageLocalPos.y : -1f;
                bool act1XmOk = act1XmY >= 0.38f && act1XmY <= 0.52f;

                var routes = storyDirector.GetAuditRoutes();
                int totalSamples = 0;
                int groundMiss = 0;
                int bldgClips = 0;
                int buriedCount = 0;
                int stairSideClips = 0;
                float maxYGap = 0f;
                float scaleY = Mathf.Max(0.01f, sr.lossyScale.y);
                float capRad = 0.22f * scaleY;

                for (int ri = 0; ri < routes.Length; ri++)
                {
                    var r = routes[ri];
                    if (r.pts == null || r.pts.Length < 2) continue;
                    for (int si = 0; si < r.pts.Length - 1; si++)
                    {
                        Vector3 a = r.pts[si];
                        Vector3 b = r.pts[si + 1];
                        bool isFlatSeg = Mathf.Abs(b.y - a.y) < 0.08f;
                        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.25f));
                        for (int k = 0; k <= steps; k++)
                        {
                            totalSamples++;
                            Vector3 lp = Vector3.Lerp(a, b, k / (float)steps);
                            if (!PaperPuppetActor.TrySampleWalkableGroundY(sr, lp, out float gy))
                            {
                                groundMiss++;
                                Debug.LogWarning($"[PuppetRouteMiss] route={r.name} lp=({lp.x:F2},{lp.y:F2},{lp.z:F2})");
                                continue;
                            }
                            maxYGap = Mathf.Max(maxYGap, Mathf.Abs(gy - lp.y));

                            // Check overhead stair/terrace burial
                            Vector3 upOrigin = sr.TransformPoint(new Vector3(lp.x, gy + 1.55f, lp.z));
                            RaycastHit[] buryHits = Physics.RaycastAll(upOrigin, Vector3.down, 1.41f * scaleY, ~0, QueryTriggerInteraction.Ignore);
                            for (int bhi = 0; bhi < buryHits.Length; bhi++)
                            {
                                var bh = buryHits[bhi];
                                if (bh.normal.y > 0.45f && PaperPuppetActor.IsWalkableGroundCollider(bh.collider))
                                {
                                    float bhy = sr.InverseTransformPoint(bh.point).y;
                                    if (bhy > gy + 0.14f && bhy < gy + 1.45f)
                                    {
                                        buriedCount++;
                                        Debug.LogWarning($"[PuppetRouteBuried] route={r.name} lp=({lp.x:F2},{gy:F2},{lp.z:F2}) overheadY={bhy:F2} col={bh.collider.name}");
                                        break;
                                    }
                                }
                            }

                            Vector3 c0 = sr.TransformPoint(new Vector3(lp.x, gy + 0.38f, lp.z));
                            Vector3 c1 = sr.TransformPoint(new Vector3(lp.x, gy + 1.38f, lp.z));
                            Collider[] hits = Physics.OverlapCapsule(c0, c1, capRad, ~0, QueryTriggerInteraction.Ignore);
                            bool allowStairTouch = !isFlatSeg || (si == 0 || k <= 1 || k >= steps - 1);
                            for (int hi = 0; hi < hits.Length; hi++)
                            {
                                if (IsBuildingBarrierCollider(hits[hi]))
                                {
                                    bldgClips++;
                                    Debug.LogWarning($"[PuppetRouteClip] route={r.name} pt=({lp.x:F2},{gy:F2},{lp.z:F2}) collider={hits[hi].name}");
                                    break;
                                }
                            }
                            if (!allowStairTouch)
                            {
                                Collider[] stHits = Physics.OverlapCapsule(c0, c1, 0.14f * scaleY, ~0, QueryTriggerInteraction.Ignore);
                                for (int hi = 0; hi < stHits.Length; hi++)
                                {
                                    if (stHits[hi].name.StartsWith("07_Town_Upper_Routes", StringComparison.Ordinal))
                                    {
                                        stairSideClips++;
                                        Debug.LogWarning($"[PuppetRouteStairClip] route={r.name} pt=({lp.x:F2},{gy:F2},{lp.z:F2}) collider={stHits[hi].name}");
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }

                    bool routePass = act1XmOk && groundMiss == 0 && bldgClips == 0 && buriedCount == 0 && stairSideClips == 0 && maxYGap <= 0.50f;
                    Debug.Log($"[PuppetRouteAudit] PASS={routePass} routes={routes.Length} samples={totalSamples} bldgClips={bldgClips} buried={buriedCount} stairClips={stairSideClips} groundMiss={groundMiss} maxYGap={maxYGap:F3} act1XmY={act1XmY:F3}");

                    StartCoroutine(CaptureEndOfFramePng(_v30VerifyPath, "V30HudCapture", _autoTestTimer));
                }
            }

            if (!string.IsNullOrEmpty(_puppetFramePath) && storyDirector != null && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                if (!_puppetSetupDone && _autoTestTimer >= 4.4f)
                {
                    _puppetSetupDone = true;
                    SetSettingsOpen(false);
                    previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
                    _puppetSavedXrPos = previewCamera.xrOriginRoot.position;
                    var py = previewCamera.GetPitchYaw();
                    _puppetSavedPitch = py.pitch;
                    _puppetSavedYaw = py.yaw;

                    storyDirector.BeginAct(StoryAct.Act2_BorrowSun, true);
                    Transform sr = stageController.stageRoot;
                    Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                    previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-3.8f, 2.3f, -10.8f)) - camOffset;
                    previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-1.4f, 0.7f, -6.6f)));
                }
                if (!_puppetCaptured && _autoTestTimer >= 5.3f)
                {
                    _puppetCaptured = true;
                    StartCoroutine(CaptureEndOfFramePng(_puppetFramePath, "PuppetStreetCapture", _autoTestTimer, () =>
                    {
                        previewCamera.xrOriginRoot.position = _puppetSavedXrPos;
                        previewCamera.SetPitchYaw(_puppetSavedPitch, _puppetSavedYaw);
                        storyDirector.BeginAct(StoryAct.Act1_Opening, true);
                    }));
                }
            }

            if (!string.IsNullOrEmpty(_freeCamLockCapturePath))
            {
                if (!_freeBaselineRecorded && _autoTestTimer >= 1.2f && Camera.main != null)
                {
                    _freeBaselineRecorded = true;
                    _freeBaselinePos = Camera.main.transform.position;
                    _freeBaselineRot = Camera.main.transform.rotation;
                }
                if (!_freeLockVerified && _autoTestTimer >= 7.5f && Camera.main != null)
                {
                    _freeLockVerified = true;
                    float posDelta = Vector3.Distance(_freeBaselinePos, Camera.main.transform.position);
                    float rotDelta = Quaternion.Angle(_freeBaselineRot, Camera.main.transform.rotation);
                    bool pass = WeatherTownUserSettings.ViewMode == CameraViewMode.FreeRoam &&
                                posDelta < 0.0005f && rotDelta < 0.01f;
                    Debug.Log($"[FreeCamLockAudit] PASS={pass} viewMode={WeatherTownUserSettings.ViewMode} posDelta={posDelta:F4} rotDelta={rotDelta:F4}");
                    StartCoroutine(CaptureEndOfFramePng(_freeCamLockCapturePath, "FreeCamLockCapture", _autoTestTimer));
                }
            }

            if (!string.IsNullOrEmpty(_trackCapturePath))
            {
                if (!_trackSetupDone && _autoTestTimer >= 3.2f)
                {
                    _trackSetupDone = true;
                    SetSettingsOpen(false);
                    if (previewCamera != null)
                    {
                        previewCamera.SetTrackStyle(CameraTrackStyle.FullTownLoop);
                        previewCamera.TrackProgress = 0.28f;
                        WeatherTownUserSettings.TrackPlaying = true;
                        previewCamera.SetViewMode(CameraViewMode.TrackOrbit, immediate: true);
                    }
                }
                if (!_trackCaptured && _autoTestTimer >= 4.2f)
                {
                    _trackCaptured = true;
                    StartCoroutine(CaptureEndOfFramePng(_trackCapturePath, "TrackFrameCapture", _autoTestTimer));
                }
            }

            if (!string.IsNullOrEmpty(_settingsAudioCapturePath) && !_audioCaptured && _autoTestTimer >= 6.0f)
            {
                _audioCaptured = true;
                SetSettingsOpen(true);
                _settingsTab = 1;
                WeatherTownUserSettings.MasterVolume = 0.75f;
                WeatherTownUserSettings.ApplyMasterAudio();
                Debug.Log($"[SettingsAudit] master={WeatherTownUserSettings.MasterVolume:F2} music={WeatherTownUserSettings.MusicVolume:F2} ambience={WeatherTownUserSettings.AmbienceVolume:F2} sfx={WeatherTownUserSettings.SfxVolume:F2} muted={WeatherTownUserSettings.Muted}");
                WeatherTownUserSettings.MasterVolume = 0.85f;
                WeatherTownUserSettings.ApplyMasterAudio();
                StartCoroutine(CaptureEndOfFramePng(_settingsAudioCapturePath, "SettingsAudioCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_settingsKeysCapturePath) && !_keysCaptured && _autoTestTimer >= 7.8f)
            {
                _keysCaptured = true;
                SetSettingsOpen(true);
                _settingsTab = 2;

                Key origHudKey = WeatherTownUserSettings.GetKey(GameAction.ToggleHud);
                Key origCamKey = WeatherTownUserSettings.GetKey(GameAction.ToggleCameraMode);
                WeatherTownUserSettings.SetKey(GameAction.ToggleHud, origCamKey, out var swapped);
                bool swapOk = swapped.HasValue && swapped.Value == GameAction.ToggleCameraMode &&
                              WeatherTownUserSettings.GetKey(GameAction.ToggleHud) == origCamKey &&
                              WeatherTownUserSettings.GetKey(GameAction.ToggleCameraMode) == origHudKey;
                WeatherTownUserSettings.ResetAll();
                SetNotice("已完成双视角与自定义按键核验");
                Debug.Log($"[KeybindAudit] PASS={(swapOk ? "True" : "False")} swapDetected={(swapped.HasValue ? swapped.Value.ToString() : "None")}");
                StartCoroutine(CaptureEndOfFramePng(_settingsKeysCapturePath, "SettingsKeysCapture", _autoTestTimer, () =>
                {
                    SetSettingsOpen(false);
                    WeatherTownUserSettings.ResetAll();
                }));
            }

            if (!string.IsNullOrEmpty(_lightingVerifyPath) && !_lightingAuditStarted && _autoTestTimer >= 5.2f)
            {
                _lightingAuditStarted = true;
                StartCoroutine(RunLightingContrastAuditCoroutine(_lightingVerifyPath, _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_c01CloseVerifyPath) && !_c01CloseStarted && _autoTestTimer >= 6.0f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _c01CloseStarted = true;
                StartCoroutine(RunC01CloseCaptureCoroutine(_c01CloseVerifyPath, _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_s3ClimbVerifyPath) && !_s3ClimbStarted && _autoTestTimer >= 6.6f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _s3ClimbStarted = true;
                StartCoroutine(RunS3ClimbAuditCoroutine(_s3ClimbVerifyPath, _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_beamsVerifyPath) && !_beamsAuditStarted && _autoTestTimer >= 7.8f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _beamsAuditStarted = true;
                StartCoroutine(RunBeamsAuditCoroutine(_beamsVerifyPath, _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_physicsVerifyPath) && !_physicsAuditStarted && _autoTestTimer >= 8.6f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _physicsAuditStarted = true;
                StartCoroutine(RunPhysicsRopeAuditCoroutine(_physicsVerifyPath, _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_ambientLifeVerifyPath) && !_ambientAuditStarted && _autoTestTimer >= 10.6f && previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                bool waitingBeams = !string.IsNullOrEmpty(_beamsVerifyPath) && !_beamsAuditDone;
                bool waitingPhys = !string.IsNullOrEmpty(_physicsVerifyPath) && !_physicsAuditDone;
                if (!waitingBeams && !waitingPhys)
                {
                    _ambientAuditStarted = true;
                    StartCoroutine(RunAmbientLifeAuditCoroutine(_ambientLifeVerifyPath, _ambientT2VerifyPath, _ambientCloseVerifyPath, _autoTestTimer));
                }
            }

            bool waitingAmbient = !string.IsNullOrEmpty(_ambientLifeVerifyPath) && !_ambientAuditDone;
            bool hasTheatreTests = !string.IsNullOrEmpty(_curtainCloseVerifyPath) ||
                                   !string.IsNullOrEmpty(_theatreWideVerifyPath) ||
                                   !string.IsNullOrEmpty(_theatreRearVerifyPath) ||
                                   !string.IsNullOrEmpty(_theatreCeilingVerifyPath) ||
                                   !string.IsNullOrEmpty(_dioramaRoomVerifyPath);
            if (hasTheatreTests && !_theatreAuditStarted && !waitingAmbient && _autoTestTimer >= 11.2f &&
                previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _theatreAuditStarted = true;
                StartCoroutine(RunV40TheatreAuditCoroutine());
            }

            bool waitingTheatre = hasTheatreTests && !_theatreAuditDone;
            bool hasObserverTests = !string.IsNullOrEmpty(_observer3PVerifyPath) ||
                                    !string.IsNullOrEmpty(_observer1PVerifyPath) ||
                                    !string.IsNullOrEmpty(_observerTown3PVerifyPath) ||
                                    !string.IsNullOrEmpty(_observerTown1PVerifyPath);
            if (hasObserverTests && !_observerAuditStarted && !waitingAmbient && !waitingTheatre && _autoTestTimer >= 11.6f &&
                previewCamera != null && storyDirector != null && stageController != null && stageController.stageRoot != null && observerController != null && Camera.main != null)
            {
                _observerAuditStarted = true;
                StartCoroutine(RunV41ObserverAuditCoroutine());
            }

            bool waitingObserver = hasObserverTests && !_observerAuditDone;
            if (!string.IsNullOrEmpty(_lightingUiVerifyPath) && !_lightingUiCaptured && _autoTestTimer >= 13.0f && !waitingAmbient && !waitingTheatre && !waitingObserver)
            {
                _lightingUiCaptured = true;
                WeatherTownUserSettings.ResetLighting(saveNow: false);
                _settingsTab = 3;
                SetSettingsOpen(true);
                SetNotice("当前为统一剧场打光：可按需微调外围明暗、主光角度、色温与阴影反差");
                StartCoroutine(CaptureEndOfFramePng(_lightingUiVerifyPath, "LightingUiCapture", _autoTestTimer, () =>
                {
                    SetSettingsOpen(false);
                }));
            }

            bool hasHudBranchTests = !string.IsNullOrEmpty(_hudSettingsVerifyPath) || !string.IsNullOrEmpty(_hudHiddenVerifyPath);
            if (hasHudBranchTests && !_hudBranchAuditStarted && !waitingAmbient && !waitingTheatre && !waitingObserver && _autoTestTimer >= 2.2f)
            {
                _hudBranchAuditStarted = true;
                StartCoroutine(RunV41BranchHudAuditCoroutine());
            }

            if (!string.IsNullOrEmpty(_hdrpComparisonOutDir) && !_hdrpComparisonStarted &&
                _autoTestTimer >= 2.5f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _hdrpComparisonStarted = true;
                StartCoroutine(RunV41HdrpComparisonAuditCoroutine(_hdrpComparisonOutDir));
            }

            if (!string.IsNullOrEmpty(_storyActsOutDir) && !_storyActsStarted &&
                _autoTestTimer >= 2.5f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _storyActsStarted = true;
                StartCoroutine(RunStoryActsAuditCoroutine(_storyActsOutDir));
            }

            if (!string.IsNullOrEmpty(_livingWorldOutDir) && !_livingWorldStarted &&
                _autoTestTimer >= 2.5f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _livingWorldStarted = true;
                StartCoroutine(RunLivingWorldAuditCoroutine(_livingWorldOutDir));
            }

            if (!string.IsNullOrEmpty(_handsAndBaseOutDir) && !_handsAndBaseStarted &&
                _autoTestTimer >= 2.2f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _handsAndBaseStarted = true;
                StartCoroutine(RunHandsAndBaseAuditCoroutine(_handsAndBaseOutDir));
            }

            if (!string.IsNullOrEmpty(_rehearsalVideoOutPath) && !_rehearsalVideoStarted &&
                _autoTestTimer >= 2.5f && previewCamera != null && stageController != null && stageController.stageRoot != null && Camera.main != null)
            {
                _rehearsalVideoStarted = true;
                StartCoroutine(RunRehearsalVideoCoroutine(_rehearsalVideoOutPath));
            }
        }

        private IEnumerator RunHandsAndBaseAuditCoroutine(string outDir)
        {
            Directory.CreateDirectory(outDir);
            SetSettingsOpen(false);
            WeatherTownUserSettings.HideTopLeftHud = true;
            showOverlay = false;
            tonightStory?.StopStoryReturnToSandbox();
            observerController?.SetAuditHidden(true);
            vrHandRig?.SetAuditForceHidden(true);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);

            Transform sr = stageController.stageRoot;
            Camera cam = Camera.main;
            Vector3 camOff = cam.transform.position - previewCamera.xrOriginRoot.position;

            // Shot 1: Wide 3/4 view showing entire miniature theatre seated solidly on its sculpted walnut-brass pedestal in gouache starry void
            previewCamera.xrOriginRoot.position = new Vector3(-0.62f, 0.36f, -2.55f) - camOff;
            previewCamera.LookAtWorldPoint(new Vector3(0f, 0.14f, 0f));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "01_pedestal_and_gouache_sky_wide.png"));
            yield return new WaitForEndOfFrame();

            // Shot 2: Low-angle architectural view of the curved walnut pedestal, antique brass bands, corbels, fluted drum & floor plinth
            previewCamera.xrOriginRoot.position = new Vector3(0.78f, -0.18f, -1.75f) - camOff;
            previewCamera.LookAtWorldPoint(new Vector3(0f, -0.22f, -0.05f));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "02_pedestal_base_closeup.png"));
            yield return new WaitForEndOfFrame();

            // Shot 3: First-person Quest 3 ergonomics preview of BOTH Left & Right Sculpted Origami Paper-Craft Hands!
            previewCamera.xrOriginRoot.position = new Vector3(0f, 0.48f, -1.68f) - camOff;
            previewCamera.LookAtWorldPoint(new Vector3(0f, 0.34f, 0f));
            yield return new WaitForEndOfFrame();

            var handPreviewRoot = new GameObject("Audit_OrigamiHandsPreview");
            var leftGo = new GameObject("Audit_LeftOrigamiHand");
            leftGo.transform.SetParent(handPreviewRoot.transform, false);
            var lh = leftGo.AddComponent<VRPhysicsHand>();
            lh.Initialize(isLeft: true, sr, vrHandRig, enablePhysicsColliders: false);

            var rightGo = new GameObject("Audit_RightOrigamiHand");
            rightGo.transform.SetParent(handPreviewRoot.transform, false);
            var rh = rightGo.AddComponent<VRPhysicsHand>();
            rh.Initialize(isLeft: false, sr, vrHandRig, enablePhysicsColliders: false);

            // Place true 1:1 adult-scale rigged hands in natural Quest 3 VR viewing pose in front of HMD (left open palm, right poised index-point!)
            Transform ct = cam.transform;
            Vector3 lPos = ct.position + ct.forward * 0.50f - ct.right * 0.19f - ct.up * 0.10f;
            Quaternion lRot = Quaternion.LookRotation((ct.forward + ct.right * 0.22f - ct.up * 0.14f).normalized, ct.up) * Quaternion.Euler(6f, 0f, 48f);
            lh.UpdatePoseAndPhysics(lPos, lRot, triggerVal: 0.02f, gripVal: 0.04f, thumbTouch: 0.05f, dt: 1f, runPhysics: false);

            Vector3 rPos = ct.position + ct.forward * 0.49f + ct.right * 0.19f - ct.up * 0.09f;
            Quaternion rRot = Quaternion.LookRotation((ct.forward - ct.right * 0.20f - ct.up * 0.12f).normalized, ct.up) * Quaternion.Euler(6f, 0f, -48f);
            rh.UpdatePoseAndPhysics(rPos, rRot, triggerVal: 0.04f, gripVal: 0.88f, thumbTouch: 0.65f, dt: 1f, runPhysics: false);

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "03_origami_hands_vr_pov.png"));
            yield return new WaitForEndOfFrame();

            // Shot 4: Close-up 4-pose finger-clipping audit (Left = Trigger Pinch trig=0.92 grip=0.0; Right = Full Grab Fist trig=0.92 grip=0.92!)
            Vector3 lShow = ct.position + ct.forward * 0.44f - ct.right * 0.13f - ct.up * 0.04f;
            Quaternion lShowRot = Quaternion.LookRotation((-ct.forward + ct.right * 0.55f + ct.up * 0.35f).normalized, ct.up) * Quaternion.Euler(-22f, 0f, 18f);
            lh.UpdatePoseAndPhysics(lShow, lShowRot, triggerVal: 0.92f, gripVal: 0.0f, thumbTouch: 0.8f, dt: 1f, runPhysics: false);

            Vector3 rShow = ct.position + ct.forward * 0.44f + ct.right * 0.13f - ct.up * 0.04f;
            Quaternion rShowRot = Quaternion.LookRotation((ct.forward - ct.right * 0.45f - ct.up * 0.35f).normalized, ct.up) * Quaternion.Euler(14f, 0f, -20f);
            rh.UpdatePoseAndPhysics(rShow, rShowRot, triggerVal: 0.92f, gripVal: 0.92f, thumbTouch: 0.85f, dt: 1f, runPhysics: false);

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "04_origami_hands_closeup.png"));
            yield return new WaitForEndOfFrame();

            Destroy(handPreviewRoot);

            // Shot 5: Exact seated-VR top-down close-up of the recessed walnut cornice, flush brass rail, 3 tassels (center pulled 65% to verify zero detachment!) & brass handwheel
            var frontConsole = FindFirstObjectByType<StageFrontConsoleController>();
            if (frontConsole != null)
            {
                frontConsole.EnsureBuilt();
                frontConsole.SetAuditPullPreview(1, 0.65f);
            }
            var ld = FindFirstObjectByType<TheatreLightingDirector>();
            if (ld != null)
            {
                ld.SetCloudRain(0.75f, true);
                ld.SetDryOneSqmCircleAlpha(1.0f);
                ld.UpdateUmbrellaShelterFootprint();
            }
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-1.2f, 5.0f, -22.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-1.2f, -0.95f, -15.4f)));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "05_front_console_topdown_vr_pov.png"));
            yield return new WaitForEndOfFrame();

            // Shot 6: Tight side-profile macro grazing across the curved walnut apron & left brass rail brackets to prove 0mm floating gap!
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-12.2f, -0.35f, -16.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-2.0f, -0.95f, -15.4f)));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "06_front_console_side_profile_closeup.png"));
            yield return new WaitForEndOfFrame();

            if (frontConsole != null) frontConsole.SetAuditPullPreview(1, 0f);
            if (ld != null)
            {
                ld.SetCloudRain(0f, true);
                ld.SetDryOneSqmCircleAlpha(0f);
            }

            // Shot 7 (#1 Visual Proof): Seated VR POV looking at CLOSED crimson velvet curtain + right-front brass handwheel + glowing golden opening guide arrow & prompt card!
            var redCurtain = FindFirstObjectByType<OpeningRedCurtainController>();
            var stageReveal = FindFirstObjectByType<StageProgressiveRevealController>();
            if (redCurtain != null) redCurtain.SetOpenImmediate(0.0f);
            if (stageReveal != null) stageReveal.HideAllImmediate();
            if (storyDirector != null)
            {
                if (storyDirector.xiaoman != null) storyDirector.xiaoman.gameObject.SetActive(false);
                if (storyDirector.xiaoxia != null) storyDirector.xiaoxia.gameObject.SetActive(false);
            }
            if (frontConsole != null) frontConsole.SetAuditForceOpeningGuide(true);
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(1.2f, 5.2f, -25.8f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(2.2f, 2.2f, -9.0f)));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "07_closed_curtain_opening_guide.png"));
            yield return new WaitForEndOfFrame();
            if (frontConsole != null) frontConsole.SetAuditForceOpeningGuide(false);
            if (storyDirector != null)
            {
                if (storyDirector.xiaoman != null) storyDirector.xiaoman.gameObject.SetActive(true);
                if (storyDirector.xiaoxia != null) storyDirector.xiaoxia.gameObject.SetActive(true);
            }
            if (redCurtain != null) redCurtain.SetOpenImmediate(1.0f);
            if (stageReveal != null) stageReveal.SetAllRevealedImmediate();

            // Shot 8 (#1 + #5 + #7 + #8 + #11 Visual Proof): Verify BOTH B01 & C01 roof-beam-safe golden guide arrows + exterior A01 lamp cord + D01 clock dial + plaza puppies!
            if (tonightStory != null)
            {
                tonightStory.SetAuditDemoGuideBeacon(new Vector3(-4.60f, 3.35f, 3.10f), 1.25f, slot: 0);
                tonightStory.SetAuditDemoGuideBeacon(new Vector3(6.20f, 3.25f, -6.55f), 1.25f, slot: 1);
            }
            var bubbles = FindObjectsByType<PuppetSpeechBubble>(FindObjectsSortMode.None);
            if (bubbles != null && bubbles.Length > 0)
            {
                bubbles[0].ShowLine("小满", "看右侧屋顶上方箭头绝不穿房梁，门外灯绳与小狗也全部到位！", 8f, immediate: true, lateralOffsetStage: 0f);
            }
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 6.2f, -27.5f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.2f, 3.2f, -1.5f)));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "08_distant_bubble_and_guide_arrow.png"));
            yield return new WaitForEndOfFrame();
            if (tonightStory != null) tonightStory.ClearAuditDemoGuideBeacon();
            if (bubbles != null) for (int b = 0; b < bubbles.Length; b++) bubbles[b].HideImmediate();

            Debug.Log("[HandsAndBaseAudit] Captured 8 verification PNGs successfully.");
            Application.Quit();
        }

        private IEnumerator RunC01CloseCaptureCoroutine(string outputPath, float elapsedSec)
        {
            SetSettingsOpen(false);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();

            storyDirector.BeginAct(StoryAct.Act4_LetGo, true);
            Transform sr = stageController.stageRoot;
            Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(1.5f, 5.2f, -13.2f)) - camOffset;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(5.8f, 2.4f, -6.4f)));

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            yield return StartCoroutine(CaptureEndOfFramePng(outputPath, "C01CloseCapture", elapsedSec, () =>
            {
                previewCamera.xrOriginRoot.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
            }));
        }

        private IEnumerator RunS3ClimbAuditCoroutine(string outputPath, float elapsedSec)
        {
            SetSettingsOpen(false);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();

            storyDirector.BeginAct(StoryAct.Act4_LetGo, true);
            Transform sr = stageController.stageRoot;
            if (storyDirector.xiaoman != null)
            {
                if (storyDirector.sharedUmbrellaPivot != null)
                {
                    storyDirector.xiaoman.AttachUmbrella(storyDirector.sharedUmbrellaPivot, new Vector3(-0.22f, 0.58f, 0.02f));
                }
                storyDirector.xiaoman.speedMultiplier = 1.0f;
                storyDirector.xiaoman.SnapToPose(new Vector3(9.22f, 0.03f, -6.15f), false, PuppetMotionState.WalkStair, 0.2f);
                storyDirector.xiaoman.SetRoute(new[]
                {
                    new Vector3(9.22f, 0.03f, -6.15f),
                    new Vector3(8.72f, 0.78f, -5.10f),
                    new Vector3(8.30f, 1.42f, -4.15f)
                }, 2.2f);
            }

            yield return new WaitForSeconds(0.55f);

            bool livePass = false;
            Vector3 xmPos = Vector3.zero;
            float sampledGy = -1f;
            if (storyDirector.xiaoman != null)
            {
                xmPos = storyDirector.xiaoman.StageLocalPos;
                if (PaperPuppetActor.TrySampleWalkableGroundY(sr, xmPos, out sampledGy))
                {
                    livePass = xmPos.y >= 0.45f && Mathf.Abs(xmPos.y - sampledGy) <= 0.16f;
                }
                storyDirector.xiaoman.StopRoute();
            }
            Debug.Log($"[S3ClimbLiveAudit] PASS={livePass} pos=({xmPos.x:F2},{xmPos.y:F2},{xmPos.z:F2}) groundY={sampledGy:F2}");

            Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(11.2f, 4.4f, -10.2f)) - camOffset;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(8.1f, 1.2f, -3.5f)));

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            yield return StartCoroutine(CaptureEndOfFramePng(outputPath, "S3ClimbCapture", elapsedSec, () =>
            {
                previewCamera.xrOriginRoot.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
                storyDirector.BeginAct(StoryAct.Act1_Opening, true);
            }));
        }

        private void LogStorySandboxAudit()
        {
            if (storyDirector == null) return;
            bool storyMode = storyDirector.storyModeEnabled;
            bool xmActive = storyDirector.xiaoman != null && storyDirector.xiaoman.gameObject.activeInHierarchy;
            bool xxActive = storyDirector.xiaoxia != null && storyDirector.xiaoxia.gameObject.activeInHierarchy;
            bool umbActive = storyDirector.sharedUmbrellaPivot != null && storyDirector.sharedUmbrellaPivot.gameObject.activeInHierarchy;
            var ld = FindFirstObjectByType<TheatreLightingDirector>();
            bool dryActive = ld != null && ld.plazaDryCircle != null && ld.plazaDryCircle.gameObject.activeInHierarchy;
            bool noteActive = ld != null && ld.a01NoteSlip != null && ld.a01NoteSlip.gameObject.activeInHierarchy;
            bool pagesActive = ld != null && ld.c01CurledPagesRoot != null && ld.c01CurledPagesRoot.gameObject.activeInHierarchy;
            bool pass = !storyMode && xmActive && xxActive && umbActive && !dryActive && !noteActive && !pagesActive;
            Vector3 xmPos = storyDirector.xiaoman != null ? storyDirector.xiaoman.StageLocalPos : Vector3.zero;
            Vector3 xxPos = storyDirector.xiaoxia != null ? storyDirector.xiaoxia.StageLocalPos : Vector3.zero;
            Debug.Log($"[StorySandboxAudit] PASS={pass} storyMode={storyMode} xm={xmActive} xx={xxActive} umb={umbActive} dryCircle={dryActive} note={noteActive} pages={pagesActive} xmPos=({xmPos.x:F2},{xmPos.y:F2},{xmPos.z:F2}) xxPos=({xxPos.x:F2},{xxPos.y:F2},{xxPos.z:F2})");
        }

        private IEnumerator RunPhysicsRopeAuditCoroutine(string outputPath, float elapsedSec)
        {
            SetSettingsOpen(false);
            var savedVm = WeatherTownUserSettings.ViewMode;
            observerController?.SetAuditHidden(true);
            WeatherTownUserSettings.ResetLighting(saveNow: false);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();

            storyDirector.EnterStoryFreeSandboxMode(false);
            Transform sr = stageController.stageRoot;
            Transform modelRoot = storyDirector.modelRoot != null ? storyDirector.modelRoot : sr.Find("WeatherTown_v24_VR");
            var flyMr = modelRoot != null ? modelRoot.Find("11_Sky_FlyBars_Static")?.GetComponent<MeshRenderer>() : null;
            var ambMr = modelRoot != null ? modelRoot.Find("12k_Sky_Ambient_Props")?.GetComponent<MeshRenderer>() : null;
            bool rawFlyDisabled = flyMr == null || !flyMr.enabled;
            bool rawAmbDisabled = ambMr == null || !ambMr.enabled;

            Transform cleanRig = sr.Find("Stage_CleanSkyRig");
            int cleanBars = 0;
            if (cleanRig != null)
            {
                foreach (Transform ch in cleanRig)
                {
                    if (ch.name.StartsWith("CleanFlyBar_", StringComparison.Ordinal)) cleanBars++;
                }
            }
            var wires = sr.GetComponentsInChildren<PhysicsCatenaryWire>(true);
            var hangingProps = sr.GetComponentsInChildren<PhysicsHangingProp>(true);

            float maxSag = 0f;
            for (int i = 0; i < wires.Length; i++)
            {
                if (wires[i].MaxMidSag > maxSag) maxSag = wires[i].MaxMidSag;
            }

            Physics.SyncTransforms();
            var cloud1Phys = storyDirector.cloud1Prop != null ? storyDirector.cloud1Prop.GetComponent<PhysicsHangingProp>() : null;
            var balloonWestPhys = storyDirector.balloonWestProp != null ? storyDirector.balloonWestProp.GetComponent<PhysicsHangingProp>() : null;
            var moonPhys = storyDirector.moonProp != null ? storyDirector.moonProp.GetComponent<PhysicsHangingProp>() : null;
            var umb1Phys = storyDirector.umbrella1Prop != null ? storyDirector.umbrella1Prop.GetComponent<PhysicsHangingProp>() : null;

            cloud1Phys?.PokeImpulse(new Vector3(6.2f, 0.6f, 2.2f));
            balloonWestPhys?.PokeImpulse(new Vector3(5.4f, 0.4f, 1.8f));
            moonPhys?.PokeImpulse(new Vector3(-4.2f, 0.4f, 1.4f));
            if (umb1Phys != null)
            {
                Vector3 curPos = StagePivotNormalizer.StageLocalPosition(sr, umb1Phys.transform);
                umb1Phys.SetPinnedTestPos(curPos + new Vector3(0.45f, 1.85f, 0.25f));
            }
            if (wires.Length > 0)
            {
                wires[0].ApplyImpulse(new Vector3(-4.0f, 11.4f, -0.20f), new Vector3(0f, 0f, 3.2f), 8.0f);
            }

            Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-1.5f, 8.2f, -18.5f)) - camOffset;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-1.8f, 8.8f, 0.2f)));

            yield return new WaitForSeconds(0.45f);
            yield return new WaitForEndOfFrame();

            float swingDisp = Mathf.Max(
                cloud1Phys != null ? cloud1Phys.CurrentSwingDisplacement : 0f,
                Mathf.Max(
                    balloonWestPhys != null ? balloonWestPhys.CurrentSwingDisplacement : 0f,
                    moonPhys != null ? moonPhys.CurrentSwingDisplacement : 0f));
            float ropeCurveDev = umb1Phys != null ? umb1Phys.MaxRopeCurveDeviation : 0f;
            bool pass = rawFlyDisabled && rawAmbDisabled &&
                        cleanBars == 2 && wires.Length == 2 && hangingProps.Length == 10 &&
                        maxSag >= 0.60f && swingDisp >= 0.25f && ropeCurveDev >= 0.08f;

            Debug.Log($"[PhysicsRopeAudit] PASS={pass} rawFlyDisabled={rawFlyDisabled} rawAmbDisabled={rawAmbDisabled} cleanBars={cleanBars} catenaryWires={wires.Length} hangingProps={hangingProps.Length} maxCatenarySag={maxSag:F3} swingDisp={swingDisp:F3} ropeCurveDev={ropeCurveDev:F3}");
            LogStorySandboxAudit();

            yield return StartCoroutine(CaptureEndOfFramePng(outputPath, "PhysicsSwingCapture", elapsedSec, () =>
            {
                umb1Phys?.SetPinnedTestPos(null);
                storyDirector.EnterStoryFreeSandboxMode(false);
                previewCamera.xrOriginRoot.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
                previewCamera.SetViewMode(savedVm, true);
                observerController?.SetAuditHidden(false);
                _physicsAuditDone = true;
            }));
        }

        private IEnumerator RunAmbientLifeAuditCoroutine(string wideT1Path, string wideT2Path, string closePath, float elapsedSec)
        {
            SetSettingsOpen(false);
            var savedVm = WeatherTownUserSettings.ViewMode;
            observerController?.SetAuditHidden(true);
            WeatherTownUserSettings.ResetLighting(saveNow: false);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            storyDirector.EnterStoryFreeSandboxMode(false);
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            lightingDir?.RefreshLiveActLighting();

            Transform sr = stageController.stageRoot;
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();

            Vector3 overviewOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            Vector3 lockedXrPos = sr.TransformPoint(new Vector3(0.0f, 5.9f, -21.2f)) - overviewOffset;
            previewCamera.xrOriginRoot.position = lockedXrPos;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 3.0f, -0.5f)));
            var lockedPy = previewCamera.GetPitchYaw();
            if (Camera.main != null) Camera.main.fieldOfView = 60f;
            yield return new WaitForSeconds(0.35f);
            previewCamera.xrOriginRoot.position = lockedXrPos;
            previewCamera.SetPitchYaw(lockedPy.pitch, lockedPy.yaw);
            Vector3 camPos1 = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Quaternion camRot1 = Camera.main != null ? Camera.main.transform.rotation : Quaternion.identity;
            float fov1 = Camera.main != null ? Camera.main.fieldOfView : 60f;
            float scale1 = sr.localScale.x;

            int swayMeshes = 0;
            int swayFoliageVerts = 0;
            var uvBuf = new System.Collections.Generic.List<Vector4>();
            foreach (var mr in sr.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || !mr.enabled) continue;
                if (!mr.name.StartsWith("V25_08_Scenery", StringComparison.Ordinal)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                uvBuf.Clear();
                mf.sharedMesh.GetUVs(2, uvBuf);
                int actV = 0;
                for (int i = 0; i < uvBuf.Count; i++)
                {
                    if (uvBuf[i].x > 1e-5f) actV++;
                }
                if (actV > 0)
                {
                    swayMeshes++;
                    swayFoliageVerts += actV;
                }
            }

            int swayCutEdgeVerts = 0;
            Transform edgeTf = sr.Find("V26_PaperCutEdges");
            if (edgeTf != null)
            {
                var edgeMf = edgeTf.GetComponent<MeshFilter>();
                if (edgeMf != null && edgeMf.sharedMesh != null)
                {
                    uvBuf.Clear();
                    edgeMf.sharedMesh.GetUVs(2, uvBuf);
                    for (int i = 0; i < uvBuf.Count; i++)
                    {
                        if (uvBuf[i].x > 1e-5f) swayCutEdgeVerts++;
                    }
                }
            }

            var ambientLife = FindFirstObjectByType<AmbientStageLifeController>();
            Transform forestRoot = sr.Find("Stage_PaperForest_Backdrop");
            int forestCards = 0;
            Transform firstForestCard = null;
            if (forestRoot != null)
            {
                for (int i = 0; i < forestRoot.childCount; i++)
                {
                    Transform ch = forestRoot.GetChild(i);
                    if (ch != null && ch.name.StartsWith("PaperForestFar_", StringComparison.Ordinal))
                    {
                        forestCards++;
                        if (firstForestCard == null) firstForestCard = ch;
                    }
                }
            }

            var fireflies = sr.GetComponentInChildren<FireflySwarmController>(true);
            float windT1 = ambientLife != null ? ambientLife.WindTime : 0f;
            Quaternion rot1 = firstForestCard != null ? firstForestCard.localRotation : Quaternion.identity;
            int ffCount = fireflies != null ? fireflies.FireflyCount : 0;
            int litT1 = fireflies != null ? fireflies.LitCount : 0;
            float[] glows1 = Array.Empty<float>();
            Vector3[] pos1 = Array.Empty<Vector3>();
            if (fireflies != null) fireflies.GetBlinkSnapshot(out glows1, out pos1);

            yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(wideT1Path, "AmbientWideT1", elapsedSec));

            yield return new WaitForSeconds(0.90f);
            yield return new WaitForEndOfFrame();

            float windT2 = ambientLife != null ? ambientLife.WindTime : 0f;
            Quaternion rot2 = firstForestCard != null ? firstForestCard.localRotation : Quaternion.identity;
            float forestRotDeltaDeg = Quaternion.Angle(rot1, rot2);
            float windDt = windT2 - windT1;
            int litT2 = fireflies != null ? fireflies.LitCount : 0;
            float[] glows2 = Array.Empty<float>();
            Vector3[] pos2 = Array.Empty<Vector3>();
            if (fireflies != null) fireflies.GetBlinkSnapshot(out glows2, out pos2);

            float blinkDelta = 0f;
            float posDelta = 0f;
            int cmpLen = Mathf.Min(glows1.Length, glows2.Length);
            for (int i = 0; i < cmpLen; i++)
            {
                blinkDelta += Mathf.Abs(glows2[i] - glows1[i]);
                posDelta += Vector3.Distance(pos2[i], pos1[i]);
            }

            int chimneyEmitters = ambientLife != null ? ambientLife.ChimneyEmitterCount : 0;
            int chimneyParticles = ambientLife != null ? ambientLife.ActiveChimneyParticleCount : 0;

            Vector3 camPos2 = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Quaternion camRot2 = Camera.main != null ? Camera.main.transform.rotation : Quaternion.identity;
            float fov2 = Camera.main != null ? Camera.main.fieldOfView : 60f;
            float scale2 = sr.localScale.x;
            float camDrift = Vector3.Distance(camPos1, camPos2);
            float rotDrift = Quaternion.Angle(camRot1, camRot2);
            float fovDrift = Mathf.Abs(fov2 - fov1);
            float scaleDrift = Mathf.Abs(scale2 - scale1);

            bool pass = swayMeshes >= 4 && swayFoliageVerts >= 1000 && swayCutEdgeVerts >= 500 &&
                        forestCards == 10 && forestRotDeltaDeg > 0.03f && windDt > 0.50f &&
                        ffCount >= 48 && (litT1 > 0 || litT2 > 0) && blinkDelta > 0.40f && posDelta > 0.40f &&
                        chimneyEmitters >= 1 && chimneyParticles > 0;

            Debug.Log($"[AmbientLifeAudit] PASS={pass} swayMeshes={swayMeshes} swayFoliageVerts={swayFoliageVerts} swayCutEdgeVerts={swayCutEdgeVerts} forestCards={forestCards} forestRotDeltaDeg={forestRotDeltaDeg:F3} windDt={windDt:F3} fireflies={ffCount} litT1={litT1} litT2={litT2} blinkDelta={blinkDelta:F3} posDelta={posDelta:F3} chimneyEmitters={chimneyEmitters} chimneyParticles={chimneyParticles} camDrift={camDrift:F4} rotDrift={rotDrift:F3} fovDrift={fovDrift:F3} scaleDrift={scaleDrift:F5}");

            if (!string.IsNullOrEmpty(wideT2Path))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(wideT2Path, "AmbientWideT2", _autoTestTimer));
            }

            string finalClosePath = !string.IsNullOrEmpty(closePath)
                ? closePath
                : Path.Combine(Path.GetDirectoryName(wideT1Path) ?? ".", "pc_v35_firefly_forest_close.png");

            Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-3.2f, 5.2f, -15.8f)) - camOffset;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-1.2f, 3.8f, 3.5f)));

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            yield return StartCoroutine(CaptureEndOfFramePng(finalClosePath, "AmbientCloseCapture", _autoTestTimer));

            if (!string.IsNullOrEmpty(_treeCloseVerifyPath))
            {
                Vector3 camOffTree = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(4.2f, 6.8f, 3.2f)) - camOffTree;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(5.5f, 6.8f, 12.6f)));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_treeCloseVerifyPath, "TreeCloseCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_realismCloseVerifyPath))
            {
                Vector3 camOffReal = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-3.0f, 3.3f, -11.2f)) - camOffReal;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-5.2f, 1.4f, -5.6f)));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();

                int lmCount = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;
                int probeCount = LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0;
                int shadowLights = 0;
                foreach (var lt in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (lt != null && lt.enabled && lt.gameObject.activeInHierarchy && lt.shadows != LightShadows.None)
                    {
                        shadowLights++;
                    }
                }
                var urpAsset = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                int msaa = urpAsset != null ? urpAsset.msaaSampleCount : 4;
                bool hdrGrading = urpAsset != null && urpAsset.supportsHDR;
                int dustParticles = 0;
                var dustRoot = sr != null ? sr.Find("Stage_FloatingDustMotes") : null;
                if (dustRoot != null)
                {
                    foreach (var ps in dustRoot.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        if (ps != null && ps.gameObject.activeInHierarchy) dustParticles += ps.particleCount;
                    }
                }
                bool rPass = lmCount >= 1 && probeCount >= 30 && shadowLights >= 10 && msaa >= 4 && hdrGrading && dustParticles >= 40;
                Debug.Log($"[RealismAudit] PASS={rPass} lightmaps={lmCount} probes={probeCount} shadowLights={shadowLights} msaa={msaa} hdrGrading={hdrGrading} dustParticles={dustParticles}");
                yield return StartCoroutine(CaptureEndOfFramePng(_realismCloseVerifyPath, "RealismCloseCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_heroCloseVerifyPath) && storyDirector != null)
            {
                Vector3 camOffHero = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-0.55f, 2.25f, -10.8f)) - camOffHero;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-0.72f, 1.05f, -6.10f)));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_heroCloseVerifyPath, "HeroCloseCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_clockCloseVerifyPath) && lightingDir != null)
            {
                Vector3 camOffClock = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.25f, 6.72f, 5.45f)) - camOffClock;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.09f, 6.65f, 7.77f)));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();

                float sec1 = lightingDir.CurrentClockSecondDeg;
                lightingDir.GetFlameTelemetry(out int fCount, out float fInt0, out Color fCol0, out Vector3 fPos0, out bool candleActive);
                float minInt = fInt0, maxInt = fInt0;
                float minCol = fCol0.g + fCol0.b, maxCol = fCol0.g + fCol0.b;
                float maxPosDelta = 0f;

                yield return StartCoroutine(CaptureEndOfFramePng(_clockCloseVerifyPath, "ClockCloseT1Capture", _autoTestTimer));

                float sampleElapsed = 0f;
                while (sampleElapsed < 1.15f)
                {
                    yield return new WaitForSeconds(0.06f);
                    sampleElapsed += 0.06f;
                    lightingDir.GetFlameTelemetry(out _, out float fi, out Color fc, out Vector3 fp, out _);
                    if (fi < minInt) minInt = fi;
                    if (fi > maxInt) maxInt = fi;
                    float cg = fc.g + fc.b;
                    if (cg < minCol) minCol = cg;
                    if (cg > maxCol) maxCol = cg;
                    float pd = Vector3.Distance(fPos0, fp);
                    if (pd > maxPosDelta) maxPosDelta = pd;
                }
                yield return new WaitForEndOfFrame();

                float sec2 = lightingDir.CurrentClockSecondDeg;
                float clockSecDelta = Mathf.Abs(Mathf.DeltaAngle(sec1, sec2));
                if (!string.IsNullOrEmpty(_clockCloseT2VerifyPath))
                {
                    yield return StartCoroutine(CaptureEndOfFramePng(_clockCloseT2VerifyPath, "ClockCloseT2Capture", _autoTestTimer));
                }

                bool xmActive = storyDirector != null && storyDirector.xiaoman != null && storyDirector.xiaoman.gameObject.activeInHierarchy;
                bool xxActive = storyDirector != null && storyDirector.xiaoxia != null && storyDirector.xiaoxia.gameObject.activeInHierarchy;
                bool umbActive = storyDirector != null && storyDirector.sharedUmbrellaPivot != null && storyDirector.sharedUmbrellaPivot.gameObject.activeInHierarchy;
                Vector3 xmPos = xmActive ? storyDirector.xiaoman.StageLocalPos : Vector3.zero;
                Vector3 xxPos = xxActive ? storyDirector.xiaoxia.StageLocalPos : Vector3.zero;
                float xmErr = (xmActive && PaperPuppetActor.TrySampleWalkableGroundY(sr, xmPos, out float xmg)) ? Mathf.Abs(xmPos.y - (xmg + 0.015f)) : 99f;
                float xxErr = (xxActive && PaperPuppetActor.TrySampleWalkableGroundY(sr, xxPos, out float xxg)) ? Mathf.Abs(xxPos.y - (xxg + 0.015f)) : 99f;
                bool heroInCenter = xmActive && xxActive && umbActive &&
                                    xmPos.x >= -2.5f && xmPos.x <= 1.5f && xmPos.z >= -8.0f && xmPos.z <= -4.5f &&
                                    xxPos.x >= -2.5f && xxPos.x <= 1.5f && xxPos.z >= -8.0f && xxPos.z <= -4.5f &&
                                    xmErr <= 0.08f && xxErr <= 0.08f;

                float intSpan = maxInt - minInt;
                float colSpan = maxCol - minCol;
                bool v39Pass = heroInCenter && clockSecDelta >= 3.0f && fCount >= 12 && candleActive &&
                               intSpan >= 0.003f && colSpan >= 0.005f && maxPosDelta >= 0.001f;
                Debug.Log($"[V39DetailAudit] PASS={v39Pass} heroCenter={heroInCenter} xmGroundErr={xmErr:F3} xxGroundErr={xxErr:F3} clockSecDeltaDeg={clockSecDelta:F2} flameLights={fCount} candleActive={candleActive} flameIntSpan={intSpan:F4} flameColSpan={colSpan:F4} flamePosSpan={maxPosDelta:F4}");
            }

            previewCamera.xrOriginRoot.position = savedXrPos;
            previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
            previewCamera.SetViewMode(savedVm, true);
            observerController?.SetAuditHidden(false);
            _ambientAuditDone = true;
        }

        private IEnumerator RunV40TheatreAuditCoroutine()
        {
            SetSettingsOpen(false);
            bool prevOverlay = showOverlay;
            showOverlay = false;
            var savedVm = WeatherTownUserSettings.ViewMode;
            observerController?.SetAuditHidden(true);
            WeatherTownUserSettings.ResetLighting(saveNow: false);
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);

            Transform sr = stageController.stageRoot;
            StageScaleMode savedScaleMode = stageController.currentMode;
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();
            float savedFov = Camera.main != null ? Camera.main.fieldOfView : 60f;

            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            lightingDir?.RefreshLiveActLighting();

            // Audit V40 geometry, materials & legacy curtain removal
            int oldCurtainTris = 0;
            Transform modelRoot = storyDirector != null && storyDirector.modelRoot != null ? storyDirector.modelRoot : sr.Find("WeatherTown_v24_VR");
            Transform cycTf = null;
            if (modelRoot != null)
            {
                foreach (var t in modelRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "02_Stage_Curtains_And_Cyc") { cycTf = t; break; }
                }
            }
            if (cycTf != null)
            {
                var cycMf = cycTf.GetComponent<MeshFilter>();
                var cycMr = cycTf.GetComponent<MeshRenderer>();
                if (cycMf != null && cycMr != null && cycMf.sharedMesh != null)
                {
                    var mats = cycMr.sharedMaterials;
                    for (int s = 0; s < cycMf.sharedMesh.subMeshCount; s++)
                    {
                        string mn = (s < mats.Length && mats[s] != null) ? mats[s].name : "";
                        if (mn.IndexOf("Heavy_Slate_Indigo_Linen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Heavy Slate Indigo Linen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Dead_Matte_Roof_Black", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Dead Matte Roof Black", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            oldCurtainTris += cycMf.sharedMesh.GetTriangles(s).Length / 3;
                        }
                    }
                }
            }

            // Switch to TheatreAudience (0.45x) first to audit full auditorium shell, ceiling, rear wall & inward balconies
            stageController.ApplyMode(StageScaleMode.TheatreAudience, false);
            lightingDir?.RefreshLiveActLighting();
            if (Camera.main != null) Camera.main.fieldOfView = 66f;

            Transform v40Root = sr.Find("V40_Theatre_Architecture");
            Transform stageEnc = v40Root != null ? v40Root.Find("StageEnclosure") : null;
            Transform audEnc = v40Root != null ? v40Root.Find("AuditoriumEnclosure") : null;
            Transform curtainsRoot = stageEnc != null ? stageEnc.Find("Curtains") : null;
            var mainDrapeMr = curtainsRoot != null ? curtainsRoot.Find("V40_MainDrape_West")?.GetComponent<MeshRenderer>() : null;
            string velvetShaderName = mainDrapeMr != null && mainDrapeMr.sharedMaterial != null && mainDrapeMr.sharedMaterial.shader != null
                ? mainDrapeMr.sharedMaterial.shader.name
                : "None";

            int curtainRenderers = 0;
            int curtainVerts = 0;
            if (curtainsRoot != null)
            {
                foreach (var mr in curtainsRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr != null && mr.enabled)
                    {
                        curtainRenderers++;
                        var mf = mr.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) curtainVerts += mf.sharedMesh.vertexCount;
                    }
                }
            }

            bool stageBoxOk = stageEnc != null && stageEnc.Find("V40_StageExteriorBox") != null;
            var ceilMr = audEnc != null ? audEnc.Find("V40_AudVaultCeiling/V40_AudVaultCeilingShell")?.GetComponent<MeshRenderer>() : null;
            var rearMr = audEnc != null ? audEnc.Find("V40_Rear_Auditorium_Wall/V40_RearWallMesh")?.GetComponent<MeshRenderer>() : null;
            bool ceilOk = ceilMr != null && ceilMr.gameObject.activeInHierarchy && ceilMr.enabled;
            bool rearOk = rearMr != null && rearMr.gameObject.activeInHierarchy && rearMr.enabled;

            bool balconyInwardOk = false;
            Transform balWest = audEnc != null ? audEnc.Find("V40_SideWalls_And_Balconies/SideBalcony_West_1") : null;
            Transform balFront = balWest != null ? balWest.Find("FrontWall") : null;
            if (balWest != null && balFront != null)
            {
                balconyInwardOk = sr.InverseTransformPoint(balFront.position).x > sr.InverseTransformPoint(balWest.position).x;
            }

            int exShellCount = 0;
            GameObject exRoom = stageController.exhibitionRoom != null ? stageController.exhibitionRoom : GameObject.Find("Exhibition_DarkRoom");
            if (exRoom != null)
            {
                foreach (var mr in exRoom.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr != null && mr.enabled &&
                        (mr.name.StartsWith("ExhibitionWallMesh_", StringComparison.Ordinal) || mr.name == "ExhibitionCeilingMesh"))
                    {
                        exShellCount++;
                    }
                }
            }

            if (!string.IsNullOrEmpty(_theatreWideVerifyPath))
            {
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 5.4f, -26.2f)) - camOff;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 6.2f, 0.5f)));
                if (Camera.main != null) Camera.main.fieldOfView = 66f;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_theatreWideVerifyPath, "TheatreWideCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_theatreRearVerifyPath))
            {
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 6.2f, 3.8f)) - camOff;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 4.8f, -28.5f)));
                if (Camera.main != null) Camera.main.fieldOfView = 82f;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_theatreRearVerifyPath, "TheatreRearCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_theatreCeilingVerifyPath))
            {
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 3.8f, -16.2f)) - camOff;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 14.5f, 1.5f)));
                if (Camera.main != null) Camera.main.fieldOfView = 72f;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_theatreCeilingVerifyPath, "TheatreCeilingCapture", _autoTestTimer));
            }

            // Switch to DioramaTable (0.085x): auditorium enclosure hides cleanly, leaving framed miniature stage box on pedestal inside Exhibition_DarkRoom
            stageController.ApplyMode(StageScaleMode.DioramaTable, false);
            lightingDir?.RefreshLiveActLighting();
            bool audHiddenInDiorama = audEnc == null || !audEnc.gameObject.activeInHierarchy;

            if (!string.IsNullOrEmpty(_curtainCloseVerifyPath))
            {
                if (Camera.main != null) Camera.main.fieldOfView = 58f;
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-9.6f, 6.2f, -12.2f)) - camOff;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-16.2f, 6.4f, 0.2f)));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_curtainCloseVerifyPath, "CurtainCloseCapture", _autoTestTimer));
            }

            if (!string.IsNullOrEmpty(_dioramaRoomVerifyPath))
            {
                if (Camera.main != null) Camera.main.fieldOfView = 62f;
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = new Vector3(-3.35f, 2.15f, -3.55f) - camOff;
                previewCamera.LookAtWorldPoint(new Vector3(0.05f, 1.18f, 0.05f));
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                yield return StartCoroutine(CaptureEndOfFramePng(_dioramaRoomVerifyPath, "DioramaRoomCapture", _autoTestTimer));
            }

            bool v40Pass = oldCurtainTris == 0 &&
                           velvetShaderName == "WeatherTown/TheatreVelvet" &&
                           curtainRenderers >= 10 &&
                           curtainVerts >= 20000 &&
                           stageBoxOk &&
                           ceilOk &&
                           rearOk &&
                           balconyInwardOk &&
                           audHiddenInDiorama &&
                           exShellCount >= 5;
            Debug.Log($"[V40TheatreAudit] PASS={v40Pass} oldCurtainTris={oldCurtainTris} velvetShader={velvetShaderName} curtainRenderers={curtainRenderers} curtainVerts={curtainVerts} stageBox={stageBoxOk} ceilingActive={ceilOk} rearWallActive={rearOk} balconyInward={balconyInwardOk} audHiddenDiorama={audHiddenInDiorama} exVisibleShell={exShellCount}");

            stageController.ApplyMode(savedScaleMode, false);
            lightingDir?.RefreshLiveActLighting();
            if (Camera.main != null) Camera.main.fieldOfView = savedFov;
            previewCamera.xrOriginRoot.position = savedXrPos;
            previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
            previewCamera.SetViewMode(savedVm, true);
            observerController?.SetAuditHidden(false);
            showOverlay = prevOverlay;
            _theatreAuditDone = true;
        }

        private IEnumerator RunBeamsAuditCoroutine(string outputPath, float elapsedSec)
        {
            SetSettingsOpen(false);
            var savedVm = WeatherTownUserSettings.ViewMode;
            observerController?.SetAuditHidden(true);
            WeatherTownUserSettings.ResetLighting(saveNow: false);
            WeatherTownUserSettings.SpotBeamIntensity = 1.00f;
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            Vector3 savedXrPos = previewCamera.xrOriginRoot.position;
            var savedPy = previewCamera.GetPitchYaw();

            if (storyDirector.storyModeEnabled) storyDirector.BeginAct(StoryAct.Act4_LetGo, true);
            else storyDirector.EnterStoryFreeSandboxMode(false);
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            lightingDir?.RefreshLiveActLighting();

            Transform sr = stageController.stageRoot;
            Vector3 camOffset = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 6.6f, -23.8f)) - camOffset;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 6.2f, 0.0f)));

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            bool rawDisabled = lightingDir != null && (lightingDir.stageSpotBeamsRenderer == null || !lightingDir.stageSpotBeamsRenderer.enabled);
            int volCount = 0;
            int outerVerts = 0;
            string shaderName = "None";
            Transform volRoot = sr.Find("Stage_VolumetricSpotBeams");
            if (volRoot != null)
            {
                foreach (var mr in volRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    volCount++;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mr.name == "OuterVeil" && mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount > outerVerts)
                    {
                        outerVerts = mf.sharedMesh.vertexCount;
                    }
                    if (shaderName == "None" && mr.sharedMaterial != null && mr.sharedMaterial.shader != null)
                    {
                        shaderName = mr.sharedMaterial.shader.name;
                    }
                }
            }
            bool pass = rawDisabled && volCount == 8 && outerVerts >= 1000 && shaderName == "WeatherTown/StageSpotBeam";
            Debug.Log($"[SpotBeamAudit] PASS={pass} rawDisabled={rawDisabled} volRenderers={volCount} outerVerts={outerVerts} shader={shaderName}");

            yield return StartCoroutine(CaptureEndOfFramePng(outputPath, "SpotBeamsCapture", elapsedSec, () =>
            {
                previewCamera.xrOriginRoot.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
                previewCamera.SetViewMode(savedVm, true);
                observerController?.SetAuditHidden(false);
                if (storyDirector.storyModeEnabled) storyDirector.BeginAct(StoryAct.Act1_Opening, true);
                else storyDirector.EnterStoryFreeSandboxMode(false);
                _beamsAuditDone = true;
            }));
        }

        private IEnumerator RunLightingContrastAuditCoroutine(string outputPath, float elapsedSec)
        {
            SetSettingsOpen(false);
            var savedVm = WeatherTownUserSettings.ViewMode;
            var savedScale = stageController != null ? stageController.currentMode : StageScaleMode.DioramaTable;
            Vector3 savedXrPos = previewCamera != null && previewCamera.xrOriginRoot != null ? previewCamera.xrOriginRoot.position : Vector3.zero;
            var savedPy = previewCamera != null ? previewCamera.GetPitchYaw() : (pitch: 18f, yaw: 0f);

            observerController?.SetAuditHidden(true);
            if (stageController != null)
            {
                stageController.ApplyMode(StageScaleMode.DioramaTable, false);
            }
            if (previewCamera != null)
            {
                previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
                if (stageController != null && previewCamera.xrOriginRoot != null)
                {
                    previewCamera.xrOriginRoot.position = stageController.dioramaSpawnPos;
                }
                previewCamera.SetPitchYaw(18f, 0f);
            }

            WeatherTownUserSettings.ResetLighting(saveNow: false);
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            lightingDir?.RefreshLiveActLighting();
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            int w = Screen.width;
            int h = Screen.height;
            var tex1 = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex1.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] dramPixels = tex1.GetPixels32();
            Destroy(tex1);

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            byte[] png = EncodeUncompressedPng24(dramPixels, w, h);
            File.WriteAllBytes(outputPath, png);
            Debug.Log($"[LightingCapture] Saved {w}x{h} frame ({png.Length} bytes) -> {outputPath} (t={elapsedSec:F2}s)");

            ComputeStageLightingMetrics(dramPixels, w, h, out float dramCenterMean, out float dramSurroundMean, out float dramP15, out float dramP95);

            WeatherTownUserSettings.SurroundBrightness = 1.00f;
            lightingDir?.RefreshLiveActLighting();
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            var tex2 = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex2.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] brightPixels = tex2.GetPixels32();
            Destroy(tex2);

            ComputeStageLightingMetrics(brightPixels, w, h, out float brightCenterMean, out float brightSurroundMean, out _, out _);

            WeatherTownUserSettings.ResetLighting(saveNow: false);
            lightingDir?.RefreshLiveActLighting();

            if (stageController != null && stageController.currentMode != savedScale)
            {
                stageController.ApplyMode(savedScale, false);
            }
            if (previewCamera != null)
            {
                if (previewCamera.xrOriginRoot != null) previewCamera.xrOriginRoot.position = savedXrPos;
                previewCamera.SetPitchYaw(savedPy.pitch, savedPy.yaw);
                previewCamera.SetViewMode(savedVm, true);
            }
            observerController?.SetAuditHidden(false);

            float centerToSurround = dramCenterMean / Mathf.Max(0.002f, dramSurroundMean);
            float surroundDrop = brightSurroundMean > 0.001f ? dramSurroundMean / brightSurroundMean : 1f;
            float contrastRatio = dramP95 / Mathf.Max(0.005f, dramP15);
            int surMats = lightingDir != null ? lightingDir.SurroundMaterialCount : 0;
            bool pass = dramCenterMean > dramSurroundMean * 2.2f &&
                        dramSurroundMean < brightSurroundMean * 0.65f &&
                        (dramP95 - dramP15) >= 0.25f &&
                        dramP95 >= 0.38f &&
                        contrastRatio >= 4.0f &&
                        surMats >= 10;

            Debug.Log($"[LightingAudit] PASS={pass} stageCenter={dramCenterMean:F4} stageSurround={dramSurroundMean:F4} maxSurroundCenter={brightCenterMean:F4} maxSurround={brightSurroundMean:F4} centerToSurround={centerToSurround:F2}x surroundSliderDrop={surroundDrop:F2}x p15={dramP15:F4} p95={dramP95:F4} contrastRatio={contrastRatio:F2}x surroundMatCount={surMats}");
        }

        private IEnumerator RunV41ObserverAuditCoroutine()
        {
            SetSettingsOpen(false);
            bool prevOverlay = showOverlay;
            showOverlay = false;
            WeatherTownUserSettings.ResetLighting(saveNow: false);
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            lightingDir?.RefreshLiveActLighting();

            CameraViewMode savedMode = WeatherTownUserSettings.ViewMode;
            StageScaleMode savedScale = stageController.currentMode;
            ObserverZoneMode savedZone = observerController.zoneMode;
            float savedFov = Camera.main != null ? Camera.main.fieldOfView : 60f;
            if (Camera.main != null) Camera.main.fieldOfView = 60f;

            observerController.SetAuditHidden(false);

            // 1. Hall/Exhibition 3P spawn & walk displacement verification
            if (stageController.currentMode != StageScaleMode.DioramaTable)
            {
                stageController.ApplyMode(StageScaleMode.DioramaTable, false);
                lightingDir?.RefreshLiveActLighting();
            }
            observerController.SetZoneMode(ObserverZoneMode.RoomHall);
            previewCamera.SetViewMode(CameraViewMode.ObserverThirdPerson, true);
            observerController.PlaceAtDefaultSpawn(keepYaw: false);
            Vector3 hallStart = observerController.ObserverWorldPos;
            observerController.StepSimulatedInput(new Vector2(0.35f, 0.94f), 0.55f, run: false);
            Vector3 hallEnd = observerController.ObserverWorldPos;
            float hallWalkDisp = Vector2.Distance(new Vector2(hallStart.x, hallStart.z), new Vector2(hallEnd.x, hallEnd.z));
            float hallGroundErr = Mathf.Abs(hallEnd.y - observerController.LastGroundY);
            observerController.SetHallShowcasePose(
                new Vector3(2.60f, 0.0f, -2.55f),
                owlYawDeg: -44.0f,
                camYawDeg: -22.0f,
                camPitchDeg: 16.4f,
                armDist: 2.75f,
                shoulderRightOffset: -1.48f,
                anchorHeight: 1.54f,
                showcaseFov: 51.0f);
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (!string.IsNullOrEmpty(_observer3PVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_observer3PVerifyPath, "ObserverHall3PCapture", _autoTestTimer));
            }

            // 2. Hall/Exhibition 1P perspective verification
            previewCamera.SetViewMode(CameraViewMode.ObserverFirstPerson, true);
            observerController.TickObserver(0.016f, true);
            bool fpHidden = true;
            foreach (var r in observerController.bodyRenderers)
            {
                if (r != null && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) { fpHidden = false; break; }
            }
            float fpEyeY = Camera.main != null ? Camera.main.transform.position.y - observerController.ObserverWorldPos.y : 0f;
            bool fpEyeOk = fpEyeY >= 1.40f && fpEyeY <= 1.66f;
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (!string.IsNullOrEmpty(_observer1PVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_observer1PVerifyPath, "ObserverHall1PCapture", _autoTestTimer));
            }

            // 3. Shrink Into Town (0.45x) + Town 3P street walk verification
            previewCamera.SetViewMode(CameraViewMode.ObserverThirdPerson, true);
            observerController.SetZoneMode(ObserverZoneMode.InsideTown);
            lightingDir?.RefreshLiveActLighting();
            bool townZoneOk = observerController.zoneMode == ObserverZoneMode.InsideTown && stageController.currentMode == StageScaleMode.TheatreAudience;
            Vector3 townStart = observerController.ObserverWorldPos;
            observerController.StepSimulatedInput(Vector2.up, 0.55f, run: false);
            Vector3 townEnd = observerController.ObserverWorldPos;
            float townWalkDisp = Vector2.Distance(new Vector2(townStart.x, townStart.z), new Vector2(townEnd.x, townEnd.z));
            float townGroundErr = Mathf.Abs(townEnd.y - observerController.LastGroundY);
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (!string.IsNullOrEmpty(_observerTown3PVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_observerTown3PVerifyPath, "ObserverTown3PCapture", _autoTestTimer));
            }

            // 4. Town 1P street eye-level perspective verification
            previewCamera.SetViewMode(CameraViewMode.ObserverFirstPerson, true);
            observerController.TickObserver(0.016f, true);
            float townEyeY = Camera.main != null ? Camera.main.transform.position.y - observerController.ObserverWorldPos.y : 0f;
            bool townEyeOk = townEyeY >= 0.62f && townEyeY <= 0.80f;
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (!string.IsNullOrEmpty(_observerTown1PVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_observerTown1PVerifyPath, "ObserverTown1PCapture", _autoTestTimer));
            }

            bool lanternOk = observerController.lanternLight != null && observerController.lanternLight.enabled;
            bool obsPass = hallWalkDisp >= 0.35f && hallGroundErr <= 0.05f && fpHidden && fpEyeOk &&
                           townZoneOk && townWalkDisp >= 0.25f && townGroundErr <= 0.06f && townEyeOk && lanternOk;
            Debug.Log($"[V41ObserverAudit] PASS={obsPass} hallWalkDisp={hallWalkDisp:F3} hallGroundErr={hallGroundErr:F3} fpHidden={fpHidden} fpEyeY={fpEyeY:F2} townZone={townZoneOk} townWalkDisp={townWalkDisp:F3} townGroundErr={townGroundErr:F3} townEyeY={townEyeY:F2} lanternLight={lanternOk}");

            observerController.SetZoneMode(savedZone);
            if (stageController.currentMode != savedScale)
            {
                stageController.ApplyMode(savedScale, false);
            }
            lightingDir?.RefreshLiveActLighting();
            previewCamera.SetViewMode(savedMode, true);
            if (Camera.main != null) Camera.main.fieldOfView = savedFov;
            showOverlay = prevOverlay;
            _observerAuditDone = true;
        }

        private IEnumerator RunV41BranchHudAuditCoroutine()
        {
            bool prevShowOverlay = showOverlay;
            bool prevHideHud = WeatherTownUserSettings.HideTopLeftHud;

            WeatherTownUserSettings.HideTopLeftHud = false;
            showOverlay = false;
            _settingsTab = 0;
            SetSettingsOpen(true);
            SetNotice("左上角快捷栏隐藏选项已就绪（Esc 打开设置 / F9 一键显隐）", 5.0f);

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            int visibleHudBluePx = CountTopLeftHudBluePixels();
            if (!string.IsNullOrEmpty(_hudSettingsVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_hudSettingsVerifyPath, "V41BranchHudSettingsCapture", _autoTestTimer));
            }

            WeatherTownUserSettings.HideTopLeftHud = true;
            bool persisted = WeatherTownUserSettings.HideTopLeftHud &&
                             PlayerPrefs.GetInt("WT_V27_HideTopLeftHud", 0) == 1;
            SetSettingsOpen(false);

            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();

            int hiddenHudBluePx = CountTopLeftHudBluePixels();
            if (!string.IsNullOrEmpty(_hudHiddenVerifyPath))
            {
                yield return StartCoroutine(CaptureEndOfFramePng(_hudHiddenVerifyPath, "V41BranchHudHiddenCapture", _autoTestTimer));
            }

            bool hiddenBarDrawn = hiddenHudBluePx > 0;
            bool pass = visibleHudBluePx > 500 && persisted && !hiddenBarDrawn;
            Debug.Log($"[V41BranchHudAudit] PASS={pass} persisted={persisted} visibleHudBluePx={visibleHudBluePx} hiddenHudBluePx={hiddenHudBluePx} hiddenBarDrawn={hiddenBarDrawn}");

            WeatherTownUserSettings.HideTopLeftHud = prevHideHud;
            WeatherTownUserSettings.Save();
            showOverlay = prevShowOverlay;
        }

        private IEnumerator RunV41HdrpComparisonAuditCoroutine(string outDir)
        {
            Directory.CreateDirectory(outDir);
            bool prevHide = WeatherTownUserSettings.HideTopLeftHud;
            bool prevOverlay = showOverlay;
            CameraViewMode savedMode = WeatherTownUserSettings.ViewMode;
            StageScaleMode savedScale = stageController.currentMode;
            ObserverZoneMode savedZone = observerController != null ? observerController.zoneMode : ObserverZoneMode.RoomHall;
            float savedFov = Camera.main != null ? Camera.main.fieldOfView : 60f;

            SetSettingsOpen(false);
            WeatherTownUserSettings.HideTopLeftHud = true;
            showOverlay = false;
            tonightStory?.StopStoryReturnToSandbox();
            vrHandRig?.SetStoryModeActive(false);
            vrHandRig?.ClearAuditHandOverride();
            vrHandRig?.SetAuditForceHidden(true);

            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            Transform sr = stageController.stageRoot;

            float MeasureFrameAvgLuma()
            {
                int w = Screen.width;
                int h = Screen.height;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                Color32[] px = tex.GetPixels32();
                Destroy(tex);
                double sum = 0d;
                int cnt = 0;
                int step = 8;
                for (int y = 0; y < h; y += step)
                {
                    int row = y * w;
                    for (int x = 0; x < w; x += step)
                    {
                        Color32 c = px[row + x];
                        sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                        cnt++;
                    }
                }
                return cnt > 0 ? (float)(sum / cnt) : 0f;
            }

            float steadyDt = 0f;
            int steadyFrames = 0;
            float lastShotFps = 0f;

            void SetShotFov(float fov)
            {
                if (Camera.main == null) return;
                Camera.main.fieldOfView = fov;
                if (Camera.main.usePhysicalProperties)
                {
                    Camera.main.focalLength = Camera.FieldOfViewToFocalLength(fov, Camera.main.sensorSize.y);
                }
            }

            IEnumerator WaitDxrConverge(int frames = 40)
            {
                // Warm up 8 frames after mode switch so steady-state FPS reflects real gameplay
                for (int w = 0; w < 8; w++)
                {
                    yield return new WaitForEndOfFrame();
                }
                float t0 = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                for (int f = 0; f < frames; f++)
                {
                    yield return new WaitForEndOfFrame();
                }
                float dt = Mathf.Max(0.001f, Time.realtimeSinceStartup - t0);
                int fc = Mathf.Max(1, Time.frameCount - f0);
                lastShotFps = fc / dt;
                steadyDt += dt;
                steadyFrames += fc;
            }

            // 1. Theatre Wide (0.45x)
            observerController?.SetAuditHidden(true);
            stageController.ApplyMode(StageScaleMode.TheatreAudience, false);
            lightingDir?.RefreshLiveActLighting();
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            SetShotFov(66f);
            Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 5.4f, -26.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 6.2f, 0.5f)));
            yield return StartCoroutine(WaitDxrConverge(40));
            float wideFps = lastShotFps;
            float lumaWide = MeasureFrameAvgLuma();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "urp_vr_theatre_wide.png"), "UrpVrTheatreWide", _autoTestTimer));

            // 2. Observer Hall 3P (0.085x)
            if (observerController != null)
            {
                observerController.SetAuditHidden(false);
                stageController.ApplyMode(StageScaleMode.DioramaTable, false);
                lightingDir?.RefreshLiveActLighting();
                observerController.SetZoneMode(ObserverZoneMode.RoomHall);
                previewCamera.SetViewMode(CameraViewMode.ObserverThirdPerson, true);
                observerController.PlaceAtDefaultSpawn(keepYaw: false);
                observerController.SetHallShowcasePose(
                    new Vector3(2.60f, 0.0f, -2.55f),
                    owlYawDeg: -44.0f,
                    camYawDeg: -22.0f,
                    camPitchDeg: 16.4f,
                    armDist: 2.75f,
                    shoulderRightOffset: -1.48f,
                    anchorHeight: 1.54f,
                    showcaseFov: 51.0f);
                SetShotFov(51.0f);
            }
            yield return StartCoroutine(WaitDxrConverge(40));
            float hallFps = lastShotFps;
            float lumaHall = MeasureFrameAvgLuma();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "urp_vr_observer_hall_3p.png"), "UrpVrObserverHall3P", _autoTestTimer));

            // 3. Observer Town 3P (0.45x)
            if (observerController != null)
            {
                previewCamera.SetViewMode(CameraViewMode.ObserverThirdPerson, true);
                observerController.SetZoneMode(ObserverZoneMode.InsideTown);
                lightingDir?.RefreshLiveActLighting();
                observerController.StepSimulatedInput(Vector2.up, 0.55f, run: false);
                SetShotFov(60f);
            }
            yield return StartCoroutine(WaitDxrConverge(40));
            float townFps = lastShotFps;
            float lumaTown = MeasureFrameAvgLuma();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "urp_vr_observer_town_3p.png"), "UrpVrObserverTown3P", _autoTestTimer));

            // 4. Realism A01 + Wet Plaza Closeup (0.085x)
            observerController?.SetAuditHidden(true);
            stageController.ApplyMode(StageScaleMode.DioramaTable, false);
            lightingDir?.RefreshLiveActLighting();
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            SetShotFov(60f);
            camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-3.0f, 3.3f, -11.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-5.2f, 1.4f, -5.6f)));
            yield return StartCoroutine(WaitDxrConverge(40));
            float closeFps = lastShotFps;
            float lumaClose = MeasureFrameAvgLuma();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "urp_vr_realism_closeup.png"), "UrpVrRealismCloseup", _autoTestTimer));

            float dtTotal = Mathf.Max(0.01f, steadyDt);
            int framesRendered = Mathf.Max(1, steadyFrames);
            float avgFps = framesRendered / dtTotal;
            float avgMs = (dtTotal * 1000f) / framesRendered;

            int pinkOrNull = 0;
            foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    pinkOrNull++;
                    Debug.LogWarning($"[V41HdrpDxrAudit][BrokenMat] go={mr.name} mat=EMPTY shader=NONE");
                    continue;
                }
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null ||
                        m.shader.name == "Hidden/InternalErrorShader" ||
                        m.shader.name.Contains("HDRP"))
                    {
                        pinkOrNull++;
                        Debug.LogWarning($"[V42VrUrpAudit][BrokenMat] go={mr.name} mat={(m != null ? m.name : "NULL")} shader={(m != null && m.shader != null ? m.shader.name : "NULL")}");
                    }
                }
            }

            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            int msaaCount = urp != null ? urp.msaaSampleCount : 0;
            bool hdrOn = urp != null && urp.supportsHDR;
            var vol = FindFirstObjectByType<Volume>();
            var prof = vol != null ? (vol.profile ?? vol.sharedProfile) : null;

            bool mbOff = true;
            if (prof != null && prof.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var mbComp))
                mbOff = !mbComp.active || mbComp.intensity.value <= 0.001f;
            bool pass = urp != null && pinkOrNull == 0 && mbOff && Screen.width >= 1920 && Screen.height >= 1080 && avgFps >= 60.0f;
            Debug.Log($"[V42VrUrpAudit] PASS={pass} res={Screen.width}x{Screen.height} motionBlurOff={mbOff} gfxApi={SystemInfo.graphicsDeviceType} gpu=\"{SystemInfo.graphicsDeviceName}\" msaa={msaaCount} hdr={hdrOn} pinkOrNullRenderers={pinkOrNull} avgLuma=({lumaWide:F3},{lumaHall:F3},{lumaTown:F3},{lumaClose:F3}) shotFps=({wideFps:F1},{hallFps:F1},{townFps:F1},{closeFps:F1}) fps={avgFps:F1} frameMs={avgMs:F1}");

            if (observerController != null)
            {
                observerController.SetAuditHidden(false);
                observerController.SetZoneMode(savedZone);
            }
            if (stageController.currentMode != savedScale)
            {
                stageController.ApplyMode(savedScale, false);
            }
            lightingDir?.RefreshLiveActLighting();
            previewCamera.SetViewMode(savedMode, true);
            if (Camera.main != null) Camera.main.fieldOfView = savedFov;
            WeatherTownUserSettings.HideTopLeftHud = prevHide;
            WeatherTownUserSettings.Save();
            showOverlay = prevOverlay;

            Debug.Log("[V42VrUrpAudit] Quitting standalone player cleanly after VR-URP comparison audit.");
            Application.Quit();
        }

        private IEnumerator RunLivingWorldAuditCoroutine(string outDir)
        {
            Directory.CreateDirectory(outDir);
            if (tonightStory == null) tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            if (vrHandRig == null) vrHandRig = FindFirstObjectByType<VRHandGestureRig>();
            var eco = FindFirstObjectByType<LivingTownEcosystemController>();
            var mg = FindFirstObjectByType<TownMiniGamesController>();
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            Transform sr = stageController != null ? stageController.stageRoot : null;

            SetSettingsOpen(false);
            WeatherTownUserSettings.HideTopLeftHud = true;
            showOverlay = false;
            if (tonightStory != null)
            {
                tonightStory.HidePcUtilityBarForAudit = true;
                tonightStory.StopStoryReturnToSandbox();
            }
            eco?.EnsureInitialized();
            mg?.EnsureInitialized();
            vrHandRig?.SetAuditForceHidden(true);

            // 1. Wide Ecosystem Shot (windmills, bunting lines, cats, birds, boats, leaves, plane hoops, sprouts)
            if (observerController != null) observerController.SetAuditHidden(true);
            stageController.ApplyMode(StageScaleMode.DioramaTable, false);
            lightingDir?.RefreshLiveActLighting();
            previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
            if (Camera.main != null) Camera.main.fieldOfView = 42f;
            Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.0f, 7.2f, -21.8f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 3.8f, -1.8f)));
            for (int f = 0; f < 16; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "living_01_ecosystem_wide.png"), "Living01Wide", _autoTestTimer));

            // 2. Run all 5 mini-games + hand clap + bloom sprouts, then capture close-up of cats, blooming sunflowers, boats & A01!
            mg?.AuditRunAllFiveMiniGames();
            eco?.TriggerHandClapWave();
            for (int f = 0; f < 12; f++) yield return new WaitForEndOfFrame();
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(-1.45f, 3.65f, -13.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(-1.60f, 0.95f, -6.4f)));
            for (int f = 0; f < 14; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "living_02_cat_and_sprouts_closeup.png"), "Living02Closeup", _autoTestTimer));

            // 3. Sky mini-games showcase: glowing constellation rays, 3 lit gold hoops, flying paper plane trail & confetti
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.35f, 6.85f, -18.2f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 5.4f, -2.5f)));
            for (int f = 0; f < 14; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "living_03_minigame_plane_and_star.png"), "Living03MiniGames", _autoTestTimer));

            // 4. Open-Palm VR hand summoning birds + butterflies + spinning charged windmills
            vrHandRig?.SetAuditForceHidden(false);
            Vector3 palmPos = new Vector3(0.25f, 4.15f, -6.20f);
            vrHandRig?.SetAuditPalmSummon(true, palmPos);
            eco?.TriggerPalmBirdSummon(palmPos);
            previewCamera.xrOriginRoot.position = sr.TransformPoint(new Vector3(0.60f, 5.20f, -15.6f)) - camOff;
            previewCamera.LookAtWorldPoint(sr.TransformPoint(new Vector3(0.0f, 3.85f, -4.5f)));

            float t0 = Time.realtimeSinceStartup;
            int f0 = Time.frameCount;
            for (int f = 0; f < 36; f++) yield return new WaitForEndOfFrame();
            float fps = Mathf.Max(1, Time.frameCount - f0) / Mathf.Max(0.001f, Time.realtimeSinceStartup - t0);
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "living_04_hand_palm_birds_and_wind.png"), "Living04PalmBirds", _autoTestTimer));
            vrHandRig?.ClearAuditHandOverride();

            // 5. Camera forward airwall test (Item 5) + Left-Edge Mini-Games Drawer capture (Item 11) + HangingRaindrops count (Item 7)
            previewCamera.FocusOnStagePoint(new Vector3(0.0f, 5.4f, -24.0f), new Vector3(0.0f, 5.0f, 0.0f));
            Vector3 startCamWorld = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            bool fwdBlocked = false;
            for (int step = 0; step < 30; step++)
            {
                if (previewCamera.DollyFreeCamera(0.28f)) fwdBlocked = true;
            }
            Vector3 endCamWorld = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            float fwdAdvance = Vector3.Distance(startCamWorld, endCamWorld);
            int dropCount = FindObjectsByType<HangingRaindropPhysics>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            Debug.Log($"[CameraForwardAudit] PASS={(fwdAdvance > 4.0f)} advance={fwdAdvance:F2}m blocked={fwdBlocked} lastHit={previewCamera.LastHitColliderName} hangingRaindrops={dropCount}");

            WeatherTownUserSettings.HideTopLeftHud = false;
            showOverlay = false;
            _leftMiniGameDrawerOpen = true;
            _leftDrawerSlide01 = 1f;
            previewCamera.FocusOnStagePoint(new Vector3(0.0f, 5.4f, -26.2f), new Vector3(0.0f, 6.2f, 0.5f));
            for (int f = 0; f < 10; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "living_05_left_drawer.png"), "Living05LeftDrawer", _autoTestTimer));
            _leftMiniGameDrawerOpen = false;
            WeatherTownUserSettings.HideTopLeftHud = true;

            // Targeted close-up visual audit shots for the 13 fixes (Items 4, 6, 7, 8, 9, 10, 11, 12, 13)!
            previewCamera.FocusOnStagePoint(new Vector3(-2.65f, 1.55f, -11.35f), new Vector3(-2.45f, 0.35f, -7.85f));
            for (int f = 0; f < 8; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "verify_cat_boat_pot_close.png"), "VerifyCatBoatPot", _autoTestTimer));

            previewCamera.FocusOnStagePoint(new Vector3(-1.85f, 5.10f, -12.80f), new Vector3(-5.80f, 3.60f, -6.40f));
            for (int f = 0; f < 8; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "verify_windmill_bird_close.png"), "VerifyWindmillBird", _autoTestTimer));

            previewCamera.FocusOnStagePoint(new Vector3(-2.45f, 2.35f, -7.25f), new Vector3(0.15f, 2.15f, -3.55f));
            for (int f = 0; f < 8; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "verify_wall_light_fix.png"), "VerifyWallLightFix", _autoTestTimer));

            // Close-up of A01 crafting pose (Item 8) + new rounded anti-clipping SpeechBubble (Items 4 & 10)
            var xmActor = FindObjectsByType<PaperPuppetActor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(p => p != null && p.name.IndexOf("Xiaoman", StringComparison.OrdinalIgnoreCase) >= 0);
            var xxActor = FindObjectsByType<PaperPuppetActor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(p => p != null && p.name.IndexOf("Xiaoxia", StringComparison.OrdinalIgnoreCase) >= 0);
            // Simulate Act 0 -> Act 1 transition first (WalkFlat -> IdleCraft) then capture front close-up of Xiaoman's chest & arms!
            if (xmActor != null)
            {
                xmActor.SnapToPose(new Vector3(-6.75f, 0.16f, -5.42f), true, PuppetMotionState.WalkFlat);
                for (int f = 0; f < 4; f++) yield return new WaitForEndOfFrame();
                xmActor.DetachUmbrella(stageController.stageRoot, new Vector3(-4.95f, 0.03f, -8.55f));
                xmActor.SnapToPose(new Vector3(-6.75f, 0.16f, -5.42f), true, PuppetMotionState.IdleCraft);
                xmActor.LookAtStageLocalPoint(new Vector3(-7.05f, 0.16f, -6.55f));
            }
            if (xxActor != null && tonightStory != null)
            {
                var bub = tonightStory.gameObject.GetComponent<PuppetSpeechBubble>();
                if (bub == null) bub = tonightStory.gameObject.AddComponent<PuppetSpeechBubble>();
                bub.Initialize(stageController.stageRoot, xxActor, new Color(0.86f, 0.42f, 0.24f, 1f), 2.30f);
                bub.ShowLine("小夏", "……原来你连最后一次道别，都不愿见我一面吗。", 8.0f, immediate: true);
            }
            // Close-up straight facing Xiaoman's front torso & both arms behind A01 desk (matching User Image 1 angle)
            previewCamera.FocusOnStagePoint(new Vector3(-7.10f, 1.38f, -6.92f), new Vector3(-6.75f, 1.08f, -5.42f));
            for (int f = 0; f < 10; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "verify_a01_craft_close.png"), "VerifyA01CraftClose", _autoTestTimer));

            previewCamera.FocusOnStagePoint(new Vector3(-0.20f, 2.05f, -10.85f), new Vector3(0.55f, 1.55f, -7.25f));
            for (int f = 0; f < 8; f++) yield return new WaitForEndOfFrame();
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "verify_bubble_close.png"), "VerifyBubbleClose", _autoTestTimer));

            // Audit default 1P Observer entry into the miniature town (Item 5)
            var obs = FindFirstObjectByType<ObserverCharacterController>();
            float obsAdvance = 0f;
            if (obs != null)
            {
                previewCamera.SetViewMode(CameraViewMode.ObserverFirstPerson, immediate: true);
                obs.SetZoneMode(ObserverZoneMode.RoomHall);
                Vector3 obsStart = obs.transform.position;
                for (int s = 0; s < 40; s++)
                {
                    obs.StepSimulatedInput(new Vector2(0f, 1f), 0.05f, run: true);
                }
                obsAdvance = Vector3.Distance(obsStart, obs.transform.position);
                previewCamera.SetViewMode(CameraViewMode.FreeRoam, immediate: true);
            }
            Debug.Log($"[ObserverEntryAudit] PASS={(obsAdvance >= 2.0f)} advance={obsAdvance:F2}m");
            Debug.Log($"[TripoPropsAudit] catPrefab={(eco != null && eco.tripoCatPrefab != null)} boatPrefab={(eco != null && eco.tripoBoatPrefab != null)} birdPrefab={(eco != null && eco.tripoBirdPrefab != null)}");

            // Verify zero pink/HDRP materials across all newly spawned ecosystem & mini-game renderers
            int pinkOrNull = 0;
            foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (mr == null || !mr.enabled) continue;
                var mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0) { pinkOrNull++; continue; }
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader" || m.shader.name.Contains("HDRP"))
                    {
                        pinkOrNull++;
                        Debug.LogWarning($"[LivingWorldAudit][BrokenMat] go={mr.name} mat={(m != null ? m.name : "NULL")}");
                    }
                }
            }

            int wCnt = eco != null ? eco.WindmillCount : 0;
            int cCnt = eco != null ? eco.CatCount : 0;
            int bCnt = eco != null ? eco.BirdCount : 0;
            int bfCnt = eco != null ? eco.ButterflyCount : 0;
            int btCnt = eco != null ? eco.BoatCount : 0;
            int bnCnt = eco != null ? eco.BuntingCount : 0;
            int chCnt = eco != null ? eco.ChimeCount : 0;
            int clapCnt = eco != null ? eco.ClapTriggerCount : 0;
            int mgDone = mg != null ? mg.CompletedCount : 0;

            int actorsWithCtrl = 0;
            int xmClips = 0;
            int xxClips = 0;
            foreach (var p in FindObjectsByType<PaperPuppetActor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p == null || p.tripoAnimator == null || p.tripoAnimator.runtimeAnimatorController == null) continue;
                actorsWithCtrl++;
                int cc = p.tripoAnimator.runtimeAnimatorController.animationClips != null ? p.tripoAnimator.runtimeAnimatorController.animationClips.Length : 0;
                if (p.name.IndexOf("Xiaoman", StringComparison.OrdinalIgnoreCase) >= 0) xmClips = cc;
                else if (p.name.IndexOf("Xiaoxia", StringComparison.OrdinalIgnoreCase) >= 0) xxClips = cc;
            }
            Debug.Log($"[TripoAnimAudit] actorsWithController={actorsWithCtrl} xiaomanClips={xmClips} xiaoxiaClips={xxClips}");

            bool pass = pinkOrNull == 0 && wCnt >= 4 && cCnt >= 3 && bCnt >= 3 && bfCnt >= 2 && btCnt >= 2 && bnCnt >= 3 && chCnt >= 2 && mgDone == 5 && clapCnt >= 1 && fps >= 60f;
            Debug.Log($"[LivingWorldAudit] PASS={pass} pinkOrNullRenderers={pinkOrNull} windmills={wCnt} cats={cCnt} birds={bCnt} butterflies={bfCnt} boats={btCnt} buntings={bnCnt} chimes={chCnt} miniGamesCompleted={mgDone}/5 clapCount={clapCnt} fps={fps:F1}");
            Application.Quit();
        }

        private IEnumerator RunStoryActsAuditCoroutine(string outDir)
        {
            Directory.CreateDirectory(outDir);
            if (tonightStory == null) tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            if (vrHandRig == null) vrHandRig = FindFirstObjectByType<VRHandGestureRig>();
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            Transform sr = stageController != null ? stageController.stageRoot : null;

            SetSettingsOpen(false);
            WeatherTownUserSettings.HideTopLeftHud = true;
            showOverlay = false;
            if (tonightStory != null) tonightStory.HidePcUtilityBarForAudit = true;

            float steadyDt = 0f;
            int steadyFrames = 0;

            void SetShotFov(float fov)
            {
                if (Camera.main == null) return;
                Camera.main.fieldOfView = fov;
                if (Camera.main.usePhysicalProperties)
                {
                    Camera.main.focalLength = Camera.FieldOfViewToFocalLength(fov, Camera.main.sensorSize.y);
                }
            }

            void ApplyHall1PVr()
            {
                if (observerController == null) return;
                observerController.SetAuditHidden(false);
                stageController.ApplyMode(StageScaleMode.DioramaTable, false);
                lightingDir?.RefreshLiveActLighting();
                observerController.SetZoneMode(ObserverZoneMode.RoomHall);
                previewCamera.SetViewMode(CameraViewMode.ObserverFirstPerson, true);
                observerController.SetHallFirstPersonVrPose(
                    new Vector3(0.0f, 0.0f, -4.35f),
                    camYawDeg: 0.0f,
                    camPitchDeg: 1.5f,
                    fovDeg: 56.0f);
                SetShotFov(56.0f);
            }

            void ApplyFreeRoamStageShot(Vector3 stageCamPos, Vector3 stageLookTarget, float fov)
            {
                if (sr == null || Camera.main == null || previewCamera == null) return;
                observerController?.SetAuditHidden(true);
                stageController.ApplyMode(StageScaleMode.DioramaTable, false);
                lightingDir?.RefreshLiveActLighting();
                previewCamera.SetViewMode(CameraViewMode.FreeRoam, true);
                SetShotFov(fov);
                Vector3 camOff = Camera.main.transform.position - previewCamera.xrOriginRoot.position;
                previewCamera.xrOriginRoot.position = sr.TransformPoint(stageCamPos) - camOff;
                previewCamera.LookAtWorldPoint(sr.TransformPoint(stageLookTarget));
            }

            IEnumerator WaitConverge(int frames = 22)
            {
                for (int w = 0; w < 6; w++) yield return new WaitForEndOfFrame();
                float t0 = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                for (int f = 0; f < frames; f++) yield return new WaitForEndOfFrame();
                steadyDt += Mathf.Max(0.001f, Time.realtimeSinceStartup - t0);
                steadyFrames += Mathf.Max(1, Time.frameCount - f0);
            }

            IEnumerator StepRealTimeSeconds(float seconds, int minFrames = 14)
            {
                float elapsed = 0f;
                int frames = 0;
                float t0 = Time.realtimeSinceStartup;
                int f0 = Time.frameCount;
                int maxFrames = Mathf.Max(360, Mathf.CeilToInt(seconds * 160f));
                while ((elapsed < seconds || frames < minFrames) && frames < maxFrames)
                {
                    yield return new WaitForEndOfFrame();
                    elapsed += Time.deltaTime;
                    frames++;
                }
                steadyDt += Mathf.Max(0.001f, Time.realtimeSinceStartup - t0);
                steadyFrames += Mathf.Max(1, Time.frameCount - f0);
            }

            // 0. Camera Descent Test in ObserverFirstPerson (Q / Ctrl / C / PgDn)
            vrHandRig?.SetAuditForceHidden(false);
            ApplyHall1PVr();
            tonightStory?.StopStoryReturnToSandbox();
            yield return StartCoroutine(WaitConverge(10));
            float camYBefore = Camera.main != null ? Camera.main.transform.position.y : 0f;
            if (observerController != null)
            {
                observerController.StepVerticalCameraAdjust(-1f, 0.65f);
            }
            yield return StartCoroutine(WaitConverge(10));
            float camYAfter = Camera.main != null ? Camera.main.transform.position.y : 0f;
            float camDropM = camYBefore - camYAfter;
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_cam_lowered_view.png"), "RehearsalCamLowered", _autoTestTimer));

            // 1. LIVE REHEARSAL START: Act00 Closed Red Curtain (0 buildings, zero protruding terrace/puppets!)
            ApplyHall1PVr();
            var musicSeen = new System.Collections.Generic.HashSet<string>();
            float maxSpotDevDeg = 0f;
            tonightStory?.StartStory();
            yield return StartCoroutine(WaitConverge(12));
            int b0 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            float curtainClosedVal = tonightStory != null ? tonightStory.GetCurtainOpen01() : 1f;
            if (tonightStory != null) musicSeen.Add(tonightStory.GetCurrentMusicCueName());
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_01_curtain_closed.png"), "Rehearsal01Closed", _autoTestTimer));

            // 2. LIVE REHEARSAL: Curtain physically parts + Xiaoman & Xiaoxia walk from wings + spotlights follow!
            tonightStory?.RehearsalTriggerNextStep();
            yield return StartCoroutine(StepRealTimeSeconds(4.2f, 30));
            int b0Part = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            float curtainPartVal = tonightStory != null ? tonightStory.GetCurtainOpen01() : 0f;
            if (tonightStory != null) maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg());
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_02_live_wings_followspot.png"), "Rehearsal02Wings", _autoTestTimer));

            // 3. LIVE REHEARSAL: Act0 — ONLY A01 Umbrella Workshop pops up + Xiaoman walks around craft table into A01!
            tonightStory?.AdvanceCurrentBeatImmediate();
            yield return StartCoroutine(StepRealTimeSeconds(4.8f, 30));
            int b1 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_03_live_a01_popup_inside.png"), "Rehearsal03A01", _autoTestTimer));

            // 4. LIVE REHEARSAL: Act1 — B01 Red Art Studio & C01 Paper Workshop pop up + spotlights lock on craft studios! (5 bld)
            tonightStory?.AdvanceCurrentBeatImmediate();
            yield return StartCoroutine(StepRealTimeSeconds(3.4f, 26));
            int b3 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_04_live_craft_b01_c01.png"), "Rehearsal04Craft", _autoTestTimer));

            // 5. LIVE REHEARSAL: Act2 Start — ONLY Central Market B04/B02/B03 + Warm Festoons/Smoke/Fireflies! (8 bld; NO clocktower or rain clouds yet!)
            tonightStory?.AdvanceCurrentBeatImmediate();
            yield return StartCoroutine(StepRealTimeSeconds(3.6f, 26));
            int b5 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_05_live_market_glow.png"), "Rehearsal05Market", _autoTestTimer));

            // 6. LIVE REHEARSAL: Act2 Midnight Shutter Beat — ONLY Upper Clock Terrace + D01 Clocktower + 3 Rain Clouds! (9 bld)
            tonightStory?.RehearsalUnlockRevealLayer(6);
            yield return StartCoroutine(StepRealTimeSeconds(2.8f, 24));
            int b6 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_06_live_clocktower_rain.png"), "Rehearsal06Clock", _autoTestTimer));

            // 7. LIVE REHEARSAL: Act3 -> Act4 Imbalance (D02 + Hanging Umbrellas + Sky Stars + Golden Sun + Front Rim + Whipping Spotlights! 10 bld)
            tonightStory?.AdvanceCurrentBeatImmediate(); // -> Act3 (Layer 7)
            yield return StartCoroutine(StepRealTimeSeconds(0.5f, 8));
            tonightStory?.AdvanceCurrentBeatImmediate(); // -> Act4 (Layer 8)
            yield return StartCoroutine(StepRealTimeSeconds(0.5f, 8));
            tonightStory?.RehearsalTriggerNextStep();    // -> Trigger Imbalance!
            yield return StartCoroutine(StepRealTimeSeconds(3.2f, 24));
            int b8 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_07_live_imbalance_whip.png"), "Rehearsal07Imbalance", _autoTestTimer));

            // 8. LIVE REHEARSAL: Let go of Sun -> One-Sqm Umbrella Reunion (Layer 8 = 10 bld, all 4 spotlights converge into golden halo!)
            tonightStory?.SetupAuditSnapshot(TonightAct.Act4_PartCloudsAndOneSqm, 268f, showImbalance: false);
            yield return StartCoroutine(StepRealTimeSeconds(1.8f, 20));
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_08_live_onesqm_converge.png"), "Rehearsal08Reunion", _autoTestTimer));

            // 9. LIVE REHEARSAL: Act5 — East Mid Terrace + C02 + BR1 Bridge pop up + sweeping follow-spots! (Layer 9 = 11 bld)
            tonightStory?.SetupOpeningAuditSnapshot(5);
            yield return StartCoroutine(StepRealTimeSeconds(1.8f, 20));
            int b9 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_09_live_east_alley_bridge.png"), "Rehearsal09Bridge", _autoTestTimer));

            // 10. LIVE REHEARSAL: Act6 -> Act7 Finale (Layer 11 = All 13/13 buildings + High Terraces + Paper Forest + High-Sky Cranes!)
            tonightStory?.AdvanceCurrentBeatImmediate(); // -> Act6 (triggers FinaleCranes music + Layer 10)
            yield return StartCoroutine(StepRealTimeSeconds(0.5f, 8));
            tonightStory?.SetupAuditSnapshot(TonightAct.Act7_LiftLastCloudFinale, 412f);
            yield return StartCoroutine(StepRealTimeSeconds(1.8f, 20));
            int b11 = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
            float minCraneY = tonightStory != null ? tonightStory.GetMinActiveCraneAltitude() : 0f;
            float activeMusicVol = tonightStory != null ? tonightStory.GetActiveMusicVolume() : 0f;
            if (tonightStory != null) { musicSeen.Add(tonightStory.GetCurrentMusicCueName()); maxSpotDevDeg = Mathf.Max(maxSpotDevDeg, tonightStory.GetSpotlightDeviationDeg()); }
            yield return StartCoroutine(CaptureEndOfFramePng(Path.Combine(outDir, "rehearsal_10_live_finale_cranes.png"), "Rehearsal10Finale", _autoTestTimer));

            // Route Clearance Assertion: no waypoint enters front-south bush arc (z < -8.5 && x > 1.5)
            bool routeClearOk = false;
            if (tonightStory != null)
            {
                var route = tonightStory.GetRoutePlazaToS3Clear();
                if (route != null && route.Length > 0)
                {
                    routeClearOk = true;
                    for (int ri = 0; ri < route.Length; ri++)
                    {
                        Vector3 p = route[ri];
                        if (p.z < -8.5f && p.x > 1.5f)
                        {
                            routeClearOk = false;
                            break;
                        }
                    }
                }
            }

            // Universal Touch Reactor Runtime Audit (non-story stars, buildings, clocktower, balloon, festoon, fireflies)
            var touchReactor = FindFirstObjectByType<StageUniversalTouchReactor>();
            int touchReactions = 0;
            if (touchReactor != null)
            {
                string[] probeTargets = { "Star_04", "06a_Building_A01", "06c_Building_D01", "12f_Sky_Balloon_West", "Festoon", "Fireflies" };
                for (int pi = 0; pi < probeTargets.Length; pi++)
                {
                    if (touchReactor.SimulateTouchAtTargetName(probeTargets[pi])) touchReactions++;
                }
            }

            int pinkOrNull = 0;
            foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0) { pinkOrNull++; continue; }
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || m.shader == null ||
                        m.shader.name == "Hidden/InternalErrorShader" ||
                        m.shader.name.Contains("HDRP"))
                    {
                        pinkOrNull++;
                        Debug.LogWarning($"[StoryActsAudit][BrokenMat] go={mr.name} mat={(m != null ? m.name : "NULL")} shader={(m != null && m.shader != null ? m.shader.name : "NULL")}");
                    }
                }
            }

            bool progressiveOk = b0 == 0 && b0Part == 0 && b1 == 1 && b3 == 5 && b5 == 8 && b6 == 9 && b8 == 10 && b9 == 11 && b11 == 13 &&
                                 curtainClosedVal <= 0.01f && curtainPartVal >= 0.45f;
            bool featuresOk = camDropM >= 0.35f && musicSeen.Count >= 4 && activeMusicVol > 0.05f && maxSpotDevDeg >= 6.0f;
            float avgFps = steadyFrames / Mathf.Max(0.01f, steadyDt);
            bool pass = tonightStory != null && pinkOrNull == 0 && Screen.width >= 1920 && Screen.height >= 1080 &&
                        avgFps >= 60.0f && progressiveOk && featuresOk && touchReactions >= 6 && routeClearOk && minCraneY >= 8.2f;
            Debug.Log($"[StoryActsAudit] PASS={pass} res={Screen.width}x{Screen.height} shots=11 camDropM={camDropM:F2} musicCues={musicSeen.Count} musicVol={activeMusicVol:F2} maxSpotDevDeg={maxSpotDevDeg:F1} progressive={progressiveOk} bldLayers=({b0},{b0Part},{b1},{b3},{b5},{b6},{b8},{b9},{b11}) touchReactions={touchReactions} routeClear={routeClearOk} minCraneY={minCraneY:F2} fps={avgFps:F1} pinkOrNullRenderers={pinkOrNull}");
            Application.Quit();
        }

        private IEnumerator RunRehearsalVideoCoroutine(string outMp4Path)
        {
            if (tonightStory == null) tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            if (vrHandRig == null) vrHandRig = FindFirstObjectByType<VRHandGestureRig>();
            if (audioSynth == null) audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            if (storyDirector != null) storyDirector.storyModeEnabled = false;

            SetSettingsOpen(false);
            showOverlay = false;
            if (tonightStory != null) tonightStory.HidePcUtilityBarForAudit = true;
            vrHandRig?.SetAuditForceHidden(true);

            string outDir = Path.GetDirectoryName(outMp4Path);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

            string wingetFfmpeg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe");
            string ffmpegExe = File.Exists(wingetFfmpeg) ? wingetFfmpeg : "ffmpeg";
            string tempVideoPath = Path.Combine(outDir ?? ".", "_rehearsal_tmp_video.mp4");
            string tempWavPath = Path.Combine(outDir ?? ".", "_rehearsal_tmp_audio.wav");

            // Setup Hall 1P Showcase framing
            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            observerController?.SetAuditHidden(false);
            stageController.ApplyMode(StageScaleMode.DioramaTable, false);
            lightingDir?.RefreshLiveActLighting();
            observerController?.SetZoneMode(ObserverZoneMode.RoomHall);
            previewCamera.SetViewMode(CameraViewMode.ObserverFirstPerson, true);
            observerController?.SetHallFirstPersonVrPose(new Vector3(0.0f, 0.0f, -4.35f), camYawDeg: 0.0f, camPitchDeg: 1.5f, fovDeg: 56.0f);
            if (Camera.main != null)
            {
                Camera.main.fieldOfView = 56.0f;
                if (Camera.main.usePhysicalProperties) Camera.main.focalLength = Camera.FieldOfViewToFocalLength(56.0f, Camera.main.sensorSize.y);
            }

            // Warmup 12 frames so HDRP auto-exposure & reflections settle
            for (int i = 0; i < 12; i++) yield return new WaitForEndOfFrame();

            const int fps = 30;
            Time.captureFramerate = fps;
            int w = Screen.width;
            int h = Screen.height;
            var frameTex = new Texture2D(w, h, TextureFormat.RGB24, false);
            byte[] rawBuf = new byte[w * h * 3];
            int totalFrames = 0;

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = ffmpegExe,
                Arguments = $"-y -f rawvideo -vcodec rawvideo -pix_fmt rgb24 -s {w}x{h} -r {fps} -i - -vf vflip -c:v libx264 -preset fast -crf 19 -pix_fmt yuv420p -movflags +faststart \"{tempVideoPath}\"",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            var ffProc = System.Diagnostics.Process.Start(psi);
            ffProc.ErrorDataReceived += (_, __) => { };
            ffProc.BeginErrorReadLine();
            Stream stdin = ffProc.StandardInput.BaseStream;

            IEnumerator RecordFrames(int count, Action<int> perFrameTick = null)
            {
                for (int f = 0; f < count; f++)
                {
                    perFrameTick?.Invoke(f);
                    yield return new WaitForEndOfFrame();
                    frameTex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    frameTex.GetRawTextureData<byte>().CopyTo(rawBuf);
                    stdin.Write(rawBuf, 0, rawBuf.Length);
                    audioSynth?.CaptureAudioFrame();
                    totalFrames++;
                }
            }

            IEnumerator RecordUntil(float maxSec, Func<bool> stopCond, Action<int> perFrameTick = null)
            {
                int maxFrames = Mathf.Max(1, Mathf.RoundToInt(maxSec * fps));
                for (int f = 0; f < maxFrames; f++)
                {
                    if (stopCond != null && stopCond()) break;
                    perFrameTick?.Invoke(f);
                    yield return new WaitForEndOfFrame();
                    frameTex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                    frameTex.GetRawTextureData<byte>().CopyTo(rawBuf);
                    stdin.Write(rawBuf, 0, rawBuf.Length);
                    audioSynth?.CaptureAudioFrame();
                    totalFrames++;
                }
            }

            void LogStage(string tag)
            {
                int bld = tonightStory != null ? tonightStory.GetVisibleBuildingMeshCount() : -1;
                string actName = tonightStory != null ? tonightStory.CurrentAct.ToString() : "None";
                Debug.Log($"[RehearsalVideo][Stage] {tag} t={totalFrames / (float)fps:F1}s act={actName} bld={bld}");
            }

            // Start synced offline audio right before StartStory() so OvertureVelvet begins cleanly at frame 0
            audioSynth?.BeginOfflineAudioCapture(fps);
            tonightStory?.StartStory();
            LogStage("01_Act00_Closed");

            // 1. Act00 Closed Red Curtain (1.5s < 2.2s auto-part) -> Curtain Parts & Wing Entrances -> Opening Chat!
            yield return StartCoroutine(RecordFrames(45));
            tonightStory?.RehearsalTriggerBeaconExact("act00_curtain");
            LogStage("02_Act00_Parting");
            yield return StartCoroutine(RecordUntil(13.5f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act0_PrologueRainOnStrings));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act0_PrologueRainOnStrings);
            LogStage("03_Act0_A01Popup");

            // 2. Act0 A01 Popup + Moon Touch (Layer 2) + Spotlights Ignite
            yield return StartCoroutine(RecordUntil(7.0f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act0_moon"));
            yield return StartCoroutine(RecordFrames(24));
            tonightStory?.RehearsalTriggerBeaconExact("act0_moon"); // Layer 2 (A02/A03/S1)
            yield return StartCoroutine(RecordFrames(60));
            tonightStory?.RehearsalTriggerBeaconExact("act0_wave"); // 4 spotlights ignite!
            yield return StartCoroutine(RecordUntil(3.5f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act1_SecretPaintedSun));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act1_SecretPaintedSun);
            LogStage("04_Act1_CraftStudios");

            // 3. Act1 Craft Delivery (Layer 3 B01/C01 -> Layer 4 B04/B02 -> Layer 5 B03/Festoons/Fireflies)
            yield return StartCoroutine(RecordFrames(75));
            tonightStory?.RehearsalTriggerBeaconExact("act1_b01_pigment"); // -> Layer 4 (B04/B02)
            yield return StartCoroutine(RecordFrames(96));
            tonightStory?.RehearsalTriggerBeaconExact("act1_c01_paper");   // -> Layer 5 (B03 + festoons + fireflies)
            yield return StartCoroutine(RecordUntil(7.0f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act2_WindowMisunderstanding));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act2_WindowMisunderstanding);
            LogStage("05_Act2_MarketLit");

            // 4. Act2 Window Misunderstanding (Layer 5 lit market -> knock -> act2_shutter -> Layer 6 ONLY D01 Clocktower & 3 Rain Clouds!)
            yield return StartCoroutine(RecordUntil(11.0f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act2_knock"));
            yield return StartCoroutine(RecordFrames(20));
            tonightStory?.RehearsalTriggerBeaconExact("act2_knock");
            yield return StartCoroutine(RecordFrames(45));
            tonightStory?.RehearsalTriggerBeaconExact("act2_shutter"); // -> Layer 6 (D01 + 3 Rain Clouds!)
            LogStage("06_Act2_ClocktowerRain");
            yield return StartCoroutine(RecordUntil(6.5f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act3_ThresholdAndPlane));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act3_ThresholdAndPlane);
            LogStage("07_Act3_PlaneChoice");

            // 5. Act3 Threshold & Glowing Paper Plane (Layer 7: D02 + Hanging Umbrellas + Fly-Bars + Stars/Planes)
            yield return StartCoroutine(RecordUntil(6.5f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act3_branch_plane"));
            yield return StartCoroutine(RecordFrames(24));
            tonightStory?.RehearsalTriggerBeaconExact("act3_branch_plane");
            yield return StartCoroutine(RecordUntil(8.0f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act4_PartCloudsAndOneSqm));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act4_PartCloudsAndOneSqm);
            LogStage("08_Act4_SunImbalance");

            // 6. Act4 Sun Imbalance Whip -> Let Go -> Cloud Part -> 3 Hero Stars -> One-Sqm Umbrella Reunion (Layer 8)
            yield return StartCoroutine(RecordFrames(45));
            tonightStory?.RehearsalTriggerBeaconExact("act4_sun_tempt"); // Imbalance whip!
            yield return StartCoroutine(RecordFrames(84));
            tonightStory?.RehearsalTriggerBeaconExact("act4_sun_letgo");
            yield return StartCoroutine(RecordFrames(42));
            tonightStory?.RehearsalTriggerBeaconExact("act4_cloud1"); // cloud part 1/2
            yield return StartCoroutine(RecordFrames(36));
            tonightStory?.RehearsalTriggerBeaconExact("act4_cloud1"); // cloud part 2/2 -> stars
            yield return StartCoroutine(RecordUntil(2.5f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act4_star_0"));
            yield return StartCoroutine(RecordFrames(18));
            tonightStory?.RehearsalTriggerBeaconExact("act4_star_0");
            yield return StartCoroutine(RecordFrames(24));
            tonightStory?.RehearsalTriggerBeaconExact("act4_star_1");
            yield return StartCoroutine(RecordFrames(24));
            tonightStory?.RehearsalTriggerBeaconExact("act4_star_2"); // -> One-Sqm Umbrella Reunion!
            LogStage("09_Act4_OneSqmReunion");
            yield return StartCoroutine(RecordUntil(8.5f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act5_BridgeAndClocktower));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act5_BridgeAndClocktower);
            LogStage("10_Act5_BridgeCamDrop");

            // 7. Act5 East Alley & Timber Arch Bridge (Layer 9) + Live Smooth Camera Descent Showcase!
            yield return StartCoroutine(RecordFrames(36, f => observerController?.StepVerticalCameraAdjust(-1f, (1f / fps) * 0.45f)));
            yield return StartCoroutine(RecordUntil(9.5f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act5_bridge"));
            tonightStory?.RehearsalTriggerBeaconExact("act5_bridge");
            yield return StartCoroutine(RecordFrames(36));
            tonightStory?.RehearsalTriggerBeaconExact("act5_clock"); // midnight bell!
            yield return StartCoroutine(RecordFrames(36, f => observerController?.StepVerticalCameraAdjust(1f, (1f / fps) * 0.45f)));
            yield return StartCoroutine(RecordUntil(6.0f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act6_CranesAndFarewellTerrace));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act6_CranesAndFarewellTerrace);
            LogStage("11_Act6_FarewellCranes");

            // 8. Act6 High Farewell Terrace (Layer 10) -> Cranes & Paper Mountain Forest (Layer 11)
            yield return StartCoroutine(RecordUntil(8.5f, () => tonightStory != null && tonightStory.ActiveBeaconId == "act6_cranes"));
            tonightStory?.RehearsalTriggerBeaconExact("act6_cranes"); // -> Layer 11 Forest + 5 Cranes flight!
            yield return StartCoroutine(RecordFrames(54));
            tonightStory?.RehearsalTriggerBeaconExact("act6_umbrella");
            yield return StartCoroutine(RecordUntil(6.0f, () => tonightStory != null && tonightStory.CurrentAct == TonightAct.Act7_LiftLastCloudFinale));
            tonightStory?.RehearsalEnsureAct(TonightAct.Act7_LiftLastCloudFinale);
            LogStage("12_Act7_Finale");

            // 9. Act7 Lift Last Cloud Finale & Curtain Call
            yield return StartCoroutine(RecordFrames(36));
            tonightStory?.RehearsalTriggerBeaconExact("act7_lift_cloud");
            yield return StartCoroutine(RecordFrames(135)); // 4.5s serene finale hold
            LogStage("13_End");

            // Finalize video pipe & mux synced audio
            try { stdin.Flush(); stdin.Close(); } catch { }
            ffProc.WaitForExit(30000);
            int vidExit = ffProc.ExitCode;
            ffProc.Dispose();
            Destroy(frameTex);
            Time.captureFramerate = 0;

            bool wavOk = audioSynth != null && audioSynth.FinishOfflineAudioCaptureToWav(tempWavPath);
            bool muxOk = false;
            if (vidExit == 0 && File.Exists(tempVideoPath) && wavOk && File.Exists(tempWavPath))
            {
                var muxPsi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = ffmpegExe,
                    Arguments = $"-y -i \"{tempVideoPath}\" -i \"{tempWavPath}\" -c:v copy -c:a aac -b:a 192k -shortest -movflags +faststart \"{outMp4Path}\"",
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                var muxProc = System.Diagnostics.Process.Start(muxPsi);
                muxProc.ErrorDataReceived += (_, __) => { };
                muxProc.BeginErrorReadLine();
                muxProc.WaitForExit(30000);
                muxOk = muxProc.ExitCode == 0 && File.Exists(outMp4Path);
                muxProc.Dispose();
            }

            try { if (File.Exists(tempVideoPath)) File.Delete(tempVideoPath); } catch { }
            try { if (File.Exists(tempWavPath)) File.Delete(tempWavPath); } catch { }

            long fileBytes = File.Exists(outMp4Path) ? new FileInfo(outMp4Path).Length : 0;
            bool ok = muxOk && fileBytes > 500000;
            Debug.Log($"[RehearsalVideo] PASS={ok} res={w}x{h} fps={fps} frames={totalFrames} durSec={totalFrames / (float)fps:F1} wavOk={wavOk} bytes={fileBytes} path={outMp4Path}");
            Application.Quit();
        }

        private static int CountTopLeftHudBluePixels()
        {
            int w = Screen.width;
            int h = Screen.height;
            int xMax = Mathf.Min(530, w);
            int yTopMin = 14;
            int yTopMax = Mathf.Min(48, h);
            if (xMax <= 16 || yTopMax <= yTopMin) return 0;

            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] pixels = tex.GetPixels32();
            Destroy(tex);

            int count = 0;
            for (int yTop = yTopMin; yTop < yTopMax; yTop++)
            {
                int row = (h - 1 - yTop) * w;
                for (int x = 16; x < xMax; x++)
                {
                    Color32 c = pixels[row + x];
                    if (c.b >= 68 && (c.b - c.r) >= 24)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private static void ComputeStageLightingMetrics(Color32[] pixels, int w, int h, out float centerMean, out float surroundMean, out float centerP15, out float centerP95)
        {
            double cSum = 0d;
            int cCnt = 0;
            double sSum = 0d;
            int sCnt = 0;
            int[] hist = new int[256];

            int step = Mathf.Max(1, w / 320);
            for (int y = 0; y < h; y += step)
            {
                float ny = y / (float)Mathf.Max(1, h - 1);
                int row = y * w;
                for (int x = 0; x < w; x += step)
                {
                    float nx = x / (float)Mathf.Max(1, w - 1);
                    Color32 c = pixels[row + x];
                    float lum = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

                    bool inHud = nx < 0.45f && ny > 0.80f;
                    bool inSurround = !inHud && (nx < 0.11f || nx > 0.89f || ny < 0.08f);
                    bool inCenter = nx >= 0.27f && nx <= 0.73f && ny >= 0.24f && ny <= 0.76f;

                    if (inSurround)
                    {
                        sSum += lum;
                        sCnt++;
                    }
                    else if (inCenter)
                    {
                        cSum += lum;
                        cCnt++;
                        int bin = Mathf.Clamp(Mathf.RoundToInt(lum * 255f), 0, 255);
                        hist[bin]++;
                    }
                }
            }

            centerMean = cCnt > 0 ? (float)(cSum / cCnt) : 0f;
            surroundMean = sCnt > 0 ? (float)(sSum / sCnt) : 0f;
            centerP15 = SampleHistogramQuantile(hist, cCnt, 0.15f);
            centerP95 = SampleHistogramQuantile(hist, cCnt, 0.95f);
        }

        private static float SampleHistogramQuantile(int[] hist, int total, float q)
        {
            if (total <= 0) return 0f;
            int target = Mathf.Clamp(Mathf.RoundToInt(total * q), 0, total);
            int acc = 0;
            for (int i = 0; i < hist.Length; i++)
            {
                acc += hist[i];
                if (acc >= target) return i / 255f;
            }
            return 1f;
        }

        private IEnumerator CaptureEndOfFramePng(string outputPath, string logTag, float elapsedSec, Action onDone = null)
        {
            yield return new WaitForEndOfFrame();
            int w = Screen.width;
            int h = Screen.height;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] pixels = tex.GetPixels32();
            Destroy(tex);

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            byte[] png = EncodeUncompressedPng24(pixels, w, h);
            File.WriteAllBytes(outputPath, png);

            if (_globalVolume == null) _globalVolume = FindFirstObjectByType<Volume>();
            Debug.Log($"[{logTag}] Saved {w}x{h} frame ({png.Length} bytes) -> {outputPath} (t={elapsedSec:F2}s, volEnabled={(_globalVolume != null && _globalVolume.enabled)})");
            onDone?.Invoke();
        }

        private static byte[] EncodeUncompressedPng24(Color32[] pixelsBottomUp, int width, int height)
        {
            int stride = 1 + width * 3;
            byte[] raw = new byte[stride * height];
            for (int y = 0; y < height; y++)
            {
                int srcRow = (height - 1 - y) * width;
                int dst = y * stride;
                raw[dst++] = 0;
                for (int x = 0; x < width; x++)
                {
                    Color32 c = pixelsBottomUp[srcRow + x];
                    raw[dst++] = c.r;
                    raw[dst++] = c.g;
                    raw[dst++] = c.b;
                }
            }

            uint s1 = 1, s2 = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                s1 = (s1 + raw[i]) % 65521u;
                s2 = (s2 + s1) % 65521u;
            }
            uint adler = (s2 << 16) | s1;

            using var ms = new MemoryStream();
            ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

            byte[] ihdr = new byte[13];
            WriteBE32(ihdr, 0, (uint)width);
            WriteBE32(ihdr, 4, (uint)height);
            ihdr[8] = 8;
            ihdr[9] = 2;
            WritePngChunk(ms, "IHDR", ihdr);

            using (var zms = new MemoryStream())
            {
                zms.WriteByte(0x78);
                zms.WriteByte(0x01);
                int off = 0;
                while (off < raw.Length)
                {
                    int len = Math.Min(65535, raw.Length - off);
                    bool last = off + len >= raw.Length;
                    zms.WriteByte(last ? (byte)1 : (byte)0);
                    zms.WriteByte((byte)(len & 0xFF));
                    zms.WriteByte((byte)((len >> 8) & 0xFF));
                    int nlen = ~len & 0xFFFF;
                    zms.WriteByte((byte)(nlen & 0xFF));
                    zms.WriteByte((byte)((nlen >> 8) & 0xFF));
                    zms.Write(raw, off, len);
                    off += len;
                }
                byte[] ad = new byte[4];
                WriteBE32(ad, 0, adler);
                zms.Write(ad, 0, 4);
                WritePngChunk(ms, "IDAT", zms.ToArray());
            }

            WritePngChunk(ms, "IEND", Array.Empty<byte>());
            return ms.ToArray();
        }

        private static void WriteBE32(byte[] buf, int off, uint val)
        {
            buf[off] = (byte)(val >> 24);
            buf[off + 1] = (byte)(val >> 16);
            buf[off + 2] = (byte)(val >> 8);
            buf[off + 3] = (byte)val;
        }

        private static void WritePngChunk(MemoryStream dst, string tag, byte[] data)
        {
            byte[] lenBytes = new byte[4];
            WriteBE32(lenBytes, 0, (uint)data.Length);
            dst.Write(lenBytes, 0, 4);

            byte[] typeBytes = { (byte)tag[0], (byte)tag[1], (byte)tag[2], (byte)tag[3] };
            dst.Write(typeBytes, 0, 4);
            if (data.Length > 0) dst.Write(data, 0, data.Length);

            uint crc = 0xFFFFFFFFu;
            crc = UpdateCrc32(crc, typeBytes, 0, 4);
            if (data.Length > 0) crc = UpdateCrc32(crc, data, 0, data.Length);
            crc ^= 0xFFFFFFFFu;
            byte[] crcBytes = new byte[4];
            WriteBE32(crcBytes, 0, crc);
            dst.Write(crcBytes, 0, 4);
        }

        private static uint UpdateCrc32(uint crc, byte[] data, int off, int len)
        {
            for (int i = 0; i < len; i++)
            {
                crc ^= data[off + i];
                for (int b = 0; b < 8; b++)
                {
                    crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
                }
            }
            return crc;
        }

        private void EnsureStyles()
        {
            if (_cardStyle != null) return;

            _cjkFont = StorybookUiSkin.GetCjkUiFont(14);

            _bgTex = MakeSolidTex(new Color(0.055f, 0.085f, 0.145f, 0.84f));
            _panelTex = MakeSolidTex(new Color(0.055f, 0.085f, 0.145f, 0.95f));
            _pillTex = MakeSolidTex(new Color(0.055f, 0.085f, 0.145f, 0.65f));
            _btnNormalTex = MakeSolidTex(new Color(0.14f, 0.21f, 0.34f, 0.95f));
            _btnHoverTex = MakeSolidTex(new Color(0.21f, 0.31f, 0.48f, 0.98f));
            _btnActiveTex = MakeSolidTex(new Color(0.76f, 0.54f, 0.18f, 0.98f));
            _btnDangerTex = MakeSolidTex(new Color(0.62f, 0.20f, 0.18f, 0.98f));
            _sliderBgTex = MakeSolidTex(new Color(0.15f, 0.21f, 0.33f, 1f));
            _sliderThumbTex = MakeSolidTex(new Color(0.95f, 0.78f, 0.38f, 1f));

            _cardStyle = new GUIStyle(GUI.skin.box);
            _cardStyle.normal.background = _bgTex;
            _cardStyle.padding = new RectOffset(14, 14, 10, 10);

            _panelStyle = new GUIStyle(GUI.skin.box);
            _panelStyle.normal.background = _panelTex;
            _panelStyle.padding = new RectOffset(20, 20, 16, 16);

            _titleStyle = new GUIStyle(GUI.skin.label);
            if (_cjkFont != null) _titleStyle.font = _cjkFont;
            _titleStyle.fontSize = 15;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.normal.textColor = new Color(0.98f, 0.90f, 0.68f);

            _sectionStyle = new GUIStyle(GUI.skin.label);
            if (_cjkFont != null) _sectionStyle.font = _cjkFont;
            _sectionStyle.fontSize = 15;
            _sectionStyle.fontStyle = FontStyle.Bold;
            _sectionStyle.normal.textColor = new Color(0.98f, 0.85f, 0.52f);

            _hintStyle = new GUIStyle(GUI.skin.label);
            if (_cjkFont != null) _hintStyle.font = _cjkFont;
            _hintStyle.fontSize = 13;
            _hintStyle.wordWrap = true;
            _hintStyle.normal.textColor = new Color(0.88f, 0.93f, 0.98f);

            _keysStyle = new GUIStyle(GUI.skin.label);
            if (_cjkFont != null) _keysStyle.font = _cjkFont;
            _keysStyle.fontSize = 12;
            _keysStyle.wordWrap = true;
            _keysStyle.normal.textColor = new Color(0.72f, 0.82f, 0.92f);

            _btnStyle = new GUIStyle(GUI.skin.button);
            if (_cjkFont != null) _btnStyle.font = _cjkFont;
            _btnStyle.fontSize = 13;
            _btnStyle.normal.background = _btnNormalTex;
            _btnStyle.hover.background = _btnHoverTex;
            _btnStyle.active.background = _btnActiveTex;
            _btnStyle.normal.textColor = new Color(0.90f, 0.95f, 1.0f);
            _btnStyle.hover.textColor = Color.white;
            _btnStyle.active.textColor = Color.white;
            _btnStyle.padding = new RectOffset(8, 8, 4, 4);

            _btnActiveStyle = new GUIStyle(_btnStyle);
            _btnActiveStyle.fontStyle = FontStyle.Bold;
            _btnActiveStyle.normal.background = _btnActiveTex;
            _btnActiveStyle.hover.background = _btnActiveTex;
            _btnActiveStyle.normal.textColor = new Color(0.10f, 0.08f, 0.04f);
            _btnActiveStyle.hover.textColor = Color.black;

            _btnDangerStyle = new GUIStyle(_btnStyle);
            _btnDangerStyle.fontStyle = FontStyle.Bold;
            _btnDangerStyle.normal.background = _btnDangerTex;
            _btnDangerStyle.hover.background = _btnDangerTex;
            _btnDangerStyle.normal.textColor = new Color(1.0f, 0.95f, 0.90f);

            _noticeStyle = new GUIStyle(GUI.skin.box);
            if (_cjkFont != null) _noticeStyle.font = _cjkFont;
            _noticeStyle.fontSize = 13;
            _noticeStyle.fontStyle = FontStyle.Bold;
            _noticeStyle.alignment = TextAnchor.MiddleCenter;
            _noticeStyle.normal.background = _btnActiveTex;
            _noticeStyle.normal.textColor = new Color(0.08f, 0.06f, 0.03f);

            _sliderHStyle = new GUIStyle(GUI.skin.horizontalSlider);
            _sliderHStyle.normal.background = _sliderBgTex;
            _sliderHStyle.fixedHeight = 14f;

            _sliderThumbStyle = new GUIStyle(GUI.skin.horizontalSliderThumb);
            _sliderThumbStyle.normal.background = _sliderThumbTex;
            _sliderThumbStyle.hover.background = _sliderThumbTex;
            _sliderThumbStyle.active.background = _sliderThumbTex;
            _sliderThumbStyle.fixedWidth = 14f;
            _sliderThumbStyle.fixedHeight = 18f;
        }

        private static Texture2D MakeSolidTex(Color col)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, col);
            t.Apply();
            return t;
        }

        private bool _leftMiniGameDrawerOpen;
        private float _leftDrawerSlide01;
        public bool IsLeftDrawerOpen => _leftMiniGameDrawerOpen;

        private void OnGUI()
        {
            if (XRSettings.isDeviceActive) return;
            EnsureStyles();

            if (!WeatherTownUserSettings.HideTopLeftHud)
            {
                DrawTopLeftHud();
                DrawLivingWorldBadgeHud();
                DrawLeftMiniGameDrawer();
            }
        }

        private void DrawLeftMiniGameDrawer()
        {
            var mg = FindFirstObjectByType<TownMiniGamesController>();
            if (mg == null) return;

            float targetSlide = _leftMiniGameDrawerOpen ? 1f : 0f;
            _leftDrawerSlide01 = Mathf.MoveTowards(_leftDrawerSlide01, targetSlide, Time.unscaledDeltaTime * 6.5f);

            const float drawerW = 268f;
            const float drawerH = 382f;
            const float tabW = 34f;
            const float tabH = 116f;
            float topY = Mathf.Clamp((Screen.height - drawerH) * 0.5f, 64f, Screen.height - drawerH - 72f);
            float panelX = Mathf.Lerp(-drawerW - 6f, 10f, _leftDrawerSlide01);

            // Collapsed/attached slim left-edge vertical tab
            float tabX = _leftMiniGameDrawerOpen ? (panelX + drawerW + 2f) : 0f;
            var tabStyle = new GUIStyle(_btnStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                wordWrap = true,
                padding = new RectOffset(4, 4, 6, 6)
            };
            tabStyle.normal.background = StorybookUiSkin.DrawerTabTex;
            tabStyle.hover.background = StorybookUiSkin.BtnHoverTex;
            string tabLabel = _leftMiniGameDrawerOpen ? "◂\n收\n起" : $"▸\n小\n游\n戏\n{mg.CompletedCount}/5";
            if (GUI.Button(new Rect(tabX, topY + (drawerH - tabH) * 0.5f, tabW, tabH), tabLabel, tabStyle))
            {
                _leftMiniGameDrawerOpen = !_leftMiniGameDrawerOpen;
            }

            if (_leftDrawerSlide01 <= 0.02f) return;

            var panelStyle = new GUIStyle(_cardStyle)
            {
                padding = new RectOffset(14, 14, 12, 12)
            };
            panelStyle.normal.background = StorybookUiSkin.DrawerBgTex;

            GUILayout.BeginArea(new Rect(panelX, topY, drawerW, drawerH), panelStyle);
            GUILayout.Label($"<b>✦ VR 游乐小游戏 ({mg.CompletedCount}/5)</b>", _titleStyle);
            GUILayout.Space(4f);
            var entries = mg.GetMiniGameMenuEntries();
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                GUILayout.BeginHorizontal();
                string badge = e.completed ? "<color=#8CF0A8>✓</color> " : "<color=#F2D388>○</color> ";
                GUILayout.BeginVertical(GUILayout.Width(174f));
                GUILayout.Label($"{badge}<b>{e.title}</b>", _hintStyle);
                GUILayout.Label($"<size=11><color=#CFC4B0>{e.gestureHint}</color></size>", _hintStyle);
                GUILayout.EndVertical();
                if (GUILayout.Button("去玩 ▸", e.completed ? _btnActiveStyle : _btnStyle, GUILayout.Width(58f), GUILayout.Height(36f)))
                {
                    mg.JumpToMiniGame(e.index, previewCamera, tonightStory);
                    _leftMiniGameDrawerOpen = false;
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("▶ 播放剧目", _btnStyle, GUILayout.Height(28f)))
            {
                _leftMiniGameDrawerOpen = false;
                if (tonightStory != null && !tonightStory.IsStoryActive) tonightStory.StartStory();
            }
            if (GUILayout.Button("✦ 全景复位", _btnStyle, GUILayout.Height(28f)))
            {
                _leftMiniGameDrawerOpen = false;
                previewCamera?.FocusOnStagePoint(new Vector3(0f, 5.4f, -26.2f), new Vector3(0f, 6.2f, 0.5f));
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private static bool IsBuildingBarrierCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            string n = col.name;
            return n.StartsWith("06_Town_Buildings_Static", StringComparison.Ordinal) ||
                   n.StartsWith("06a_", StringComparison.Ordinal) ||
                   n.StartsWith("06b_", StringComparison.Ordinal) ||
                   n.StartsWith("06c_", StringComparison.Ordinal) ||
                   n == "V25_A01_DeskFrontApron";
        }

        private void DrawLivingWorldBadgeHud()
        {
            if (tonightStory != null && tonightStory.IsStoryActive) return;
            var mg = FindFirstObjectByType<TownMiniGamesController>();
            var eco = FindFirstObjectByType<LivingTownEcosystemController>();
            if (mg == null && eco == null) return;

            int done = mg != null ? mg.CompletedCount : 0;
            string hint = mg != null && !string.IsNullOrEmpty(mg.ActiveStatusHint) ? mg.ActiveStatusHint : "自由探索微缩纸镇";
            string lastEvt = eco != null && !string.IsNullOrEmpty(eco.LastEcosystemEvent) ? $" · {eco.LastEcosystemEvent}" : string.Empty;

            float w = Mathf.Min(780f, Screen.width - 28f);
            GUILayout.BeginArea(new Rect(14f, Screen.height - 58f, w, 46f));
            GUILayout.BeginVertical(_cardStyle);
            GUILayout.Label($"<b>游乐徽章 ★ {done}/5</b>  {hint}{lastEvt}  |  <color=#F2D388>左键/捏合=抓握互动 · 挥掌=生风 · 右键/H=掌心召鸟 · F=拍掌唤灵</color>", _hintStyle);
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        private void DrawTopLeftHud()
        {
            CameraViewMode vm = WeatherTownUserSettings.ViewMode;
            bool isObs1P = vm == CameraViewMode.ObserverFirstPerson;
            bool inTown = observerController != null && observerController.zoneMode == ObserverZoneMode.InsideTown;
            bool tonightActive = tonightStory != null && tonightStory.IsStoryActive;

            // Minimal clean PC preview bar (Settings Center & debug controls completely removed)
            GUILayout.BeginArea(new Rect(14f, 14f, 440f, 34f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(tonightActive ? "结束剧目 (F6)" : "▶ 开演剧目 (F6)", tonightActive ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f)))
            {
                tonightStory?.ToggleStory();
            }
            if (GUILayout.Button(inTown ? "返厅 (Z)" : "入镇 (Z)", inTown ? _btnActiveStyle : _btnStyle, GUILayout.Height(26f)) && observerController != null)
            {
                if (vm != CameraViewMode.ObserverFirstPerson && vm != CameraViewMode.ObserverThirdPerson)
                    previewCamera?.SetViewMode(CameraViewMode.ObserverFirstPerson, false);
                observerController.ToggleZoneMode();
            }
            if (GUILayout.Button(isObs1P ? "自由视角 (V)" : "第一人称 (V)", _btnStyle, GUILayout.Height(26f)))
            {
                previewCamera?.SetViewMode(isObs1P ? CameraViewMode.FreeRoam : CameraViewMode.ObserverFirstPerson, false);
            }
            if (GUILayout.Button("隐栏 (F9)", _btnStyle, GUILayout.Height(26f)))
            {
                WeatherTownUserSettings.HideTopLeftHud = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
