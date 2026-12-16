using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;

namespace WeatherTown
{
    public enum TonightAct
    {
        Inactive = -2,
        Act00_CurtainRise = -1,             // 序幕 · 红幕轻启与幕侧登场
        Act0_PrologueRainOnStrings = 0,     // 第1/8幕 · 雨夜与秘密委托
        Act1_SecretPaintedSun = 1,          // 第2/8幕 · 跨屋递物：晴天配方
        Act2_WindowMisunderstanding = 2,    // 第3/8幕 · 窗前误会
        Act3_ThresholdAndPlane = 3,         // 第4/8幕 · 挽留的双线抉择
        Act4_PartCloudsAndOneSqm = 4,       // 第5/8幕 · 失衡与放手：一平方米晴天
        Act5_BridgeAndClocktower = 5,       // 第6/8幕 · 穿巷登桥与校准零点
        Act6_CranesAndFarewellTerrace = 6,  // 第7/8幕 · 千纸鹤与高台远行
        Act7_LiftLastCloudFinale = 7        // 第8/8幕 · 提走那朵雨云
    }

    /// <summary>
    /// Deep 5-Chapter / 8-Act (~7 min) VR-first interactive miniature theatre drama:
    /// 《一平方米的天气 · 遗失的晴天配方》.
    /// Features:
    /// - Diegetic World-Space hand-painted speech bubbles on Xiaoman & Xiaoxia.
    /// - Cross-building VR craft delivery from B01 art studio & C01 paper workshop into A01.
    /// - Meaningful player branching choice in Act 3 (Paper Plane vs Festoon Light Wave).
    /// - Signature 《失衡》 dramatic reversal in Act 4 (pulling Sun too close -> spinning clocktower -> letting go).
    /// - Mathematically verified zero-bush-clipping RoutePlazaToS3Clear + articulated foot-planted strides.
    /// </summary>
    public class TonightLetterStoryController : MonoBehaviour
    {
        [Header("Runtime State")]
        [SerializeField] private TonightAct currentAct = TonightAct.Inactive;

        public bool IsStoryActive => currentAct != TonightAct.Inactive;
        public bool IsPaused { get; private set; }
        public TonightAct CurrentAct => currentAct;
        public string CurrentChapterLabel { get; private set; } = string.Empty;
        public string CurrentGestureBadge { get; private set; } = string.Empty;
        public string CurrentNarration { get; private set; } = string.Empty;
        public string CurrentPrompt { get; private set; } = string.Empty;
        public float StoryElapsedSeconds { get; private set; }
        public bool IsHoveringStoryBeacon { get; private set; }
        public bool HidePcUtilityBarForAudit { get; set; }
        public string ChosenBranchLabel => _chosenBranchLabel;

        // Cached scene references
        private Transform _stageRoot;
        private WeatherTownVRStageController _stageController;
        private TheatreLightingDirector _lightingDirector;
        private WeatherTownStoryDirector _legacyStoryDirector;
        private ProceduralAudioSynth _audioSynth;
        private ObserverCharacterController _observerController;
        private HangingPaperOrnamentsMotion _ornamentsMotion;
        private AmbientStageLifeController _ambientLife;
        private DesktopPreviewCamera _previewCamera;
        private VRHandGestureRig _handRig;

        private PaperPuppetActor _xiaoman;
        private PaperPuppetActor _xiaoxia;
        private PuppetSpeechBubble _xiaomanBubble;
        private PuppetSpeechBubble _xiaoxiaBubble;
        private OpeningRedCurtainController _redCurtain;
        private StageProgressiveRevealController _stageReveal;
        private StageSpotlightChoreographer _spotChoreo;
        private StageFrontConsoleController _frontConsole;
        private readonly float[] _beamMulBuf = new float[4];
        private readonly float[] _poolMulBuf = new float[3];
        private readonly Vector3[] _cloudMidBuf = new Vector3[3];
        private bool _curtainPartingStarted;
        private bool _wingsEntered;
        private int _wingsArrivedCount;
        private bool _act0EnterDispatched;
        private Transform _sharedUmbrellaPivot;
        private WeatherPropInteractable _sunProp;
        private WeatherPropInteractable _cloud1Prop;
        private WeatherPropInteractable _cloud2Prop;
        private WeatherPropInteractable _cloud3Prop;
        private WeatherPropInteractable _umbrella1Prop;
        private Transform _moonPivot;

        // Reversible spotlight beam intensity modulation
        private struct BeamEntry
        {
            public MeshRenderer renderer;
            public Material instancedMat;
            public float baseIntensity;
            public int beamGroup;
        }
        private readonly List<BeamEntry> _beamEntries = new List<BeamEntry>();
        private bool _beamsInstanced;

        // Reversible pool light modulation
        private struct PoolLightEntry
        {
            public Light light;
            public ScaledLightEntry scaledEntry;
            public float origIntensityAtDiorama;
            public float origLightIntensity;
            public int poolKind; // 0=A01, 1=Plaza, 2=Bridge
        }
        private readonly List<PoolLightEntry> _poolLights = new List<PoolLightEntry>();

        // Reversible star emissive modulation
        private struct StarEntry
        {
            public string name;
            public Transform transform;
            public MeshRenderer renderer;
            public Material instancedMat;
            public Color baseEmissive;
        }
        private readonly List<StarEntry> _starEntries = new List<StarEntry>();
        private bool _starsInstanced;

        private Light _planeGlowLight;

        // Act 1 glowing craft tokens (B01 gold pigment orb & C01 oiled-paper scroll) + Item 5 real VR hand grab-carry-place!
        private GameObject _craftTokenB01;
        private GameObject _craftTokenC01;
        private GameObject _a01DropZoneRing;
        private Mesh _craftOrbMesh;
        private Material _craftGoldMat;
        private Material _craftCoralMat;
        private bool _b01Delivered;
        private bool _c01Delivered;
        private bool _tokenFlying;
        private GameObject _flyingTokenGo;
        private Vector3 _tokenStartPos;
        private float _tokenFlyT;
        private bool _flyingTokenIsB01;

        // Item 5: Tactile VR hand grab/carry/pull/drag states (replaces boring click-to-trigger!)
        private bool _craftTokenHeld;
        private bool _heldTokenIsB01;
        private bool _shutterCordHeld;
        private float _shutterGrabStartY;
        private bool _sunHeld;
        private float _sunGrabStartY;
        private int _draggedCloudIdx = -1;
        private float _cloudGrabStartY;
        private bool _clockRopeHeld;
        private float _clockGrabStartY;

        // Item 6: VoiceOver tracking (audio-driven subtitle sync so text NEVER pops ahead of active speech!)
        private string _lastVoicedNarration = string.Empty;
        private string _displayedNarration = string.Empty;
        private string _pendingUnvoicedNarration = string.Empty;

        // 3D glowing golden interaction beacons + upright bouncing 3D guide arrows (up to 4 simultaneous)
        private struct BeaconSlot
        {
            public GameObject go;
            public Transform transform;
            public MeshRenderer renderer;
            public Material mat;
            public GameObject arrowGo;
            public Transform arrowTransform;
            public MeshRenderer arrowRenderer;
            public bool active;
            public string targetId;
            public string hoverHint;
            public VRGesturePose expectedPose;
            public Vector3 stageLocalPos;
            public float baseScale;
            public float appear01;
            public float arrowClearYStage;
            public bool hovered;
        }
        private readonly BeaconSlot[] _beacons = new BeaconSlot[4];
        private Mesh _beaconMesh;
        private Mesh _guideArrowMesh;
        private Material _beaconBaseMat;
        private bool _beaconsBuilt;
        private string _hoveredHint = string.Empty;
        private bool _act1BeaconsWaitingForBuildings;
        private float _act1TokenFade01;
        private readonly List<Bounds> _cachedBuildingBoundsStage = new List<Bounds>(16);
        private bool _buildingBoundsCached;
        // #6 Closer, Higher, Grabbable/Repositionable Floating VR Subtitle Card
        private Vector3 _vrHudSmoothedFwd;
        private Vector3 _vrHudAnchorCamPos;
        private bool _vrHudHasFwd;
        private float _vrHudCustomDist = 0.62f;
        private float _vrHudCustomHeight = 0.24f;
        private float _vrHudCustomLateral = 0.0f;
        private bool _vrHudGrabByRay;
        private float _vrHudRayGrabDist;
        private bool _vrHudGrabbed;
        private bool _vrHudGrabLeft;
        private Vector3 _vrHudGrabOffsetWorld;
        private Text _vrHudGrabHintText;

        // World-Space Storybook Subtitle Ribbon
        private GameObject _worldCanvasGo;
        private RectTransform _worldCanvasRect;
        private Text _worldChapterText;
        private Text _worldGestureBadgeText;
        private Text _worldNarrationText;
        private Text _worldPromptText;
        private Font _worldUiFont;
        private bool _worldCanvasBuilt;

        // Cloud formations
        private static readonly Vector3[] CloudRestStagePos =
        {
            new Vector3(-6.40f, 7.795f, 0.207f),
            new Vector3(-8.00f, 8.659f, 3.609f),
            new Vector3(-4.40f, 9.197f, 3.602f)
        };
        private static readonly Vector3[] CloudStormStagePos =
        {
            new Vector3(-3.60f, 8.05f, -3.40f),
            new Vector3(-0.40f, 8.45f, -3.10f),
            new Vector3( 2.50f, 8.10f, -3.50f)
        };
        private static readonly Vector3[] CloudPartedStagePos =
        {
            new Vector3(-8.30f, 8.65f, 0.40f),
            new Vector3(-6.70f, 9.25f, 3.20f),
            new Vector3( 7.40f, 8.85f, 2.20f)
        };
        private static readonly Vector3[] CloudFinaleBridgeHoverPos =
        {
            new Vector3(-8.30f, 8.65f, 0.40f),
            new Vector3( 4.60f, 8.40f, 1.40f),
            new Vector3( 7.60f, 8.95f, 2.40f)
        };
        private static readonly Vector3[] CloudFinaleLiftedPos =
        {
            new Vector3(-8.50f, 10.60f, 0.40f),
            new Vector3( 5.80f, 11.40f, 1.80f),
            new Vector3( 8.10f, 10.70f, 2.40f)
        };

        private readonly Vector3[] _cloudTargets = new Vector3[3];
        private bool _cloudSmoothActive;
        private float _cloudSmoothSpeed = 2.6f;

        private static readonly string[] HeroStarNames = { "Star_02", "Star_05", "Star_08" };
        private static readonly string[] CraneNames = { "PaperCrane_01", "PaperCrane_02", "PaperCrane_03", "PaperCrane_04", "PaperCrane_05" };

        // ==================== Mathematically Verified Zero-Clipping Routes ====================
        private static readonly Vector3 A01WorkbenchPos = new Vector3(-6.75f, 0.16f, -5.42f);
        private static readonly Vector3 A01UmbrellaStandPos = new Vector3(-4.95f, 0.03f, -8.55f);
        private static readonly Vector3 A01DoorSillPos = new Vector3(-4.60f, 0.03f, -8.00f);
        private static readonly Vector3 A01OutsideKnockPos = new Vector3(-3.65f, 0.03f, -8.35f);
        private static readonly Vector3 XiaoxiaWestStartPos = new Vector3(-4.95f, 2.50f, 1.68f);
        private static readonly Vector3 B01TokenPos = new Vector3(-4.60f, 3.35f, 3.10f);
        private static readonly Vector3 C01TokenPos = new Vector3( 6.20f, 3.25f, -6.55f);
        private static readonly Vector3 SunRestPos = new Vector3(7.326f, 9.0f, 3.60f);

        private static readonly Vector3[] RouteA01Enter =
        {
            new Vector3(-4.60f, 0.03f, -8.20f),
            new Vector3(-5.95f, 0.14f, -7.25f),
            new Vector3(-6.75f, 0.16f, -5.42f)
        };
        private static readonly Vector3[] RouteA01BenchToSill =
        {
            new Vector3(-6.75f, 0.16f, -5.42f),
            new Vector3(-5.95f, 0.14f, -7.25f),
            new Vector3(-4.60f, 0.03f, -8.20f)
        };
        private static readonly Vector3[] RouteAct1Xiaoxia =
        {
            new Vector3(-4.95f, 2.50f,  1.68f),
            new Vector3(-5.27f, 1.47f,  0.05f),
            new Vector3(-5.68f, 0.03f, -2.05f),
            new Vector3(-4.40f, 0.03f, -3.20f),
            new Vector3(-3.35f, 0.03f, -4.85f),
            new Vector3(-3.05f, 0.03f, -6.95f),
            new Vector3(-3.65f, 0.03f, -8.45f)
        };
        private static readonly Vector3[] RouteXiaoxiaPlazaWait =
        {
            new Vector3(-2.60f, 0.03f, -8.45f),
            new Vector3(-0.85f, 0.03f, -8.25f),
            new Vector3( 0.95f, 0.03f, -7.90f)
        };
        private static readonly Vector3[] RouteAct2Xiaoman =
        {
            new Vector3(-4.60f, 0.03f, -8.00f),
            new Vector3(-2.35f, 0.03f, -6.45f),
            new Vector3(-0.20f, 0.03f, -7.75f)
        };

        // V43, StageRoot coordinates. The leader crosses the centre of BR1 first.
        private static readonly Vector3[] RoutePlazaToS3Clear =
        {
            new Vector3(0.55000f, 0.01500f, -7.80000f),
            new Vector3(2.13000f, 0.01500f, -6.97000f),
            new Vector3(3.02000f, 0.01500f, -6.04000f),
            new Vector3(3.54000f, 0.01500f, -5.30000f),
            new Vector3(3.91000f, 0.01500f, -4.69000f),
            new Vector3(4.57000f, 0.01500f, -3.74000f),
            new Vector3(5.22000f, 0.01500f, -3.24000f),
            new Vector3(5.76000f, 0.01500f, -3.36000f),
            new Vector3(6.68000f, 0.01500f, -3.14000f),
            new Vector3(7.24000f, 0.01500f, -3.22000f),
            new Vector3(7.78000f, 0.01500f, -3.49000f),
            new Vector3(8.08000f, 0.01500f, -4.14000f),
            new Vector3(8.60000f, 0.01500f, -5.24000f),
            new Vector3(9.14000f, 0.01500f, -6.38000f),
            new Vector3(9.35000f, 0.01500f, -6.86000f),
            new Vector3(9.77000f, 0.01500f, -6.98000f),
            new Vector3(10.20000f, 0.01500f, -6.66000f),
            new Vector3(10.34000f, 0.01500f, -6.32000f),
        };

        private static readonly Vector3[] RouteEastClimbS3ToS4 =
        {
            new Vector3(10.34000f, 0.01500f, -6.32000f),
            new Vector3(10.29722f, 0.17056f, -5.98889f),
            new Vector3(10.19167f, 0.32611f, -5.76667f),
            new Vector3(10.08611f, 0.48167f, -5.54444f),
            new Vector3(9.98056f, 0.63722f, -5.32222f),
            new Vector3(9.87500f, 0.79278f, -5.10000f),
            new Vector3(9.76944f, 0.94833f, -4.87778f),
            new Vector3(9.66389f, 1.10389f, -4.65556f),
            new Vector3(9.55833f, 1.25944f, -4.43333f),
            new Vector3(9.45278f, 1.41500f, -4.21111f),
            new Vector3(9.20000f, 1.40700f, -3.75000f),
            new Vector3(8.79000f, 1.40700f, -3.03000f),
            new Vector3(8.12000f, 1.40700f, -2.62000f),
            new Vector3(7.72000f, 1.40700f, -2.18000f),
            new Vector3(7.34000f, 1.40700f, -1.45000f),
            new Vector3(7.29000f, 1.40700f, -0.71000f),
            new Vector3(7.14444f, 1.57056f, -0.39444f),
            new Vector3(7.03333f, 1.72611f, -0.18333f),
            new Vector3(6.92222f, 1.88167f, 0.02778f),
            new Vector3(6.81111f, 2.03722f, 0.23889f),
            new Vector3(6.70000f, 2.19278f, 0.45000f),
            new Vector3(6.58889f, 2.34833f, 0.66111f),
            new Vector3(6.47778f, 2.50389f, 0.87222f),
            new Vector3(6.36667f, 2.65944f, 1.08333f),
            new Vector3(6.25556f, 2.81500f, 1.29444f),
            new Vector3(6.02000f, 2.84000f, 1.53000f),
            new Vector3(5.57000f, 2.84000f, 1.98000f),
        };

        private static readonly Vector3[] RouteBridgeToS5 =
        {
            new Vector3(4.78000f, 2.84000f, 2.77000f),
            new Vector3(4.29000f, 2.84000f, 3.26000f),
            new Vector3(4.05000f, 2.81000f, 3.64000f),
            new Vector3(3.78000f, 2.81000f, 4.05000f),
            new Vector3(3.44000f, 2.81000f, 4.53000f),
            new Vector3(3.03000f, 2.81000f, 5.42000f),
            new Vector3(2.74000f, 2.81000f, 6.03000f),
            new Vector3(2.12000f, 2.81000f, 6.31000f),
            new Vector3(1.23000f, 2.81000f, 6.58000f),
            new Vector3(0.56000f, 2.81000f, 6.99000f),
            new Vector3(-0.40000f, 2.81000f, 6.93000f),
            new Vector3(-1.21000f, 2.81000f, 6.68000f),
            new Vector3(-1.88000f, 2.81000f, 6.66000f),
            new Vector3(-2.15937f, 2.98375f, 6.80625f),
            new Vector3(-2.37812f, 3.15250f, 6.91875f),
            new Vector3(-2.59687f, 3.32125f, 7.03125f),
            new Vector3(-2.81562f, 3.49000f, 7.14375f),
            new Vector3(-3.03438f, 3.65875f, 7.25625f),
            new Vector3(-3.25312f, 3.82750f, 7.36875f),
            new Vector3(-3.47188f, 3.99625f, 7.48125f),
            new Vector3(-3.69062f, 4.16500f, 7.59375f),
            new Vector3(-4.08000f, 4.16000f, 7.80000f),
            new Vector3(-4.65000f, 4.16000f, 8.12000f),
        };

        private static Vector3 XiaoxiaBridgeStop => RouteBridgeToS5[0];
        private static Vector3 XiaomanBridgeStop => RouteEastClimbS3ToS4[RouteEastClimbS3ToS4.Length - 1];

        public Vector3[] GetRoutePlazaToS3Clear() => RoutePlazaToS3Clear;

        // Act state & dramatic variables
        private int _actStep;
        private float _stepTimer;
        private bool _prologueIgniting;
        private float _prologueIgniteTimer;
        private int _prologueNotesPlayed;

        private string _chosenBranchLabel = "纸飞机传信";
        private bool _planeGrabbed;
        private bool _planeFlying;
        private bool _planeReturning;
        private float _planeFlightT;
        private Vector3 _planeStartPos = new Vector3(-4.8f, 9.90f, -1.6f);
        private Vector3 _planeLaunchPos = new Vector3(-4.8f, 9.90f, -1.6f);
        private Vector3 _planeLandedPos = new Vector3(0.30f, 1.95f, -7.90f);

        private bool _imbalanceActive;
        private float _imbalanceClockDeg;
        private int _cloudPartClicks;
        private readonly bool[] _starLit = new bool[3];

        private bool _act5XiaomanDispatched;
        private bool _act5BridgeLit;
        private bool _act5ClockStruck;

        private bool _cranesDancing;
        private float _craneDanceTime;
        private float _craneTakeoffT;
        private readonly Vector3[] _craneTakeoffStart = new Vector3[5];
        private bool _act6UmbrellaSent;

        private bool _act7CloudLifted;
        private int _act7CurtainBeat;

        // Tiny PC-only utility strip (hidden in XR and during audit)
        private bool _pcUtilGuiReady;
        private Font _pcUtilFont;
        private Texture2D _texBtnBg;
        private Texture2D _texBtnHover;
        private Texture2D _texBtnGold;
        private GUIStyle _pcLinkBtnStyle;
        private GUIStyle _pcGoldBtnStyle;

        private void Awake() { _stageRoot = transform; }
        private void Start()
        {
            CacheReferences();
            bool hasVerifyArg = false;
            string[] args = Environment.GetCommandLineArgs();
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (!string.IsNullOrEmpty(args[i]) && args[i].StartsWith("-verify", StringComparison.OrdinalIgnoreCase))
                    {
                        hasVerifyArg = true;
                        break;
                    }
                }
            }
            if (hasVerifyArg)
            {
                EnsureStoryRuntimeResources();
                _redCurtain?.SetOpenImmediate(1.0f);
                _stageReveal?.SetAllRevealedImmediate();
            }
            else if (XRSettings.isDeviceActive)
            {
                // #1 Standalone VR Boot: ALWAYS start in Curtain-Closed Overture State!
                // Red velvet curtain closed, town hidden behind curtain, diegetic golden arrow & card
                // above the front-right brass handwheel inviting the player to turn the wheel & open the show.
                EnsureStoryRuntimeResources();
                _redCurtain?.SetOpenImmediate(0.0f);
                _stageReveal?.HideAllImmediate();
                SetPuppetsVisible(false);
                _audioSynth?.SetStoryMusicCue(StoryMusicCue.OvertureVelvet, 0.36f, 2.5f);
                _spotChoreo?.SetChoreography(SpotlightChoreoMode.CurtainClosed, new Vector3(0f, 3.0f, -2.5f), Vector3.zero, 2.0f);
                SetBeamIntensityMultipliers(0.06f, 0.06f, 0.06f, 0.06f);
                SetPoolLightMultipliers(0.18f, 0.28f, 0.18f);
                if (_worldCanvasGo != null) _worldCanvasGo.SetActive(false);
                StartCoroutine(FinalizeVrClosedCurtainOvertureAfterInit());
                Debug.Log("[TonightLetterStory] VR booted in Curtain-Closed Overture State — turn brass handwheel to part curtain.");
            }
            else
            {
                StartCoroutine(AutoBeginOpeningCurtainAfterInit());
            }
        }

        private IEnumerator FinalizeVrClosedCurtainOvertureAfterInit()
        {
            // Wait 2 frames so late-initialized props/ornaments register cleanly before hiding behind the closed red curtain
            yield return null;
            yield return null;
            if (!IsStoryActive && XRSettings.isDeviceActive)
            {
                _stageReveal?.HideAllImmediate();
                _redCurtain?.SetOpenImmediate(0.0f);
                SetPuppetsVisible(false);
                if (_worldCanvasGo != null) _worldCanvasGo.SetActive(false);
            }
        }

        private IEnumerator AutoBeginOpeningCurtainAfterInit()
        {
            // Wait 2 frames so all WeatherPropInteractable / HangingPaperOrnamentsMotion home poses initialize first
            yield return null;
            yield return null;
            while (VRIntroSplashController.IsSplashActive)
            {
                yield return null;
            }
            if (!IsStoryActive)
            {
                StartStory();
            }
        }

        private void OnDisable() { if (IsStoryActive && Application.isPlaying && gameObject.scene.isLoaded) RestoreVisualDefaults(); }

        private void OnDestroy()
        {
            if (_beaconMesh != null) Destroy(_beaconMesh);
            if (_guideArrowMesh != null) Destroy(_guideArrowMesh);
            if (_beaconBaseMat != null) Destroy(_beaconBaseMat);
            for (int i = 0; i < _beacons.Length; i++)
            {
                if (_beacons[i].mat != null) Destroy(_beacons[i].mat);
                if (_beacons[i].arrowGo != null) Destroy(_beacons[i].arrowGo);
            }
            if (_craftOrbMesh != null) Destroy(_craftOrbMesh);
            if (_craftGoldMat != null) Destroy(_craftGoldMat);
            if (_craftCoralMat != null) Destroy(_craftCoralMat);
            if (_craftTokenB01 != null) Destroy(_craftTokenB01);
            if (_craftTokenC01 != null) Destroy(_craftTokenC01);
            if (_worldCanvasGo != null) Destroy(_worldCanvasGo);
            if (_texBtnBg != null) Destroy(_texBtnBg);
            if (_texBtnHover != null) Destroy(_texBtnHover);
            if (_texBtnGold != null) Destroy(_texBtnGold);
        }

        private void CacheReferences()
        {
            if (_stageRoot == null) _stageRoot = transform;
            if (_stageController == null) _stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (_lightingDirector == null) _lightingDirector = FindFirstObjectByType<TheatreLightingDirector>();
            if (_legacyStoryDirector == null) _legacyStoryDirector = FindFirstObjectByType<WeatherTownStoryDirector>();
            if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            if (_observerController == null) _observerController = FindFirstObjectByType<ObserverCharacterController>();
            if (_ambientLife == null) _ambientLife = FindFirstObjectByType<AmbientStageLifeController>();
            if (_previewCamera == null) _previewCamera = FindFirstObjectByType<DesktopPreviewCamera>();
            if (_handRig == null) _handRig = GetComponent<VRHandGestureRig>();
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_ornamentsMotion == null) _ornamentsMotion = _stageRoot.GetComponentInChildren<HangingPaperOrnamentsMotion>(true);

            if (_legacyStoryDirector != null)
            {
                if (_xiaoman == null) _xiaoman = _legacyStoryDirector.xiaoman;
                if (_xiaoxia == null) _xiaoxia = _legacyStoryDirector.xiaoxia;
                if (_sharedUmbrellaPivot == null) _sharedUmbrellaPivot = _legacyStoryDirector.sharedUmbrellaPivot;
                if (_sunProp == null) _sunProp = _legacyStoryDirector.sunProp;
                if (_cloud1Prop == null) _cloud1Prop = _legacyStoryDirector.cloud1Prop;
                if (_cloud2Prop == null) _cloud2Prop = _legacyStoryDirector.cloud2Prop;
                if (_cloud3Prop == null) _cloud3Prop = _legacyStoryDirector.cloud3Prop;
                if (_umbrella1Prop == null) _umbrella1Prop = _legacyStoryDirector.umbrella1Prop;
                if (_moonPivot == null && _legacyStoryDirector.moonProp != null) _moonPivot = _legacyStoryDirector.moonProp.transform;
            }
            if (_moonPivot == null && _lightingDirector != null) _moonPivot = _lightingDirector.moonPivot;
            if (_moonPivot == null) _moonPivot = FindChildByName(_stageRoot, "Pivot_12e_Sky_Crescent_Moon");

            CachePoolLightsIfNeeded();
        }

        private void CachePoolLightsIfNeeded()
        {
            if (_poolLights.Count > 0 || _stageRoot == null) return;
            Transform lightRoot = _stageRoot.Find("Stage_Lighting");
            if (lightRoot == null) return;
            var lights = lightRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null) continue;
                int kind = l.name == "Spot_Pool_A01Workshop" ? 0 : (l.name == "Spot_Pool_PlazaCenter" ? 1 : (l.name == "Spot_Pool_BR1Bridge" ? 2 : -1));
                if (kind < 0) continue;
                ScaledLightEntry scaled = null;
                if (_stageController != null && _stageController.scaledLights != null)
                {
                    for (int s = 0; s < _stageController.scaledLights.Count; s++)
                        if (_stageController.scaledLights[s] != null && _stageController.scaledLights[s].light == l) { scaled = _stageController.scaledLights[s]; break; }
                }
                _poolLights.Add(new PoolLightEntry { light = l, scaledEntry = scaled, origIntensityAtDiorama = scaled != null ? scaled.intensityAtDiorama : l.intensity, origLightIntensity = l.intensity, poolKind = kind });
            }
        }

        private void EnsureStoryRuntimeResources()
        {
            CacheReferences();

            if (_spotChoreo == null)
            {
                _spotChoreo = GetComponent<StageSpotlightChoreographer>();
                if (_spotChoreo == null) _spotChoreo = gameObject.AddComponent<StageSpotlightChoreographer>();
            }
            if (_spotChoreo != null && _stageRoot != null) _spotChoreo.Initialize(_stageRoot);

            if (!_beamsInstanced && _stageRoot != null)
            {
                _beamsInstanced = true;
                Transform volRoot = _stageRoot.Find("Stage_VolumetricSpotBeams");
                if (volRoot != null)
                {
                    var mrs = volRoot.GetComponentsInChildren<MeshRenderer>(true);
                    var list = new List<(MeshRenderer mr, float x)>();
                    for (int i = 0; i < mrs.Length; i++) if (mrs[i] != null) list.Add((mrs[i], _stageRoot.InverseTransformPoint(mrs[i].bounds.center).x));
                    list.Sort((a, b) => a.x.CompareTo(b.x));
                    int perGroup = Mathf.Max(1, Mathf.CeilToInt(list.Count / 4f));
                    for (int i = 0; i < list.Count; i++)
                    {
                        Material inst = list[i].mr.material;
                        float baseInt = inst != null && inst.HasProperty("_Intensity") ? inst.GetFloat("_Intensity") : 0.72f;
                        _beamEntries.Add(new BeamEntry { renderer = list[i].mr, instancedMat = inst, baseIntensity = baseInt, beamGroup = Mathf.Clamp(i / perGroup, 0, 3) });
                    }
                }
            }

            if (!_starsInstanced && _ornamentsMotion != null)
            {
                _starsInstanced = true;
                for (int i = 1; i <= 9; i++)
                {
                    string sName = $"Star_{i:D2}";
                    Transform st = _ornamentsMotion.FindOrnamentTransform(sName);
                    if (st == null) continue;
                    MeshRenderer mr = st.GetComponent<MeshRenderer>();
                    if (mr == null) continue;
                    Material inst = mr.material;
                    Color baseEm = inst != null && inst.HasProperty("_EmissionColor") ? inst.GetColor("_EmissionColor") : new Color(2.35f, 1.98f, 1.15f, 1f);
                    _starEntries.Add(new StarEntry { name = sName, transform = st, renderer = mr, instancedMat = inst, baseEmissive = baseEm });
                }
            }

            if (_planeGlowLight == null && _stageRoot != null)
            {
                var go = new GameObject("Point_StoryPlaneGlow");
                go.transform.SetParent(_stageRoot, false);
                go.transform.localPosition = _planeStartPos;
                _planeGlowLight = go.AddComponent<Light>();
                _planeGlowLight.type = LightType.Point;
                _planeGlowLight.color = new Color(1.00f, 0.85f, 0.54f, 1f);
                _planeGlowLight.shadows = LightShadows.None;
                _planeGlowLight.enabled = false;
            }

            if (!_beaconsBuilt && _stageRoot != null)
            {
                _beaconsBuilt = true;
                _beaconMesh = BuildBeaconRingMesh();
                _guideArrowMesh = BuildGuideArrowMesh();
                Material srcMat = (_starEntries.Count > 0 && _starEntries[0].renderer != null) ? _starEntries[0].renderer.sharedMaterial : null;
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _beaconBaseMat = srcMat != null ? new Material(srcMat) : new Material(urpLit);
                _beaconBaseMat.name = "StoryBeaconGoldMat";
                if (_beaconBaseMat.HasProperty("_BaseColor")) _beaconBaseMat.SetColor("_BaseColor", new Color(1.00f, 0.90f, 0.54f, 1f));
                if (_beaconBaseMat.HasProperty("_EmissionColor")) { _beaconBaseMat.EnableKeyword("_EMISSION"); _beaconBaseMat.SetColor("_EmissionColor", new Color(3.6f, 2.65f, 0.86f, 1f)); }

                for (int i = 0; i < _beacons.Length; i++)
                {
                    var go = new GameObject($"StoryBeacon_{i}");
                    go.transform.SetParent(_stageRoot, false);
                    go.AddComponent<MeshFilter>().sharedMesh = _beaconMesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    Material matCopy = new Material(_beaconBaseMat);
                    mr.sharedMaterial = matCopy;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    go.SetActive(false);

                    // #4 Upright bouncing 3D glowing golden downward guide arrow hovering directly above each interactive target!
                    var arrowGo = new GameObject($"StoryBeaconArrow_{i}");
                    arrowGo.transform.SetParent(_stageRoot, false);
                    arrowGo.AddComponent<MeshFilter>().sharedMesh = _guideArrowMesh;
                    var amr = arrowGo.AddComponent<MeshRenderer>();
                    amr.sharedMaterial = matCopy;
                    amr.shadowCastingMode = ShadowCastingMode.Off;
                    amr.receiveShadows = false;
                    amr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    arrowGo.SetActive(false);

                    _beacons[i] = new BeaconSlot
                    {
                        go = go,
                        transform = go.transform,
                        renderer = mr,
                        mat = matCopy,
                        arrowGo = arrowGo,
                        arrowTransform = arrowGo.transform,
                        arrowRenderer = amr,
                        active = false,
                        baseScale = 1f
                    };
                }
            }

            // Build Act 1 glowing craft delivery tokens (zero pink shader risk)
            if (_craftTokenB01 == null && _stageRoot != null)
            {
                var prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _craftOrbMesh = Instantiate(prim.GetComponent<MeshFilter>().sharedMesh);
                Destroy(prim);

                _craftGoldMat = new Material(_beaconBaseMat);
                if (_craftGoldMat.HasProperty("_EmissionColor")) { _craftGoldMat.EnableKeyword("_EMISSION"); _craftGoldMat.SetColor("_EmissionColor", new Color(3.6f, 2.5f, 0.65f, 1f)); }
                _craftCoralMat = new Material(_beaconBaseMat);
                if (_craftCoralMat.HasProperty("_BaseColor")) _craftCoralMat.SetColor("_BaseColor", new Color(0.98f, 0.72f, 0.48f, 1f));
                if (_craftCoralMat.HasProperty("_EmissionColor")) { _craftCoralMat.EnableKeyword("_EMISSION"); _craftCoralMat.SetColor("_EmissionColor", new Color(3.0f, 1.85f, 0.78f, 1f)); }

                _craftTokenB01 = CreateCraftToken("CraftToken_B01_GoldPigment", B01TokenPos, new Vector3(0.46f, 0.46f, 0.46f), _craftGoldMat);
                _craftTokenC01 = CreateCraftToken("CraftToken_C01_OiledPaper", C01TokenPos, new Vector3(0.56f, 0.30f, 0.30f), _craftCoralMat);

                // Pulsing golden workbench drop-zone ring over A01 for tactile Act 1 grab-carry-place!
                _a01DropZoneRing = new GameObject("A01_CraftDropZoneRing");
                _a01DropZoneRing.transform.SetParent(_stageRoot, false);
                _a01DropZoneRing.transform.localPosition = A01WorkbenchPos + new Vector3(0.10f, 1.35f, -0.25f);
                _a01DropZoneRing.transform.localScale = Vector3.one * 2.15f;
                _a01DropZoneRing.AddComponent<MeshFilter>().sharedMesh = _beaconMesh;
                var dzMr = _a01DropZoneRing.AddComponent<MeshRenderer>();
                dzMr.sharedMaterial = _craftGoldMat;
                dzMr.shadowCastingMode = ShadowCastingMode.Off;
                dzMr.receiveShadows = false;
                _a01DropZoneRing.SetActive(false);
            }

            if (GetComponent<VoiceOverController>() == null)
            {
                gameObject.AddComponent<VoiceOverController>();
            }
            if (GetComponent<A01ShutterAndClockDialController>() == null)
            {
                var dialCtrl = gameObject.AddComponent<A01ShutterAndClockDialController>();
                dialCtrl.EnsureBuilt();
            }
            // Ensure living ecosystem (buntings snapped to full-scale eaves + TripoPuppy/Cat/Bird + wire sanitizer)
            // builds BEFORE StageProgressiveRevealController captures transforms & hides Layer 1..10 at curtain-closed boot!
            var ecoCtrl = GetComponent<LivingTownEcosystemController>();
            if (ecoCtrl != null)
            {
                ecoCtrl.EnsureInitialized();
            }

            // Build diegetic World-Space character speech bubbles
            if (_xiaomanBubble == null && _xiaoman != null)
            {
                _xiaomanBubble = gameObject.AddComponent<PuppetSpeechBubble>();
                _xiaomanBubble.Initialize(_stageRoot, _xiaoman, new Color(0.14f, 0.44f, 0.52f, 1f), 2.35f);
            }
            if (_xiaoxiaBubble == null && _xiaoxia != null)
            {
                _xiaoxiaBubble = gameObject.AddComponent<PuppetSpeechBubble>();
                _xiaoxiaBubble.Initialize(_stageRoot, _xiaoxia, new Color(0.72f, 0.30f, 0.16f, 1f), 2.35f);
            }

            // Capture full-scale 13-building roof bounds BEFORE StageProgressiveRevealController hides buildings at 0.001 scale!
            CacheBuildingBoundsIfNeeded(forceRefresh: true);

            // Build theatrical red velvet opening curtain & 4-wave progressive building reveal controller
            if (_redCurtain == null && _stageRoot != null)
            {
                _redCurtain = gameObject.AddComponent<OpeningRedCurtainController>();
                _redCurtain.Initialize(_stageRoot);
            }
            if (_stageReveal == null && _stageRoot != null)
            {
                _stageReveal = gameObject.AddComponent<StageProgressiveRevealController>();
                _stageReveal.Initialize(_stageRoot);
            }

            EnsureWorldSubtitleCanvasBuilt();
        }

        private GameObject CreateCraftToken(string tokenName, Vector3 stagePos, Vector3 scale, Material mat)
        {
            var go = new GameObject(tokenName);
            go.transform.SetParent(_stageRoot, false);
            go.transform.localPosition = stagePos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = _craftOrbMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            go.SetActive(false);
            return go;
        }

        private void EnsureWorldSubtitleCanvasBuilt()
        {
            if (_worldCanvasBuilt || _stageRoot == null) return;
            _worldCanvasBuilt = true;

            // Item 2: Fixed readable size, razor-sharp 1:1 CJK font rasterization, hidden borders, translucent frosted blur backdrop
            _worldUiFont = StorybookUiSkin.GetCjkUiFont(32);
            Material ovMat = StorybookUiSkin.UiOverlayMaterial;
            _worldCanvasGo = new GameObject("Stage_StorySubtitleWorldCanvas");
            _worldCanvasGo.transform.SetParent(_stageRoot, false);

            var canvas = _worldCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 50;
            _worldCanvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4.0f;

            _worldCanvasRect = _worldCanvasGo.GetComponent<RectTransform>();
            _worldCanvasRect.sizeDelta = new Vector2(1280f, 232f);
            var bgImg = _worldCanvasGo.AddComponent<Image>();
            bgImg.sprite = StorybookUiSkin.PanelSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;
            if (ovMat != null) bgImg.material = ovMat;

            // Extra warm dark backing layer so floating VR subtitle stays effortless to read against glowing lights
            var contrastGo = new GameObject("SubtitleContrastBacking");
            contrastGo.transform.SetParent(_worldCanvasRect, false);
            var contrastRt = contrastGo.AddComponent<RectTransform>();
            contrastRt.anchorMin = Vector2.zero; contrastRt.anchorMax = Vector2.one;
            contrastRt.offsetMin = Vector2.zero; contrastRt.offsetMax = Vector2.zero;
            var contrastImg = contrastGo.AddComponent<Image>();
            contrastImg.sprite = StorybookUiSkin.PanelSprite;
            contrastImg.type = Image.Type.Sliced;
            contrastImg.color = new Color(0.06f, 0.05f, 0.04f, 0.78f);
            contrastImg.raycastTarget = false;
            if (ovMat != null) contrastImg.material = ovMat;

            // Clean borderless translucent header tags (zero border lines, zero FiligreeRule)
            var chapBg = new GameObject("ChapterPill");
            chapBg.transform.SetParent(_worldCanvasRect, false);
            var chapRect = chapBg.AddComponent<RectTransform>();
            chapRect.anchorMin = chapRect.anchorMax = chapRect.pivot = new Vector2(0f, 1f);
            chapRect.anchoredPosition = new Vector2(36f, -14f);
            chapRect.sizeDelta = new Vector2(520f, 36f);
            _worldChapterText = CreateUiText("ChapterText", chapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 25, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1.0f, 0.93f, 0.72f, 1f));

            var gestBg = new GameObject("GesturePill");
            gestBg.transform.SetParent(_worldCanvasRect, false);
            var gestRect = gestBg.AddComponent<RectTransform>();
            gestRect.anchorMin = gestRect.anchorMax = gestRect.pivot = new Vector2(1f, 1f);
            gestRect.anchoredPosition = new Vector2(-36f, -14f);
            gestRect.sizeDelta = new Vector2(460f, 36f);
            _worldGestureBadgeText = CreateUiText("GestureText", gestRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 24, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.84f, 0.94f, 1.0f, 0.98f));

            _worldNarrationText = CreateUiText("NarrationText", _worldCanvasRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -56f), new Vector2(-72f, 100f), 32, FontStyle.Bold, TextAnchor.UpperLeft, new Color(1.0f, 0.99f, 0.97f, 1f));
            _worldNarrationText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _worldNarrationText.lineSpacing = 1.16f;
            _worldPromptText = CreateUiText("PromptText", _worldCanvasRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 34f), new Vector2(-72f, 38f), 24, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1.0f, 0.88f, 0.56f, 0.98f));
            _worldPromptText.rectTransform.pivot = new Vector2(0.5f, 0f);

            // #6 Subtle brass-tinted bottom grab bar hint for VR hand repositioning
            _vrHudGrabHintText = CreateUiText("GrabHandleHint", _worldCanvasRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 6f), new Vector2(-72f, 24f), 17, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.88f, 0.80f, 0.62f, 0.85f));
            _vrHudGrabHintText.rectTransform.pivot = new Vector2(0.5f, 0f);
            _vrHudGrabHintText.text = "━━ ⠿ 伸手握持此字幕板可自由拖放至顺眼位置 ━━";
            _vrHudGrabHintText.gameObject.SetActive(XRSettings.isDeviceActive);

            PositionWorldSubtitleCanvas(immediate: true);
            _worldCanvasGo.SetActive(false);
        }

        private static void CreateUiBar(string barName, RectTransform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(barName);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            go.AddComponent<Image>().color = col;
        }

        private Text CreateUiText(string name, RectTransform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, int fs, FontStyle style, TextAnchor align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.anchoredPosition = pos; rt.sizeDelta = size;
            var txt = go.AddComponent<Text>();
            txt.font = _worldUiFont; txt.fontSize = fs; txt.fontStyle = style; txt.alignment = align; txt.color = color;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap; txt.verticalOverflow = VerticalWrapMode.Overflow; txt.raycastTarget = false;
            Material ovTextMat = StorybookUiSkin.UiTextOverlayMaterial;
            if (ovTextMat != null) txt.material = ovTextMat;
            return txt;
        }

        private void RefreshWorldSubtitleText()
        {
            if (!_worldCanvasBuilt || _worldCanvasGo == null) return;
            int mins = Mathf.FloorToInt(StoryElapsedSeconds / 60f);
            int secs = Mathf.FloorToInt(StoryElapsedSeconds % 60f);
            int actNum = Mathf.Clamp((int)currentAct + 1, 1, 8);
            if (_worldChapterText != null)
            {
                if (currentAct == TonightAct.Act00_CurtainRise)
                    _worldChapterText.text = $"序幕 · {CurrentChapterLabel} ｜ {mins:D2}:{secs:D2}";
                else
                    _worldChapterText.text = $"第 {actNum}/8 幕 · {CurrentChapterLabel} ｜ {mins:D2}:{secs:D2}";
            }
            if (_worldGestureBadgeText != null) _worldGestureBadgeText.text = CurrentGestureBadge;
            if (_worldNarrationText != null)
            {
                string shownNar = !string.IsNullOrEmpty(_displayedNarration) ? _displayedNarration : CurrentNarration;
                _worldNarrationText.text = shownNar;
            }
            if (_worldPromptText != null)
            {
                string promptClean = XRSettings.isDeviceActive ? SanitizePromptForVr(CurrentPrompt) : CurrentPrompt;
                _worldPromptText.text = !string.IsNullOrEmpty(_hoveredHint) ? $"✦ 手势已触达：{_hoveredHint}" : $"▸ {promptClean}";
            }
        }

        private static string SanitizePromptForVr(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string s = raw;
            if (s.Contains("按 Enter") || s.Contains("按 F6"))
            {
                return "按 B/Y 键打开菜单可重演探索另一分支，或继续自由把玩全场 50+ 互动机关";
            }
            s = s.Replace("（PC：快速横扫鼠标或左键点击光环 / 按 E）", "（伸手在光环旁快速横挥，或按住扳机对准点选）");
            s = s.Replace("（PC 可按 E）", "（按握持键或扳机键抓握）");
            s = s.Replace("（或轻触弯月 / 按 E）", "（或伸手轻触弯月）");
            s = s.Replace("（或按 E）", "");
            s = s.Replace(" / 按 E", "");
            s = s.Replace("按 E ", "");
            s = s.Replace("按 Q ", "");
            s = s.Replace("按回车", "按手柄扳机");
            return s;
        }

        private void PositionWorldSubtitleCanvas(bool immediate)
        {
            if (!_worldCanvasBuilt || _worldCanvasGo == null || _stageRoot == null) return;
            bool inTown = _observerController != null && _observerController.zoneMode == ObserverZoneMode.InsideTown;
            Camera cam = Camera.main;
            if (XRSettings.isDeviceActive && cam != null)
            {
                // #1 Fix: Lazy-Follow + Hand-Approach-Freeze + Direct/Ray Dual-Mode Grabbable Subtitle Card!
                // Never runs away when you lean in or reach for it: freezes stationary in world space whenever
                // either hand is within 0.44m OR aiming a Trigger ray at it, and only follows when you walk >0.32m or turn >24°!
                if (_worldCanvasGo.transform.parent != null) _worldCanvasGo.transform.SetParent(null, true);
                Vector3 camPos = cam.transform.position;
                Vector3 rawFwdFlat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                if (rawFwdFlat.sqrMagnitude < 1e-4f) rawFwdFlat = cam.transform.forward;
                rawFwdFlat.Normalize();

                if (immediate || !_vrHudHasFwd)
                {
                    _vrHudSmoothedFwd = rawFwdFlat;
                    _vrHudAnchorCamPos = camPos;
                    _vrHudHasFwd = true;
                }

                bool handApproaching = false;
                bool rayAimingCard = false;
                if (!immediate && _handRig != null && _worldCanvasGo.activeSelf)
                {
                    Vector3 cardW = _worldCanvasGo.transform.position;
                    bool rApproach = _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f && (Vector3.Distance(_handRig.RightHandWorldPos, cardW) < 0.44f || IsHandNearWorldSubtitle(_handRig.RightHandWorldPos));
                    bool lApproach = _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f && (Vector3.Distance(_handRig.LeftHandWorldPos, cardW) < 0.44f || IsHandNearWorldSubtitle(_handRig.LeftHandWorldPos));
                    handApproaching = rApproach || lApproach;
                    rayAimingCard = !_handRig.IsPointerOverVrMenu && _handRig.HasActiveAimRay && IsRayHittingWorldSubtitle(_handRig.ActiveAimRayWorld, out _);

                    if (!_vrHudGrabbed && !_handRig.IsGrabOccupied && !_handRig.IsPointerOverVrMenu)
                    {
                        bool rightDirect = (_handRig.IsRightHandGrabbing || _handRig.RightTriggerValue > 0.65f) && IsHandNearWorldSubtitle(_handRig.RightHandWorldPos);
                        bool leftDirect = (_handRig.IsLeftHandGrabbing || _handRig.LeftTriggerValue > 0.65f) && IsHandNearWorldSubtitle(_handRig.LeftHandWorldPos);
                        bool rayGrab = rayAimingCard && (_handRig.IsRightHandGrabbing || _handRig.IsLeftHandGrabbing || _handRig.JustPinchedThisFrame);

                        if (rightDirect || leftDirect)
                        {
                            _vrHudGrabbed = true;
                            _vrHudGrabByRay = false;
                            _vrHudGrabLeft = leftDirect && !rightDirect;
                            Vector3 handW = _vrHudGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos;
                            _vrHudGrabOffsetWorld = _worldCanvasGo.transform.position - handW;
                            _handRig.IsGrabOccupied = true;
                            _handRig.SendHapticPulseForNode(_vrHudGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.24f, 0.03f);
                        }
                        else if (rayGrab && IsRayHittingWorldSubtitle(_handRig.ActiveAimRayWorld, out Vector3 hitPt))
                        {
                            _vrHudGrabbed = true;
                            _vrHudGrabByRay = true;
                            _vrHudGrabLeft = !_handRig.IsRightHandActive;
                            _vrHudRayGrabDist = Mathf.Clamp(Vector3.Distance(_handRig.ActiveAimRayWorld.origin, hitPt), 0.38f, 1.35f);
                            _vrHudGrabOffsetWorld = _worldCanvasGo.transform.position - hitPt;
                            _handRig.IsGrabOccupied = true;
                            _handRig.SendHapticPulseForNode(_vrHudGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.24f, 0.03f);
                        }
                    }
                    else if (_vrHudGrabbed)
                    {
                        bool stillHeld = _vrHudGrabByRay
                            ? (_handRig.IsPinchingOrGrabbing || _handRig.IsRightHandGrabbing || _handRig.IsLeftHandGrabbing)
                            : (_vrHudGrabLeft ? (_handRig.IsLeftHandGrabbing || _handRig.LeftTriggerValue > 0.45f) : (_handRig.IsRightHandGrabbing || _handRig.RightTriggerValue > 0.45f));
                        if (!stillHeld)
                        {
                            _vrHudGrabbed = false;
                            _vrHudGrabByRay = false;
                            _handRig.IsGrabOccupied = false;
                            _vrHudAnchorCamPos = camPos;
                            Vector3 rel = _worldCanvasGo.transform.position - camPos;
                            Vector3 rightFlat = Vector3.Cross(Vector3.up, _vrHudSmoothedFwd).normalized;
                            _vrHudCustomDist = Mathf.Clamp(Vector3.Dot(rel, _vrHudSmoothedFwd), 0.42f, 1.30f);
                            _vrHudCustomHeight = Mathf.Clamp(rel.y, -0.22f, 0.56f);
                            _vrHudCustomLateral = Mathf.Clamp(Vector3.Dot(rel, rightFlat), -0.45f, 0.45f);
                            _handRig.SendHapticPulseForNode(_vrHudGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.18f, 0.025f);
                        }
                        else
                        {
                            Vector3 dragPos;
                            if (_vrHudGrabByRay)
                            {
                                Ray r = _handRig.ActiveAimRayWorld;
                                dragPos = r.origin + r.direction * _vrHudRayGrabDist + _vrHudGrabOffsetWorld;
                            }
                            else
                            {
                                Vector3 handW = _vrHudGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos;
                                dragPos = handW + _vrHudGrabOffsetWorld;
                            }
                            Vector3 fromEye = dragPos - camPos;
                            float dMag = Mathf.Clamp(fromEye.magnitude, 0.42f, 1.30f);
                            if (fromEye.sqrMagnitude > 1e-4f) dragPos = camPos + fromEye.normalized * dMag;
                            _worldCanvasGo.transform.position = Vector3.Lerp(_worldCanvasGo.transform.position, dragPos, 1f - Mathf.Exp(-18f * Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f)));
                            Vector3 faceDir = _worldCanvasGo.transform.position - camPos;
                            if (faceDir.sqrMagnitude > 1e-5f)
                                _worldCanvasGo.transform.rotation = Quaternion.LookRotation(faceDir.normalized, Vector3.up);
                            _worldCanvasGo.transform.localScale = Vector3.one * Mathf.Clamp(dMag * 0.00078f, 0.00040f, 0.00095f);
                            if (_vrHudGrabHintText != null) _vrHudGrabHintText.text = "✦ 正在调整位置 · 松手即锁定在此处";
                            return;
                        }
                    }
                }
                if (_vrHudGrabHintText != null)
                {
                    _vrHudGrabHintText.text = (handApproaching || rayAimingCard)
                        ? "✦ 已定住字幕板 · 握持或按扳机即可自由拖放"
                        : "━━ ⠿ 靠近或用扳机指向即可定住并拖放此字幕板 ━━";
                }

                // Freeze completely in world space while hand approaches or ray aims at it (ZERO running away!)
                if (!immediate && (handApproaching || rayAimingCard))
                {
                    return;
                }

                if (!immediate)
                {
                    float yawDeltaDeg = Vector3.Angle(_vrHudSmoothedFwd, rawFwdFlat);
                    if (yawDeltaDeg > 24f)
                    {
                        float yawFollow = 1f - Mathf.Exp(-4.5f * Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f));
                        _vrHudSmoothedFwd = Vector3.Slerp(_vrHudSmoothedFwd, rawFwdFlat, yawFollow).normalized;
                    }
                    // Lazy positional deadzone (0.32m): leaning forward to read/grab NEVER pushes the subtitle back!
                    Vector3 camShift = camPos - _vrHudAnchorCamPos;
                    if (camShift.magnitude > 0.32f)
                    {
                        float posFollow = 1f - Mathf.Exp(-4.0f * Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f));
                        _vrHudAnchorCamPos = Vector3.Lerp(_vrHudAnchorCamPos, camPos, posFollow);
                    }
                }

                Vector3 rightAxis = Vector3.Cross(Vector3.up, _vrHudSmoothedFwd).normalized;
                Vector3 targetPos = _vrHudAnchorCamPos + _vrHudSmoothedFwd * _vrHudCustomDist + Vector3.up * _vrHudCustomHeight + rightAxis * _vrHudCustomLateral;
                Vector3 lookDir = targetPos - camPos;
                Quaternion targetRot = lookDir.sqrMagnitude > 1e-5f
                    ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                    : Quaternion.LookRotation(_vrHudSmoothedFwd, Vector3.up);
                Vector3 targetScale = Vector3.one * Mathf.Clamp(_vrHudCustomDist * 0.00078f, 0.00042f, 0.00095f);
                if (immediate)
                {
                    _worldCanvasGo.transform.position = targetPos;
                    _worldCanvasGo.transform.rotation = targetRot;
                    _worldCanvasGo.transform.localScale = targetScale;
                }
                else
                {
                    float k = 1f - Mathf.Exp(-5.5f * Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f));
                    _worldCanvasGo.transform.position = Vector3.Lerp(_worldCanvasGo.transform.position, targetPos, k);
                    _worldCanvasGo.transform.rotation = Quaternion.Slerp(_worldCanvasGo.transform.rotation, targetRot, k);
                    _worldCanvasGo.transform.localScale = Vector3.Lerp(_worldCanvasGo.transform.localScale, targetScale, k);
                }
            }
            else if (inTown && cam != null)
            {
                if (_worldCanvasGo.transform.parent != null) _worldCanvasGo.transform.SetParent(null, true);
                Vector3 fwdFlat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                if (fwdFlat.sqrMagnitude < 1e-4f) fwdFlat = cam.transform.forward;
                fwdFlat.Normalize();
                Vector3 targetPos = cam.transform.position + fwdFlat * 0.86f - Vector3.up * 0.27f;
                Quaternion targetRot = Quaternion.LookRotation((targetPos - cam.transform.position).normalized, Vector3.up);
                Vector3 targetScale = Vector3.one * 0.00050f;
                if (immediate) { _worldCanvasGo.transform.position = targetPos; _worldCanvasGo.transform.rotation = targetRot; _worldCanvasGo.transform.localScale = targetScale; }
                else { float k = Mathf.Clamp01(Time.deltaTime * 6.5f); _worldCanvasGo.transform.position = Vector3.Lerp(_worldCanvasGo.transform.position, targetPos, k); _worldCanvasGo.transform.rotation = Quaternion.Slerp(_worldCanvasGo.transform.rotation, targetRot, k); _worldCanvasGo.transform.localScale = Vector3.Lerp(_worldCanvasGo.transform.localScale, targetScale, k); }
            }
            else
            {
                if (_worldCanvasGo.transform.parent != _stageRoot) _worldCanvasGo.transform.SetParent(_stageRoot, false);
                _worldCanvasGo.transform.localPosition = new Vector3(0.0f, 0.85f, -12.85f);
                _worldCanvasGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                _worldCanvasGo.transform.localScale = Vector3.one * 0.0094f;
            }
        }

        private bool IsHandNearWorldSubtitle(Vector3 handWorldPos)
        {
            if (_worldCanvasGo == null || !_worldCanvasGo.activeSelf || handWorldPos.sqrMagnitude < 1e-5f) return false;
            Vector3 local = _worldCanvasGo.transform.InverseTransformPoint(handWorldPos);
            return Mathf.Abs(local.x) <= 780f && Mathf.Abs(local.y) <= 260f && Mathf.Abs(local.z) <= 380f;
        }

        private bool IsRayHittingWorldSubtitle(Ray ray, out Vector3 hitWorld)
        {
            hitWorld = Vector3.zero;
            if (_worldCanvasGo == null || !_worldCanvasGo.activeSelf) return false;
            Plane p = new Plane(_worldCanvasGo.transform.forward, _worldCanvasGo.transform.position);
            if (!p.Raycast(ray, out float enter) || enter < 0.08f || enter > 2.2f) return false;
            hitWorld = ray.GetPoint(enter);
            Vector3 local = _worldCanvasGo.transform.InverseTransformPoint(hitWorld);
            return Mathf.Abs(local.x) <= 720f && Mathf.Abs(local.y) <= 210f;
        }

        public void ResetVrSubtitlePlacement()
        {
            _vrHudCustomDist = 0.62f;
            _vrHudCustomHeight = 0.24f;
            _vrHudCustomLateral = 0f;
            _vrHudGrabbed = false;
            _vrHudGrabByRay = false;
            _vrHudHasFwd = false;
        }

        public void ToggleStory() { if (IsStoryActive) StopStoryReturnToSandbox(); else StartStory(); }

        public void SetPaused(bool paused)
        {
            if (!IsStoryActive) { IsPaused = false; return; }
            IsPaused = paused;
        }

        public void TogglePause()
        {
            if (!IsStoryActive) return;
            IsPaused = !IsPaused;
        }

        public void StartStory()
        {
            IsPaused = false;
            EnsureStoryRuntimeResources();
            if (_legacyStoryDirector != null) _legacyStoryDirector.storyModeEnabled = false;
            if (_ornamentsMotion != null)
            {
                Vector3 restPlane = _ornamentsMotion.GetRestStageLocalPosition("PaperPlane_01");
                if (restPlane.sqrMagnitude > 0.01f) _planeStartPos = restPlane;
                _ornamentsMotion.ClearAllOverrides();
            }

            StoryElapsedSeconds = 0f;
            _chosenBranchLabel = "纸飞机传信";
            _cranesDancing = false;
            _planeReturning = false;
            _planeFlying = false;
            _planeGrabbed = false;
            _imbalanceActive = false;
            _cloudSmoothActive = false;
            _tokenFlying = false;
            _craftTokenHeld = false;
            _shutterCordHeld = false;
            _sunHeld = false;
            _draggedCloudIdx = -1;
            _clockRopeHeld = false;
            _lastVoicedNarration = string.Empty;
            _displayedNarration = string.Empty;
            _pendingUnvoicedNarration = string.Empty;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
            if (_craftTokenB01 != null) _craftTokenB01.SetActive(false);
            if (_craftTokenC01 != null) _craftTokenC01.SetActive(false);
            if (_a01DropZoneRing != null) _a01DropZoneRing.SetActive(false);
            VoiceOverController.StopAll();
            _xiaomanBubble?.HideImmediate();
            _xiaoxiaBubble?.HideImmediate();

            _curtainPartingStarted = false;
            _wingsEntered = false;
            _wingsArrivedCount = 0;

            _stageReveal?.HideAllImmediate();
            _redCurtain?.SetOpenImmediate(0.0f);

            SetCloudsStagePositionsImmediate(CloudRestStagePos, true);
            if (_xiaoman != null)
            {
                _xiaoman.StopRoute();
                _xiaoman.SnapToPose(new Vector3(-13.6f, 0.03f, 0.6f), true, PuppetMotionState.StandWatch, overrideYaw: 120f);
                if (_sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _xiaoman.SetUmbrellaDroop(0.45f); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, false); }
            }
            if (_xiaoxia != null)
            {
                _xiaoxia.StopRoute();
                _xiaoxia.SnapToPose(new Vector3(13.6f, 0.03f, 0.6f), false, PuppetMotionState.StandWatch, overrideYaw: -120f);
            }
            SetPuppetsVisible(false);

            _handRig?.ClearAuditHandOverride();
            _handRig?.SetStoryModeActive(true);
            _vrHudHasFwd = false;
            if (_worldCanvasGo != null) _worldCanvasGo.SetActive(true);
            EnterAct(TonightAct.Act00_CurtainRise);
        }

        /// <summary>
        /// #1 Seamless opening from the physical front-right antique-brass music-box handwheel:
        /// Preserves the player's hand-wound curtain opening progress and smoothly finishes parting the red velvet curtain!
        /// </summary>
        public void StartStoryFromHandwheel()
        {
            float woundOpen = _redCurtain != null ? Mathf.Clamp01(_redCurtain.Open01) : 0f;
            StartStory();
            if (_redCurtain != null && woundOpen > 0.01f)
            {
                _redCurtain.SetOpenImmediate(woundOpen);
            }
            BeginOpeningCurtainPart();
        }

        public void StopStoryReturnToSandbox()
        {
            IsPaused = false;
            if (currentAct == TonightAct.Inactive) return;
            currentAct = TonightAct.Inactive;
            CurrentChapterLabel = CurrentGestureBadge = CurrentNarration = CurrentPrompt = _hoveredHint = string.Empty;
            IsHoveringStoryBeacon = false;
            _planeGrabbed = false;
            _imbalanceActive = false;
            _cloudSmoothActive = false;
            _tokenFlying = false;
            _craftTokenHeld = false;
            _shutterCordHeld = false;
            _sunHeld = false;
            _draggedCloudIdx = -1;
            _clockRopeHeld = false;
            _lastVoicedNarration = string.Empty;
            _displayedNarration = string.Empty;
            _pendingUnvoicedNarration = string.Empty;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
            if (_craftTokenB01 != null) _craftTokenB01.SetActive(false);
            if (_craftTokenC01 != null) _craftTokenC01.SetActive(false);
            if (_a01DropZoneRing != null) _a01DropZoneRing.SetActive(false);
            VoiceOverController.StopAll();
            _xiaomanBubble?.HideImmediate();
            _xiaoxiaBubble?.HideImmediate();

            _redCurtain?.SetOpenImmediate(1.0f);
            _stageReveal?.SetAllRevealedImmediate();
            SetPuppetsVisible(true);
            _spotChoreo?.RestoreRestImmediate();
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.SandboxLullaby, 0.30f, 3.6f);
            _audioSynth?.SetRainAmbience(0f);

            _handRig?.ClearAuditHandOverride();
            _handRig?.SetStoryModeActive(false);
            if (_worldCanvasGo != null) _worldCanvasGo.SetActive(false);
            RestoreVisualDefaults();
        }

        private void RestoreVisualDefaults()
        {
            ClearAllBeacons();
            if (_planeGlowLight != null) _planeGlowLight.enabled = false;
            _ornamentsMotion?.ClearAllOverrides();
            for (int i = 0; i < _beamEntries.Count; i++)
                if (_beamEntries[i].instancedMat != null && _beamEntries[i].instancedMat.HasProperty("_Intensity"))
                    _beamEntries[i].instancedMat.SetFloat("_Intensity", _beamEntries[i].baseIntensity);
            bool hadScaled = false;
            for (int i = 0; i < _poolLights.Count; i++)
            {
                var pe = _poolLights[i];
                if (pe.scaledEntry != null) { pe.scaledEntry.intensityAtDiorama = pe.origIntensityAtDiorama; hadScaled = true; }
                else if (pe.light != null) pe.light.intensity = pe.origLightIntensity;
            }
            if (hadScaled && _stageController != null) _stageController.UpdatePhotometricLights();
            for (int i = 0; i < _starEntries.Count; i++)
                if (_starEntries[i].instancedMat != null && _starEntries[i].instancedMat.HasProperty("_EmissionColor"))
                    _starEntries[i].instancedMat.SetColor("_EmissionColor", _starEntries[i].baseEmissive);

            SetCloudsStagePositionsImmediate(CloudRestStagePos, true);
            if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(SunRestPos);
            if (_lightingDirector != null)
            {
                _lightingDirector.SetA01ShutterClosed(false, true);
                _lightingDirector.SetCloudRain(0f, true);
                _lightingDirector.UpdateBridgeLamps(Vector3.zero, false, 0f);
                _lightingDirector.SetDryOneSqmCircleAlpha(0f);
                _lightingDirector.UpdateClockHands(304.25f, 51f);
            }
            if (_xiaoman != null)
            {
                _xiaoman.StopRoute(); _xiaoman.SetUmbrellaDroop(0f);
                _xiaoman.SnapToPose(new Vector3(-0.20f, 0.03f, -7.55f), true, PuppetMotionState.StandWatch);
                if (_sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true); }
            }
            if (_xiaoxia != null) { _xiaoxia.StopRoute(); _xiaoxia.SnapToPose(new Vector3(0.65f, 0.03f, -7.65f), false, PuppetMotionState.StandWatch); }
        }

        // ==================== 8-Act Entry ====================
        private void EnterAct(TonightAct act)
        {
            currentAct = act;
            _actStep = 0;
            _stepTimer = 0f;
            _planeGrabbed = false;
            _imbalanceActive = false;
            ClearAllBeacons();
            if (_craftTokenB01 != null) _craftTokenB01.SetActive(false);
            if (_craftTokenC01 != null) _craftTokenC01.SetActive(false);
            if (_worldCanvasGo != null && !_worldCanvasGo.activeSelf) _worldCanvasGo.SetActive(true);

            switch (act)
            {
                case TonightAct.Act00_CurtainRise: SetupAct00CurtainRise(); break;
                case TonightAct.Act0_PrologueRainOnStrings: SetupAct0(); break;
                case TonightAct.Act1_SecretPaintedSun: SetupAct1(); break;
                case TonightAct.Act2_WindowMisunderstanding: SetupAct2(); break;
                case TonightAct.Act3_ThresholdAndPlane: SetupAct3(); break;
                case TonightAct.Act4_PartCloudsAndOneSqm: SetupAct4(); break;
                case TonightAct.Act5_BridgeAndClocktower: SetupAct5(); break;
                case TonightAct.Act6_CranesAndFarewellTerrace: SetupAct6(); break;
                case TonightAct.Act7_LiftLastCloudFinale: SetupAct7(); break;
            }
            PositionWorldSubtitleCanvas(immediate: true);
            RefreshWorldSubtitleText();
        }

        private void SetupAct00CurtainRise()
        {
            _curtainPartingStarted = false;
            _wingsEntered = false;
            _wingsArrivedCount = 0;
            SetPuppetsVisible(false);
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.OvertureVelvet, 0.44f, 3.6f);
            _audioSynth?.SetRainAmbience(0f);
            _spotChoreo?.SetChoreography(SpotlightChoreoMode.CurtainClosed, new Vector3(0f, 3.0f, -2.5f), Vector3.zero, 2.5f);
            SetBeamIntensityMultipliers(0.06f, 0.06f, 0.06f, 0.06f);
            SetPoolLightMultipliers(0.18f, 0.28f, 0.18f);
            if (_lightingDirector != null)
            {
                _lightingDirector.SetA01ShutterClosed(false, true);
                _lightingDirector.SetCloudRain(0f, true);
                _lightingDirector.UpdateBridgeLamps(Vector3.zero, false, 0f);
                _lightingDirector.SetDryOneSqmCircleAlpha(0f);
                _lightingDirector.UpdateClockHands(300f, 0f);
            }
            SetBeacon(0, "act00_curtain", "挥手或轻触拉开红丝绒大幕", VRGesturePose.PalmSwipe, _redCurtain != null ? _redCurtain.GetCurtainCenterStagePos() : new Vector3(0f, 5.8f, -2.55f), 1.45f);
            CurrentChapterLabel = "红幕轻启";
            CurrentGestureBadge = "开场 · 挥手启幕";
            CurrentNarration = "剧场灯光渐暗，一平方米的微缩纸镇正在红丝绒大幕后静静等待苏醒……";
            CurrentPrompt = "挥手或轻触红幕布中央（或按 E）亲手拉开大幕，静候片刻也将自动启幕";
        }

        private void BeginOpeningCurtainPart()
        {
            if (_curtainPartingStarted) return;
            _curtainPartingStarted = true;
            _actStep = 1;
            _stepTimer = 0f;
            ClearAllBeacons();
            _audioSynth?.PlayPaperRustle(StageToWorld(new Vector3(0f, 5.0f, -2.0f)), 0.55f);
            _audioSynth?.PlayPluckNote(0, StageToWorld(new Vector3(0f, 5.0f, -2.0f)), 0.45f);
            float remDur = _redCurtain != null ? Mathf.Lerp(3.6f, 1.4f, _redCurtain.Open01) : 3.6f;
            _redCurtain?.AnimateToOpen(1.0f, remDur);
            SetPoolLightMultipliers(0.32f, 0.72f, 0.30f);
            CurrentChapterLabel = "幕后登场";
            CurrentGestureBadge = "开场 · 红幕缓缓拉开";
            CurrentNarration = "深红丝绒大幕缓缓向两侧收拢，空旷的圆形舞台中央正等待主角步入……";
            CurrentPrompt = "请凝望左右两侧红幕，小满与小夏正从幕后缓步走上舞台……";
        }

        private void LaunchWingEntrances()
        {
            if (_wingsEntered) return;
            _wingsEntered = true;
            _wingsArrivedCount = 0;
            SetPuppetsVisible(true);

            Vector3[] xmIn =
            {
                new Vector3(-12.8f, 0.03f,  0.4f),
                new Vector3(-11.0f, 0.03f, -2.2f),
                new Vector3( -7.5f, 0.03f, -4.8f),
                new Vector3( -4.2f, 0.03f, -6.6f),
                new Vector3( -2.1f, 0.03f, -7.2f)
            };
            Vector3[] xxIn =
            {
                new Vector3( 12.8f, 0.03f,  0.4f),
                new Vector3( 11.0f, 0.03f, -2.2f),
                new Vector3(  7.5f, 0.03f, -4.8f),
                new Vector3(  4.2f, 0.03f, -6.6f),
                new Vector3(  2.1f, 0.03f, -7.2f)
            };

            void OnWingArrived()
            {
                _wingsArrivedCount++;
                if (currentAct == TonightAct.Act00_CurtainRise && _wingsArrivedCount >= 2 && _actStep < 2)
                {
                    _actStep = 2;
                    _stepTimer = 0f;
                    _xiaoman?.LookAtStageLocalPoint(new Vector3(2.1f, 0.03f, -7.2f));
                    _xiaoxia?.LookAtStageLocalPoint(new Vector3(-2.1f, 0.03f, -7.2f));
                    if (_xiaoman != null) _xiaoman.motionState = PuppetMotionState.WaveGreet;
                    if (_xiaoxia != null) _xiaoxia.motionState = PuppetMotionState.BowThanks;
                    _xiaomanBubble?.ShowLine("小满", "红幕拉开了！今晚的雨夜故事，要先搭起我的小伞坊……", 5.2f, lateralOffsetStage: -0.75f);
                    _xiaoxiaBubble?.ShowLine("小夏", "嘘，看上面——云端里的执灯人已经入座啦。", 5.2f, lateralOffsetStage: 0.75f);
                    CurrentNarration = "小满与小夏从左右幕侧走到舞台中央相视一笑，整座纸镇即将如立体书般逐层展开。";
                    CurrentPrompt = "前场伞坊与弯月即将升起……";
                }
            }

            if (_xiaoman != null) _xiaoman.SetRoute(xmIn, 1.55f, OnWingArrived); else _wingsArrivedCount++;
            if (_xiaoxia != null) _xiaoxia.SetRoute(xxIn, 1.55f, OnWingArrived); else _wingsArrivedCount++;
        }

        private void SetupAct0()
        {
            _redCurtain?.SetOpenImmediate(1.0f);
            SetPuppetsVisible(true);
            EnsurePuppetNearRouteStart(_xiaoman, new Vector3(-2.1f, 0.03f, -7.2f), 4.5f, PuppetMotionState.StandWatch);
            EnsurePuppetNearRouteStart(_xiaoxia, new Vector3(2.1f, 0.03f, -7.2f), 4.5f, PuppetMotionState.StandWatch);
            _stageReveal?.RevealUpToWave(1); // Layer 1: ONLY A01 Umbrella Workshop + Pearl Crescent Moon!
            _act0EnterDispatched = false;
            _prologueIgniting = false; _prologueIgniteTimer = 0f; _prologueNotesPlayed = 0;
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.WorkshopWaltz, 0.44f, 3.6f);
            _audioSynth?.SetRainAmbience(0.18f);
            _ornamentsMotion?.SetStarGlobalScale(0.85f);
            SetAllStarsEmissiveMultiplier(0.22f);
            SetBeamIntensityMultipliers(0.08f, 0.08f, 0.08f, 0.08f);
            SetPoolLightMultipliers(0.65f, 0.35f, 0.26f);
            if (_lightingDirector != null) { _lightingDirector.SetA01ShutterClosed(false, true); _lightingDirector.SetCloudRain(0.10f, false); _lightingDirector.UpdateBridgeLamps(Vector3.zero, false, 0f); _lightingDirector.SetDryOneSqmCircleAlpha(0f); _lightingDirector.UpdateClockHands(300f, 0f); }

            // Xiaoman waits 0.55s for A01 pop-up before walking cleanly via open east aisle into A01; Xiaoxia waits on flat front plaza
            if (_xiaoxia != null)
            {
                _xiaoxia.SetRoute(new[] { _xiaoxia.StageLocalPos, new Vector3(2.0f, 0.03f, -7.2f) }, 1.50f, () =>
                {
                    if (_xiaoxia != null) _xiaoxia.LookAtStageLocalPoint(A01WorkbenchPos);
                });
            }

            _xiaomanBubble?.ShowLine("小满", "糟了……金黄水粉用光了，伞里的太阳只画了一半！", 5.5f);
            CurrentChapterLabel = "雨夜与秘密委托";
            CurrentGestureBadge = "第1层 · 伞坊独起与孤月";
            CurrentNarration = "小满的 A01 小伞坊率先如立体书般升起，珍珠弯月独自垂落夜空；整座小镇仍在沉睡……";
            CurrentPrompt = "请聆听工坊里的低语，准备轻触弯月唤醒西侧街邻……";
        }

        private void SetupAct1()
        {
            _redCurtain?.SetOpenImmediate(1.0f);
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(3); // Layer 3: B01 Red Art Studio + C01 Paper Workshop + S2 stairs & props!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.WorkshopWaltz, 0.44f, 3.6f);
            _audioSynth?.SetRainAmbience(0.24f);
            EnsurePuppetNearRouteStart(_xiaoman, A01WorkbenchPos, 1.4f, PuppetMotionState.IdleCraft);
            ParkUmbrellaAtA01Stand();
            _b01Delivered = false;
            _c01Delivered = false;
            _tokenFlying = false;
            SetBeamIntensityMultipliers(1.0f, 1.0f, 1.0f, 1.0f);
            SetPoolLightMultipliers(1.22f, 0.92f, 0.88f);
            SetAllStarsEmissiveMultiplier(0.65f);
            _ornamentsMotion?.SetStarGlobalScale(0.95f);

            // #1 Wait until Layer 3 (B01 Red Art Studio & C01 Paper Workshop) finishes rising BEFORE spawning the 2 craft tokens & beacons!
            _act1BeaconsWaitingForBuildings = true;
            _act1TokenFade01 = 0f;
            ClearAllBeacons();
            if (_craftTokenB01 != null) { _craftTokenB01.transform.localPosition = B01TokenPos; _craftTokenB01.transform.localScale = Vector3.one * 0.01f; _craftTokenB01.SetActive(false); }
            if (_craftTokenC01 != null) { _craftTokenC01.transform.localPosition = C01TokenPos; _craftTokenC01.transform.localScale = Vector3.one * 0.01f; _craftTokenC01.SetActive(false); }

            // Xiaoxia climbs newly risen S1 stairs to B01 balcony to look at paintings while waiting
            if (_xiaoxia != null)
            {
                _xiaoxia.SetRoute(new[]
                {
                    _xiaoxia.StageLocalPos,
                    new Vector3(-3.8f, 0.03f, -4.5f),
                    new Vector3(-5.68f, 0.03f, -2.05f),
                    new Vector3(-5.27f, 1.47f, 0.05f),
                    XiaoxiaWestStartPos
                }, 1.55f);
            }

            _xiaomanBubble?.ShowLine("小满", "红画室和纸艺坊正在升起啦！等它们落稳，能帮我借来颜料和油纸吗？", 6.5f);
            CurrentChapterLabel = "跨屋递物：晴天配方";
            CurrentGestureBadge = "第3层 · 双工坊正在升起";
            CurrentNarration = "应小满所求，B01 红画室与 C01 纸艺坊正拔地而起，待两座工坊稳稳落座后，晴天配方材料便会亮起……";
            CurrentPrompt = "请稍候双工坊升起到位……";
        }

        private void ParkUmbrellaAtA01Stand()
        {
            if (_xiaoman != null && _stageRoot != null) _xiaoman.DetachUmbrella(_stageRoot, A01UmbrellaStandPos);
            if (_sharedUmbrellaPivot != null && _stageRoot != null)
            {
                _sharedUmbrellaPivot.SetParent(_stageRoot, true);
                StagePivotNormalizer.SetStageLocalPosition(_stageRoot, _sharedUmbrellaPivot, A01UmbrellaStandPos);
                _sharedUmbrellaPivot.localRotation = Quaternion.Euler(0f, 22f, -10f);
            }
        }

        private void RefreshAct1CraftBeacons()
        {
            ClearAllBeacons();
            int done = (_b01Delivered ? 1 : 0) + (_c01Delivered ? 1 : 0);
            int slot = 0;
            if (!_b01Delivered) SetBeacon(slot++, "act1_b01_pigment", "从 B01 二楼红画室取金黄颜料送给 A01", VRGesturePose.PinchGrab, B01TokenPos, 1.15f);
            if (!_c01Delivered) SetBeacon(slot++, "act1_c01_paper", "从 C01 二楼纸艺坊取防雨油纸送给 A01", VRGesturePose.PinchGrab, C01TokenPos, 1.15f);
            CurrentChapterLabel = "跨屋递物：晴天配方";
            CurrentGestureBadge = done < 2 ? "第3层 · 双工坊应声升起" : "第4层 · 中央集市苏醒";
            CurrentNarration = done < 2
                ? "应小满所求，B01 二楼红画室与 C01 纸艺坊拔地而起！请把金黄颜料与防雨油纸送入 A01。"
                : "晴天宽伞完工的暖意唤醒了中央集市、街道灯串、轻烟与萤火虫！";
            CurrentPrompt = done < 2
                ? $"用手抓起发光材料，亲手搬运到 A01 伞坊金环内松手（PC 可按 E）：已送达 {done}/2"
                : "中央集市街铺与灯串正次第展开，小满刷刷画完了伞里的太阳……";
        }

        private void SetupAct2()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(5); // Layer 5: Central Market B04/B02/B03 + Festoons + Smoke + Fireflies (8 buildings; clocktower & rain clouds still hidden!)
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.StormTension, 0.44f, 3.8f);
            _audioSynth?.SetRainAmbience(0.55f);
            if (_xiaoman != null && !_xiaoman.IsMovingOnRoute) _xiaoman.motionState = PuppetMotionState.IdleCraft;
            EnsurePuppetNearRouteStart(_xiaoxia, RouteAct1Xiaoxia[0], 2.2f, PuppetMotionState.StandWatch);
            _audioSynth?.PlayPluckNote(7, StageToWorld(new Vector3(0f, 6.5f, 9.0f)), 0.45f);
            CurrentChapterLabel = "窗前误会";
            CurrentGestureBadge = "第5层 · 中央集市灯火";
            CurrentNarration = "中央集市与暖金灯串次第亮起，拎着行囊的小夏走下湿石阶，想在远行前与小满道别。";
            CurrentPrompt = "小夏正沿着西侧石阶一步步走向 A01 伞坊……";
            _xiaoxiaBubble?.ShowLine("小夏", "午夜的车快开了……临走前，再去伞坊看看小满吧。", 5.5f);

            _xiaoxia?.SetRoute(RouteAct1Xiaoxia, 1.25f, () =>
            {
                if (currentAct != TonightAct.Act2_WindowMisunderstanding) return;
                _actStep = 1; _stepTimer = 0f;
                _xiaoxia.LookAtStageLocalPoint(A01WorkbenchPos);
                _xiaoxiaBubble?.ShowLine("小夏", "小满，你在里面吗？我有话想对你说……", 6.0f);
                SetBeacon(0, "act2_knock", "轻触窗外替小夏敲响玻璃", VRGesturePose.IndexPoke, A01OutsideKnockPos + new Vector3(0f, 1.15f, 0f), 1.05f);
                CurrentGestureBadge = "手势 · 食指轻叩玻璃";
                CurrentNarration = "小夏停在 A01 雨窗外，收起平日的调皮，轻轻抬起了指节。";
                CurrentPrompt = "伸手轻触 A01 窗前的金色光环（或按 E）替小夏敲响两下玻璃窗";
            });
        }

        private void SetupAct3()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(7); // Layer 7: D02 + 3 Hanging Umbrellas + Sky Fly-Bars & Origami Stars/Planes/Cranes (10 buildings)!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.StormTension, 0.44f, 3.5f);
            _audioSynth?.SetRainAmbience(0.85f);
            EnsurePuppetNearRouteStart(_xiaoman, RouteA01BenchToSill[0], 1.5f, PuppetMotionState.IdleCraft);
            // Smoothly raise A01 hinged shutters & return umbrella to Xiaoman so he walks out cleanly (never trapped!)
            _lightingDirector?.SetA01ShutterClosed(false, false);
            if (_xiaoman != null && _sharedUmbrellaPivot != null)
            {
                _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero);
                _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true);
            }
            _planeGrabbed = false; _planeFlying = false; _planeReturning = false; _planeFlightT = 0f;
            _planeLaunchPos = _planeStartPos;
            MoveCloudsSmooth(CloudStormStagePos, 2.0f);
            _lightingDirector?.SetCloudRain(0.85f, false);

            CurrentChapterLabel = "挽留的双线抉择";
            CurrentGestureBadge = "第7层 · 星鹤悬伞与飞杆";
            CurrentNarration = "空中飞杆、悬吊彩伞与纸飞机自顶棚垂降！小满抱着画好的宽伞走到门槛前，却被雨滴吓得缩回脚。";
            CurrentPrompt = "小满正犹豫地走到 A01 门廊边……";
            _xiaomanBubble?.ShowLine("小满", "好冷……我做了一辈子伞，却从来不敢踩进雨里……", 5.5f);

            _xiaoman?.SetRoute(RouteA01BenchToSill, 1.10f, () =>
            {
                if (currentAct != TonightAct.Act3_ThresholdAndPlane) return;
                _actStep = 1; _stepTimer = 0f;
                _xiaoman.LookAtStageLocalPoint(new Vector3(0.95f, 0.03f, -7.90f));
                _xiaomanBubble?.ShowLine("小满", "执灯人，帮帮我！是放飞檐下的纸飞机，还是推窗点亮街灯唤住她？", 7.0f);
                // TRUE DUAL-BRANCH PLAYER CHOICE!
                SetBeacon(0, "act3_branch_plane", "【抉择A】捏合抛飞纸飞机传信给小夏", VRGesturePose.PinchGrab, _planeStartPos, 1.18f);
                SetBeacon(1, "act3_branch_festoon", "【抉择B】推开百叶并挥手点亮整街灯串唤回她", VRGesturePose.PalmSwipe, new Vector3(-2.60f, 4.40f, -6.40f), 1.25f);
                CurrentGestureBadge = "双线抉择 · 纸飞机 / 灯串";
                CurrentNarration = "你可以选择放飞小满的「纸飞机」送去字条，或挥手点亮「整街灯串」唤住小夏！";
                CurrentPrompt = "左上方抓握抛飞纸飞机（抉择A），或广场中挥手点亮灯串波浪（抉择B）";
            });
        }

        private void SetupAct4()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(8); // Layer 8: Golden Sun Astrolabe + Balloons + Front Rim Cutout Bushes (10 buildings)!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.StormTension, 0.46f, 3.4f);
            _audioSynth?.SetRainAmbience(0.95f);
            _imbalanceActive = false;
            _imbalanceClockDeg = 310f;
            _cloudPartClicks = 0;
            for (int i = 0; i < 3; i++) _starLit[i] = false;
            if (_chosenBranchLabel == "纸飞机传信") { _planeReturning = true; _planeFlightT = 0f; }

            _lightingDirector?.SetCloudRain(0.95f, false);
            Vector3 sunPos = _sunProp != null ? _stageRoot.InverseTransformPoint(_sunProp.transform.position) : SunRestPos;
            SetBeacon(0, "act4_sun_tempt", "试着拉近金太阳强行烤干大雨？", VRGesturePose.PinchGrab, sunPos, 1.42f);

            CurrentChapterLabel = "失衡与放手";
            CurrentGestureBadge = "第8层 · 金太阳与前缘剪纸";
            CurrentNarration = "金太阳星盘与热气球在雨夜高空显露，暴雨越下越大——要不要试着把金太阳拉下来？";
            CurrentPrompt = "捏合抓握右上方金太阳拉向广场（或按 E），看看强行改天换日会发生什么……";
        }

        private void SetupAct5()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(9); // Layer 9: East Mid Terrace + C02 + S3/S4 East Alley Stairs + BR1 Timber Arch Bridge & Lamps (11 buildings)!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.OneSqmReunion, 0.46f, 3.8f);
            _audioSynth?.SetRainAmbience(0.35f);
            EnsurePuppetNearRouteStart(_xiaoxia, RoutePlazaToS3Clear[0], 2.6f, PuppetMotionState.StandWatch);
            _act5XiaomanDispatched = false;
            _act5BridgeLit = false;
            _act5ClockStruck = false;
            SetBeamIntensityMultipliers(1.02f, 1.02f, 1.02f, 1.02f);
            SetPoolLightMultipliers(0.95f, 1.05f, 1.05f);
            _lightingDirector?.SetCloudRain(0.35f, false);
            _lightingDirector?.SetDryOneSqmCircleAlpha(0.90f);

            _xiaoxiaBubble?.ShowLine("小夏", "走吧，穿过东边那条石板巷，我们去拱桥上看最后一眼小镇。", 5.5f);
            CurrentChapterLabel = "穿巷登桥与校准零点";
            CurrentGestureBadge = "第9层 · 东巷与木拱桥展开";
            CurrentNarration = "东侧民居、石阶与 BR1 木拱桥在两人脚步前次第铺展，他们共伞迈步穿巷登桥。";
            CurrentPrompt = "静观他们迈着清晰步伐登上拱木桥（绝不穿模、绝不重叠）……";

            Vector3[] xxRoute = ConcatRoutes(RoutePlazaToS3Clear, RouteEastClimbS3ToS4, new[] { XiaoxiaBridgeStop });
            _xiaoxia?.SetRoute(xxRoute, 1.55f);
        }

        private void SetupAct6()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(10); // Layer 10: High Farewell Terraces A04, C03 + S5/S6/BR2 (13 buildings)!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.FinaleCranes, 0.46f, 4.0f);
            _audioSynth?.SetRainAmbience(0.22f);
            EnsurePuppetNearRouteStart(_xiaoxia, RouteBridgeToS5[0], 2.6f, PuppetMotionState.StandWatch);
            _act6UmbrellaSent = false;
            _xiaoxiaBubble?.ShowLine("小夏", "零点了。谢谢你，这一平方米的晴天我会一直带着。", 6.0f);
            CurrentChapterLabel = "千纸鹤与高台远行";
            CurrentGestureBadge = "第10层 · 高台远行露台";
            CurrentNarration = "零点钟声回荡，最高层远行露台次第升起。小夏走向 S5 高台，小满在拱桥目送。";
            CurrentPrompt = "小夏正迈步走向远方高台，天顶五只千纸鹤正等待起风……";

            _xiaoxia?.SetRoute(RouteBridgeToS5, 1.48f, () =>
            {
                if (currentAct != TonightAct.Act6_CranesAndFarewellTerrace) return;
                _actStep = 1; _stepTimer = 0f;
                _xiaoxia.LookAtStageLocalPoint(XiaomanBridgeStop);
                RefreshAct6Beacons();
            });
        }

        private void SetupAct7()
        {
            SetPuppetsVisible(true);
            _stageReveal?.RevealUpToWave(11); // Layer 11: Full Cutout Paper Mountain Forest Panorama Finale (13/13 buildings + forest)!
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.FinaleCranes, 0.46f, 4.0f);
            _audioSynth?.SetRainAmbience(0.18f);
            _act7CloudLifted = false; _act7CurtainBeat = 0;
            MoveCloudsSmooth(CloudFinaleBridgeHoverPos, 1.8f);
            SetBeamIntensityMultipliers(1.10f, 1.10f, 1.10f, 1.10f);
            SetPoolLightMultipliers(1.08f, 1.12f, 1.42f);
            SetAllStarsEmissiveMultiplier(1.38f);
            _ornamentsMotion?.SetStarGlobalScale(1.14f);
            _lightingDirector?.SetCloudRain(0.26f, false);

            CurrentChapterLabel = "提走那朵雨云";
            CurrentGestureBadge = "手势 · 捏合提起雨云";
            CurrentNarration = "拱桥上方只剩最后一朵轻柔的剪纸雨云，正等着你——那双托举晴雨的手。";
            CurrentPrompt = "捏合抓起拱桥上方最后一朵雨云向上提离（或轻触弯月 / 按 E）定格今夜晴光";
            SetBeacon(0, "act7_lift_cloud", "提起最后一朵纸雨云", VRGesturePose.PinchGrab, CloudFinaleBridgeHoverPos[1], 1.42f);
            SetBeacon(1, "act7_moon", "或掌心轻触弯月定格晴天", VRGesturePose.OpenPalm, GetMoonStageLocalPos(), 1.38f);
        }

        // ==================== Update Loop ====================
        private void Update()
        {
            HandleGlobalHotkey();
            if (!IsStoryActive) return;
            if (IsPaused)
            {
                PositionWorldSubtitleCanvas(immediate: false);
                return;
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            StoryElapsedSeconds += dt;
            _stepTimer += dt;

            UpdateSmoothClouds(dt);
            UpdateCraftTokenFlight(dt);
            UpdateTactileVrGrabs(dt);
            UpdatePlaneReturnFlight(dt);
            UpdateCraneOrbit(dt);
            UpdateActStateMachine(dt);
            UpdateDynamicSpotlightChoreography();
            UpdateBeaconsVisual(dt);
            HandleVrAndPcGestureInput();
            PositionWorldSubtitleCanvas(immediate: false);
            RefreshWorldSubtitleText();

            // Audio-First Narration Subtitle Sync: NEVER overwrite the floating subtitle card while the previous speaker is still talking!
            if (!string.IsNullOrEmpty(CurrentNarration) && CurrentNarration != _lastVoicedNarration)
            {
                _lastVoicedNarration = CurrentNarration;
                string queuedNar = CurrentNarration;
                bool synced = VoiceOverController.TrySpeakSynced("旁白", queuedNar, isDialogue: false, onStarted: dur =>
                {
                    _displayedNarration = queuedNar;
                    _pendingUnvoicedNarration = string.Empty;
                    RefreshWorldSubtitleText();
                });
                if (!synced)
                {
                    if (!VoiceOverController.IsSpeaking)
                    {
                        _displayedNarration = queuedNar;
                        _pendingUnvoicedNarration = string.Empty;
                        RefreshWorldSubtitleText();
                    }
                    else
                    {
                        _pendingUnvoicedNarration = queuedNar;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(_pendingUnvoicedNarration) && !VoiceOverController.IsSpeaking && VoiceOverController.TimeSinceSpeechEnded >= 0.25f)
            {
                _displayedNarration = _pendingUnvoicedNarration;
                _pendingUnvoicedNarration = string.Empty;
                RefreshWorldSubtitleText();
            }
        }

        /// <summary>
        /// Item 5: Genuine tactile VR hand grab/carry/place, cord-pull, sun-drag & cloud-drag mechanics!
        /// Replaces boring click-to-trigger with real physical spatial manipulation across the miniature town.
        /// </summary>
        private void UpdateTactileVrGrabs(float dt)
        {
            if (_handRig == null) return;
            if (_frontConsole == null) _frontConsole = FindFirstObjectByType<StageFrontConsoleController>();
            bool anyHeld = _craftTokenHeld || _planeGrabbed || _shutterCordHeld || _sunHeld || _draggedCloudIdx >= 0 || _clockRopeHeld;
            if (anyHeld || _frontConsole == null || !_frontConsole.IsConsoleInteracting)
                _handRig.IsGrabOccupied = anyHeld;

            Vector3 handStage = _handRig.ActiveHandStageLocalPos;

            // 1. Act 1: Real Hand Grab-Carry-Place for B01 Gold Pigment & C01 Oiled Paper -> A01 Workbench!
            if (_craftTokenHeld)
            {
                GameObject heldGo = _heldTokenIsB01 ? _craftTokenB01 : _craftTokenC01;
                Vector3 dropTarget = A01WorkbenchPos + new Vector3(0.10f, 1.35f, -0.25f);
                if (_a01DropZoneRing != null)
                {
                    _a01DropZoneRing.SetActive(true);
                    float pulse = 1.95f + 0.25f * Mathf.Sin(Time.time * 5.2f);
                    _a01DropZoneRing.transform.localScale = Vector3.one * pulse;
                    _a01DropZoneRing.transform.Rotate(0f, 55f * dt, 0f, Space.Self);
                }

                if (heldGo != null)
                {
                    Vector3 cur = heldGo.transform.localPosition;
                    heldGo.transform.localPosition = Vector3.Lerp(cur, handStage, Mathf.Clamp01(dt * 16f));
                    heldGo.transform.Rotate(0f, 180f * dt, 0f, Space.Self);
                }

                float distToA01 = heldGo != null ? Vector3.Distance(heldGo.transform.localPosition, dropTarget) : 99f;
                bool insideDropZone = distToA01 <= 3.10f || Vector3.Distance(handStage, dropTarget) <= 3.10f;

                if (insideDropZone && _handRig.IsPinchingOrGrabbing)
                {
                    if (Mathf.FloorToInt(Time.time * 5f) != Mathf.FloorToInt((Time.time - dt) * 5f))
                        _handRig.SendHapticPulse(0.14f, 0.025f);
                }

                if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                {
                    _craftTokenHeld = false;
                    _handRig.IsGrabOccupied = false;
                    if (_a01DropZoneRing != null) _a01DropZoneRing.SetActive(false);

                    if (insideDropZone && heldGo != null)
                    {
                        _handRig.SendHapticPulse(0.36f, 0.07f);
                        _tokenFlying = true;
                        _flyingTokenGo = heldGo;
                        _tokenStartPos = heldGo.transform.localPosition;
                        _tokenFlyT = 0.72f;
                        _flyingTokenIsB01 = _heldTokenIsB01;
                        _audioSynth?.PlayPluckNote(_heldTokenIsB01 ? 4 : 7, StageToWorld(dropTarget), 0.62f);
                    }
                    else if (heldGo != null)
                    {
                        heldGo.transform.localPosition = _heldTokenIsB01 ? B01TokenPos : C01TokenPos;
                        _audioSynth?.PlayPaperRustle(StageToWorld(handStage), 0.28f);
                        RefreshAct1CraftBeacons();
                    }
                }
            }
            else if (_a01DropZoneRing != null && _a01DropZoneRing.activeSelf)
            {
                _a01DropZoneRing.SetActive(false);
            }

            // 2. Act 2: Grab & Physically Pull A01 Shutter Cord Downward!
            if (_shutterCordHeld)
            {
                float pulledDown = _shutterGrabStartY - handStage.y;
                if (pulledDown >= 0.85f)
                {
                    _shutterCordHeld = false;
                    _handRig.IsGrabOccupied = false;
                    _handRig.SendHapticPulse(0.35f, 0.07f);
                    TriggerTargetById("act2_shutter");
                }
                else if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                {
                    _shutterCordHeld = false;
                    _handRig.IsGrabOccupied = false;
                    if (pulledDown >= 0.35f) TriggerTargetById("act2_shutter");
                }
            }

            // 3. Act 4 Step 0: Grab & Physically Pull Golden Sun Down Toward the Town Plaza!
            if (_sunHeld)
            {
                if (_sunProp != null && _stageRoot != null)
                {
                    Vector3 targetSun = Vector3.Lerp(SunRestPos, new Vector3(0.6f, 6.8f, -3.5f), Mathf.Clamp01((_sunGrabStartY - handStage.y) / 1.45f));
                    _sunProp.transform.position = Vector3.Lerp(_sunProp.transform.position, _stageRoot.TransformPoint(targetSun), Mathf.Clamp01(dt * 10f));
                }
                float pullDown = _sunGrabStartY - handStage.y;
                if (pullDown >= 1.15f)
                {
                    _sunHeld = false;
                    _handRig.IsGrabOccupied = false;
                    _handRig.SendHapticPulse(0.45f, 0.09f);
                    TriggerTargetById("act4_sun_tempt");
                }
                else if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                {
                    _sunHeld = false;
                    _handRig.IsGrabOccupied = false;
                    if (pullDown >= 0.55f) TriggerTargetById("act4_sun_tempt");
                    else if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(SunRestPos);
                }
            }

            // 4. Act 4 Step 2 (Part Clouds Sideways) & Act 7 (Lift Last Cloud Up & Away!)
            if (_draggedCloudIdx >= 0)
            {
                WeatherPropInteractable cProp = _draggedCloudIdx == 0 ? _cloud1Prop : (_draggedCloudIdx == 1 ? _cloud2Prop : _cloud3Prop);
                if (cProp != null && _stageRoot != null)
                {
                    Vector3 curStage = _stageRoot.InverseTransformPoint(cProp.transform.position);
                    Vector3 clampedTarget = new Vector3(
                        Mathf.Clamp(handStage.x, -9.5f, 9.5f),
                        Mathf.Clamp(handStage.y, 6.5f, 12.2f),
                        Mathf.Clamp(curStage.z, -4.5f, 4.5f));
                    cProp.transform.position = Vector3.Lerp(cProp.transform.position, _stageRoot.TransformPoint(clampedTarget), Mathf.Clamp01(dt * 12f));

                    if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 2)
                    {
                        if (Mathf.Abs(clampedTarget.x) >= 5.10f)
                        {
                            _draggedCloudIdx = -1;
                            _handRig.IsGrabOccupied = false;
                            _handRig.SendHapticPulse(0.32f, 0.06f);
                            TriggerTargetById("act4_cloud1");
                        }
                    }
                    else if (currentAct == TonightAct.Act7_LiftLastCloudFinale && !_act7CloudLifted)
                    {
                        if ((handStage.y - _cloudGrabStartY) >= 1.25f || clampedTarget.y >= 10.2f)
                        {
                            _draggedCloudIdx = -1;
                            _handRig.IsGrabOccupied = false;
                            _handRig.SendHapticPulse(0.42f, 0.08f);
                            TriggerAct7LiftCloudFinale();
                        }
                    }
                }
                if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                {
                    if (_draggedCloudIdx >= 0 && currentAct == TonightAct.Act7_LiftLastCloudFinale && !_act7CloudLifted &&
                        (_handRig.ReleaseVelocityStage.y > 1.2f || (handStage.y - _cloudGrabStartY) >= 0.65f))
                    {
                        TriggerAct7LiftCloudFinale();
                    }
                    _draggedCloudIdx = -1;
                    _handRig.IsGrabOccupied = false;
                }
            }

            // 5. Act 5: Grab & Pull Midnight Clocktower Bell Cord Downward!
            if (_clockRopeHeld)
            {
                float pullDown = _clockGrabStartY - handStage.y;
                if (pullDown >= 0.78f)
                {
                    _clockRopeHeld = false;
                    _handRig.IsGrabOccupied = false;
                    _handRig.SendHapticPulse(0.40f, 0.08f);
                    TriggerTargetById("act5_clock");
                }
                else if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                {
                    _clockRopeHeld = false;
                    _handRig.IsGrabOccupied = false;
                    if (pullDown >= 0.30f) TriggerTargetById("act5_clock");
                }
            }
        }

        private void UpdateCraftTokenFlight(float dt)
        {
            if (!_tokenFlying || _flyingTokenGo == null) return;
            _tokenFlyT += dt / 1.35f;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_tokenFlyT));
            Vector3 dest = A01WorkbenchPos + new Vector3(0.15f, 0.95f, -0.25f);
            Vector3 pos = Vector3.Lerp(_tokenStartPos, dest, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 3.2f);
            _flyingTokenGo.transform.localPosition = pos;
            _flyingTokenGo.transform.Rotate(0f, 240f * dt, 0f, Space.Self);
            if (_tokenFlyT >= 1f)
            {
                _tokenFlying = false;
                _flyingTokenGo.SetActive(false);
                _audioSynth?.PlayPluckNote(_flyingTokenIsB01 ? 4 : 7, StageToWorld(A01WorkbenchPos), 0.65f);
                if (_flyingTokenIsB01)
                {
                    _b01Delivered = true;
                    _xiaomanBubble?.ShowLine("小满", "金黄水粉到了！这下伞里的太阳终于能画亮了！", 4.5f);
                }
                else
                {
                    _c01Delivered = true;
                    _xiaomanBubble?.ShowLine("小满", "防雨油纸也到了！再涂一层胶就大功告成！", 4.5f);
                }

                if (_b01Delivered ^ _c01Delivered)
                {
                    _stageReveal?.RevealUpToWave(4); // Layer 4: Central Market Front Shops B04 & B02 + Street Props (7 buildings)!
                }
                else if (_b01Delivered && _c01Delivered)
                {
                    _actStep = 2; _stepTimer = 0f;
                    ClearAllBeacons();
                    _stageReveal?.RevealUpToWave(5); // Layer 5: Central Market B03 + Festoons + Smoke + Fireflies (8 buildings)!
                    _ambientLife?.TriggerFestoonWave(new Vector3(0f, 5.0f, -2.0f));
                    if (_sharedUmbrellaPivot != null) _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true);
                    _audioSynth?.PlayUmbrellaPop(StageToWorld(A01WorkbenchPos), 0.72f);
                    if (_xiaoman != null) _xiaoman.motionState = PuppetMotionState.CheerJump;
                    if (_xiaoxia != null) _xiaoxia.motionState = PuppetMotionState.ClapHappy;
                    _xiaomanBubble?.ShowLine("小满", "谢谢你，看不见的帮手！双人太阳伞完工啦，整条集市都亮起来了！", 5.0f);
                }
                RefreshAct1CraftBeacons();
            }
        }

        /// <summary>
        /// #8 Speech-Synchronized Pacing Gate: strictly waits until the active dialogue/narration voice clip
        /// finishes speaking (plus a natural breathing beat) before advancing to the next story action!
        /// </summary>
        private bool IsSpeechBeatFinished(float minSilentPause = 0.45f, float maxSafetyTimeout = 19.0f)
        {
            if (_stepTimer >= maxSafetyTimeout) return true;
            if (VoiceOverController.IsSpeaking) return false;
            return VoiceOverController.TimeSinceSpeechEnded >= minSilentPause;
        }

        private void UpdateActStateMachine(float dt)
        {
            if (_imbalanceActive)
            {
                _imbalanceClockDeg = (_imbalanceClockDeg + 420f * dt) % 360f;
                _lightingDirector?.UpdateClockHands(_imbalanceClockDeg * 0.25f, _imbalanceClockDeg);
            }

            switch (currentAct)
            {
                case TonightAct.Act00_CurtainRise:
                    if (_actStep == 0 && _stepTimer >= 2.2f && IsSpeechBeatFinished(0.35f))
                    {
                        BeginOpeningCurtainPart();
                    }
                    else if (_actStep == 1 && !_wingsEntered && _redCurtain != null && _redCurtain.Open01 >= 0.30f && IsSpeechBeatFinished(0.30f))
                    {
                        LaunchWingEntrances();
                    }
                    else if (_actStep == 2 && _stepTimer >= 4.5f && IsSpeechBeatFinished(0.55f))
                    {
                        EnterAct(TonightAct.Act0_PrologueRainOnStrings);
                    }
                    break;

                case TonightAct.Act0_PrologueRainOnStrings:
                    if (!_act0EnterDispatched && _stepTimer >= 0.55f)
                    {
                        _act0EnterDispatched = true;
                        if (_xiaoman != null)
                        {
                            // Smooth direct path into A01 doorway without redundant 0.20m Z-reversal between A01DoorSillPos & RouteA01Enter[0]
                            Vector3[] enterRoute = ConcatRoutes(new[] { _xiaoman.StageLocalPos }, RouteA01Enter);
                            _xiaoman.SetRoute(enterRoute, 1.65f, () =>
                            {
                                if (_xiaoman != null) { _xiaoman.motionState = PuppetMotionState.IdleCraft; _xiaoman.LookAtStageLocalPoint(new Vector3(-6.75f, 0.16f, -8.5f)); }
                                ParkUmbrellaAtA01Stand();
                            });
                        }
                    }
                    if (_actStep == 0 && _stepTimer >= 5.2f && IsSpeechBeatFinished(0.55f))
                    {
                        _actStep = 1; _stepTimer = 0f;
                        _xiaoman.motionState = PuppetMotionState.PointSky;
                        _xiaomanBubble?.ShowLine("小满", "咦？云端上有微光……你是今夜的执灯人吗？", 5.5f);
                        CurrentNarration = "高处的执灯者俯身凝望这座微缩剧场，小满似乎察觉到了你的存在。";
                        CurrentPrompt = "伸出食指轻触上方珍珠弯月（或按 E）回应小满，点亮第一缕银光";
                        CurrentGestureBadge = "手势 · 食指轻触弯月";
                        SetBeacon(0, "act0_moon", "轻触弯月回应小满", VRGesturePose.IndexPoke, GetMoonStageLocalPos(), 1.48f);
                    }
                    else if (_prologueIgniting)
                    {
                        _prologueIgniteTimer += dt;
                        float b0 = Mathf.Clamp01(_prologueIgniteTimer / 0.45f), b1 = Mathf.Clamp01((_prologueIgniteTimer - 0.35f) / 0.45f);
                        float b2 = Mathf.Clamp01((_prologueIgniteTimer - 0.70f) / 0.45f), b3 = Mathf.Clamp01((_prologueIgniteTimer - 1.05f) / 0.45f);
                        SetBeamIntensityMultipliers(Mathf.Lerp(0.08f, 1.0f, b0), Mathf.Lerp(0.08f, 1.0f, b1), Mathf.Lerp(0.08f, 1.0f, b2), Mathf.Lerp(0.08f, 1.0f, b3));
                        float pt = Mathf.Clamp01(_prologueIgniteTimer / 1.5f);
                        SetPoolLightMultipliers(Mathf.Lerp(0.45f, 1.0f, pt), Mathf.Lerp(0.28f, 1.0f, pt), Mathf.Lerp(0.26f, 1.0f, pt));
                        SetAllStarsEmissiveMultiplier(Mathf.Lerp(0.22f, 0.65f, pt));
                        int[] notes = { 0, 2, 4, 7 };
                        int want = Mathf.Clamp(Mathf.FloorToInt(_prologueIgniteTimer / 0.34f) + 1, 0, 4);
                        while (_prologueNotesPlayed < want) { _audioSynth?.PlayPluckNote(notes[_prologueNotesPlayed], StageToWorld(GetMoonStageLocalPos()), 0.55f); _prologueNotesPlayed++; }
                        if (_prologueIgniteTimer >= 2.2f && IsSpeechBeatFinished(0.45f)) { _xiaoman.motionState = PuppetMotionState.IdleCraft; EnterAct(TonightAct.Act1_SecretPaintedSun); }
                    }
                    break;

                case TonightAct.Act1_SecretPaintedSun:
                    if (_act1BeaconsWaitingForBuildings)
                    {
                        if (_stageReveal == null || _stageReveal.IsLayerFullyRevealed(3) || _stepTimer >= 2.8f)
                        {
                            _act1BeaconsWaitingForBuildings = false;
                            _act1TokenFade01 = 0.01f;
                            if (_craftTokenB01 != null && !_b01Delivered) { _craftTokenB01.transform.localPosition = B01TokenPos; _craftTokenB01.SetActive(true); }
                            if (_craftTokenC01 != null && !_c01Delivered) { _craftTokenC01.transform.localPosition = C01TokenPos; _craftTokenC01.SetActive(true); }
                            _audioSynth?.PlayPluckNote(4, StageToWorld(B01TokenPos), 0.48f);
                            RefreshAct1CraftBeacons();
                        }
                    }
                    else if (_act1TokenFade01 > 0f && _act1TokenFade01 < 1f)
                    {
                        _act1TokenFade01 = Mathf.MoveTowards(_act1TokenFade01, 1f, dt / 0.85f);
                        float ease = 1f - (1f - _act1TokenFade01) * (1f - _act1TokenFade01) * (1f - _act1TokenFade01);
                        if (_craftTokenB01 != null && _craftTokenB01.activeSelf && !_craftTokenHeld && !_tokenFlying)
                            _craftTokenB01.transform.localScale = new Vector3(0.46f, 0.46f, 0.46f) * Mathf.Lerp(0.02f, 1f, ease);
                        if (_craftTokenC01 != null && _craftTokenC01.activeSelf && !_craftTokenHeld && !_tokenFlying)
                            _craftTokenC01.transform.localScale = new Vector3(0.56f, 0.30f, 0.30f) * Mathf.Lerp(0.02f, 1f, ease);
                    }
                    if (_actStep == 2 && _stepTimer >= 4.2f && IsSpeechBeatFinished(0.55f)) EnterAct(TonightAct.Act2_WindowMisunderstanding);
                    break;

                case TonightAct.Act2_WindowMisunderstanding:
                    if (_actStep == 2 && _stepTimer >= 4.2f && (_xiaoxia == null || !_xiaoxia.IsMovingOnRoute) && IsSpeechBeatFinished(0.60f))
                        EnterAct(TonightAct.Act3_ThresholdAndPlane);
                    break;

                case TonightAct.Act3_ThresholdAndPlane:
                    if (_planeGrabbed && _handRig != null)
                    {
                        Vector3 holdPos = _handRig.ActiveHandStageLocalPos;
                        holdPos.y = Mathf.Max(holdPos.y, 2.2f);
                        Vector3 aimDir = (_planeLandedPos - holdPos).sqrMagnitude > 0.04f ? (_planeLandedPos - holdPos).normalized : Vector3.forward;
                        _ornamentsMotion?.SetOrnamentOverride("PaperPlane_01", true, holdPos, Quaternion.LookRotation(aimDir, Vector3.up), scaleMul: 1.40f, hideString: true);
                        UpdatePlaneGlowLight(holdPos);
                        if (_handRig.JustReleasedThisFrame || !_handRig.IsPinchingOrGrabbing) { _planeGrabbed = false; LaunchPaperPlaneFrom(holdPos); }
                    }
                    else if (_planeFlying)
                    {
                        _planeFlightT += dt / 2.5f;
                        ApplyPaperPlaneFlightPose(Mathf.Clamp01(_planeFlightT));
                        if (_planeFlightT >= 1.25f)
                        {
                            _planeFlying = false;
                            if (_planeGlowLight != null) _planeGlowLight.enabled = false;
                            _xiaoxia?.LookAtStageLocalPoint(A01DoorSillPos);
                            _xiaoxiaBubble?.ShowLine("小夏", "这是小满折的纸飞机……上面写着‘别走，看看伞里’！", 5.0f);
                            _actStep = 2; _stepTimer = 0f;
                        }
                    }
                    else if (_actStep == 2 && _stepTimer >= 4.0f && IsSpeechBeatFinished(0.55f))
                    {
                        EnterAct(TonightAct.Act4_PartCloudsAndOneSqm);
                    }
                    break;

                case TonightAct.Act4_PartCloudsAndOneSqm:
                    if (_actStep == 2)
                    {
                        if (_beacons[0].active) _beacons[0].stageLocalPos = GetCloudStagePos(0);
                        if (_beacons[1].active) _beacons[1].stageLocalPos = GetCloudStagePos(1);
                        float avgAbsX = (Mathf.Abs(GetCloudStagePos(0).x) + Mathf.Abs(GetCloudStagePos(1).x) + Mathf.Abs(GetCloudStagePos(2).x)) / 3f;
                        if (avgAbsX >= 5.35f) CompleteAct4CloudParting();
                    }
                    else if (_actStep == 4 && _stepTimer >= 4.8f && (_xiaoman == null || !_xiaoman.IsMovingOnRoute) && IsSpeechBeatFinished(0.65f))
                    {
                        EnterAct(TonightAct.Act5_BridgeAndClocktower);
                    }
                    break;

                case TonightAct.Act5_BridgeAndClocktower:
                    if (!_act5XiaomanDispatched && _stepTimer >= 2.2f)
                    {
                        _act5XiaomanDispatched = true;
                        Vector3[] xmRoute = ConcatRoutes(RoutePlazaToS3Clear, RouteEastClimbS3ToS4);
                        _xiaoman?.SetRoute(xmRoute, 1.55f);
                    }
                    if (_actStep == 0 && _act5XiaomanDispatched && _stepTimer >= 4.8f
                        && (_xiaoxia == null || !_xiaoxia.IsMovingOnRoute)
                        && (_xiaoman == null || !_xiaoman.IsMovingOnRoute)
                        && IsSpeechBeatFinished(0.50f)) { _actStep = 1; RefreshAct5Beacons(); }
                    else if (_actStep == 2 && _stepTimer >= 4.2f && (_xiaoman == null || !_xiaoman.IsMovingOnRoute) && IsSpeechBeatFinished(0.55f)) EnterAct(TonightAct.Act6_CranesAndFarewellTerrace);
                    break;

                case TonightAct.Act6_CranesAndFarewellTerrace:
                    if (_actStep == 0 && _stepTimer >= 5.0f && (_xiaoxia == null || !_xiaoxia.IsMovingOnRoute) && IsSpeechBeatFinished(0.50f)) { _actStep = 1; RefreshAct6Beacons(); }
                    else if (_actStep == 2 && _stepTimer >= 4.5f && (_xiaoxia == null || !_xiaoxia.IsMovingOnRoute) && IsSpeechBeatFinished(0.55f)) EnterAct(TonightAct.Act7_LiftLastCloudFinale);
                    break;

                case TonightAct.Act7_LiftLastCloudFinale:
                    if (_act7CloudLifted && _act7CurtainBeat == 0 && _stepTimer >= 4.2f && IsSpeechBeatFinished(0.60f))
                    {
                        _act7CurtainBeat = 1; _stepTimer = 0f;
                        CurrentNarration = $"雨落在线上，晴天藏在伞里。今夜抉择：「{_chosenBranchLabel}」 · 谢谢你，执灯者。";
                        CurrentPrompt = "按 Enter 重演探索另一分支，或按 F6 退回自由互动赏景（全场 50+ 物件皆可继续把玩）";
                    }
                    break;
            }
        }

        private void HandleVrAndPcGestureInput()
        {
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding) return;
            if (XRSettings.isDeviceActive && _handRig != null && _handRig.IsPointerOverVrMenu) return;
            var kb = Keyboard.current;
            if (!XRSettings.isDeviceActive && kb != null && kb.eKey.wasPressedThisFrame) { TriggerPrimaryOrClosestTarget(); return; }

            Camera cam = Camera.main;
            var mouse = Mouse.current;
            Vector2 mPos = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            bool overTopBar = !XRSettings.isDeviceActive && mPos.y > Screen.height - 56f;

            _hoveredHint = string.Empty;
            int hoveredIdx = -1;
            float bestScore = float.MaxValue;
            bool hasHandPos = _handRig != null && _handRig.IsHandActiveAndVisible;
            Vector3 handStagePos = hasHandPos ? _handRig.ActiveHandStageLocalPos : Vector3.zero;
            bool inTown = _observerController != null && _observerController.zoneMode == ObserverZoneMode.InsideTown;
            float touchRadiusStage = inTown ? 2.6f : 1.85f;

            for (int i = 0; i < _beacons.Length; i++)
            {
                _beacons[i].hovered = false;
                if (!_beacons[i].active) continue;
                if (hasHandPos)
                {
                    float d3 = Vector3.Distance(handStagePos, _beacons[i].stageLocalPos);
                    if (d3 < touchRadiusStage && d3 < bestScore) { bestScore = d3; hoveredIdx = i; }
                    else if (XRSettings.isDeviceActive && _handRig.TryAimNearStagePoint(_beacons[i].stageLocalPos, touchRadiusStage, 9.0f, 9.5f))
                    {
                        float rayScore = 1.4f + d3 * 0.05f;
                        if (rayScore < bestScore) { bestScore = rayScore; hoveredIdx = i; }
                    }
                }
                if (!XRSettings.isDeviceActive && !overTopBar && cam != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(StageToWorld(_beacons[i].stageLocalPos));
                    if (sp.z > 0.05f) { float dPx = Vector2.Distance(mPos, new Vector2(sp.x, sp.y)); if (dPx < 78f && dPx * 0.015f < bestScore) { bestScore = dPx * 0.015f; hoveredIdx = i; } }
                }
            }

            IsHoveringStoryBeacon = hoveredIdx >= 0;
            if (hoveredIdx >= 0) { _beacons[hoveredIdx].hovered = true; _hoveredHint = _beacons[hoveredIdx].hoverHint; _handRig?.SetSuggestedContextPose(_beacons[hoveredIdx].expectedPose, _beacons[hoveredIdx].stageLocalPos); }
            else _handRig?.SetSuggestedContextPose(VRGesturePose.OpenPalm, null);

            if (_handRig == null) return;

            // Interactive cloth-dynamics hand grab for Act 00 opening red velvet curtain (Item 8)
            if (currentAct == TonightAct.Act00_CurtainRise && !_curtainPartingStarted && _redCurtain != null)
            {
                if (_redCurtain.IsHandGrabbingCurtain)
                {
                    _redCurtain.UpdateCurtainGrab(handStagePos, _handRig.LastSwipeDirStage * 3.5f, Time.deltaTime);
                    if (!_handRig.IsPinchingOrGrabbing || _handRig.JustReleasedThisFrame)
                    {
                        bool opened = _redCurtain.ReleaseCurtainGrab(_handRig.ReleaseVelocityStage);
                        if (opened) { _handRig.SendHapticPulse(0.35f, 0.08f); BeginOpeningCurtainPart(); return; }
                    }
                    else if (_redCurtain.Open01 >= 0.48f)
                    {
                        _redCurtain.ReleaseCurtainGrab(_handRig.LastSwipeDirStage * 2.5f);
                        _handRig.SendHapticPulse(0.35f, 0.08f);
                        BeginOpeningCurtainPart();
                        return;
                    }
                    return;
                }
                else if (hasHandPos && _handRig.JustPinchedThisFrame && _redCurtain.TryGrabCurtain(handStagePos))
                {
                    _handRig.SendHapticPulse(0.22f, 0.05f);
                    _audioSynth?.PlayPaperRustle(StageToWorld(handStagePos), 0.35f);
                    return;
                }
            }

            // Only allow explicit swipe triggers on PC mouse preview; in VR require deliberate grab/trigger so putting on headset or waving never skips story beats!
            if (!XRSettings.isDeviceActive && _handRig.JustSwipedThisFrame)
            {
                if (currentAct == TonightAct.Act00_CurtainRise && _actStep == 0) { _handRig.SendHapticPulse(0.30f, 0.06f); TriggerTargetById("act00_curtain"); return; }
                if (currentAct == TonightAct.Act0_PrologueRainOnStrings && _actStep == 2) { _handRig.SendHapticPulse(0.30f, 0.06f); TriggerTargetById("act0_wave"); return; }
                if (currentAct == TonightAct.Act3_ThresholdAndPlane && _actStep == 1) { _handRig.SendHapticPulse(0.30f, 0.06f); TriggerTargetById("act3_branch_festoon"); return; }
                if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 2) { _handRig.SendHapticPulse(0.30f, 0.06f); TriggerTargetById("act4_cloud1"); return; }
                if (currentAct == TonightAct.Act6_CranesAndFarewellTerrace && _actStep == 1 && !_cranesDancing) { _handRig.SendHapticPulse(0.30f, 0.06f); TriggerTargetById("act6_cranes"); return; }
            }

            if (hoveredIdx >= 0 && _handRig.JustPinchedThisFrame)
            {
                _handRig.SendHapticPulse(0.28f, 0.055f);
                string tid = _beacons[hoveredIdx].targetId;

                // Item 5: Genuine tactile VR grab/carry/pull/drag interactions instead of boring instant-click!
                if (tid == "act3_branch_plane" && !_planeFlying && !_planeGrabbed)
                {
                    _chosenBranchLabel = "纸飞机传信";
                    BeginGrabPaperPlane();
                }
                else if ((tid == "act1_b01_pigment" || tid == "act1_c01_paper") && !_tokenFlying && !_craftTokenHeld && XRSettings.isDeviceActive)
                {
                    bool isB01 = tid == "act1_b01_pigment";
                    if ((isB01 && !_b01Delivered) || (!isB01 && !_c01Delivered))
                    {
                        _craftTokenHeld = true;
                        _heldTokenIsB01 = isB01;
                        _handRig.IsGrabOccupied = true;
                        _audioSynth?.PlayPluckNote(isB01 ? 2 : 5, StageToWorld(handStagePos), 0.50f);
                        CurrentPrompt = isB01
                            ? "已抓住金黄水粉！请用手搬运到左侧 A01 伞坊金环内松手"
                            : "已抓住防雨油纸！请用手搬运到左侧 A01 伞坊金环内松手";
                    }
                }
                else if (tid == "act2_shutter" && XRSettings.isDeviceActive)
                {
                    _shutterCordHeld = true;
                    _shutterGrabStartY = handStagePos.y;
                    _handRig.IsGrabOccupied = true;
                    CurrentPrompt = "已握住百叶拉绳，请向下拉动合拢百叶窗！";
                }
                else if (tid == "act4_sun_tempt" && XRSettings.isDeviceActive)
                {
                    _sunHeld = true;
                    _sunGrabStartY = handStagePos.y;
                    _handRig.IsGrabOccupied = true;
                    CurrentPrompt = "已抓住金太阳星盘，试着向下拉近广场……";
                }
                else if ((tid == "act4_cloud1" || tid == "act4_cloud2") && XRSettings.isDeviceActive)
                {
                    _draggedCloudIdx = tid == "act4_cloud1" ? 0 : 1;
                    _cloudGrabStartY = handStagePos.y;
                    _handRig.IsGrabOccupied = true;
                    CurrentPrompt = "已抓住纸雨云，请向舞台左右两侧拖开乌云！";
                }
                else if (tid == "act5_clock" && XRSettings.isDeviceActive)
                {
                    _clockRopeHeld = true;
                    _clockGrabStartY = handStagePos.y;
                    _handRig.IsGrabOccupied = true;
                    CurrentPrompt = "已握住零点钟绳，请向下轻拉敲响午夜钟声！";
                }
                else if (tid == "act7_lift_cloud" && XRSettings.isDeviceActive)
                {
                    _draggedCloudIdx = 1;
                    _cloudGrabStartY = handStagePos.y;
                    _handRig.IsGrabOccupied = true;
                    CurrentPrompt = "已抓住拱桥上最后一朵雨云，请向上提起离开剧场！";
                }
                else
                {
                    TriggerTargetById(tid);
                }
            }
            else if (XRSettings.isDeviceActive && hoveredIdx >= 0 && bestScore < 0.24f)
            {
                // Require genuine close physical fingertip touch (< 24% beacon radius) so casual gazing/aiming never accidentally skips beats!
                string tid = _beacons[hoveredIdx].targetId;
                bool isTapOnly = tid == "act0_moon" || tid == "act2_knock" || tid.StartsWith("act4_star_", StringComparison.Ordinal) ||
                                 tid == "act5_bridge" || tid == "act6_umbrella" || tid == "act7_moon";
                if (isTapOnly)
                {
                    _handRig.SendHapticPulse(0.24f, 0.05f);
                    TriggerTargetById(tid);
                }
            }
        }

        private void TriggerPrimaryOrClosestTarget()
        {
            for (int i = 0; i < _beacons.Length; i++) if (_beacons[i].active) { TriggerTargetById(_beacons[i].targetId); return; }
            AdvanceCurrentBeatImmediate();
        }

        private void TriggerTargetById(string tid)
        {
            switch (tid)
            {
                case "act00_curtain":
                    if (currentAct == TonightAct.Act00_CurtainRise && !_curtainPartingStarted)
                    {
                        BeginOpeningCurtainPart();
                    }
                    break;

                case "act0_moon":
                    if (currentAct == TonightAct.Act0_PrologueRainOnStrings && _actStep == 1)
                    {
                        _actStep = 2; _stepTimer = 0f;
                        _stageReveal?.RevealUpToWave(2); // Layer 2: West neighbors A02, A03 + S1 West Gallery Stairs!
                        SetAllStarsEmissiveMultiplier(0.48f);
                        _audioSynth?.PlayPluckNote(0, StageToWorld(GetMoonStageLocalPos()), 0.60f);
                        ClearAllBeacons();
                        SetBeacon(0, "act0_wave", "横扫手掌点亮四束剧场聚光灯", VRGesturePose.PalmSwipe, new Vector3(0f, 7.6f, -2.5f), 1.35f);
                        CurrentGestureBadge = "第2层 · 西侧街邻升起";
                        CurrentNarration = "珍珠弯月泛起银光，西侧街邻 A02、A03 与石阶悄然升起，请挥手点亮剧场顶灯。";
                        CurrentPrompt = "横向快速挥手（PC：快速横扫鼠标或左键点击光环 / 按 E）点亮四束暖光聚光灯";
                    }
                    break;

                case "act0_wave":
                    if (currentAct == TonightAct.Act0_PrologueRainOnStrings && !_prologueIgniting)
                    {
                        _prologueIgniting = true; _prologueIgniteTimer = 0f; ClearAllBeacons();
                        _ambientLife?.TriggerFestoonWave(new Vector3(0f, 6.0f, -2.0f));
                        CurrentPrompt = "四束舞台聚光灯与街道串灯正次第亮起……";
                    }
                    break;

                case "act1_b01_pigment":
                    if (currentAct == TonightAct.Act1_SecretPaintedSun && !_b01Delivered && !_tokenFlying && _craftTokenB01 != null)
                    {
                        _tokenFlying = true; _flyingTokenGo = _craftTokenB01; _tokenStartPos = B01TokenPos; _tokenFlyT = 0f; _flyingTokenIsB01 = true;
                        _audioSynth?.PlayPluckNote(2, StageToWorld(B01TokenPos), 0.55f);
                        ClearAllBeacons();
                        CurrentPrompt = "金黄水粉颜料正飞渡舞台送进 A01 工坊……";
                    }
                    break;

                case "act1_c01_paper":
                    if (currentAct == TonightAct.Act1_SecretPaintedSun && !_c01Delivered && !_tokenFlying && _craftTokenC01 != null)
                    {
                        _tokenFlying = true; _flyingTokenGo = _craftTokenC01; _tokenStartPos = C01TokenPos; _tokenFlyT = 0f; _flyingTokenIsB01 = false;
                        _audioSynth?.PlayPaperRustle(StageToWorld(C01TokenPos), 0.55f);
                        ClearAllBeacons();
                        CurrentPrompt = "防雨油纸卷正飞渡舞台送进 A01 工坊……";
                    }
                    break;

                case "act2_knock":
                    if (currentAct == TonightAct.Act2_WindowMisunderstanding && _actStep == 1)
                    {
                        _xiaoxia?.TriggerKnock();
                        _audioSynth?.PlayPluckNote(3, StageToWorld(A01OutsideKnockPos), 0.55f);
                        _xiaomanBubble?.ShowLine("小满", "啊！油纸还没干，不能现在被她看见！", 4.5f);
                        ClearAllBeacons();
                        SetBeacon(0, "act2_shutter", "向下拉动 A01 门外发光灯绳合拢纸百叶", VRGesturePose.PinchGrab, A01ShutterAndClockDialController.ExteriorShutterBeadRestStage, 1.05f);
                        CurrentGestureBadge = "手势 · 下拉门外百叶灯绳";
                        CurrentNarration = "叩叩两声！慌乱的小满手忙脚乱藏起宽伞，门外那根百叶拉绳正微微晃动。";
                        CurrentPrompt = "伸手抓住 A01 门外垂下的发光灯绳向下拉动，合拢纸百叶";
                    }
                    break;

                case "act2_shutter":
                    if (currentAct == TonightAct.Act2_WindowMisunderstanding && _actStep == 1)
                    {
                        _actStep = 2; _stepTimer = 0f; ClearAllBeacons();
                        _stageReveal?.RevealUpToWave(6); // Layer 6: Upper Clock Terrace + D01 Midnight Clocktower + 3 West Rain Clouds (9 buildings)!
                        _lightingDirector?.SetA01ShutterClosed(true, false);
                        if (_sharedUmbrellaPivot != null) _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, false);
                        _audioSynth?.PlayPaperRustle(StageToWorld(A01OutsideKnockPos), 0.65f);
                        _xiaoxiaBubble?.ShowLine("小夏", "……原来你连最后一次道别，都不愿见我一面吗。", 5.5f);
                        CurrentGestureBadge = "第6层 · 午夜钟楼与雨云";
                        CurrentNarration = "纸百叶哗啦合拢，远方午夜钟楼与三朵雨云在夜幕中压顶升起，小夏转身步入雨夜广场。";
                        CurrentPrompt = "小夏正迈步走向广场另一头……";
                        _xiaoxia?.SetRoute(RouteXiaoxiaPlazaWait, 1.28f);
                    }
                    break;

                case "act3_branch_plane":
                    if (currentAct == TonightAct.Act3_ThresholdAndPlane && !_planeFlying)
                    {
                        _chosenBranchLabel = "纸飞机传信";
                        _lightingDirector?.SetA01ShutterClosed(false, false);
                        LaunchPaperPlaneFrom(_planeStartPos);
                    }
                    break;

                case "act3_branch_festoon":
                    if (currentAct == TonightAct.Act3_ThresholdAndPlane && _actStep == 1)
                    {
                        _chosenBranchLabel = "灯串唤归";
                        _actStep = 2; _stepTimer = 0f; ClearAllBeacons();
                        _lightingDirector?.SetA01ShutterClosed(false, false);
                        _ambientLife?.TriggerFestoonWave(A01DoorSillPos);
                        _audioSynth?.PlayPluckNote(2, StageToWorld(A01DoorSillPos), 0.60f);
                        _audioSynth?.PlayPluckNote(6, StageToWorld(new Vector3(0.5f, 3.0f, -7.5f)), 0.62f);
                        _xiaoxia?.LookAtStageLocalPoint(A01DoorSillPos);
                        _xiaoxiaBubble?.ShowLine("小夏", "整条街的灯都为我亮了起来……小满，你推开窗了！", 5.5f);
                        CurrentGestureBadge = "抉择B · 灯串唤归";
                        CurrentNarration = "你挥手点亮了贯穿广场的暖金灯波，小夏停下脚步，惊喜地转身回望。";
                        CurrentPrompt = "暖灯留住了她的脚步……";
                    }
                    break;

                case "act4_sun_tempt":
                    if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 0)
                    {
                        // TRIGGER SIGNATURE 《失衡》 DRAMATIC REVERSAL!
                        _actStep = 1; _stepTimer = 0f; _imbalanceActive = true; ClearAllBeacons();
                        if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(new Vector3(0.6f, 6.8f, -3.5f));
                        SetBeamIntensityMultipliers(1.65f, 1.65f, 1.65f, 1.65f);
                        SetPoolLightMultipliers(1.55f, 1.68f, 1.35f);
                        _lightingDirector?.SetCloudRain(0.15f, false);
                        _audioSynth?.PlayClockBell(StageToWorld(new Vector3(0.5f, 6.2f, 4.5f)), 0.85f);
                        if (_xiaoman != null) { _xiaoman.motionState = PuppetMotionState.Frozen; _xiaoman.SetUmbrellaDroop(0.85f); }
                        _xiaomanBubble?.ShowLine("小满", "太刺眼了！钟楼指针失控了……这不是我们的小镇，快放手吧！", 6.5f);
                        SetBeacon(0, "act4_sun_letgo", "松手放回金太阳，恢复雨夜平衡", VRGesturePose.OpenPalm, new Vector3(0.6f, 6.8f, -3.5f), 1.45f);
                        CurrentChapterLabel = "失衡的晴天";
                        CurrentGestureBadge = "反转 · 强借晴天失衡！";
                        CurrentNarration = "强行拉近太阳令剧场骤然失衡——顶灯刺眼发白、钟楼狂转、小满僵在原地！";
                        CurrentPrompt = "张开手掌轻触金太阳选择「放手」（或按 E），归还纸镇本来的雨夜";
                    }
                    break;

                case "act4_sun_letgo":
                    if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 1)
                    {
                        _actStep = 2; _stepTimer = 0f; _imbalanceActive = false; ClearAllBeacons();
                        _audioSynth?.SetStoryMusicCue(StoryMusicCue.WorkshopWaltz, 0.44f, 3.6f);
                        _audioSynth?.SetRainAmbience(0.75f);
                        if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(SunRestPos);
                        SetBeamIntensityMultipliers(0.88f, 0.88f, 0.88f, 0.88f);
                        SetPoolLightMultipliers(1.0f, 0.90f, 0.90f);
                        _lightingDirector?.SetCloudRain(0.92f, false);
                        if (_xiaoman != null) { _xiaoman.motionState = PuppetMotionState.StandWatch; _xiaoman.SetUmbrellaDroop(0.45f); }
                        _audioSynth?.PlayPluckNote(0, StageToWorld(SunRestPos), 0.55f);
                        _xiaomanBubble?.ShowLine("小满", "呼……谢谢你放手。我们不用抢走整片天空，轻轻拨开乌云就好。", 5.5f);
                        SetBeacon(0, "act4_cloud1", "温柔挥手拨散广场乌云", VRGesturePose.PalmSwipe, GetCloudStagePos(0), 1.38f);
                        SetBeacon(1, "act4_cloud2", "温柔挥手拨散广场乌云", VRGesturePose.PalmSwipe, GetCloudStagePos(1), 1.38f);
                        CurrentChapterLabel = "放手与拨云摘星";
                        CurrentGestureBadge = "手势 · 挥手拨云";
                        CurrentNarration = "太阳归位，深情暖夜重回纸镇。请温柔地横向挥手，替小满拨散广场乌云。";
                        CurrentPrompt = "横向挥手或拖拽拨开乌云（或按 E）：0/2";
                    }
                    break;

                case "act4_cloud1":
                case "act4_cloud2":
                    if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 2)
                    {
                        _cloudPartClicks++;
                        _audioSynth?.PlayPaperRustle(StageToWorld(GetCloudStagePos(0)), 0.55f);
                        _audioSynth?.PlayPluckNote(_cloudPartClicks == 1 ? 2 : 5, StageToWorld(GetCloudStagePos(1)), 0.50f);
                        if (_cloudPartClicks == 1)
                        {
                            for (int i = 0; i < 3; i++) _cloudMidBuf[i] = Vector3.Lerp(GetCloudStagePos(i), CloudPartedStagePos[i], 0.50f);
                            MoveCloudsSmooth(_cloudMidBuf, 3.2f);
                            _lightingDirector?.SetCloudRain(0.58f, false);
                            CurrentPrompt = "再挥手扫开一次或继续拖拽乌云至舞台两侧（1/2）";
                        }
                        else { MoveCloudsSmooth(CloudPartedStagePos, 3.4f); CompleteAct4CloudParting(); }
                    }
                    break;

                case "act4_star_0":
                case "act4_star_1":
                case "act4_star_2":
                    if (currentAct == TonightAct.Act4_PartCloudsAndOneSqm && _actStep == 3)
                    {
                        int idx = tid[tid.Length - 1] - '0';
                        if (idx >= 0 && idx < 3 && !_starLit[idx])
                        {
                            LightHeroStar(idx, true);
                            if (_starLit[0] && _starLit[1] && _starLit[2]) CompleteAct4StarsAndOneSqm();
                            else RefreshAct4StarBeacons();
                        }
                    }
                    break;

                case "act5_bridge":
                    if (currentAct == TonightAct.Act5_BridgeAndClocktower && !_act5BridgeLit)
                    {
                        _act5BridgeLit = true;
                        _lightingDirector?.UpdateBridgeLamps(new Vector3(5.3f, 2.83f, 2.2f), true, 1.0f);
                        SetPoolLightMultipliers(1.0f, 1.05f, 1.48f);
                        _ambientLife?.TriggerFestoonWave(new Vector3(5.3f, 3.2f, 2.2f));
                        _audioSynth?.PlayPluckNote(6, StageToWorld(new Vector3(5.3f, 3.2f, 2.2f)), 0.62f);
                        CheckAct5Completion();
                    }
                    break;

                case "act5_clock":
                    if (currentAct == TonightAct.Act5_BridgeAndClocktower && !_act5ClockStruck)
                    {
                        _act5ClockStruck = true;
                        _lightingDirector?.UpdateClockHands(360f, 0f);
                        _audioSynth?.PlayClockBell(StageToWorld(new Vector3(0.5f, 6.2f, 4.5f)), 0.78f);
                        CheckAct5Completion();
                    }
                    break;

                case "act6_cranes":
                    if (currentAct == TonightAct.Act6_CranesAndFarewellTerrace && !_cranesDancing) { BeginSmoothCraneTakeoff(); CheckAct6Completion(); }
                    break;

                case "act6_umbrella":
                    if (currentAct == TonightAct.Act6_CranesAndFarewellTerrace && !_act6UmbrellaSent)
                    {
                        _act6UmbrellaSent = true;
                        _umbrella1Prop?.GetComponent<PhysicsHangingProp>()?.AddTouchImpulse(new Vector3(-1.8f, 1.2f, 1.8f));
                        _audioSynth?.PlayUmbrellaPop(StageToWorld(new Vector3(-3.0f, 5.5f, 4.0f)), 0.70f);
                        CheckAct6Completion();
                    }
                    break;

                case "act7_lift_cloud":
                case "act7_moon":
                    if (currentAct == TonightAct.Act7_LiftLastCloudFinale && !_act7CloudLifted) TriggerAct7LiftCloudFinale();
                    break;
            }
        }

        private void BeginGrabPaperPlane()
        {
            _planeGrabbed = true; ClearAllBeacons();
            _lightingDirector?.SetA01ShutterClosed(false, false);
            _audioSynth?.PlayPaperRustle(StageToWorld(_planeStartPos), 0.55f);
            CurrentNarration = "已捏住小满的纸飞机！移向广场后松手，让它飞向小夏。";
            CurrentPrompt = "松开手势即可放飞纸飞机回信……";
        }

        private void LaunchPaperPlaneFrom(Vector3 releasePos)
        {
            _planeFlying = true; _planeFlightT = 0f; _planeLaunchPos = releasePos; ClearAllBeacons();
            _audioSynth?.PlayPaperRustle(StageToWorld(releasePos), 0.65f);
            _audioSynth?.PlayPluckNote(5, StageToWorld(releasePos), 0.55f);
            CurrentNarration = "纸飞机乘着微光掠过开阔广场，稳稳滑翔到小夏身前！";
            CurrentPrompt = "纸飞机回信正滑翔送达……";
        }

        private void CompleteAct4CloudParting()
        {
            _actStep = 3; _stepTimer = 0f;
            _lightingDirector?.SetCloudRain(0.32f, false);
            SetBeamIntensityMultipliers(0.95f, 0.95f, 0.95f, 0.95f);
            RefreshAct4StarBeacons();
        }

        private void RefreshAct4StarBeacons()
        {
            ClearAllBeacons();
            int lit = 0, slot = 0;
            for (int i = 0; i < 3; i++)
            {
                if (_starLit[i]) { lit++; continue; }
                Vector3 pos = _ornamentsMotion != null ? _ornamentsMotion.GetRestStageLocalPosition(HeroStarNames[i]) : Vector3.up * 9.5f;
                SetBeacon(slot++, $"act4_star_{i}", "食指点亮温柔折纸星", VRGesturePose.IndexPoke, pos, 1.05f);
            }
            CurrentGestureBadge = "手势 · 食指点亮折纸星";
            CurrentNarration = "云缝透出星辉，请用指尖点亮三颗温柔的折纸星，给怕水的小满迈步的勇气。";
            CurrentPrompt = $"依次轻触三颗发光折纸星（或按 E）：已点亮 {lit}/3";
        }

        private void LightHeroStar(int idx, bool playAudio)
        {
            _starLit[idx] = true;
            string sName = HeroStarNames[idx];
            SetStarEmissiveMultiplier(sName, 2.35f);
            _ornamentsMotion?.SetStarHighlight(sName, 1.40f);
            if (playAudio && _audioSynth != null)
            {
                int[] notes = { 2, 4, 7 };
                _audioSynth.PlayPluckNote(notes[idx], StageToWorld(_ornamentsMotion != null ? _ornamentsMotion.GetRestStageLocalPosition(sName) : Vector3.up * 9f), 0.62f);
            }
        }

        private void CompleteAct4StarsAndOneSqm()
        {
            _actStep = 4; _stepTimer = 0f; ClearAllBeacons();
            _audioSynth?.SetStoryMusicCue(StoryMusicCue.OneSqmReunion, 2.0f);
            _audioSynth?.SetRainAmbience(0.32f);
            SetBeamIntensityMultipliers(1.06f, 1.06f, 1.06f, 1.06f);
            SetPoolLightMultipliers(1.05f, 1.18f, 1.02f);

            if (_xiaoman != null)
            {
                if (_sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _xiaoman.SetUmbrellaDroop(0f); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true); }
                _audioSynth?.PlayUmbrellaPop(StageToWorld(A01DoorSillPos), 0.80f);
                _xiaoman.SetRoute(RouteAct2Xiaoman, 1.65f, () =>
                {
                    _lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
                    _xiaoman.LookAtStageLocalPoint(_xiaoxia != null ? _xiaoxia.StageLocalPos : new Vector3(0.95f, 0.03f, -7.90f));
                    _xiaoxia?.LookAtStageLocalPoint(_xiaoman.StageLocalPos);
                    _xiaomanBubble?.ShowLine("小满", "我借不来整片天，但伞下这一平方米，永远是晴天。", 5.5f, lateralOffsetStage: -1.65f);
                    _xiaoxiaBubble?.ShowLine("小夏", "傻瓜……你把晴天全留给我，自己半边肩膀都湿透了。", 5.5f, lateralOffsetStage: 1.65f);
                });
            }
            _lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
            CurrentChapterLabel = "一平方米的晴天";
            CurrentGestureBadge = "奇观 · 伞里晴天";
            CurrentNarration = "小满第一次踏进雨洼大步奔向小夏！鹅黄宽伞撑开，伞内手绘太阳骤然发光。";
            CurrentPrompt = "雨珠悬停在伞沿之外，一平方米金色晴天在广场绽放……";
        }

        private void RefreshAct5Beacons()
        {
            ClearAllBeacons();
            int done = (_act5BridgeLit ? 1 : 0) + (_act5ClockStruck ? 1 : 0);
            int slot = 0;
            if (!_act5BridgeLit) SetBeacon(slot++, "act5_bridge", "轻触点亮 BR1 拱桥路灯", VRGesturePose.IndexPoke, new Vector3(5.45f, 3.55f, 2.05f), 1.22f);
            if (!_act5ClockStruck) SetBeacon(slot++, "act5_clock", "拨动钟楼上的机械钟盘归正 00:00 零点", VRGesturePose.PinchGrab, A01ShutterAndClockDialController.ActiveClockDialStagePos, 1.25f);
            CurrentGestureBadge = "手势 · 点桥灯 + 校零点钟";
            CurrentNarration = "两人已错步登上 BR1 拱木桥，请点亮桥头暖灯并校准失衡的钟楼归正零点。";
            CurrentPrompt = done < 2 ? $"轻触拱桥路灯与大钟楼钟面（可按 Tab 第一人称入镇）：已完成 {done}/2" : "桥灯通明，零点钟声庄严回荡在纸镇夜空……";
        }

        private void CheckAct5Completion()
        {
            RefreshAct5Beacons();
            if (_act5BridgeLit && _act5ClockStruck) { _actStep = 2; _stepTimer = 0f; }
        }

        private void RefreshAct6Beacons()
        {
            ClearAllBeacons();
            int done = (_cranesDancing ? 1 : 0) + (_act6UmbrellaSent ? 1 : 0);
            int slot = 0;
            if (!_cranesDancing)
                SetBeacon(slot++, "act6_cranes", "向上挥手放飞五只千纸鹤", VRGesturePose.OpenPalm, _ornamentsMotion != null ? _ornamentsMotion.GetRestStageLocalPosition("PaperCrane_01") : new Vector3(2.9f, 9.65f, -0.8f), 1.25f);
            if (!_act6UmbrellaSent)
                SetBeacon(slot++, "act6_umbrella", "轻触悬吊彩伞送去祝福", VRGesturePose.IndexPoke, _umbrella1Prop != null ? _stageRoot.InverseTransformPoint(_umbrella1Prop.transform.position) : new Vector3(-5.0f, 7.2f, -1.5f), 1.18f);
            CurrentGestureBadge = "手势 · 挥手唤鹤 + 轻触彩伞";
            CurrentNarration = "小夏已登上远方的 S5 高台回望，请唤醒五只千纸鹤与悬空彩伞为她送行。";
            CurrentPrompt = done < 2 ? $"挥手放飞五只千纸鹤并轻触空中彩伞（或按 E）：已完成 {done}/2" : "五只千纸鹤在高空绕镇盘旋，送别远行的旅人……";
        }

        private void CheckAct6Completion()
        {
            RefreshAct6Beacons();
            if (_cranesDancing && _act6UmbrellaSent) { _actStep = 2; _stepTimer = 0f; }
        }

        private void BeginSmoothCraneTakeoff()
        {
            _cranesDancing = true; _craneDanceTime = 0f; _craneTakeoffT = 0f;
            _stageReveal?.RevealUpToWave(11); // Layer 11: Paper Mountain Forest Panorama rises as cranes take flight!
            for (int i = 0; i < CraneNames.Length; i++)
                _craneTakeoffStart[i] = _ornamentsMotion != null ? _ornamentsMotion.GetRestStageLocalPosition(CraneNames[i]) : new Vector3(2f + i, 9.5f, 0f);
            _audioSynth?.PlayPaperRustle(StageToWorld(new Vector3(2f, 9.5f, 0f)), 0.62f);
            _audioSynth?.PlayPluckNote(6, StageToWorld(new Vector3(2f, 9.5f, 0f)), 0.58f);
        }

        private void TriggerAct7LiftCloudFinale()
        {
            _act7CloudLifted = true; _act7CurtainBeat = 0; _stepTimer = 0f; ClearAllBeacons();
            MoveCloudsSmooth(CloudFinaleLiftedPos, 2.0f);
            SetBeamIntensityMultipliers(1.15f, 1.15f, 1.15f, 1.15f);
            SetPoolLightMultipliers(1.12f, 1.16f, 1.46f);
            SetAllStarsEmissiveMultiplier(1.58f);
            _ornamentsMotion?.SetStarGlobalScale(1.18f);
            _lightingDirector?.SetCloudRain(0.12f, false);
            _lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
            _ambientLife?.TriggerFestoonWave(new Vector3(0f, 5.0f, -2.0f));

            if (_xiaoman != null) _xiaoman.motionState = PuppetMotionState.LookUp;
            if (_xiaoxia != null) _xiaoxia.motionState = PuppetMotionState.LookUp;
            _xiaomanBubble?.ShowLine("小满", "谢谢你，云端上的执灯人！", 9.0f);
            _xiaoxiaBubble?.ShowLine("小夏", "这一平方米的晴天，我们永远记得。", 9.0f);

            if (_audioSynth != null)
            {
                Vector3 wp = StageToWorld(new Vector3(0f, 5f, -2f));
                _audioSynth.PlayPluckNote(0, wp, 0.58f); _audioSynth.PlayPluckNote(4, wp, 0.58f); _audioSynth.PlayPluckNote(7, wp, 0.62f);
            }
            CurrentChapterLabel = "提走那朵雨云";
            CurrentGestureBadge = "谢幕 · 一平方米晴天";
            CurrentNarration = "最后一朵纸雨云被你轻轻提离剧场上空，小满与小夏同时抬头向云端的你致谢。";
            CurrentPrompt = "今夜的留白正缓缓定格……";
        }

        public void AdvanceCurrentBeatImmediate()
        {
            if (!IsStoryActive) return;
            if (currentAct == TonightAct.Act7_LiftLastCloudFinale) { if (!_act7CloudLifted) TriggerAct7LiftCloudFinale(); else StartStory(); return; }
            EnterAct((TonightAct)((int)currentAct + 1));
        }

        public void RehearsalTriggerNextStep()
        {
            if (!IsStoryActive) return;
            for (int i = 0; i < _beacons.Length; i++)
            {
                if (_beacons[i].active)
                {
                    TriggerTargetById(_beacons[i].targetId);
                    return;
                }
            }
            AdvanceCurrentBeatImmediate();
        }

        public void RehearsalUnlockRevealLayer(int layer) => _stageReveal?.RevealUpToWave(layer);

        public bool RehearsalTriggerBeaconExact(string targetId)
        {
            if (!IsStoryActive || string.IsNullOrEmpty(targetId)) return false;
            for (int i = 0; i < _beacons.Length; i++)
            {
                if (_beacons[i].active && _beacons[i].targetId == targetId)
                {
                    TriggerTargetById(targetId);
                    return true;
                }
            }
            return false;
        }

        public void RehearsalEnsureAct(TonightAct act)
        {
            if (!IsStoryActive || currentAct == act) return;
            if ((int)currentAct < (int)act) EnterAct(act);
        }

        public bool HasActiveBeacon
        {
            get
            {
                for (int i = 0; i < _beacons.Length; i++) if (_beacons[i].active) return true;
                return false;
            }
        }

        public bool ArePuppetsWalking =>
            (_xiaoman != null && _xiaoman.IsMovingOnRoute) ||
            (_xiaoxia != null && _xiaoxia.IsMovingOnRoute);

        public string ActiveBeaconId
        {
            get
            {
                for (int i = 0; i < _beacons.Length; i++) if (_beacons[i].active) return _beacons[i].targetId;
                return string.Empty;
            }
        }

        public float GetSpotlightDeviationDeg() => _spotChoreo != null ? _spotChoreo.GetMaxBeamDeviationDeg() : 0f;

        public string GetCurrentMusicCueName() => _audioSynth != null ? _audioSynth.CurrentMusicCue.ToString() : "None";

        public float GetActiveMusicVolume() => _audioSynth != null ? _audioSynth.ActiveMusicVolume : 0f;

        private void SetPuppetsVisible(bool visible)
        {
            if (_xiaoman != null && _xiaoman.gameObject.activeSelf != visible) _xiaoman.gameObject.SetActive(visible);
            if (_xiaoxia != null && _xiaoxia.gameObject.activeSelf != visible) _xiaoxia.gameObject.SetActive(visible);
        }

        private void EnsurePuppetNearRouteStart(PaperPuppetActor puppet, Vector3 startPos, float maxDist, PuppetMotionState fallbackState)
        {
            if (puppet == null) return;
            if (Vector3.Distance(puppet.StageLocalPos, startPos) > maxDist)
            {
                puppet.StopRoute();
                puppet.SnapToPose(startPos, puppet == _xiaoman, fallbackState);
            }
        }

        private void UpdateDynamicSpotlightChoreography()
        {
            if (_spotChoreo == null) return;
            Vector3 xmPos = _xiaoman != null ? _xiaoman.StageLocalPos + Vector3.up * 1.1f : new Vector3(-2f, 1.1f, -7.2f);
            Vector3 xxPos = _xiaoxia != null ? _xiaoxia.StageLocalPos + Vector3.up * 1.1f : new Vector3( 2f, 1.1f, -7.2f);

            switch (currentAct)
            {
                case TonightAct.Act00_CurtainRise:
                    if (!_curtainPartingStarted)
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.CurtainClosed, new Vector3(0f, 3.2f, -2.5f), Vector3.zero, 2.5f);
                    else
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.DualWingFollow, xmPos, xxPos, 3.8f);
                    break;
                case TonightAct.Act0_PrologueRainOnStrings:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.A01AndMoon, A01WorkbenchPos + Vector3.up * 1.1f, GetMoonStageLocalPos(), 3.2f);
                    break;
                case TonightAct.Act1_SecretPaintedSun:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.CraftDualFocus, B01TokenPos, C01TokenPos, 3.4f);
                    break;
                case TonightAct.Act2_WindowMisunderstanding:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.TrackTargetSingle, xxPos, A01WorkbenchPos + Vector3.up * 1.0f, 3.6f);
                    break;
                case TonightAct.Act3_ThresholdAndPlane:
                    if (_planeFlying)
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.TrackTargetSingle, EvaluatePlaneBezier(Mathf.Clamp01(_planeFlightT)), xxPos, 5.2f);
                    else
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.DualChoiceSplit, _planeStartPos, new Vector3(-2.60f, 4.40f, -6.40f), 3.4f);
                    break;
                case TonightAct.Act4_PartCloudsAndOneSqm:
                    if (_imbalanceActive)
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.ImbalanceWhip, new Vector3(0.5f, 3.5f, -4.5f), Vector3.zero, 6.5f);
                    else if (_actStep >= 4)
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.OneSqmConverge, (xmPos + xxPos) * 0.5f, xmPos, 4.2f);
                    else
                        _spotChoreo.SetChoreography(SpotlightChoreoMode.DualWingFollow, xmPos, xxPos, 3.2f);
                    break;
                case TonightAct.Act5_BridgeAndClocktower:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.BridgeWalkFollow, xxPos, new Vector3(0.55f, 6.20f, 3.65f), 3.8f);
                    break;
                case TonightAct.Act6_CranesAndFarewellTerrace:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.SplitFarewell, xmPos, xxPos, 3.4f);
                    break;
                case TonightAct.Act7_LiftLastCloudFinale:
                    _spotChoreo.SetChoreography(SpotlightChoreoMode.FinaleCraneFan, new Vector3(0f, 6.5f, -2.0f), new Vector3(4.85f, 3.2f, 2.45f), 2.8f);
                    break;
                default:
                    _spotChoreo.RestoreRestImmediate();
                    break;
            }
        }

        // ==================== Aerial Trajectories & Audits ====================
        private Vector3 EvaluatePlaneBezier(float u)
        {
            Vector3 p0 = _planeLaunchPos, p3 = _planeLandedPos;
            Vector3 p1 = new Vector3(-2.65f, 6.85f, -5.85f), p2 = new Vector3(-0.75f, 3.85f, -7.85f);
            float omt = 1f - u;
            return omt * omt * omt * p0 + 3f * omt * omt * u * p1 + 3f * omt * u * u * p2 + u * u * u * p3;
        }

        private void ApplyPaperPlaneFlightPose(float u)
        {
            Vector3 pos = EvaluatePlaneBezier(u);
            Vector3 next = EvaluatePlaneBezier(Mathf.Clamp01(u + 0.03f));
            Vector3 dir = (next - pos).sqrMagnitude > 1e-5f ? (next - pos).normalized : Vector3.forward;
            _ornamentsMotion?.SetOrnamentOverride("PaperPlane_01", true, pos, Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI) * -20f), scaleMul: 1.42f, hideString: true);
            UpdatePlaneGlowLight(pos);
        }

        private void UpdatePlaneReturnFlight(float dt)
        {
            if (!_planeReturning) return;
            _planeFlightT += dt / 2.2f;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_planeFlightT));
            Vector3 pos = Vector3.Lerp(_planeLandedPos, _planeStartPos, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 1.4f);
            _ornamentsMotion?.SetOrnamentOverride("PaperPlane_01", true, pos, Quaternion.LookRotation((_planeStartPos - _planeLandedPos).normalized, Vector3.up), scaleMul: Mathf.Lerp(1.42f, 1.0f, u), hideString: u < 0.92f);
            if (_planeFlightT >= 1f) { _planeReturning = false; _ornamentsMotion?.SetOrnamentOverride("PaperPlane_01", false, Vector3.zero, Quaternion.identity); }
        }

        private void UpdateCraneOrbit(float dt)
        {
            if (!_cranesDancing || _ornamentsMotion == null) return;
            _craneDanceTime += dt * (currentAct == TonightAct.Act7_LiftLastCloudFinale ? 0.68f : 0.95f);
            _craneTakeoffT = Mathf.Clamp01(_craneTakeoffT + dt / 2.4f);
            float blend = Mathf.SmoothStep(0f, 1f, _craneTakeoffT);
            for (int i = 0; i < CraneNames.Length; i++)
            {
                Vector3 orbitPos = EvaluateHighCraneOrbitPos(_craneDanceTime, i, out Vector3 tangent);
                _ornamentsMotion.SetOrnamentOverride(CraneNames[i], true, Vector3.Lerp(_craneTakeoffStart[i], orbitPos, blend), Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(5f, 0f, -12f), scaleMul: Mathf.Lerp(1.0f, 1.28f, blend), hideString: true);
            }
        }

        private static Vector3 EvaluateHighCraneOrbitPos(float t, int i, out Vector3 tangent)
        {
            float angle = t * 0.54f + i * (Mathf.PI * 2f / 5f);
            float rx = 4.9f + (i % 2) * 0.95f, rz = 2.8f + ((i + 1) % 2) * 0.65f;
            Vector3 center = new Vector3(0.25f, 9.15f + (i % 3) * 0.38f, -1.25f);
            Vector3 pos = new Vector3(center.x + Mathf.Cos(angle) * rx, Mathf.Max(8.50f, center.y + Mathf.Sin(angle * 2f + i) * 0.35f), center.z + Mathf.Sin(angle) * rz);
            tangent = new Vector3(-Mathf.Sin(angle) * rx, Mathf.Cos(angle * 2f + i) * 0.18f, Mathf.Cos(angle) * rz).normalized;
            return pos;
        }

        public float GetMinActiveCraneAltitude()
        {
            if (!_cranesDancing || _ornamentsMotion == null || _stageRoot == null) return 9.0f;
            float minY = float.MaxValue;
            for (int i = 0; i < CraneNames.Length; i++)
            {
                Transform ct = _ornamentsMotion.FindOrnamentTransform(CraneNames[i]);
                if (ct != null) minY = Mathf.Min(minY, _stageRoot.InverseTransformPoint(ct.position).y);
            }
            return minY < float.MaxValue ? minY : 9.0f;
        }

        public float GetPuppetSeparationStage() => (_xiaoman != null && _xiaoxia != null) ? Vector3.Distance(_xiaoman.StageLocalPos, _xiaoxia.StageLocalPos) : 1.0f;

        public int GetVisibleBuildingMeshCount() => _stageReveal != null ? _stageReveal.CountVisibleBuildingMeshes() : -1;
        public float GetCurtainOpen01() => _redCurtain != null ? _redCurtain.Open01 : 1f;

        // ==================== Deterministic Audit Snapshots ====================
        public void SetupOpeningAuditSnapshot(int phase)
        {
            EnsureStoryRuntimeResources();
            if (_legacyStoryDirector != null) _legacyStoryDirector.storyModeEnabled = false;
            _handRig?.SetStoryModeActive(true);
            if (_worldCanvasGo != null) _worldCanvasGo.SetActive(true);

            _cloudSmoothActive = false; _planeReturning = false; _planeFlying = false; _planeGrabbed = false; _cranesDancing = false; _imbalanceActive = false; _tokenFlying = false;
            _ornamentsMotion?.ClearAllOverrides();
            ClearAllBeacons();
            if (_craftTokenB01 != null) _craftTokenB01.SetActive(false);
            if (_craftTokenC01 != null) _craftTokenC01.SetActive(false);
            if (_planeGlowLight != null) _planeGlowLight.enabled = false;
            _xiaomanBubble?.HideImmediate();
            _xiaoxiaBubble?.HideImmediate();

            if (phase == 0)
            {
                // Phase 0: Red velvet curtain CLOSED, zero buildings visible!
                currentAct = TonightAct.Act00_CurtainRise;
                StoryElapsedSeconds = 1f;
                _stageReveal?.HideAllImmediate();
                _redCurtain?.SetOpenImmediate(0.0f);
                _spotChoreo?.RestoreRestImmediate();
                SetBeamIntensityMultipliers(0.06f, 0.06f, 0.06f, 0.06f);
                SetPoolLightMultipliers(0.18f, 0.28f, 0.18f);
                _lightingDirector?.SetCloudRain(0f, true);
                _xiaoman?.SnapToPose(new Vector3(-13.6f, 0.03f, 0.6f), true, PuppetMotionState.StandWatch, overrideYaw: 120f);
                _xiaoxia?.SnapToPose(new Vector3(13.6f, 0.03f, 0.6f), false, PuppetMotionState.StandWatch, overrideYaw: -120f);
                SetPuppetsVisible(false);
                SetBeacon(0, "act00_curtain", "挥手或轻触拉开红丝绒大幕", VRGesturePose.PalmSwipe, _redCurtain != null ? _redCurtain.GetCurtainCenterStagePos() : new Vector3(0f, 5.8f, -2.55f), 1.45f);
                _handRig?.SetAuditHandPose(true, new Vector3(0f, 5.8f, -2.55f), VRGesturePose.PalmSwipe);
                CurrentChapterLabel = "红幕轻启"; CurrentGestureBadge = "开场 · 挥手启幕";
                CurrentNarration = "剧场灯光渐暗，一平方米的微缩纸镇正在红丝绒大幕后静静等待苏醒……";
                CurrentPrompt = "挥手或轻触红幕布中央（或按 E）亲手拉开大幕";
            }
            else if (phase == 1)
            {
                // Phase 1: Red curtain parting (80%), ZERO buildings yet, Xiaoman & Xiaoxia stepping out from left & right wings!
                currentAct = TonightAct.Act00_CurtainRise;
                StoryElapsedSeconds = 6f;
                _stageReveal?.HideAllImmediate();
                _redCurtain?.SetOpenImmediate(0.80f);
                SetPuppetsVisible(true);
                _spotChoreo?.RestoreRestImmediate();
                SetBeamIntensityMultipliers(0.45f, 0.45f, 0.45f, 0.45f);
                SetPoolLightMultipliers(0.45f, 0.88f, 0.42f);
                _lightingDirector?.SetCloudRain(0f, true);
                _xiaoman?.SnapToPose(new Vector3(-4.4f, 0.03f, -6.5f), true, PuppetMotionState.WaveGreet, phase: 0.95f);
                _xiaoman?.LookAtStageLocalPoint(new Vector3(0f, 0.03f, -7.2f));
                if (_xiaoman != null && _sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _xiaoman.SetUmbrellaDroop(0.40f); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, false); }
                _xiaoxia?.SnapToPose(new Vector3(4.4f, 0.03f, -6.5f), false, PuppetMotionState.BowThanks, phase: 2.35f);
                _xiaoxia?.LookAtStageLocalPoint(new Vector3(0f, 0.03f, -7.2f));
                _xiaomanBubble?.ShowLine("小满", "红幕拉开了！今晚的雨夜故事，要先搭起我的小伞坊……", 10f, immediate: true, lateralOffsetStage: -0.55f);
                _xiaoxiaBubble?.ShowLine("小夏", "嘘，看上面——云端里的执灯人已经入座啦。", 10f, immediate: true, lateralOffsetStage: 0.55f);
                _handRig?.SetAuditHandPose(false, Vector3.zero, VRGesturePose.OpenPalm);
                CurrentChapterLabel = "幕后登场"; CurrentGestureBadge = "开场 · 双人步入舞台";
                CurrentNarration = "深红丝绒大幕缓缓向两侧收拢，小满与小夏从左右幕后步入空旷的圆形舞台。";
                CurrentPrompt = "建筑尚未展开，纸镇即将随剧情如立体书般逐层苏醒……";
            }
            else if (phase == 2)
            {
                // Phase 2 (Layer 1): ONLY A01 Umbrella Workshop + Pearl Crescent Moon (1 building!)
                currentAct = TonightAct.Act0_PrologueRainOnStrings;
                StoryElapsedSeconds = 22f;
                _redCurtain?.SetOpenImmediate(1.0f);
                SetPuppetsVisible(true);
                _spotChoreo?.RestoreRestImmediate();
                _stageReveal?.SetRevealLevelImmediate(1);
                SetBeamIntensityMultipliers(0.32f, 0.32f, 0.32f, 0.32f);
                SetPoolLightMultipliers(1.05f, 0.42f, 0.25f);
                _lightingDirector?.SetA01ShutterClosed(false, true);
                _lightingDirector?.SetCloudRain(0.10f, true);
                _xiaoman?.SnapToPose(A01WorkbenchPos, true, PuppetMotionState.IdleCraft);
                _xiaoxia?.SnapToPose(new Vector3(2.0f, 0.03f, -7.2f), false, PuppetMotionState.StandWatch);
                _xiaoxia?.LookAtStageLocalPoint(A01WorkbenchPos);
                _xiaomanBubble?.ShowLine("小满", "糟了……金黄水粉用光了，伞里的太阳只画了一半！", 10f, immediate: true, lateralOffsetStage: 0.35f);
                SetBeacon(0, "act0_moon", "轻触弯月回应小满", VRGesturePose.IndexPoke, GetMoonStageLocalPos(), 1.48f);
                _handRig?.SetAuditHandPose(true, GetMoonStageLocalPos(), VRGesturePose.IndexPoke);
                CurrentChapterLabel = "雨夜与秘密委托"; CurrentGestureBadge = "第1层 · 伞坊独起与孤月";
                CurrentNarration = "小满的 A01 小伞坊率先如立体书般升起，珍珠弯月独自垂落夜空；整座小镇仍在沉睡……";
                CurrentPrompt = "轻触上方珍珠弯月，唤醒西侧街邻与画室……";
            }
            else if (phase == 3)
            {
                // Phase 3 (Layer 3): A01 + A02 + A03 + B01 Red Art Studio + C01 Paper Workshop (5 buildings; central market & clocktower still hidden!)
                currentAct = TonightAct.Act1_SecretPaintedSun;
                StoryElapsedSeconds = 64f;
                _redCurtain?.SetOpenImmediate(1.0f);
                _stageReveal?.SetRevealLevelImmediate(3);
                SetBeamIntensityMultipliers(1.0f, 1.0f, 1.0f, 1.0f);
                SetPoolLightMultipliers(1.22f, 0.92f, 0.88f);
                _lightingDirector?.SetA01ShutterClosed(false, true);
                _lightingDirector?.SetCloudRain(0.16f, true);
                _xiaoman?.SnapToPose(A01WorkbenchPos, true, PuppetMotionState.IdleCraft);
                _xiaoxia?.SnapToPose(XiaoxiaWestStartPos, false, PuppetMotionState.StandWatch);
                if (_craftTokenB01 != null) { _craftTokenB01.transform.localPosition = B01TokenPos; _craftTokenB01.SetActive(true); }
                if (_craftTokenC01 != null) { _craftTokenC01.transform.localPosition = C01TokenPos; _craftTokenC01.SetActive(true); }
                SetBeacon(0, "act1_b01_pigment", "从 B01 画室取金黄颜料", VRGesturePose.PinchGrab, B01TokenPos, 1.15f);
                SetBeacon(1, "act1_c01_paper", "从 C01 纸艺坊取防雨油纸", VRGesturePose.PinchGrab, C01TokenPos, 1.15f);
                _handRig?.SetAuditHandPose(true, B01TokenPos, VRGesturePose.PinchGrab);
                _xiaomanBubble?.ShowLine("小满", "红画室和纸艺坊升起来啦！能帮我借来颜料和油纸吗？", 10f, immediate: true, lateralOffsetStage: 0.35f);
                CurrentChapterLabel = "跨屋递物：晴天配方"; CurrentGestureBadge = "第3层 · 双工坊应声升起";
                CurrentNarration = "应小满所求，B01 二楼红画室与 C01 纸艺坊拔地而起！中央集市与钟楼仍在静候。";
                CurrentPrompt = "捏合拾取二楼画室与纸艺坊的发光材料送入 A01 工坊（0/2）";
            }
            else if (phase == 4)
            {
                // Phase 4 (Layer 6): Central Market + D01 Midnight Clocktower + 3 West Rain Clouds (9 buildings; D02, sky stars, east bridge & forest still hidden!)
                currentAct = TonightAct.Act2_WindowMisunderstanding;
                StoryElapsedSeconds = 128f;
                _redCurtain?.SetOpenImmediate(1.0f);
                _stageReveal?.SetRevealLevelImmediate(6);
                SetCloudsStagePositionsImmediate(CloudStormStagePos, true);
                SetBeamIntensityMultipliers(0.95f, 0.95f, 0.95f, 0.95f);
                SetPoolLightMultipliers(1.05f, 0.98f, 0.88f);
                _lightingDirector?.SetA01ShutterClosed(false, true);
                _lightingDirector?.SetCloudRain(0.62f, true);
                _xiaoman?.SnapToPose(A01WorkbenchPos, true, PuppetMotionState.IdleCraft);
                _xiaoxia?.SnapToPose(A01OutsideKnockPos, false, PuppetMotionState.StandWatch);
                _xiaoxia?.LookAtStageLocalPoint(A01WorkbenchPos);
                _xiaoxiaBubble?.ShowLine("小夏", "午夜的车快开了……小满，你在里面吗？", 10f, immediate: true, lateralOffsetStage: 0.55f);
                _handRig?.SetAuditHandPose(false, Vector3.zero, VRGesturePose.IndexPoke);
                CurrentChapterLabel = "窗前误会"; CurrentGestureBadge = "第6层 · 午夜钟楼与雨云";
                CurrentNarration = "中央集市苏醒后，午夜钟楼与雨云压顶而起；东巷拱桥与远山剪纸森林仍在远方沉睡。";
                CurrentPrompt = "小夏停在 A01 雨窗外轻轻抬起了指节……";
            }
            else
            {
                // Phase 5 (Layer 9): East Alley C02 + BR1 Timber Arch Bridge + Full Sky Rigging (11 buildings; high farewell terraces A04/C03 & back forest still hidden!)
                currentAct = TonightAct.Act5_BridgeAndClocktower;
                StoryElapsedSeconds = 302f;
                _redCurtain?.SetOpenImmediate(1.0f);
                _stageReveal?.SetRevealLevelImmediate(9);
                SetCloudsStagePositionsImmediate(CloudPartedStagePos, true);
                SetBeamIntensityMultipliers(1.05f, 1.05f, 1.05f, 1.05f);
                SetPoolLightMultipliers(0.98f, 1.05f, 1.25f);
                _lightingDirector?.SetCloudRain(0.28f, true);
                _lightingDirector?.UpdateBridgeLamps(new Vector3(5.2f, 2.83f, 2.2f), true, 1.0f);
                _xiaoman?.SnapToPose(XiaomanBridgeStop, false, PuppetMotionState.StandWatch);
                if (_xiaoman != null && _sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true); }
                _xiaoxia?.SnapToPose(XiaoxiaBridgeStop, false, PuppetMotionState.StandWatch);
                _xiaoman?.LookAtStageLocalPoint(XiaoxiaBridgeStop);
                _xiaoxia?.LookAtStageLocalPoint(XiaomanBridgeStop);
                _xiaoxiaBubble?.ShowLine("小夏", "穿过东边石板巷登上拱桥，就快到零点了……", 10f, immediate: true, lateralOffsetStage: 0.65f);
                _handRig?.SetAuditHandPose(false, Vector3.zero, VRGesturePose.OpenPalm);
                CurrentChapterLabel = "穿巷登桥与校准零点"; CurrentGestureBadge = "第9层 · 东巷与木拱桥展开";
                CurrentNarration = "东侧民居 C02、石阶与 BR1 木拱桥在两人脚步前铺展，高台远行露台与群山即将敞开。";
                CurrentPrompt = "两人并肩站在暖灯木拱桥上，等待午夜钟声敲响……";
            }

            UpdateBeaconsVisual(0f);
            _displayedNarration = CurrentNarration;
            _pendingUnvoicedNarration = string.Empty;
            PositionWorldSubtitleCanvas(immediate: true);
            RefreshWorldSubtitleText();
        }

        public void SetupAuditSnapshot(TonightAct act, float simulatedElapsedSec = 0f, bool showImbalance = false)
        {
            EnsureStoryRuntimeResources();
            if (_legacyStoryDirector != null) _legacyStoryDirector.storyModeEnabled = false;
            _redCurtain?.SetOpenImmediate(1.0f);
            SetPuppetsVisible(true);
            int targetRevealLayer = act == TonightAct.Act1_SecretPaintedSun ? 3
                                  : (act == TonightAct.Act3_ThresholdAndPlane ? 7
                                  : (act == TonightAct.Act4_PartCloudsAndOneSqm ? 8 : StageProgressiveRevealController.MaxLayer));
            _stageReveal?.SetRevealLevelImmediate(targetRevealLayer);
            _handRig?.SetStoryModeActive(true);
            if (_worldCanvasGo != null) _worldCanvasGo.SetActive(true);

            StoryElapsedSeconds = simulatedElapsedSec;
            _cloudSmoothActive = false; _planeReturning = false; _planeFlying = false; _planeGrabbed = false; _cranesDancing = false; _imbalanceActive = false; _tokenFlying = false;
            _ornamentsMotion?.ClearAllOverrides();
            ClearAllBeacons();
            if (_craftTokenB01 != null) _craftTokenB01.SetActive(false);
            if (_craftTokenC01 != null) _craftTokenC01.SetActive(false);
            if (_planeGlowLight != null) _planeGlowLight.enabled = false;
            _xiaomanBubble?.HideImmediate();
            _xiaoxiaBubble?.HideImmediate();
            currentAct = act;

            if (act == TonightAct.Act1_SecretPaintedSun)
            {
                SetCloudsStagePositionsImmediate(CloudRestStagePos, true);
                _xiaoman?.SnapToPose(A01WorkbenchPos, true, PuppetMotionState.IdleCraft);
                _xiaoxia?.SnapToPose(XiaoxiaWestStartPos, false, PuppetMotionState.StandWatch);
                SetBeamIntensityMultipliers(1f, 1f, 1f, 1f); SetPoolLightMultipliers(1.22f, 0.92f, 0.88f); SetAllStarsEmissiveMultiplier(0.65f);
                _lightingDirector?.SetA01ShutterClosed(false, true); _lightingDirector?.SetCloudRain(0.16f, true);
                if (_craftTokenB01 != null) { _craftTokenB01.transform.localPosition = B01TokenPos; _craftTokenB01.SetActive(true); }
                if (_craftTokenC01 != null) { _craftTokenC01.transform.localPosition = C01TokenPos; _craftTokenC01.SetActive(true); }
                SetBeacon(0, "act1_b01_pigment", "从 B01 画室取金黄颜料", VRGesturePose.PinchGrab, B01TokenPos, 1.15f);
                SetBeacon(1, "act1_c01_paper", "从 C01 纸艺坊取防雨油纸", VRGesturePose.PinchGrab, C01TokenPos, 1.15f);
                _handRig?.SetAuditHandPose(true, B01TokenPos, VRGesturePose.PinchGrab);
                _xiaomanBubble?.ShowLine("小满", "能帮我从二楼画室和纸艺坊借来颜料和油纸吗？", 10f, immediate: true);
                CurrentChapterLabel = "跨屋递物：晴天配方"; CurrentGestureBadge = "手势 · 捏合跨屋递物";
                CurrentNarration = "制作晴天宽伞需要两样手艺材料：B01 红画室的金黄颜料与 C01 纸艺坊的防雨油纸。";
                CurrentPrompt = "捏合拾取二楼画室与纸艺坊的发光材料送入 A01 工坊（0/2）";
            }
            else if (act == TonightAct.Act3_ThresholdAndPlane)
            {
                SetCloudsStagePositionsImmediate(CloudStormStagePos, true);
                _xiaoman?.SnapToPose(A01DoorSillPos, true, PuppetMotionState.StandWatch);
                _xiaoxia?.SnapToPose(new Vector3(0.95f, 0.03f, -7.90f), false, PuppetMotionState.StandWatch);
                _xiaoman?.LookAtStageLocalPoint(new Vector3(0.95f, 0.03f, -7.90f));
                _xiaoxia?.LookAtStageLocalPoint(A01DoorSillPos);
                SetBeamIntensityMultipliers(0.98f, 0.98f, 0.98f, 0.98f); SetPoolLightMultipliers(1.05f, 1.05f, 0.92f);
                _lightingDirector?.SetA01ShutterClosed(false, true); _lightingDirector?.SetCloudRain(0.68f, true);
                SetBeacon(0, "act3_branch_plane", "【抉择A】抛飞纸飞机传信", VRGesturePose.PinchGrab, _planeStartPos, 1.18f);
                SetBeacon(1, "act3_branch_festoon", "【抉择B】挥手点亮整街灯串", VRGesturePose.PalmSwipe, new Vector3(-2.60f, 4.40f, -6.40f), 1.25f);
                _handRig?.SetAuditHandPose(true, _planeStartPos, VRGesturePose.PinchGrab);
                _xiaomanBubble?.ShowLine("小满", "执灯人，是放飞纸飞机，还是点亮整街灯串唤住她？", 10f, immediate: true, lateralOffsetStage: 0.45f);
                _xiaoxiaBubble?.ShowLine("小夏", "……午夜的雨越下越大了。", 10f, immediate: true, lateralOffsetStage: 0.25f);
                CurrentChapterLabel = "挽留的双线抉择"; CurrentGestureBadge = "双线抉择 · 纸飞机 / 灯串";
                CurrentNarration = "你可以选择放飞小满的「纸飞机」送去字条，或挥手点亮「整街灯串」唤住小夏！";
                CurrentPrompt = "左上方抓握抛飞纸飞机（抉择A），或广场中挥手点亮灯串波浪（抉择B）";
            }
            else if (act == TonightAct.Act4_PartCloudsAndOneSqm && showImbalance)
            {
                SetCloudsStagePositionsImmediate(CloudStormStagePos, true);
                _xiaoman?.SnapToPose(A01DoorSillPos, true, PuppetMotionState.Frozen);
                _xiaoxia?.SnapToPose(new Vector3(0.95f, 0.03f, -7.90f), false, PuppetMotionState.StandWatch);
                _xiaoman?.LookAtStageLocalPoint(new Vector3(0.6f, 0.03f, -12.0f));
                _xiaoxia?.LookAtStageLocalPoint(A01DoorSillPos);
                if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(new Vector3(0.6f, 6.8f, -3.5f));
                SetBeamIntensityMultipliers(1.62f, 1.62f, 1.62f, 1.62f); SetPoolLightMultipliers(1.52f, 1.65f, 1.32f);
                _lightingDirector?.SetCloudRain(0.15f, true); _lightingDirector?.UpdateClockHands(135f, 245f);
                SetBeacon(0, "act4_sun_letgo", "张掌放回金太阳", VRGesturePose.OpenPalm, new Vector3(0.6f, 6.8f, -3.5f), 1.45f);
                _handRig?.SetAuditHandPose(true, new Vector3(0.6f, 6.8f, -3.5f), VRGesturePose.OpenPalm);
                _xiaomanBubble?.ShowLine("小满", "太刺眼了！钟楼失控了……这不是我们的小镇，快放手吧！", 10f, immediate: true, lateralOffsetStage: 0.55f);
                CurrentChapterLabel = "失衡的晴天"; CurrentGestureBadge = "反转 · 强借晴天失衡！";
                CurrentNarration = "强行拉近太阳令剧场骤然失衡——顶灯刺眼发白、钟楼狂转、小满僵在原地！";
                CurrentPrompt = "张开手掌轻触金太阳选择「放手」（或按 E），归还纸镇本来的雨夜";
            }
            else if (act == TonightAct.Act4_PartCloudsAndOneSqm)
            {
                _actStep = 4;
                _audioSynth?.SetStoryMusicCue(StoryMusicCue.OneSqmReunion, 1.5f);
                if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(SunRestPos);
                SetCloudsStagePositionsImmediate(CloudPartedStagePos, true);
                _xiaoman?.SnapToPose(new Vector3(-0.20f, 0.03f, -7.75f), true, PuppetMotionState.StandWatch);
                if (_xiaoman != null && _sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _xiaoman.SetUmbrellaDroop(0f); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true); }
                _xiaoxia?.SnapToPose(new Vector3(0.95f, 0.03f, -7.90f), false, PuppetMotionState.StandWatch);
                _xiaoman?.LookAtStageLocalPoint(new Vector3(0.95f, 0.03f, -7.90f));
                _xiaoxia?.LookAtStageLocalPoint(new Vector3(-0.20f, 0.03f, -7.75f));
                SetBeamIntensityMultipliers(1.06f, 1.06f, 1.06f, 1.06f); SetPoolLightMultipliers(1.05f, 1.18f, 1.02f);
                LightHeroStar(0, false); LightHeroStar(1, false); LightHeroStar(2, false);
                _lightingDirector?.SetCloudRain(0.32f, true); _lightingDirector?.SetDryOneSqmCircleAlpha(1.0f);
                _handRig?.SetAuditHandPose(false, Vector3.zero, VRGesturePose.OpenPalm);
                _xiaomanBubble?.ShowLine("小满", "我借不来整片天，但伞下这一平方米，永远是晴天。", 10f, immediate: true, lateralOffsetStage: -1.75f);
                _xiaoxiaBubble?.ShowLine("小夏", "傻瓜……你的半边肩膀都湿透了。", 10f, immediate: true, lateralOffsetStage: 1.75f);
                CurrentChapterLabel = "一平方米的晴天"; CurrentGestureBadge = "奇观 · 伞里晴天";
                CurrentNarration = "小满第一次踏进雨洼大步奔向小夏！鹅黄宽伞撑开，伞内手绘太阳骤然发光。";
                CurrentPrompt = "雨珠悬停在伞沿之外，一平方米金色晴天在广场绽放……";
            }
            else if (act == TonightAct.Act7_LiftLastCloudFinale)
            {
                if (_sunProp != null && _stageRoot != null) _sunProp.transform.position = _stageRoot.TransformPoint(SunRestPos);
                SetCloudsStagePositionsImmediate(CloudFinaleLiftedPos, true);
                _xiaoman?.SnapToPose(XiaomanBridgeStop, false, PuppetMotionState.LookUp);
                if (_xiaoman != null && _sharedUmbrellaPivot != null) { _xiaoman.AttachUmbrella(_sharedUmbrellaPivot, Vector3.zero); _lightingDirector?.SetSharedUmbrellaSunInside(_sharedUmbrellaPivot, true); }
                _xiaoxia?.SnapToPose(RouteBridgeToS5[RouteBridgeToS5.Length - 1], true, PuppetMotionState.LookUp);
                BeginSmoothCraneTakeoff(); _craneTakeoffT = 1f; _craneDanceTime = 4.6f; UpdateCraneOrbit(0.01f);
                TriggerAct7LiftCloudFinale();
                _xiaomanBubble?.ShowLine("小满", "谢谢你，云端上的执灯人！", 10f, immediate: true);
                _xiaoxiaBubble?.ShowLine("小夏", "这一平方米的晴天，我们永远记得。", 10f, immediate: true);
                CurrentChapterLabel = "提走那朵雨云";
                CurrentNarration = $"雨落在线上，晴天藏在伞里。今夜抉择：「{_chosenBranchLabel}」 · 谢谢你，执灯者。";
                CurrentPrompt = "按 Enter 重演探索另一分支，或按 F6 退回自由互动赏景（全场 50+ 物件皆可继续把玩）";
                _handRig?.SetAuditHandPose(false, Vector3.zero, VRGesturePose.OpenPalm);
            }

            UpdateBeaconsVisual(0f);
            _displayedNarration = CurrentNarration;
            _pendingUnvoicedNarration = string.Empty;
            PositionWorldSubtitleCanvas(immediate: true);
            RefreshWorldSubtitleText();
        }

        // ==================== Helpers ====================
        private void MoveCloudsSmooth(Vector3[] targets, float speed) { for (int i = 0; i < 3; i++) _cloudTargets[i] = targets[i]; _cloudSmoothSpeed = speed; _cloudSmoothActive = true; }
        private void UpdateSmoothClouds(float dt)
        {
            if (!_cloudSmoothActive) return;
            bool any = false;
            for (int i = 0; i < 3; i++)
            {
                var cp = GetCloudProp(i); if (cp == null || cp.IsGrabbed) continue;
                Vector3 next = Vector3.MoveTowards(GetCloudStagePos(i), _cloudTargets[i], _cloudSmoothSpeed * dt);
                SetSingleCloudStagePos(i, next);
                if ((next - _cloudTargets[i]).sqrMagnitude > 0.002f) any = true;
            }
            if (!any) _cloudSmoothActive = false;
        }
        private void HandleGlobalHotkey()
        {
            if (XRSettings.isDeviceActive) return; // #8 Never let legacy PC hotkeys (Enter/F6) hijack VR playback!
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding) return;
            var kb = Keyboard.current; if (kb == null) return;
            if (kb.f6Key.wasPressedThisFrame) ToggleStory();
            else if (IsStoryActive && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) AdvanceCurrentBeatImmediate();
        }
        private void UpdatePlaneGlowLight(Vector3 stagePos)
        {
            if (_planeGlowLight == null) return;
            _planeGlowLight.enabled = true; _planeGlowLight.transform.localPosition = stagePos + new Vector3(0f, 0.25f, 0f);
            float r = _stageController != null ? (_stageController.CurrentScale / Mathf.Max(0.001f, _stageController.dioramaScale)) : 1f;
            _planeGlowLight.range = 0.55f * r; _planeGlowLight.intensity = 0.35f * r * r;
        }
        private void SetBeamIntensityMultipliers(float b0, float b1, float b2, float b3)
        {
            _beamMulBuf[0] = b0; _beamMulBuf[1] = b1; _beamMulBuf[2] = b2; _beamMulBuf[3] = b3;
            for (int i = 0; i < _beamEntries.Count; i++) if (_beamEntries[i].instancedMat != null && _beamEntries[i].instancedMat.HasProperty("_Intensity")) _beamEntries[i].instancedMat.SetFloat("_Intensity", _beamEntries[i].baseIntensity * _beamMulBuf[_beamEntries[i].beamGroup]);
        }
        private void SetPoolLightMultipliers(float a01, float plaza, float bridge)
        {
            _poolMulBuf[0] = a01; _poolMulBuf[1] = plaza; _poolMulBuf[2] = bridge; bool hs = false;
            for (int i = 0; i < _poolLights.Count; i++) { var p = _poolLights[i]; if (p.scaledEntry != null) { p.scaledEntry.intensityAtDiorama = p.origIntensityAtDiorama * _poolMulBuf[p.poolKind]; hs = true; } else if (p.light != null) p.light.intensity = p.origLightIntensity * _poolMulBuf[p.poolKind]; }
            if (hs && _stageController != null) _stageController.UpdatePhotometricLights();
        }
        private void SetAllStarsEmissiveMultiplier(float mul) { for (int i = 0; i < _starEntries.Count; i++) if (_starEntries[i].instancedMat != null && _starEntries[i].instancedMat.HasProperty("_EmissionColor")) _starEntries[i].instancedMat.SetColor("_EmissionColor", _starEntries[i].baseEmissive * mul); }
        private void SetStarEmissiveMultiplier(string sName, float mul) { for (int i = 0; i < _starEntries.Count; i++) if (_starEntries[i].name == sName && _starEntries[i].instancedMat != null && _starEntries[i].instancedMat.HasProperty("_EmissionColor")) { _starEntries[i].instancedMat.SetColor("_EmissionColor", _starEntries[i].baseEmissive * mul); return; } }
        private void CacheBuildingBoundsIfNeeded(bool forceRefresh = false)
        {
            if (_stageRoot == null) return;
            if (!forceRefresh && _buildingBoundsCached && _cachedBuildingBoundsStage.Count >= 10) return;
            var fresh = new List<Bounds>(16);
            string[] names =
            {
                "06a_Building_A01_UmbrellaWorkshop",
                "06b_Building_C01_PaperWorkshop",
                "06c_Building_D01_ClockTower",
                "RevealBld_B01", "RevealBld_A02", "RevealBld_A03",
                "RevealBld_B02", "RevealBld_B03", "RevealBld_B04",
                "RevealBld_C02", "RevealBld_D02", "RevealBld_A04", "RevealBld_C03"
            };
            for (int n = 0; n < names.Length; n++)
            {
                Transform tf = FindChildByName(_stageRoot, names[n]);
                if (tf == null) continue;
                bool hasB = false;
                Bounds b = new Bounds();
                foreach (var mf in tf.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds mb = mf.sharedMesh.bounds;
                    Matrix4x4 toStage = _stageRoot.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    Vector3 c = mb.center, e = mb.extents;
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = toStage.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                        if (!hasB) { b = new Bounds(pt, Vector3.zero); hasB = true; }
                        else b.Encapsulate(pt);
                    }
                }
                if (hasB && b.size.y > 0.8f && b.size.sqrMagnitude > 1.0f) fresh.Add(b);
            }
            if (fresh.Count >= _cachedBuildingBoundsStage.Count)
            {
                _cachedBuildingBoundsStage.Clear();
                _cachedBuildingBoundsStage.AddRange(fresh);
            }
            if (_cachedBuildingBoundsStage.Count >= 10) _buildingBoundsCached = true;
        }

        private float ComputeSafeArrowBaseYStage(Vector3 beaconStagePos, float baseScale)
        {
            // Never let any downward golden arrow clip into roofs, eaves, rafters, or walls:
            // Uses full-scale 13-building bounds captured pre-hide, wide ±1.08 XZ footprint pad (wider than arrow cone),
            // and lifts arrow tip to b.max.y + 1.05 so even at bottom of the -0.34 vertical bob it stays +0.71 strictly clear!
            float defaultY = beaconStagePos.y + 1.50f * Mathf.Clamp(baseScale, 0.90f, 1.55f);
            CacheBuildingBoundsIfNeeded();
            float safeY = defaultY;
            const float footprintPad = 1.08f;
            for (int i = 0; i < _cachedBuildingBoundsStage.Count; i++)
            {
                Bounds b = _cachedBuildingBoundsStage[i];
                bool inXZ = beaconStagePos.x >= b.min.x - footprintPad && beaconStagePos.x <= b.max.x + footprintPad &&
                            beaconStagePos.z >= b.min.z - footprintPad && beaconStagePos.z <= b.max.z + footprintPad;
                if (inXZ && beaconStagePos.y < b.max.y + 0.90f)
                {
                    safeY = Mathf.Max(safeY, b.max.y + 1.05f);
                }
            }
            return safeY;
        }

        private void SetBeacon(int slot, string id, string hint, VRGesturePose pose, Vector3 pos, float scale)
        {
            if (slot < 0 || slot >= _beacons.Length || _beacons[slot].go == null) return;
            _beacons[slot].active = true; _beacons[slot].targetId = id; _beacons[slot].hoverHint = hint; _beacons[slot].expectedPose = pose;
            _beacons[slot].stageLocalPos = pos; _beacons[slot].baseScale = scale; _beacons[slot].hovered = false;
            _beacons[slot].appear01 = 0.01f; // Smooth fade/scale bloom from 0 -> 1!
            _beacons[slot].arrowClearYStage = ComputeSafeArrowBaseYStage(pos, scale);
            _beacons[slot].go.SetActive(true); _beacons[slot].transform.localPosition = pos; _beacons[slot].transform.localScale = Vector3.one * 0.01f;
            if (_beacons[slot].arrowGo != null)
            {
                _beacons[slot].arrowGo.SetActive(true);
                _beacons[slot].arrowTransform.localPosition = new Vector3(pos.x, _beacons[slot].arrowClearYStage, pos.z);
                _beacons[slot].arrowTransform.localRotation = Quaternion.identity;
                _beacons[slot].arrowTransform.localScale = Vector3.one * 0.01f;
            }
        }
        private void ClearAllBeacons()
        {
            for (int i = 0; i < _beacons.Length; i++)
            {
                _beacons[i].active = false;
                _beacons[i].hovered = false;
                _beacons[i].appear01 = 0f;
                if (_beacons[i].go != null && _beacons[i].go.activeSelf) _beacons[i].go.SetActive(false);
                if (_beacons[i].arrowGo != null && _beacons[i].arrowGo.activeSelf) _beacons[i].arrowGo.SetActive(false);
            }
            IsHoveringStoryBeacon = false;
        }
        private void UpdateBeaconsVisual(float dt)
        {
            float t = Time.time;
            for (int i = 0; i < _beacons.Length; i++)
            {
                if (!_beacons[i].active || _beacons[i].transform == null) continue;
                _beacons[i].appear01 = Mathf.MoveTowards(_beacons[i].appear01, 1f, Mathf.Max(0.01f, dt) / 0.80f);
                float ease = 1f - (1f - _beacons[i].appear01) * (1f - _beacons[i].appear01) * (1f - _beacons[i].appear01);
                float ringBob = Mathf.Sin(t * 2.2f + i) * 0.08f;
                _beacons[i].transform.localPosition = _beacons[i].stageLocalPos + new Vector3(0f, ringBob, 0f);
                _beacons[i].transform.localRotation = Quaternion.Euler(18f * Mathf.Sin(t * 1.1f + i), t * 42f + i * 55f, 12f * Mathf.Cos(t * 0.9f + i));
                _beacons[i].transform.localScale = Vector3.one * (_beacons[i].baseScale * ease * (1f + 0.12f * Mathf.Sin(t * 3.2f + i * 1.3f)) * (_beacons[i].hovered ? 1.26f : 1f));
                if (_beacons[i].arrowTransform != null)
                {
                    float arrowBob = 0.34f * Mathf.Sin(t * 4.4f + i * 1.2f);
                    float arrowY = Mathf.Max(_beacons[i].arrowClearYStage, _beacons[i].stageLocalPos.y + 1.42f * Mathf.Clamp(_beacons[i].baseScale, 0.90f, 1.55f));
                    _beacons[i].arrowTransform.localPosition = new Vector3(_beacons[i].stageLocalPos.x, arrowY + arrowBob, _beacons[i].stageLocalPos.z);
                    _beacons[i].arrowTransform.localRotation = Quaternion.Euler(0f, t * 92f + i * 48f, 0f);
                    float arrowScale = Mathf.Clamp(_beacons[i].baseScale * 1.18f, 1.05f, 1.65f) * ease * (_beacons[i].hovered ? 1.18f : 1.0f);
                    _beacons[i].arrowTransform.localScale = Vector3.one * arrowScale;
                }
                if (_beacons[i].mat != null && _beacons[i].mat.HasProperty("_EmissionColor"))
                {
                    float pulse = (1.0f + 0.24f * Mathf.Sin(t * 4.4f + i)) * ease;
                    _beacons[i].mat.SetColor("_EmissionColor", new Color(4.4f, 3.25f, 0.98f, 1f) * pulse * (_beacons[i].hovered ? 1.55f : 1f));
                }
            }
        }
        public void SetAuditDemoGuideBeacon(Vector3 stagePos, float scale = 1.25f, int slot = 0)
        {
            EnsureStoryRuntimeResources();
            SetBeacon(slot, $"audit_demo_{slot}", "视觉验收目标指引箭头", VRGesturePose.PinchGrab, stagePos, scale);
            _beacons[slot].appear01 = 1f;
            UpdateBeaconsVisual(1.0f);
        }
        public void ClearAuditDemoGuideBeacon()
        {
            ClearAllBeacons();
        }
        private Vector3 GetMoonStageLocalPos() => (_moonPivot != null && _stageRoot != null) ? _stageRoot.InverseTransformPoint(_moonPivot.position) : new Vector3(-1.80f, 9.245f, -0.20f);
        private WeatherPropInteractable GetCloudProp(int idx) => idx == 0 ? _cloud1Prop : (idx == 1 ? _cloud2Prop : _cloud3Prop);
        private Vector3 GetCloudStagePos(int idx) { var cp = GetCloudProp(idx); return (cp != null && _stageRoot != null) ? _stageRoot.InverseTransformPoint(cp.transform.position) : CloudRestStagePos[Mathf.Clamp(idx, 0, 2)]; }
        private void SetSingleCloudStagePos(int idx, Vector3 p) { var cp = GetCloudProp(idx); if (cp != null && _stageRoot != null) cp.transform.position = _stageRoot.TransformPoint(p); }
        private void SetCloudsStagePositionsImmediate(Vector3[] pos, bool interactive) { for (int i = 0; i < 3; i++) { var cp = GetCloudProp(i); if (cp == null) continue; cp.SetExternalSwayOverride(false); cp.SetInteractive(interactive); SetSingleCloudStagePos(i, pos[i]); } }
        private Vector3 StageToWorld(Vector3 p) => _stageRoot != null ? _stageRoot.TransformPoint(p) : p;
        private static Transform FindChildByName(Transform r, string n) { if (r == null) return null; foreach (var t in r.GetComponentsInChildren<Transform>(true)) if (t != null && t.name == n) return t; return null; }
        private static Vector3[] ConcatRoutes(params Vector3[][] segs) { var l = new List<Vector3>(48); foreach (var s in segs) { if (s == null) continue; foreach (var p in s) if (l.Count == 0 || (l[l.Count - 1] - p).sqrMagnitude > 1e-4f) l.Add(p); } return l.ToArray(); }
        private static Mesh BuildBeaconRingMesh()
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            void AddTorus(float mR, float r2, int sM, int sm, Quaternion tilt)
            {
                int bv = verts.Count;
                for (int i = 0; i <= sM; i++) { float u = (float)i / sM * Mathf.PI * 2f; float cu = Mathf.Cos(u), su = Mathf.Sin(u); for (int j = 0; j <= sm; j++) { float v = (float)j / sm * Mathf.PI * 2f; float cv = Mathf.Cos(v), sv = Mathf.Sin(v); float r = mR + r2 * cv; verts.Add(tilt * new Vector3(r * cu, r2 * sv, r * su)); norms.Add(tilt * new Vector3(cv * cu, sv, cv * su).normalized); } }
                int st = sm + 1; for (int i = 0; i < sM; i++) for (int j = 0; j < sm; j++) { int a = bv + i * st + j, b = bv + (i + 1) * st + j, c = bv + (i + 1) * st + (j + 1), d = bv + i * st + (j + 1); tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
            }
            AddTorus(0.62f, 0.038f, 32, 8, Quaternion.identity); AddTorus(0.41f, 0.024f, 24, 6, Quaternion.Euler(52f, 0f, 28f));
            var mesh = new Mesh { name = "StoryBeaconDoubleRing" }; mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds(); return mesh;
        }
        private static Mesh BuildGuideArrowMesh()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const int sides = 8;
            // Downward-pointing bold golden cone tip at local origin (0,0,0)
            int tipIdx = verts.Count;
            verts.Add(Vector3.zero);
            int ringStart = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.64f, 0.84f, Mathf.Sin(a) * 0.64f));
            }
            int capIdx = verts.Count;
            verts.Add(new Vector3(0f, 0.84f, 0f));
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                tris.Add(tipIdx); tris.Add(ringStart + n); tris.Add(ringStart + s);
                tris.Add(capIdx); tris.Add(ringStart + s); tris.Add(ringStart + n);
            }
            int b0 = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.23f, 0.78f, Mathf.Sin(a) * 0.23f));
            }
            int b1 = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.23f, 1.92f, Mathf.Sin(a) * 0.23f));
            }
            int topC = verts.Count;
            verts.Add(new Vector3(0f, 1.92f, 0f));
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                tris.Add(b0 + s); tris.Add(b0 + n); tris.Add(b1 + n);
                tris.Add(b0 + s); tris.Add(b1 + n); tris.Add(b1 + s);
                tris.Add(topC); tris.Add(b1 + n); tris.Add(b1 + s);
            }
            var mesh = new Mesh { name = "StoryBeaconGuideArrow3D" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
        private void EnsurePcUtilityGui()
        {
            if (_pcUtilGuiReady) return; _pcUtilGuiReady = true;
            _pcUtilFont = StorybookUiSkin.GetCjkUiFont(13);
            _texBtnBg = MakeSolidTex(new Color(0.14f, 0.12f, 0.10f, 0.80f)); _texBtnHover = MakeSolidTex(new Color(0.28f, 0.22f, 0.14f, 0.92f)); _texBtnGold = MakeSolidTex(new Color(0.66f, 0.46f, 0.18f, 0.94f));
            _pcLinkBtnStyle = new GUIStyle(GUI.skin.button) { font = _pcUtilFont, fontSize = 13, alignment = TextAnchor.MiddleCenter, normal = { background = _texBtnBg, textColor = new Color(0.92f, 0.87f, 0.78f, 1f) }, hover = { background = _texBtnHover, textColor = Color.white }, padding = new RectOffset(10, 10, 4, 4) };
            _pcGoldBtnStyle = new GUIStyle(_pcLinkBtnStyle) { fontStyle = FontStyle.Bold, normal = { background = _texBtnGold, textColor = Color.white } };
        }
        private static Texture2D MakeSolidTex(Color col) { var t = new Texture2D(1, 1, TextureFormat.RGBA32, false); t.SetPixel(0, 0, col); t.Apply(); return t; }
        private void OnGUI()
        {
            if (!IsStoryActive || XRSettings.isDeviceActive || HidePcUtilityBarForAudit) return;
            EnsurePcUtilityGui();
            float stripW = 340f;
            GUILayout.BeginArea(new Rect(Screen.width - stripW - 16f, Screen.height - 42f, stripW, 30f));
            GUILayout.BeginHorizontal(); GUILayout.FlexibleSpace();
            if (currentAct == TonightAct.Act7_LiftLastCloudFinale && _act7CloudLifted)
            {
                if (GUILayout.Button("重演全剧", _pcGoldBtnStyle, GUILayout.Height(26f))) StartStory();
                GUILayout.Space(6f);
                if (GUILayout.Button("自由互动赏景 (F6)", _pcLinkBtnStyle, GUILayout.Height(26f))) StopStoryReturnToSandbox();
            }
            else
            {
                if (GUILayout.Button("切手势 (G)", _pcLinkBtnStyle, GUILayout.Height(26f)) && _handRig != null) _handRig.SetSuggestedContextPose((VRGesturePose)(((int)_handRig.CurrentPose + 1) % 4), null);
                GUILayout.Space(6f);
                if (GUILayout.Button("下一幕 ▸", _pcLinkBtnStyle, GUILayout.Height(26f))) AdvanceCurrentBeatImmediate();
                GUILayout.Space(6f);
                if (GUILayout.Button("退回赏景 (F6)", _pcLinkBtnStyle, GUILayout.Height(26f))) StopStoryReturnToSandbox();
            }
            GUILayout.EndHorizontal(); GUILayout.EndArea();
        }
    }
}
