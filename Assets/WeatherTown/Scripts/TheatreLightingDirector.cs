using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WeatherTown
{
    public class TheatreLightingDirector : MonoBehaviour
    {
        private class BaseLightSpec
        {
            public Light light;
            public Color baseColor;
            public float baseRangeDiorama;
            public float baseIntensityDiorama;
            public Quaternion baseLocalRot;
            public Vector3 baseLocalPos;
        }

        private enum FlameLightProfile
        {
            OpenCandle = 0,
            StreetLantern = 1,
            InteriorHearth = 2,
            SubtleSpill = 3
        }

        private struct FlameLightEntry
        {
            public Light light;
            public string name;
            public FlameLightProfile profile;
            public float seed;
            public float baseIntensityDiorama;
            public Color baseColor;
            public Vector3 baseLocalPos;
            public float intensityAmp;
            public float colorShiftAmp;
            public float posJitterStage;
            public float speedMul;
        }

        [Header("Core References")]
        public WeatherTownVRStageController stageController;
        public Transform stageRoot;
        public Transform mainCameraTransform;
        public Transform sunPivot;
        public Transform cloud1Pivot;
        public Transform cloud2Pivot;
        public Transform cloud3Pivot;
        public Transform clockTowerNode;
        public Transform umbrellaFinalePivot;
        public Transform moonPivot;
        public GameObject skyAmbientPropsObj;
        public MeshRenderer stageSpotBeamsRenderer;
        public Volume globalVolume;
        public Material finaleUmbrellaCanopyMat;
        public Material finaleSubtleFinialMat;
        public Material finaleHideHandleMat;
        public Material dryCircleGlowMatTemplate;
        public Material dayWarmCycloramaMat;
        public Material daySkyStarHideMat;

        [Header("Generated Procedural Props (Runtime / Setup)")]
        public Transform a01NoteSlip;
        public Transform c01CurledPagesRoot;
        public Transform clockHandsRoot;
        public Transform plazaDryCircle;

        private struct SurroundMatState
        {
            public Material mat;
            public Color origBaseColor;
            public bool hasEmission;
            public Color origEmissionColor;
            public bool hasSheen;
            public Color origSheenColor;
            public bool hasTrim;
            public Color origTrimColor;
            public float darkFloorScale;
            public bool isHallOrWoodTrim;
        }

        private readonly List<Color> _exhibitionDarkBaseEmits = new List<Color>();
        private readonly List<bool> _exhibitionDarkHasEmit = new List<bool>();

        public int SurroundMaterialCount => _surroundMatStates.Count;

        private readonly Dictionary<string, BaseLightSpec> _baseLights = new Dictionary<string, BaseLightSpec>();
        private readonly List<FlameLightEntry> _flameLamps = new List<FlameLightEntry>(16);
        private float _lastFlickerTime;
        private float _lastFlickerGust = 0.5f;
        private float _lastDeskFlameIntensity;
        private Color _lastDeskFlameColor = Color.white;
        private Vector3 _lastDeskFlameLocalPos;
        private Light _dirKey;
        private Color _dirBaseColor = new Color(1.0f, 0.875f, 0.700f);
        private float _dirBaseIntensity = 1.48f;
        private Quaternion _dirBaseLocalRot = Quaternion.identity;
        private Light _dirRim;
        private Color _dirRimBaseColor = new Color(0.36f, 0.52f, 0.86f);
        private float _dirRimBaseIntensity = 0.20f;
        private readonly List<SurroundMatState> _surroundMatStates = new List<SurroundMatState>();
        private readonly List<Renderer> _exhibitionDarkRenderers = new List<Renderer>();
        private readonly List<Color> _exhibitionDarkBaseCols = new List<Color>();
        private readonly List<Light> _exhibitionLights = new List<Light>();
        private readonly List<float> _exhibitionLightBaseInts = new List<float>();
        private MaterialPropertyBlock _exhibitionMpb;
        private bool _surroundMatCached;
        private int _lastActNumber = 1;
        private float _lastOverExpose01;
        private float _lastBlackout01;
        private int _lastLightingRev = -1;

        private Transform _clockMinuteHand;
        private Transform _clockHourHand;
        private Transform _clockSecondHand;
        private Transform _a01DeskCandleRoot;
        private Transform _a01FlamePivot;
        private Material _a01FlameOuterMat;
        private Material _a01FlameCoreMat;

        public float CurrentClockHourDeg { get; private set; } = 304.25f;
        public float CurrentClockMinuteDeg { get; private set; } = 51.0f;
        public float CurrentClockSecondDeg { get; private set; } = 180.0f;
        public bool IsA01DeskCandleActive => _a01DeskCandleRoot != null && _a01DeskCandleRoot.gameObject.activeInHierarchy;
        private readonly List<MeshRenderer> _curledPageMeshes = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _bridgeLampBulbs = new List<MeshRenderer>();
        private readonly List<Material> _bridgeLampMats = new List<Material>();
        private Light _bridgeSharedLight;
        private Light _bridgeHeroRimLight;
        private Light _sunFollowLight;
        private MeshRenderer _sunConeRenderer;
        private Material _sunConeMat;
        private Material _dryCircleMat;
        private Material _noteMat;
        private Material[] _runtimeSpotBeamMats;
        private Transform _volSpotBeamsRoot;
        private readonly List<MeshRenderer> _volWarmOuterBeams = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _volWarmInnerBeams = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _volMoonOuterBeams = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _volMoonInnerBeams = new List<MeshRenderer>();
        private Material _rtWarmOuterMat;
        private Material _rtWarmInnerMat;
        private Material _rtMoonOuterMat;
        private Material _rtMoonInnerMat;
        private float _warmOuterBaseAlpha = 0.11f;
        private float _warmInnerBaseAlpha = 0.085f;
        private float _moonOuterBaseAlpha = 0.085f;
        private float _moonInnerBaseAlpha = 0.065f;
        private MaterialPropertyBlock _spotBeamMpb;

        private readonly List<ParticleSystem> _cloudRainSystems = new List<ParticleSystem>();
        private ParticleSystem _plazaOuterRain;
        private readonly ParticleSystem.Particle[] _rainScratch = new ParticleSystem.Particle[2048];
        private ParticleSystem _finaleFrozenRain;
        private Material _rainParticleMat;
        private Material _plazaRainMat;
        private Material _frozenParticleMat;

        private readonly List<MeshRenderer> _wetGroundRenderers = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _wetReflectionRenderers = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _forestCardRenderers = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _stagePortalRenderers = new List<MeshRenderer>();
        private MaterialPropertyBlock _wetMpb;
        private MaterialPropertyBlock _wetReflMpb;
        private MaterialPropertyBlock _sunEmitMpb;
        private MaterialPropertyBlock _moonMpb;
        private MaterialPropertyBlock _forestMpb;
        private MeshRenderer _sunMeshRenderer;
        private MeshRenderer _moonMeshRenderer;
        private MeshRenderer _curtainCycRenderer;
        private Material[] _curtainCycOrigMats;
        private Material[] _curtainCycDayMats;
        private Transform _forestBackdropTransform;
        private bool _dayCycActive;
        private MeshRenderer _umbrella1Renderer;
        private Material[] _umbrella1OrigMats;
        private Material[] _umbrella1FinaleMats;

        private Material _umbrella1FinaleMatsCachedHide;
        private Material _sharedUmbrellaSunInsideMat;
        private Material[] _sharedUmbrellaOrigMats;
        private MeshRenderer _sharedUmbrellaRenderer;
        private GameObject _finaleCleanHandle;
        private GameObject _a01PaperShutterPivot;
        private PaperFlapSpring _a01ShutterSpring;
        private PaperFlapSpring _a01ShutterFrontSpring;
        private Light _a01WarmSpillLight;
        private bool _a01ShutterClosed;
        private MeshRenderer _act3BleachOverlay;
        private GameObject _clockGhostHands;
        private GameObject _act5FoldedUmbrella;
        private GameObject _act5RainSplashes;
        private GameObject _act3GiantScroll;
        private GameObject _act4GripPaw;
        private GameObject _umbrellaRimDrops;
        private GameObject _tailScarfOverlay;

        public bool IsA01ShutterClosed => _a01ShutterClosed;

        private float _lastCurl01 = -1f;
        private float _lastAppliedSmoothness = -1f;
        private float _dryCircleAlpha;
        private bool _isAct5PlazaRainActive;
        private GameObject _blinkSphere;
        private Material _blinkMat;
        private Coroutine _blinkRoutine;
        private bool _volumeAuditLogged;

        private Vector3 _noteAnchorLocal = new Vector3(-7.48f, 0.93f, -6.42f);
        private static readonly Vector3 DryCircleCenterLocal = new Vector3(-1.20f, 0.035f, -8.10f);
        private const float DryCircleRadiusLocal = 1.50f;
        private Vector3 _liveDryCenterLocal = new Vector3(-1.20f, 0.035f, -8.10f);
        private float _liveCanopyTopYLocal = 2.05f;
        private float _liveDryRadiusLocal = 1.62f;
        private Transform _trackedUmbrellaPivot;
        private bool _focalHierarchyApplied;

        private readonly Vector3[] _bridgeLampPositions = new[]
        {
            new Vector3(5.378f, 3.626f, 1.364f),
            new Vector3(4.597f, 3.626f, 3.761f),
        };
        private Light _finaleUmbrellaWarmLight;
        private Light _finaleUmbrellaInnerGlow;
        private readonly float[] _bridgeLampGlows = new float[2];

        public Vector3 NoteAnchorStageLocal => _noteAnchorLocal;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (Application.isPlaying && _lastLightingRev != WeatherTownUserSettings.LightingRevision)
            {
                RefreshLiveActLighting();
            }
            // P1-04 Live Umbrella Shelter Footprint: dynamically tracks the real open sun-umbrella (plaza OR BR1 bridge!)
            // and culls rain ONLY below the canopy plane so raindrops still visibly land ONTO the umbrella roof!
            if (Application.isPlaying && _dryCircleAlpha > 0.02f)
            {
                UpdateUmbrellaShelterFootprint();
            }
        }

        public void RefreshLiveActLighting()
        {
            var storyDir = FindFirstObjectByType<WeatherTownStoryDirector>();
            if (storyDir != null && !storyDir.storyModeEnabled)
            {
                ApplyActLighting(0, 0f, 0f);
                return;
            }
            ApplyActLighting(_lastActNumber, _lastOverExpose01, _lastBlackout01);
        }

        public void ApplySandboxStageLighting()
        {
            EnsureInitialized();
            _isAct5PlazaRainActive = false;
            SetFinaleCanopyMaterialActive(false);
            SetDaySkyState(false, 0f);
            SetCloudRain(0f, true);
            SetDryOneSqmCircleAlpha(0f);
            SetSunBeam(0f, Vector3.zero, Vector3.zero);
            SetSunnyDryMaskWorld(Vector3.zero, 0.01f, 0f);
            SetA01ShutterClosed(false, true);
            UpdateCurledPages(0f);
            UpdateNoteSlipState(0f);
            SetFinaleFrozenRainState(false, 0f);
            UpdateBridgeLamps(Vector3.zero, false, 0f);
            UpdateClockHands(304.25f, 51f, 180f);

            if (plazaDryCircle != null) plazaDryCircle.gameObject.SetActive(false);
            if (a01NoteSlip != null)
            {
                a01NoteSlip.gameObject.SetActive(false);
                var noteMr = a01NoteSlip.GetComponent<MeshRenderer>();
                if (noteMr != null) noteMr.enabled = false;
            }
            if (c01CurledPagesRoot != null) c01CurledPagesRoot.gameObject.SetActive(false);
            if (_act3BleachOverlay != null)
            {
                _act3BleachOverlay.enabled = false;
                _act3BleachOverlay.gameObject.SetActive(false);
            }
            if (_clockGhostHands != null) _clockGhostHands.SetActive(false);
            if (_act3GiantScroll != null) _act3GiantScroll.SetActive(false);
            if (_act4GripPaw != null) _act4GripPaw.SetActive(false);
            if (_act5FoldedUmbrella != null) _act5FoldedUmbrella.SetActive(false);
            if (_act5RainSplashes != null) _act5RainSplashes.SetActive(false);
            if (_umbrellaRimDrops != null) _umbrellaRimDrops.SetActive(false);
            if (_tailScarfOverlay != null) _tailScarfOverlay.SetActive(false);

            ApplyActLighting(0, 0f, 0f);
        }

        private void LateUpdate()
        {
            if (Application.isPlaying && _dryCircleAlpha > 0.05f)
            {
                CullRainInsideDryCircle();
            }
        }

        public void EnsureInitialized()
        {
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;
            if (mainCameraTransform == null && Camera.main != null) mainCameraTransform = Camera.main.transform;
            if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();

            CacheSceneLights();
            CacheWetReflections();
            CacheHeroPropRenderers();
            EnsureBlinkSphere();
            EnsureProceduralTexturesAndMaterials();
            EnsureProceduralProps();
            EnsureSunFollowCone();
            EnsureCloudRainSystems();
            CacheGroundWetnessMaterials();

            if (Application.isPlaying && !_volumeAuditLogged)
            {
                _volumeAuditLogged = true;
                LogVolumeProfileAudit();
            }
        }

        private void LogVolumeProfileAudit()
        {
            if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();
            VolumeProfile prof = globalVolume != null ? globalVolume.sharedProfile : null;
            if (prof == null)
            {
                Debug.LogWarning("[VolumeAudit] sharedProfile is NULL!");
                return;
            }
            int total = prof.components != null ? prof.components.Count : 0;
            int nonNull = 0;
            if (prof.components != null)
            {
                for (int i = 0; i < prof.components.Count; i++)
                {
                    if (prof.components[i] != null) nonNull++;
                }
            }
            bool hasTone = prof.TryGet<Tonemapping>(out var tone);
            bool hasBloom = prof.TryGet<Bloom>(out _);
            bool hasSplit = prof.TryGet<SplitToning>(out _);
            bool hasCol = prof.TryGet<ColorAdjustments>(out var colAdj);
            bool hasVig = prof.TryGet<Vignette>(out var vig);
            bool hasDof = prof.TryGet<DepthOfField>(out var dof);
            string toneMode = hasTone ? tone.mode.value.ToString() : "None";
            string dofMode = hasDof ? dof.mode.value.ToString() : "None";
            float vigVal = hasVig ? vig.intensity.value : -1f;
            float expVal = hasCol ? colAdj.postExposure.value : -99f;
            Debug.Log($"[VolumeAudit] profile={prof.name} total={total} nonNull={nonNull} Tone={toneMode} Bloom={hasBloom} Split={hasSplit} Vig={vigVal:F2} Exp={expVal:F2} DOF={dofMode}");
            if (nonNull < total || nonNull < 8)
            {
                Debug.LogWarning($"[VolumeAudit] Incomplete VolumeProfile sub-assets detected ({nonNull}/{total})!");
            }
        }

        public void CleanupEditModeRuntimeObjects()
        {
            if (stageRoot != null)
            {
                var propsRoot = stageRoot.Find("Story_Procedural_Props");
                if (propsRoot != null) DestroyImmediateOrRuntime(propsRoot.gameObject);
            }
            if (mainCameraTransform != null)
            {
                var veil = mainCameraTransform.Find("Theatre_BlinkVeil");
                if (veil != null) DestroyImmediateOrRuntime(veil.gameObject);
            }
            if (sunPivot != null)
            {
                var cone = sunPivot.Find("SunWarmBeamCone");
                if (cone != null) DestroyImmediateOrRuntime(cone.gameObject);
                var sl = sunPivot.Find("SunFollowWarmSpot");
                if (sl != null) DestroyImmediateOrRuntime(sl.gameObject);
            }
            Transform[] clouds = { cloud1Pivot, cloud2Pivot, cloud3Pivot };
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i] == null) continue;
                var cr = clouds[i].Find($"CloudRain_{i}");
                if (cr != null) DestroyImmediateOrRuntime(cr.gameObject);
            }
            if (_sharedUmbrellaRenderer != null && _sharedUmbrellaOrigMats != null)
            {
                _sharedUmbrellaRenderer.sharedMaterials = _sharedUmbrellaOrigMats;
            }
            if (umbrellaFinalePivot != null)
            {
                var fr = umbrellaFinalePivot.Find("Player_FinaleFrozenRain");
                if (fr != null) DestroyImmediateOrRuntime(fr.gameObject);
                var fl = umbrellaFinalePivot.Find("FinaleUmbrellaWarmFill");
                if (fl != null) DestroyImmediateOrRuntime(fl.gameObject);
                var fg = umbrellaFinalePivot.Find("FinaleUmbrellaInnerGlow");
                if (fg != null) DestroyImmediateOrRuntime(fg.gameObject);
                var fh = umbrellaFinalePivot.Find("Finale_CleanVerticalHandle");
                if (fh != null) DestroyImmediateOrRuntime(fh.gameObject);
            }
            if (stageController != null)
            {
                stageController.scaledLights.RemoveAll(e => e == null || e.light == null);
            }
            _cloudRainSystems.Clear();
            _plazaOuterRain = null;
            _bridgeLampBulbs.Clear();
            _bridgeLampMats.Clear();
            _curledPageMeshes.Clear();
            a01NoteSlip = null;
            c01CurledPagesRoot = null;
            clockHandsRoot = null;
            _clockHourHand = null;
            _clockMinuteHand = null;
            _clockSecondHand = null;
            _a01DeskCandleRoot = null;
            _a01FlamePivot = null;
            _a01FlameOuterMat = null;
            _a01FlameCoreMat = null;
            plazaDryCircle = null;
            _act3BleachOverlay = null;
            _clockGhostHands = null;
            _finaleCleanHandle = null;
            _act5FoldedUmbrella = null;
            _act5RainSplashes = null;
            _act3GiantScroll = null;
            if (_act4GripPaw != null)
            {
                DestroyImmediateOrRuntime(_act4GripPaw);
                _act4GripPaw = null;
            }
            if (_umbrellaRimDrops != null)
            {
                DestroyImmediateOrRuntime(_umbrellaRimDrops);
                _umbrellaRimDrops = null;
            }
            if (_a01PaperShutterPivot != null)
            {
                DestroyImmediateOrRuntime(_a01PaperShutterPivot);
                _a01PaperShutterPivot = null;
                _a01ShutterSpring = null;
                _a01ShutterFrontSpring = null;
            }
            else
            {
                _a01ShutterSpring = null;
                _a01ShutterFrontSpring = null;
            }
            _a01ShutterClosed = false;
            _sharedUmbrellaRenderer = null;
            _sharedUmbrellaOrigMats = null;
            Shader.SetGlobalVector("_WeatherSunnyPosWS", Vector4.zero);
            Shader.SetGlobalFloat("_WeatherSunnyRadWS", 0.01f);
            _dryCircleAlpha = 0f;
            _blinkSphere = null;
            _finaleFrozenRain = null;
            _finaleUmbrellaWarmLight = null;
            _finaleUmbrellaInnerGlow = null;
            _bridgeHeroRimLight = null;
            if (_tailScarfOverlay != null)
            {
                DestroyImmediateOrRuntime(_tailScarfOverlay);
                _tailScarfOverlay = null;
            }
            _volSpotBeamsRoot = null;
            _volWarmOuterBeams.Clear();
            _volWarmInnerBeams.Clear();
            _volMoonOuterBeams.Clear();
            _volMoonInnerBeams.Clear();
            if (_moonMeshRenderer != null) _moonMeshRenderer.SetPropertyBlock(null);
            SetDaySkyState(false, 0f);
        }

        public void RestoreBaseArtState()
        {
            SetFinaleCanopyMaterialActive(false);
            SetDaySkyState(false, 0f);
            _volSpotBeamsRoot = null;
            _volWarmOuterBeams.Clear();
            _volWarmInnerBeams.Clear();
            _volMoonOuterBeams.Clear();
            _volMoonInnerBeams.Clear();
            if (_moonMeshRenderer != null) _moonMeshRenderer.SetPropertyBlock(null);
            ApplyActLighting(1, 0f, 0f);
            SetSunHighlight(0f);

            if (_wetMpb == null) _wetMpb = new MaterialPropertyBlock();
            for (int i = 0; i < _wetGroundRenderers.Count; i++)
            {
                if (_wetGroundRenderers[i] != null) _wetGroundRenderers[i].SetPropertyBlock(null);
            }
            _lastAppliedSmoothness = -1f;
        }

        private void CacheSceneLights()
        {
            if (stageRoot == null || _baseLights.Count > 0) return;

            var scaledLookup = new Dictionary<Light, ScaledLightEntry>();
            if (stageController != null)
            {
                foreach (var e in stageController.scaledLights)
                {
                    if (e != null && e.light != null && !scaledLookup.ContainsKey(e.light))
                    {
                        scaledLookup[e.light] = e;
                    }
                }
            }

            Transform lightRoot = stageRoot.Find("Stage_Lighting");
            if (lightRoot == null) return;

            foreach (var lt in lightRoot.GetComponentsInChildren<Light>(true))
            {
                if (lt.name == "Dir_CoolMoonKey")
                {
                    _dirKey = lt;
                    _dirBaseColor = lt.color;
                    _dirBaseIntensity = lt.intensity;
                    _dirBaseLocalRot = lt.transform.localRotation;
                    continue;
                }
                if (lt.name == "Dir_IndigoBackRim")
                {
                    _dirRim = lt;
                    _dirRimBaseColor = lt.color;
                    _dirRimBaseIntensity = lt.intensity;
                    continue;
                }

                if (lt.name == "Point_UmbrellaHero")
                {
                    Vector3 sp = StagePivotNormalizer.StageLocalPosition(stageRoot, lt.transform);
                    if (sp.y < 3.35f)
                    {
                        sp.y = 3.35f;
                        StagePivotNormalizer.SetStageLocalPosition(stageRoot, lt.transform, sp);
                    }
                }

                float rng = scaledLookup.TryGetValue(lt, out var entry) ? entry.rangeAtDiorama : lt.range;
                float i0 = entry != null ? entry.intensityAtDiorama : lt.intensity;
                _baseLights[lt.name] = new BaseLightSpec
                {
                    light = lt,
                    baseColor = lt.color,
                    baseRangeDiorama = rng,
                    baseIntensityDiorama = i0,
                    baseLocalRot = lt.transform.localRotation,
                    baseLocalPos = lt.transform.localPosition
                };
            }
        }

        private void CacheWetReflections()
        {
            _wetReflectionRenderers.Clear();
            if (_wetReflMpb == null) _wetReflMpb = new MaterialPropertyBlock();
            if (stageRoot == null) return;
            Transform reflRoot = stageRoot.Find("Stage_WetAmberReflections");
            if (reflRoot == null) return;
            foreach (var mr in reflRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                _wetReflectionRenderers.Add(mr);
            }
        }

        private void CacheHeroPropRenderers()
        {
            if (sunPivot != null && _sunMeshRenderer == null)
            {
                _sunMeshRenderer = sunPivot.GetComponentInChildren<MeshRenderer>(true);
            }
            if (umbrellaFinalePivot != null && _umbrella1Renderer == null)
            {
                foreach (var mr in umbrellaFinalePivot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr.name.StartsWith("12h_Sky_Umbrella", StringComparison.Ordinal))
                    {
                        _umbrella1Renderer = mr;
                        _umbrella1OrigMats = mr.sharedMaterials;
                        break;
                    }
                }
            }
            if (stageRoot != null)
            {
                if (_curtainCycRenderer == null)
                {
                    foreach (var mr in stageRoot.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr.name == "02_Stage_Curtains_And_Cyc")
                        {
                            _curtainCycRenderer = mr;
                            _curtainCycOrigMats = mr.sharedMaterials;
                            break;
                        }
                    }
                }
                if (moonPivot == null)
                {
                    foreach (var t in stageRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("Pivot_12e_Sky_Crescent_Moon", StringComparison.Ordinal) ||
                            t.name.StartsWith("12e_Sky_Crescent_Moon", StringComparison.Ordinal))
                        {
                            moonPivot = t;
                            break;
                        }
                    }
                }
                if (skyAmbientPropsObj == null)
                {
                    foreach (var t in stageRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("12k_Sky_Ambient_Props", StringComparison.Ordinal))
                        {
                            skyAmbientPropsObj = t.gameObject;
                            break;
                        }
                    }
                }
                if (_forestBackdropTransform == null)
                {
                    _forestBackdropTransform = stageRoot.Find("Stage_PaperForest_Backdrop");
                }
                if (_forestCardRenderers.Count == 0 && _forestBackdropTransform != null)
                {
                    foreach (var mr in _forestBackdropTransform.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        _forestCardRenderers.Add(mr);
                    }
                }
                if (_stagePortalRenderers.Count == 0)
                {
                    foreach (var mr in stageRoot.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr.name == "01_Stage_Deck_And_Portal" || mr.name == "03_Stage_Auditorium")
                        {
                            _stagePortalRenderers.Add(mr);
                        }
                    }
                }
                if (moonPivot != null && _moonMeshRenderer == null)
                {
                    _moonMeshRenderer = moonPivot.GetComponentInChildren<MeshRenderer>(true);
                }
            }
            if (_sunEmitMpb == null) _sunEmitMpb = new MaterialPropertyBlock();
            if (_moonMpb == null) _moonMpb = new MaterialPropertyBlock();
            if (_forestMpb == null) _forestMpb = new MaterialPropertyBlock();
            if (_exhibitionMpb == null) _exhibitionMpb = new MaterialPropertyBlock();
            CacheVolumetricSpotBeams();

            if (!_surroundMatCached)
            {
                _surroundMatCached = true;
                _exhibitionDarkRenderers.Clear();
                _exhibitionDarkBaseCols.Clear();
                _exhibitionDarkBaseEmits.Clear();
                _exhibitionDarkHasEmit.Clear();
                _exhibitionLights.Clear();
                _exhibitionLightBaseInts.Clear();

                GameObject exRoom = stageController != null && stageController.exhibitionRoom != null
                    ? stageController.exhibitionRoom
                    : GameObject.Find("Exhibition_DarkRoom");
                GameObject ped = stageController != null && stageController.dioramaPedestal != null
                    ? stageController.dioramaPedestal
                    : GameObject.Find("Diorama_Exhibition_Pedestal");

                if (exRoom != null)
                {
                    foreach (var xl in exRoom.GetComponentsInChildren<Light>(true))
                    {
                        if (xl == null) continue;
                        _exhibitionLights.Add(xl);
                        _exhibitionLightBaseInts.Add(xl.intensity);
                    }
                }

                foreach (var rootObj in new[] { exRoom, ped })
                {
                    if (rootObj == null) continue;
                    foreach (var r in rootObj.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == null || r.sharedMaterial == null) continue;
                        Color c = r.sharedMaterial.HasProperty("_BaseColor")
                            ? r.sharedMaterial.GetColor("_BaseColor")
                            : Color.gray;
                        string emProp = r.sharedMaterial.HasProperty("_EmissiveColor") ? "_EmissiveColor" : "_EmissionColor";
                        bool hasEm = r.sharedMaterial.HasProperty(emProp) && (emProp == "_EmissiveColor" || r.sharedMaterial.IsKeywordEnabled("_EMISSION"));
                        Color ec = hasEm ? r.sharedMaterial.GetColor(emProp) : Color.black;
                        _exhibitionDarkRenderers.Add(r);
                        _exhibitionDarkBaseCols.Add(c);
                        _exhibitionDarkHasEmit.Add(hasEm && ec.maxColorComponent > 0.001f);
                        _exhibitionDarkBaseEmits.Add(ec);
                    }
                }

                if (Application.isPlaying)
                {
                    _surroundMatStates.Clear();
                    var surroundRenderers = new List<Renderer>(_stagePortalRenderers);
                    if (_curtainCycRenderer != null) surroundRenderers.Add(_curtainCycRenderer);
                    if (stageRoot != null)
                    {
                        Transform v40Root = stageRoot.Find("V40_Theatre_Architecture");
                        if (v40Root != null)
                        {
                            foreach (var mr in v40Root.GetComponentsInChildren<MeshRenderer>(true))
                            {
                                if (mr != null) surroundRenderers.Add(mr);
                            }
                        }
                    }

                    var runtimeInstBySrc = new Dictionary<Material, Material>();
                    for (int ri = 0; ri < surroundRenderers.Count; ri++)
                    {
                        var r = surroundRenderers[ri];
                        if (r == null) continue;
                        var mats = r.sharedMaterials;
                        bool changed = false;
                        for (int mi = 0; mi < mats.Length; mi++)
                        {
                            var m = mats[mi];
                            if (m == null) continue;
                            if (runtimeInstBySrc.TryGetValue(m, out var existingInst))
                            {
                                mats[mi] = existingInst;
                                changed = true;
                                continue;
                            }

                            string mn = m.name;
                            float darkFloor = -1f;
                            if (mn.StartsWith("Hall_", StringComparison.Ordinal) || mn.StartsWith("Hall /", StringComparison.Ordinal) ||
                                mn.Contains("Auditorium_Bench_Timber") || mn.Contains("Auditorium Bench Timber"))
                            {
                                darkFloor = 0.15f;
                            }
                            else if (mn.Contains("Dead_Matte_Roof_Black") || mn.Contains("Dead Matte Roof Black") ||
                                     mn.Contains("Matte_Black_Stage_Iron") || mn.Contains("Matte Black Stage Iron") ||
                                     mn.Contains("Fly_Loft_Hemp_Rope") || mn.Contains("Fly Loft Hemp Rope"))
                            {
                                darkFloor = 0.07f;
                            }
                            else if (mn.Contains("Heavy_Slate_Indigo_Linen") || mn.Contains("Heavy Slate Indigo Linen") ||
                                     mn.Contains("Unvarnished_Portal_Timber") || mn.Contains("Unvarnished Portal Timber"))
                            {
                                darkFloor = 0.14f;
                            }
                            else if (mn.Contains("Matte_Smoked_Oak_Deck") || mn.Contains("Matte Smoked Oak Deck") ||
                                     mn.Contains("Misty_Matte_Night_Cyclorama") || mn.Contains("Misty Matte Night Cyclorama"))
                            {
                                darkFloor = 0.22f;
                            }
                            else if (mn.Contains("TheatreVelvet_Burgundy"))
                            {
                                darkFloor = 0.36f;
                            }
                            else if (mn.Contains("TheatreVelvet_Charcoal"))
                            {
                                darkFloor = 0.22f;
                            }
                            else if (mn.Contains("TheatreWood_Walnut") || mn.Contains("TheatreBrass_Trim") || mn.Contains("TheatreCord_BrassGold"))
                            {
                                darkFloor = 0.28f;
                            }
                            else if (mn.Contains("TheatreWood_DarkOak") || mn.Contains("TheatreAcoustic_Cloth") || mn.Contains("TheatreIron_Dark"))
                            {
                                darkFloor = 0.24f;
                            }
                            else if (mn.Contains("TheatreWarmGlass") || mn.Contains("TheatreBoothGlass"))
                            {
                                darkFloor = 0.36f;
                            }
                            if (darkFloor < 0f) continue;

                            bool isHallOrWoodTrim =
                                mn.StartsWith("Hall_", StringComparison.Ordinal) || mn.StartsWith("Hall /", StringComparison.Ordinal) ||
                                mn.Contains("Auditorium_Bench_Timber") || mn.Contains("Auditorium Bench Timber") ||
                                mn.Contains("Unvarnished_Portal_Timber") || mn.Contains("Unvarnished Portal Timber") ||
                                mn.Contains("TheatreWood_") || mn.Contains("TheatreBrass_") ||
                                mn.Contains("TheatreWarmGlass") || mn.Contains("TheatreBoothGlass");

                            var inst = new Material(m);
                            inst.name = mn + "_RuntimeSurround";
                            runtimeInstBySrc[m] = inst;
                            mats[mi] = inst;
                            changed = true;
                            string emProp = inst.HasProperty("_EmissiveColor") ? "_EmissiveColor" : "_EmissionColor";
                            _surroundMatStates.Add(new SurroundMatState
                            {
                                mat = inst,
                                origBaseColor = inst.HasProperty("_BaseColor") ? inst.GetColor("_BaseColor") : Color.white,
                                hasEmission = inst.HasProperty(emProp),
                                origEmissionColor = inst.HasProperty(emProp) ? inst.GetColor(emProp) : Color.black,
                                hasSheen = inst.HasProperty("_SheenColor"),
                                origSheenColor = inst.HasProperty("_SheenColor") ? inst.GetColor("_SheenColor") : Color.black,
                                hasTrim = inst.HasProperty("_TrimColor"),
                                origTrimColor = inst.HasProperty("_TrimColor") ? inst.GetColor("_TrimColor") : Color.black,
                                darkFloorScale = darkFloor,
                                isHallOrWoodTrim = isHallOrWoodTrim
                            });
                        }
                        if (changed)
                        {
                            r.sharedMaterials = mats;
                            if (r == _curtainCycRenderer) _curtainCycOrigMats = mats;
                        }
                    }
                }
            }
        }

        public void SetDaySkyState(bool isDaySunlit, float sunMix)
        {
            // Keep midnight theatrical magic box across ALL acts (Act 2 & Act 3 NEVER swap to jarring cyan daytime!)
            CacheHeroPropRenderers();
            if (_forestBackdropTransform != null) _forestBackdropTransform.localPosition = Vector3.zero;
            if (moonPivot != null) moonPivot.gameObject.SetActive(true);
            if (skyAmbientPropsObj != null) skyAmbientPropsObj.SetActive(true);
            for (int i = 0; i < _stagePortalRenderers.Count; i++)
            {
                var portalMr = _stagePortalRenderers[i];
                if (portalMr != null)
                {
                    portalMr.shadowCastingMode = portalMr.name == "03_Stage_Auditorium"
                        ? ShadowCastingMode.Off
                        : ShadowCastingMode.On;
                    portalMr.receiveShadows = true;
                }
            }
            if (_curtainCycRenderer != null && _curtainCycOrigMats != null && _dayCycActive)
            {
                _curtainCycRenderer.sharedMaterials = _curtainCycOrigMats;
                _dayCycActive = false;
            }
            if (_forestCardRenderers.Count > 0)
            {
                for (int i = 0; i < _forestCardRenderers.Count; i++)
                {
                    var mr = _forestCardRenderers[i];
                    if (mr == null) continue;
                    mr.enabled = true;
                    mr.SetPropertyBlock(null);
                }
            }
        }

        public void SetSharedUmbrellaSunInside(Transform sharedUmbrellaPivot, bool litSun)
        {
            if (sharedUmbrellaPivot == null) return;
            _trackedUmbrellaPivot = sharedUmbrellaPivot;
            if (_sharedUmbrellaRenderer == null)
            {
                foreach (var mr in sharedUmbrellaPivot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr.name.StartsWith("10c_Prop_SharedUmbrella", StringComparison.Ordinal))
                    {
                        _sharedUmbrellaRenderer = mr;
                        _sharedUmbrellaOrigMats = mr.sharedMaterials;
                        break;
                    }
                }
            }
            if (_sharedUmbrellaRenderer == null || _sharedUmbrellaOrigMats == null) return;
            if (_sharedUmbrellaSunInsideMat == null)
            {
                var ka = GameObject.Find("SharedUmbrellaWashi_MatKeepAlive");
                if (ka != null) _sharedUmbrellaSunInsideMat = ka.GetComponent<MeshRenderer>()?.sharedMaterial;
            }
            if (_sharedUmbrellaSunInsideMat == null) return;
            var arr = (Material[])_sharedUmbrellaOrigMats.Clone();
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null && (arr[i].name.Contains("Warm_Gold") || arr[i].name.Contains("Umbrella") || arr[i].name.Contains("Shared")))
                {
                    arr[i] = _sharedUmbrellaSunInsideMat;
                }
            }
            _sharedUmbrellaRenderer.sharedMaterials = arr;
            _sharedUmbrellaSunInsideMat.SetFloat("_EmitIntensity", litSun ? 1.18f : 0.42f);
        }

        public void SetSunnyDryMaskWorld(Vector3 worldPos, float worldRadius, float strength)
        {
            Shader.SetGlobalVector("_WeatherSunnyPosWS", new Vector4(worldPos.x, worldPos.y, worldPos.z, Mathf.Clamp01(strength)));
            Shader.SetGlobalFloat("_WeatherSunnyRadWS", Mathf.Max(0.05f, worldRadius));
        }

        public void SetA01ShutterClosed(bool closed, bool snapImmediate = false)
        {
            _a01ShutterClosed = closed;
            if (_a01ShutterSpring == null && stageRoot != null)
            {
                var shTf = stageRoot.Find("V25_A01_PaperShutter_Pivot");
                if (shTf != null) _a01ShutterSpring = shTf.GetComponent<PaperFlapSpring>();
            }
            if (_a01ShutterFrontSpring == null && stageRoot != null)
            {
                var sfTf = stageRoot.Find("V25_A01_PaperShutter_Front");
                if (sfTf != null) _a01ShutterFrontSpring = sfTf.GetComponent<PaperFlapSpring>();
            }
            foreach (var sp in new[] { _a01ShutterSpring, _a01ShutterFrontSpring })
            {
                if (sp == null) continue;
                if (snapImmediate) sp.SnapClosed(closed);
                else
                {
                    sp.SetClosedTarget(closed);
                    if (closed) sp.TriggerShutterSnapImpulse(260f);
                }
            }
            if (closed)
            {
                foreach (var a01Name in new[] { "Spot_Pool_A01Workshop", "Point_A01_DeskHero", "Point_WorkshopWest", "Point_A01_WarmSpill" })
                {
                    if (_baseLights.TryGetValue(a01Name, out var spec) && spec.light != null)
                    {
                        SetScaledLightParams(spec.light, spec.baseColor, spec.baseRangeDiorama, spec.baseIntensityDiorama * 0.10f);
                    }
                }
                stageController?.UpdatePhotometricLights();
            }
        }

        public void SetFinaleCanopyMaterialActive(bool active)
        {
            CacheHeroPropRenderers();
            if (_umbrella1Renderer == null || _umbrella1OrigMats == null) return;

            if (!active)
            {
                _umbrella1Renderer.sharedMaterials = _umbrella1OrigMats;
                if (_finaleCleanHandle != null) _finaleCleanHandle.SetActive(false);
                else
                {
                    var oldH = umbrellaFinalePivot != null ? umbrellaFinalePivot.Find("Finale_CleanVerticalHandle") : null;
                    if (oldH != null) oldH.gameObject.SetActive(false);
                }
                return;
            }

            Material canopyMat = finaleUmbrellaCanopyMat;
            if (canopyMat == null)
            {
                var keepAlive = GameObject.Find("FinaleCanopy_MatKeepAlive");
                if (keepAlive != null)
                {
                    var kmr = keepAlive.GetComponent<MeshRenderer>();
                    if (kmr != null) canopyMat = kmr.sharedMaterial;
                }
            }
            if (canopyMat == null) return;

            Material finialMat = finaleSubtleFinialMat;
            if (finialMat == null)
            {
                var keepAliveF = GameObject.Find("FinaleFinial_MatKeepAlive");
                if (keepAliveF != null)
                {
                    var fmr = keepAliveF.GetComponent<MeshRenderer>();
                    if (fmr != null) finialMat = fmr.sharedMaterial;
                }
            }

            Material hideMat = finaleHideHandleMat;
            if (hideMat == null)
            {
                var keepAliveH = GameObject.Find("FinaleHideHandle_MatKeepAlive");
                if (keepAliveH != null)
                {
                    var hmr = keepAliveH.GetComponent<MeshRenderer>();
                    if (hmr != null) hideMat = hmr.sharedMaterial;
                }
            }
            if (hideMat == null)
            {
                if (_umbrella1FinaleMatsCachedHide == null)
                {
                    Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                    _umbrella1FinaleMatsCachedHide = new Material(unlit);
                    MakeTransparentUnlit(_umbrella1FinaleMatsCachedHide);
                    _umbrella1FinaleMatsCachedHide.renderQueue = 3000;
                    _umbrella1FinaleMatsCachedHide.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f));
                }
                hideMat = _umbrella1FinaleMatsCachedHide;
            }

            if (_umbrella1FinaleMats == null || _umbrella1FinaleMats.Length != _umbrella1OrigMats.Length)
            {
                _umbrella1FinaleMats = new Material[_umbrella1OrigMats.Length];
                for (int i = 0; i < _umbrella1OrigMats.Length; i++)
                {
                    Material src = _umbrella1OrigMats[i];
                    if (src != null && src.name.Contains("Vermilion"))
                    {
                        _umbrella1FinaleMats[i] = canopyMat;
                    }
                    else
                    {
                        // Hide crooked FBX J-hook & gold finial slots cleanly during Finale Act 6
                        _umbrella1FinaleMats[i] = hideMat;
                    }
                }
            }
            _umbrella1Renderer.sharedMaterials = _umbrella1FinaleMats;

            if (umbrellaFinalePivot != null)
            {
                Transform hTf = _finaleCleanHandle != null ? _finaleCleanHandle.transform : umbrellaFinalePivot.Find("Finale_CleanVerticalHandle");
                if (hTf == null)
                {
                    var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    cyl.name = "Finale_CleanVerticalHandle";
                    cyl.transform.SetParent(umbrellaFinalePivot, false);
                    cyl.transform.localPosition = new Vector3(0f, -0.22f, 0f);
                    cyl.transform.localRotation = Quaternion.identity;
                    cyl.transform.localScale = new Vector3(0.042f, 0.26f, 0.042f);
                    if (cyl.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(cyl.GetComponent<Collider>());
                    var cmr = cyl.GetComponent<MeshRenderer>();
                    if (finialMat != null) cmr.sharedMaterial = finialMat;
                    cmr.shadowCastingMode = ShadowCastingMode.Off;
                    _finaleCleanHandle = cyl;
                }
                else
                {
                    _finaleCleanHandle = hTf.gameObject;
                    _finaleCleanHandle.SetActive(true);
                }
            }
        }

        private void RegisterScaledLight(Light lt, float rangeAtDiorama, float intensityAtDiorama)
        {
            if (stageController == null || lt == null) return;
            foreach (var e in stageController.scaledLights)
            {
                if (e != null && e.light == lt)
                {
                    e.rangeAtDiorama = rangeAtDiorama;
                    e.intensityAtDiorama = intensityAtDiorama;
                    return;
                }
            }
            stageController.scaledLights.Add(new ScaledLightEntry
            {
                light = lt,
                rangeAtDiorama = rangeAtDiorama,
                intensityAtDiorama = intensityAtDiorama
            });
        }

        private void SetScaledLightParams(Light lt, Color col, float rangeDiorama, float intensityDiorama)
        {
            if (stageController == null || lt == null) return;
            lt.color = col;
            foreach (var e in stageController.scaledLights)
            {
                if (e != null && e.light == lt)
                {
                    e.rangeAtDiorama = rangeDiorama;
                    e.intensityAtDiorama = intensityDiorama;
                    break;
                }
            }
        }

        private void EnsureBlinkSphere()
        {
            if (mainCameraTransform == null) return;
            var existing = mainCameraTransform.Find("Theatre_BlinkVeil");
            if (existing != null)
            {
                _blinkSphere = existing.gameObject;
                var mr0 = _blinkSphere.GetComponent<MeshRenderer>();
                if (mr0 != null) _blinkMat = mr0.sharedMaterial;
                return;
            }

            _blinkSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _blinkSphere.name = "Theatre_BlinkVeil";
            _blinkSphere.transform.SetParent(mainCameraTransform, false);
            _blinkSphere.transform.localPosition = Vector3.zero;
            _blinkSphere.transform.localScale = Vector3.one * 0.24f;
            var col = _blinkSphere.GetComponent<Collider>();
            if (col != null) DestroyImmediateOrRuntime(col);

            var mf = _blinkSphere.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Mesh m = Instantiate(mf.sharedMesh);
                int[] tris = m.triangles;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int tmp = tris[i + 1];
                    tris[i + 1] = tris[i + 2];
                    tris[i + 2] = tmp;
                }
                m.triangles = tris;
                m.RecalculateNormals();
                mf.sharedMesh = m;
            }

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            _blinkMat = new Material(unlit);
            _blinkMat.SetFloat("_Surface", 1f);
            _blinkMat.SetFloat("_Blend", 0f);
            _blinkMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _blinkMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _blinkMat.SetFloat("_ZWrite", 0f);
            _blinkMat.SetFloat("_Cull", 0f);
            _blinkMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _blinkMat.renderQueue = 4000;
            _blinkMat.SetColor("_BaseColor", new Color(0.01f, 0.012f, 0.02f, 0f));

            var mr = _blinkSphere.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _blinkMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
        }

        public void SetBlinkVeilAlpha(float alpha)
        {
            EnsureBlinkSphere();
            if (_blinkSphere == null || _blinkMat == null) return;
            var mr = _blinkSphere.GetComponent<MeshRenderer>();
            float a = Mathf.Clamp01(alpha);
            if (a <= 0.005f)
            {
                if (mr != null) mr.enabled = false;
            }
            else
            {
                if (mr != null) mr.enabled = true;
                _blinkMat.SetColor("_BaseColor", new Color(0.01f, 0.014f, 0.024f, a));
            }
        }

        public void FadeBlinkAndExecute(float fadeOutSec, float fadeInSec, Action onDark)
        {
            if (!Application.isPlaying)
            {
                onDark?.Invoke();
                SetBlinkVeilAlpha(0f);
                return;
            }
            if (_blinkRoutine != null) StopCoroutine(_blinkRoutine);
            _blinkRoutine = StartCoroutine(BlinkCoroutine(fadeOutSec, fadeInSec, onDark));
        }

        private IEnumerator BlinkCoroutine(float fadeOutSec, float fadeInSec, Action onDark)
        {
            float t = 0f;
            while (t < fadeOutSec)
            {
                t += Time.deltaTime;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, fadeOutSec)));
                SetBlinkVeilAlpha(a);
                yield return null;
            }
            SetBlinkVeilAlpha(1f);
            onDark?.Invoke();
            yield return null;

            t = 0f;
            while (t < fadeInSec)
            {
                t += Time.deltaTime;
                float a = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(t / Mathf.Max(0.05f, fadeInSec)));
                SetBlinkVeilAlpha(a);
                yield return null;
            }
            SetBlinkVeilAlpha(0f);
            _blinkRoutine = null;
        }

        private void EnsureProceduralTexturesAndMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return;

            if (_rainParticleMat == null)
            {
                Texture2D rainTex = BuildStreakTexture(10, 128, new Color(0.76f, 0.86f, 0.98f, 0.34f));
                _rainParticleMat = new Material(unlit);
                _rainParticleMat.SetTexture("_BaseMap", rainTex);
                _rainParticleMat.SetColor("_BaseColor", new Color(0.74f, 0.84f, 0.96f, 0.40f));
                if (_rainParticleMat.HasProperty("_UnlitColorMap")) _rainParticleMat.SetTexture("_UnlitColorMap", rainTex);
                if (_rainParticleMat.HasProperty("_UnlitColor")) _rainParticleMat.SetColor("_UnlitColor", new Color(0.74f, 0.84f, 0.96f, 0.40f));
                MakeTransparentUnlit(_rainParticleMat);
            }

            if (_plazaRainMat == null)
            {
                Texture2D pRainTex = BuildStreakTexture(10, 128, new Color(0.84f, 0.93f, 1.0f, 0.42f));
                _plazaRainMat = new Material(unlit);
                _plazaRainMat.SetTexture("_BaseMap", pRainTex);
                _plazaRainMat.SetColor("_BaseColor", new Color(0.84f, 0.93f, 1.0f, 0.46f));
                if (_plazaRainMat.HasProperty("_UnlitColorMap")) _plazaRainMat.SetTexture("_UnlitColorMap", pRainTex);
                if (_plazaRainMat.HasProperty("_UnlitColor")) _plazaRainMat.SetColor("_UnlitColor", new Color(0.84f, 0.93f, 1.0f, 0.46f));
                MakeTransparentUnlit(_plazaRainMat);
                _plazaRainMat.renderQueue = (int)RenderQueue.Transparent + 5;
            }

            if (_frozenParticleMat == null)
            {
                Texture2D dropTex = BuildSoftDotTexture(64, new Color(0.86f, 0.95f, 1.0f, 0.72f));
                _frozenParticleMat = new Material(unlit);
                _frozenParticleMat.SetTexture("_BaseMap", dropTex);
                _frozenParticleMat.SetColor("_BaseColor", new Color(0.86f, 0.95f, 1.0f, 0.72f));
                if (_frozenParticleMat.HasProperty("_UnlitColorMap")) _frozenParticleMat.SetTexture("_UnlitColorMap", dropTex);
                if (_frozenParticleMat.HasProperty("_UnlitColor")) _frozenParticleMat.SetColor("_UnlitColor", new Color(0.86f, 0.95f, 1.0f, 0.72f));
                MakeTransparentUnlit(_frozenParticleMat);
            }

            if (_dryCircleMat == null)
            {
                Texture2D dryTex = BuildFeatheredPaperCircleTexture(256);
                Shader dryShader = Shader.Find("WeatherTown/DryCircleGlow");
                if (dryShader != null)
                {
                    _dryCircleMat = dryCircleGlowMatTemplate != null ? new Material(dryCircleGlowMatTemplate) : new Material(dryShader);
                    _dryCircleMat.SetTexture("_BaseMap", dryTex);
                    _dryCircleMat.SetColor("_DryColor", new Color(0.68f, 0.56f, 0.42f, 0.46f));
                    _dryCircleMat.SetColor("_RimColor", new Color(0.96f, 0.84f, 0.62f, 1.0f));
                    _dryCircleMat.SetFloat("_Alpha", 0f);
                    _dryCircleMat.SetFloat("_RimIntensity", 1.25f);
                }
                else
                {
                    _dryCircleMat = new Material(unlit);
                    _dryCircleMat.SetTexture("_BaseMap", dryTex);
                    _dryCircleMat.SetColor("_BaseColor", new Color(1.0f, 0.86f, 0.56f, 0f));
                    MakeTransparentUnlit(_dryCircleMat);
                }
            }

            if (_noteMat == null)
            {
                Texture2D noteTex = BuildSunNoteTexture(256, 192);
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? unlit;
                _noteMat = new Material(lit);
                _noteMat.SetTexture("_BaseMap", noteTex);
                _noteMat.SetColor("_BaseColor", Color.white);
                _noteMat.SetFloat("_Smoothness", 0.08f);
                _noteMat.SetFloat("_Cull", 0f);
                _noteMat.EnableKeyword("_EMISSION");
                _noteMat.SetTexture("_EmissionMap", noteTex);
                _noteMat.SetColor("_EmissionColor", new Color(0.55f, 0.44f, 0.24f));
            }
        }

        private static void MakeTransparentUnlit(Material m)
        {
            if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
            if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", 0f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        private void EnsureProceduralProps()
        {
            if (stageRoot == null) return;
            Transform propsRoot = stageRoot.Find("Story_Procedural_Props");
            if (propsRoot == null)
            {
                var go = new GameObject("Story_Procedural_Props");
                go.transform.SetParent(stageRoot, false);
                propsRoot = go.transform;
            }

            // 1. A01 Sunny Slip Note
            Transform oldNote = propsRoot.Find("A01_SunNoteSlip");
            if (oldNote != null)
            {
                a01NoteSlip = oldNote;
            }
            else
            {
                var noteObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
                noteObj.name = "A01_SunNoteSlip";
                noteObj.transform.SetParent(propsRoot, false);
                noteObj.transform.localPosition = _noteAnchorLocal;
                noteObj.transform.localRotation = Quaternion.Euler(48f, 160f, -8f);
                noteObj.transform.localScale = new Vector3(0.46f, 0.34f, 1f);
                var col = noteObj.GetComponent<Collider>();
                if (col != null) DestroyImmediateOrRuntime(col);
                var mr = noteObj.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _noteMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                a01NoteSlip = noteObj.transform;
            }

            // 2. C01 Curled Paper Pages (6 enlarged parchment sheets across C01 balcony workbench + front cobble steps)
            Transform oldC01 = propsRoot.Find("C01_CurledPaperPages");
            if (oldC01 != null)
            {
                c01CurledPagesRoot = oldC01;
                _curledPageMeshes.Clear();
                foreach (var mr in oldC01.GetComponentsInChildren<MeshRenderer>(true)) _curledPageMeshes.Add(mr);
            }
            else
            {
                var c01Go = new GameObject("C01_CurledPaperPages");
                c01Go.transform.SetParent(propsRoot, false);
                c01Go.transform.localPosition = Vector3.zero;
                c01Go.transform.localRotation = Quaternion.identity;
                c01CurledPagesRoot = c01Go.transform;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                Material pageMat = new Material(lit);
                pageMat.SetColor("_BaseColor", new Color(0.76f, 0.68f, 0.54f));
                pageMat.SetFloat("_Smoothness", 0.04f);
                pageMat.SetFloat("_Cull", 0f);
                pageMat.DisableKeyword("_EMISSION");
                pageMat.SetColor("_EmissionColor", Color.black);

                _curledPageMeshes.Clear();
                for (int i = 0; i < 6; i++)
                {
                    var pg = new GameObject($"CurledPage_{i}");
                    pg.transform.SetParent(c01Go.transform, false);
                    bool upper = i < 3;
                    int k = upper ? i - 1 : (i - 4);
                    pg.transform.localPosition = upper
                        ? new Vector3(6.05f + k * 0.34f, 3.268f, -6.42f)
                        : new Vector3(0.30f + k * 0.42f, 0.048f, -6.95f);
                    pg.transform.localRotation = upper
                        ? Quaternion.Euler(84f, 165f + k * 14f, k * 6f)
                        : Quaternion.Euler(88f, 170f + k * 18f, k * 6f);
                    var mf = pg.AddComponent<MeshFilter>();
                    mf.sharedMesh = BuildSegmentedSheetMesh(0.24f, 0.32f, 8);
                    var mr = pg.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = pageMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.enabled = false;
                    _curledPageMeshes.Add(mr);
                }
            }

            // 2b. Act 3 Chalky Bleached Street Overlay (feathered off-white sun-glare wash active strictly during Act 3)
            Transform oldBleach = propsRoot.Find("Act3_BleachedStreetOverlay");
            if (oldBleach != null)
            {
                _act3BleachOverlay = oldBleach.GetComponent<MeshRenderer>();
            }
            else
            {
                var bleachGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                bleachGo.name = "Act3_BleachedStreetOverlay";
                bleachGo.transform.SetParent(propsRoot, false);
                bleachGo.transform.localPosition = new Vector3(2.4f, 0.038f, -5.6f);
                bleachGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                bleachGo.transform.localScale = new Vector3(10.5f, 6.5f, 1f);
                if (bleachGo.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(bleachGo.GetComponent<Collider>());
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                var bleachMat = new Material(unlit);
                bleachMat.SetTexture("_BaseMap", BuildSoftDotTexture(128, new Color(0.90f, 0.91f, 0.88f, 0.64f)));
                bleachMat.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.92f, 0.72f));
                MakeTransparentUnlit(bleachMat);
                bleachMat.renderQueue = (int)RenderQueue.Transparent + 2;
                _act3BleachOverlay = bleachGo.GetComponent<MeshRenderer>();
                _act3BleachOverlay.sharedMaterial = bleachMat;
                _act3BleachOverlay.shadowCastingMode = ShadowCastingMode.Off;
                _act3BleachOverlay.receiveShadows = false;
                _act3BleachOverlay.enabled = false;
            }

            // 3. D01 Clock Dial & Mechanical Clockwork Hands (hour + minute + vermilion-brass 2Hz ticking second hand)
            Transform oldClock = propsRoot.Find("D01_ClockHands");
            if (oldClock != null && (oldClock.Find("SecondHand") == null || oldClock.Find("ClockDialFace") == null))
            {
                DestroyImmediateOrRuntime(oldClock.gameObject);
                oldClock = null;
            }
            if (oldClock != null)
            {
                clockHandsRoot = oldClock;
                _clockHourHand = oldClock.Find("HourHand");
                _clockMinuteHand = oldClock.Find("MinuteHand");
                _clockSecondHand = oldClock.Find("SecondHand");
                var ghostTf = oldClock.Find("ClockGhostHands");
                _clockGhostHands = ghostTf != null ? ghostTf.gameObject : null;
            }
            else
            {
                var clockGo = new GameObject("D01_ClockHands");
                clockGo.transform.SetParent(propsRoot, false);
                clockGo.transform.localPosition = new Vector3(0.0924f, 6.650f, 7.772f);
                clockGo.transform.localRotation = Quaternion.Euler(0f, -4f, 0f);
                clockHandsRoot = clockGo.transform;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                Material dialMat = new Material(lit);
                dialMat.SetColor("_BaseColor", new Color(0.95f, 0.89f, 0.74f));
                dialMat.SetFloat("_Metallic", 0.0f);
                dialMat.SetFloat("_Smoothness", 0.18f);
                dialMat.EnableKeyword("_EMISSION");
                dialMat.SetColor("_EmissionColor", new Color(0.46f, 0.34f, 0.17f));

                Material ironMat = new Material(lit);
                ironMat.SetColor("_BaseColor", new Color(0.11f, 0.09f, 0.08f));
                ironMat.SetFloat("_Metallic", 0.72f);
                ironMat.SetFloat("_Smoothness", 0.42f);

                Material brassMat = new Material(lit);
                brassMat.SetColor("_BaseColor", new Color(0.88f, 0.70f, 0.30f));
                brassMat.SetFloat("_Metallic", 0.85f);
                brassMat.SetFloat("_Smoothness", 0.62f);
                brassMat.EnableKeyword("_EMISSION");
                brassMat.SetColor("_EmissionColor", new Color(0.24f, 0.17f, 0.05f));

                Material secondMat = new Material(lit);
                secondMat.SetColor("_BaseColor", new Color(0.82f, 0.24f, 0.13f));
                secondMat.SetFloat("_Metallic", 0.48f);
                secondMat.SetFloat("_Smoothness", 0.50f);
                secondMat.EnableKeyword("_EMISSION");
                secondMat.SetColor("_EmissionColor", new Color(0.26f, 0.07f, 0.02f));

                var dial = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                dial.name = "ClockDialFace";
                dial.transform.SetParent(clockGo.transform, false);
                dial.transform.localPosition = new Vector3(0f, 0f, 0.012f);
                dial.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                dial.transform.localScale = new Vector3(0.945f, 0.010f, 0.945f);
                if (dial.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(dial.GetComponent<Collider>());
                var dialMr = dial.GetComponent<MeshRenderer>();
                dialMr.sharedMaterial = dialMat;
                dialMr.shadowCastingMode = ShadowCastingMode.Off;
                dialMr.receiveShadows = true;

                for (int ti = 0; ti < 12; ti++)
                {
                    float angDeg = ti * 30f;
                    float rad = angDeg * Mathf.Deg2Rad;
                    bool major = (ti % 3 == 0);
                    var tick = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    tick.name = $"ClockTick_{ti:00}";
                    tick.transform.SetParent(clockGo.transform, false);
                    float r = major ? 0.382f : 0.394f;
                    tick.transform.localPosition = new Vector3(Mathf.Sin(rad) * r, Mathf.Cos(rad) * r, -0.002f);
                    tick.transform.localRotation = Quaternion.Euler(0f, 0f, -angDeg);
                    tick.transform.localScale = major ? new Vector3(0.036f, 0.092f, 0.012f) : new Vector3(0.022f, 0.060f, 0.010f);
                    if (tick.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(tick.GetComponent<Collider>());
                    var tmr = tick.GetComponent<MeshRenderer>();
                    tmr.sharedMaterial = ironMat;
                    tmr.shadowCastingMode = ShadowCastingMode.Off;
                }

                var hParent = new GameObject("HourHand");
                hParent.transform.SetParent(clockGo.transform, false);
                var hBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hBar.transform.SetParent(hParent.transform, false);
                hBar.transform.localPosition = new Vector3(0f, 0.105f, -0.014f);
                hBar.transform.localScale = new Vector3(0.056f, 0.245f, 0.016f);
                if (hBar.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(hBar.GetComponent<Collider>());
                hBar.GetComponent<MeshRenderer>().sharedMaterial = ironMat;
                hBar.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var hTail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hTail.transform.SetParent(hParent.transform, false);
                hTail.transform.localPosition = new Vector3(0f, -0.042f, -0.014f);
                hTail.transform.localScale = new Vector3(0.038f, 0.072f, 0.014f);
                if (hTail.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(hTail.GetComponent<Collider>());
                hTail.GetComponent<MeshRenderer>().sharedMaterial = ironMat;
                hTail.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                _clockHourHand = hParent.transform;

                var mParent = new GameObject("MinuteHand");
                mParent.transform.SetParent(clockGo.transform, false);
                var mBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mBar.transform.SetParent(mParent.transform, false);
                mBar.transform.localPosition = new Vector3(0f, 0.155f, -0.026f);
                mBar.transform.localScale = new Vector3(0.038f, 0.365f, 0.014f);
                if (mBar.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(mBar.GetComponent<Collider>());
                mBar.GetComponent<MeshRenderer>().sharedMaterial = ironMat;
                mBar.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var mTail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mTail.transform.SetParent(mParent.transform, false);
                mTail.transform.localPosition = new Vector3(0f, -0.052f, -0.026f);
                mTail.transform.localScale = new Vector3(0.028f, 0.082f, 0.012f);
                if (mTail.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(mTail.GetComponent<Collider>());
                mTail.GetComponent<MeshRenderer>().sharedMaterial = ironMat;
                mTail.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                _clockMinuteHand = mParent.transform;

                var sParent = new GameObject("SecondHand");
                sParent.transform.SetParent(clockGo.transform, false);
                var sBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                sBar.transform.SetParent(sParent.transform, false);
                sBar.transform.localPosition = new Vector3(0f, 0.165f, -0.038f);
                sBar.transform.localScale = new Vector3(0.020f, 0.395f, 0.010f);
                if (sBar.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(sBar.GetComponent<Collider>());
                sBar.GetComponent<MeshRenderer>().sharedMaterial = secondMat;
                sBar.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var sCounter = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                sCounter.transform.SetParent(sParent.transform, false);
                sCounter.transform.localPosition = new Vector3(0f, -0.095f, -0.038f);
                sCounter.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                sCounter.transform.localScale = new Vector3(0.056f, 0.010f, 0.056f);
                if (sCounter.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(sCounter.GetComponent<Collider>());
                sCounter.GetComponent<MeshRenderer>().sharedMaterial = secondMat;
                sCounter.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                _clockSecondHand = sParent.transform;

                var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                hub.name = "ClockCenterHub";
                hub.transform.SetParent(clockGo.transform, false);
                hub.transform.localPosition = new Vector3(0f, 0f, -0.046f);
                hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                hub.transform.localScale = new Vector3(0.090f, 0.022f, 0.090f);
                if (hub.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(hub.GetComponent<Collider>());
                var hubMr = hub.GetComponent<MeshRenderer>();
                hubMr.sharedMaterial = brassMat;
                hubMr.shadowCastingMode = ShadowCastingMode.Off;

                _clockGhostHands = new GameObject("ClockGhostHands");
                _clockGhostHands.transform.SetParent(clockGo.transform, false);
                Shader unlitGhost = Shader.Find("Universal Render Pipeline/Unlit");
                var inkGhostMat = new Material(unlitGhost);
                inkGhostMat.SetColor("_BaseColor", new Color(0.14f, 0.12f, 0.16f, 0.62f));
                MakeTransparentUnlit(inkGhostMat);
                var goldGhostMat = new Material(unlitGhost);
                goldGhostMat.SetColor("_BaseColor", new Color(0.95f, 0.78f, 0.36f, 0.55f));
                MakeTransparentUnlit(goldGhostMat);

                float[] ghostAngles = { 28f, 68f, 114f, 162f, -44f };
                for (int gi = 0; gi < ghostAngles.Length; gi++)
                {
                    var gPivot = new GameObject($"GhostHand_{gi}");
                    gPivot.transform.SetParent(_clockGhostHands.transform, false);
                    gPivot.transform.localRotation = Quaternion.Euler(0f, 0f, ghostAngles[gi]);
                    var gBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    gBar.transform.SetParent(gPivot.transform, false);
                    gBar.transform.localPosition = new Vector3(0f, 0.24f, -0.052f - gi * 0.002f);
                    gBar.transform.localScale = new Vector3(0.068f, 0.48f, 0.014f);
                    if (gBar.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(gBar.GetComponent<Collider>());
                    var gmr = gBar.GetComponent<MeshRenderer>();
                    gmr.sharedMaterial = (gi % 2 == 0) ? inkGhostMat : goldGhostMat;
                    gmr.shadowCastingMode = ShadowCastingMode.Off;
                }
                for (int ri = 0; ri < 20; ri++)
                {
                    float a = ri * (Mathf.PI * 2f / 20f);
                    var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    seg.name = $"SpinRingSeg_{ri}";
                    seg.transform.SetParent(_clockGhostHands.transform, false);
                    seg.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.42f, Mathf.Sin(a) * 0.42f, -0.056f);
                    seg.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 90f);
                    seg.transform.localScale = new Vector3(0.115f, 0.028f, 0.012f);
                    if (seg.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(seg.GetComponent<Collider>());
                    var smr = seg.GetComponent<MeshRenderer>();
                    smr.sharedMaterial = goldGhostMat;
                    smr.shadowCastingMode = ShadowCastingMode.Off;
                }
                _clockGhostHands.SetActive(false);
            }

            // 3b. Act 3 Giant Sunlit Curled Scroll across C01 eave/balcony
            Transform oldScroll = propsRoot.Find("Act3_GiantCurledScroll");
            if (oldScroll != null)
            {
                _act3GiantScroll = oldScroll.gameObject;
            }
            else
            {
                var scrollGo = new GameObject("Act3_GiantCurledScroll");
                scrollGo.transform.SetParent(propsRoot, false);
                scrollGo.transform.localPosition = new Vector3(5.45f, 2.55f, -7.85f);
                scrollGo.transform.localRotation = Quaternion.Euler(28f, 162f, -8f);
                var mf = scrollGo.AddComponent<MeshFilter>();
                Mesh scrollMesh = BuildSegmentedSheetMesh(1.45f, 1.15f, 12);
                var sVerts = scrollMesh.vertices;
                for (int vi = 0; vi < sVerts.Length; vi++)
                {
                    float t = Mathf.Clamp01((sVerts[vi].y + 0.575f) / 1.15f);
                    sVerts[vi].z = -0.52f * t * t;
                }
                scrollMesh.vertices = sVerts;
                scrollMesh.RecalculateNormals();
                mf.sharedMesh = scrollMesh;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                var scrollMat = new Material(lit);
                scrollMat.SetColor("_BaseColor", new Color(1.0f, 0.97f, 0.91f));
                scrollMat.SetFloat("_Smoothness", 0.08f);
                scrollMat.SetFloat("_Cull", 0f);
                scrollMat.EnableKeyword("_EMISSION");
                scrollMat.SetColor("_EmissionColor", new Color(0.36f, 0.32f, 0.24f));
                var smr = scrollGo.AddComponent<MeshRenderer>();
                smr.sharedMaterial = scrollMat;
                smr.shadowCastingMode = ShadowCastingMode.Off;
                _act3GiantScroll = scrollGo;
                _act3GiantScroll.SetActive(false);
            }

            // 3c. Act 5 Genuine Folded Narrow Yellow Oil-Paper Umbrella leaning beside Xiaoman
            // 3c. Act 5 Closed Folded Yellow Oiled-Paper Umbrella resting diagonally inside left half of Dry 1m2 circle (unmistakable side silhouette)
            Transform oldFolded = propsRoot.Find("Act5_FoldedYellowUmbrella");
            if (oldFolded != null && oldFolded.Find("FoldedTieBand") == null)
            {
                DestroyImmediateOrRuntime(oldFolded.gameObject);
                oldFolded = null;
            }
            if (oldFolded != null)
            {
                _act5FoldedUmbrella = oldFolded.gameObject;
            }
            else
            {
                var fuRoot = new GameObject("Act5_FoldedYellowUmbrella");
                fuRoot.transform.SetParent(propsRoot, false);
                fuRoot.transform.localPosition = new Vector3(-2.26f, 0.11f, -8.42f);
                fuRoot.transform.localRotation = Quaternion.Euler(87f, 128f, 0f);

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                var clothMat = new Material(lit);
                clothMat.SetColor("_BaseColor", new Color(0.84f, 0.61f, 0.22f));
                clothMat.SetFloat("_Smoothness", 0.14f);
                clothMat.SetFloat("_Cull", 0f);
                clothMat.EnableKeyword("_EMISSION");
                clothMat.SetColor("_EmissionColor", new Color(0.22f, 0.15f, 0.05f));

                var woodMat = new Material(lit);
                woodMat.SetColor("_BaseColor", new Color(0.14f, 0.085f, 0.048f));
                woodMat.SetFloat("_Smoothness", 0.16f);

                var tieMat = new Material(lit);
                tieMat.SetColor("_BaseColor", new Color(0.56f, 0.16f, 0.11f));
                tieMat.SetFloat("_Smoothness", 0.10f);

                // Pointed ferrule at local Y=0, folded fluted canopy Y=0.08..0.80, bare shaft Y=0.80..1.16, J-hook Y=1.16..1.22
                var coneGo = new GameObject("FoldedCanopyCone");
                coneGo.transform.SetParent(fuRoot.transform, false);
                coneGo.transform.localPosition = new Vector3(0f, 0.80f, 0f);
                var cmf = coneGo.AddComponent<MeshFilter>();
                cmf.sharedMesh = BuildInvertedConeMesh(0.068f, 0.015f, 0.72f, 16);
                var cmr = coneGo.AddComponent<MeshRenderer>();
                cmr.sharedMaterial = clothMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;

                for (int ri = 0; ri < 8; ri++)
                {
                    var ribPivot = new GameObject($"FoldedRibPivot_{ri}");
                    ribPivot.transform.SetParent(fuRoot.transform, false);
                    ribPivot.transform.localPosition = new Vector3(0f, 0.44f, 0f);
                    ribPivot.transform.localRotation = Quaternion.Euler(0f, ri * 45f, 0f);

                    var rib = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    rib.name = $"FoldedRib_{ri}";
                    rib.transform.SetParent(ribPivot.transform, false);
                    rib.transform.localPosition = new Vector3(0.042f, 0f, 0f);
                    rib.transform.localRotation = Quaternion.Euler(0f, 0f, -4.2f);
                    rib.transform.localScale = new Vector3(0.008f, 0.71f, 0.010f);
                    if (rib.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(rib.GetComponent<Collider>());
                    var rbm = rib.GetComponent<MeshRenderer>();
                    rbm.sharedMaterial = woodMat;
                    rbm.shadowCastingMode = ShadowCastingMode.Off;
                }

                var tie = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tie.name = "FoldedTieBand";
                tie.transform.SetParent(fuRoot.transform, false);
                tie.transform.localPosition = new Vector3(0f, 0.50f, 0f);
                tie.transform.localScale = new Vector3(0.098f, 0.022f, 0.098f);
                if (tie.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(tie.GetComponent<Collider>());
                var tiemr = tie.GetComponent<MeshRenderer>();
                tiemr.sharedMaterial = tieMat;
                tiemr.shadowCastingMode = ShadowCastingMode.Off;

                var rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rod.name = "FoldedHandleRod";
                rod.transform.SetParent(fuRoot.transform, false);
                rod.transform.localPosition = new Vector3(0f, 0.58f, 0f);
                rod.transform.localScale = new Vector3(0.020f, 0.58f, 0.020f);
                if (rod.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(rod.GetComponent<Collider>());
                var rmr = rod.GetComponent<MeshRenderer>();
                rmr.sharedMaterial = woodMat;
                rmr.shadowCastingMode = ShadowCastingMode.Off;

                var jNeck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                jNeck.name = "FoldedHandleNeck";
                jNeck.transform.SetParent(fuRoot.transform, false);
                jNeck.transform.localPosition = new Vector3(0.022f, 1.182f, 0f);
                jNeck.transform.localRotation = Quaternion.Euler(0f, 0f, -45f);
                jNeck.transform.localScale = new Vector3(0.021f, 0.038f, 0.021f);
                if (jNeck.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(jNeck.GetComponent<Collider>());
                jNeck.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
                jNeck.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

                var jCrook = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                jCrook.name = "FoldedHandleCrook";
                jCrook.transform.SetParent(fuRoot.transform, false);
                jCrook.transform.localPosition = new Vector3(0.052f, 1.198f, 0f);
                jCrook.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                jCrook.transform.localScale = new Vector3(0.021f, 0.024f, 0.021f);
                if (jCrook.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(jCrook.GetComponent<Collider>());
                jCrook.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
                jCrook.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

                var tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tip.name = "FoldedGripTip";
                tip.transform.SetParent(fuRoot.transform, false);
                tip.transform.localPosition = new Vector3(0.075f, 1.170f, 0f);
                tip.transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
                tip.transform.localScale = new Vector3(0.020f, 0.032f, 0.020f);
                if (tip.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(tip.GetComponent<Collider>());
                var tmr = tip.GetComponent<MeshRenderer>();
                tmr.sharedMaterial = woodMat;
                tmr.shadowCastingMode = ShadowCastingMode.Off;

                _act5FoldedUmbrella = fuRoot;
                _act5FoldedUmbrella.SetActive(false);
            }

            // 3d. Act 5 Outer Wet Rain Splashes + Slanted Outer Falling Rain Streaks strictly outside dry circle (+20% density)
            Transform oldSplashes = propsRoot.Find("Act5_OuterRainSplashes");
            if (oldSplashes != null && oldSplashes.Find("OuterRainStreak_85") == null)
            {
                DestroyImmediateOrRuntime(oldSplashes.gameObject);
                oldSplashes = null;
            }
            if (oldSplashes != null)
            {
                _act5RainSplashes = oldSplashes.gameObject;
            }
            else
            {
                var spRoot = new GameObject("Act5_OuterRainSplashes");
                spRoot.transform.SetParent(propsRoot, false);
                Shader unlitSp = Shader.Find("Universal Render Pipeline/Unlit");
                var spMat = new Material(unlitSp);
                spMat.SetTexture("_BaseMap", BuildSplashRingTexture(64, new Color(0.76f, 0.89f, 1.0f, 0.28f)));
                spMat.SetColor("_BaseColor", Color.white);
                MakeTransparentUnlit(spMat);
                spMat.renderQueue = (int)RenderQueue.Transparent + 2;

                var streakMat = new Material(unlitSp);
                streakMat.SetTexture("_BaseMap", BuildStreakTexture(16, 64, new Color(0.84f, 0.93f, 1.0f, 0.58f)));
                streakMat.SetColor("_BaseColor", Color.white);
                streakMat.SetFloat("_Cull", 0f);
                MakeTransparentUnlit(streakMat);
                streakMat.renderQueue = (int)RenderQueue.Transparent + 3;

                var spRng = new System.Random(508);
                for (int si = 0; si < 34; si++)
                {
                    double ang = si * (Math.PI * 2.0 / 34.0) + spRng.NextDouble() * 0.25;
                    float rDist = 1.72f + (float)spRng.NextDouble() * 1.88f;
                    float sx = DryCircleCenterLocal.x + Mathf.Cos((float)ang) * rDist;
                    float sz = DryCircleCenterLocal.z + Mathf.Sin((float)ang) * rDist;
                    float qScale = 0.07f + (float)spRng.NextDouble() * 0.08f;

                    var sq = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    sq.name = $"RainSplash_{si:00}";
                    sq.transform.SetParent(spRoot.transform, false);
                    sq.transform.localPosition = new Vector3(sx, 0.037f, sz);
                    sq.transform.localRotation = Quaternion.Euler(90f, (float)(ang * Mathf.Rad2Deg), 0f);
                    sq.transform.localScale = new Vector3(qScale * 1.15f, qScale * 0.85f, 1f);
                    if (sq.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(sq.GetComponent<Collider>());
                    var smr = sq.GetComponent<MeshRenderer>();
                    smr.sharedMaterial = spMat;
                    smr.shadowCastingMode = ShadowCastingMode.Off;
                    smr.receiveShadows = false;
                }

                var stRng = new System.Random(519);
                for (int ri = 0; ri < 86; ri++)
                {
                    double ang = ri * (Math.PI * 2.0 / 86.0) + stRng.NextDouble() * 0.14;
                    float rDist = 1.72f + (float)stRng.NextDouble() * 1.15f;
                    float sx = DryCircleCenterLocal.x + Mathf.Cos((float)ang) * rDist;
                    float sz = DryCircleCenterLocal.z + Mathf.Sin((float)ang) * rDist;
                    float sy = 0.16f + (float)stRng.NextDouble() * 1.24f;
                    float sw = 0.020f + (float)stRng.NextDouble() * 0.011f;
                    float sh = 0.36f + (float)stRng.NextDouble() * 0.28f;

                    var stPivot = new GameObject($"OuterRainStreak_{ri:00}");
                    stPivot.transform.SetParent(spRoot.transform, false);
                    stPivot.transform.localPosition = new Vector3(sx, sy, sz);
                    stPivot.transform.localRotation = Quaternion.Euler(11f, -20f, 12f);

                    for (int ci = 0; ci < 2; ci++)
                    {
                        var rq = GameObject.CreatePrimitive(PrimitiveType.Quad);
                        rq.name = $"Blade_{ci}";
                        rq.transform.SetParent(stPivot.transform, false);
                        rq.transform.localRotation = Quaternion.Euler(0f, ci * 90f, 0f);
                        rq.transform.localScale = new Vector3(sw, sh, 1f);
                        if (rq.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(rq.GetComponent<Collider>());
                        var rm = rq.GetComponent<MeshRenderer>();
                        rm.sharedMaterial = streakMat;
                        rm.shadowCastingMode = ShadowCastingMode.Off;
                        rm.receiveShadows = false;
                    }
                }
                _act5RainSplashes = spRoot;
                _act5RainSplashes.SetActive(false);
            }

            // 4. BR1 Bridge 4 Warm Step-Lit Lanterns (set neatly at posts/balustrade edges + warm character separation rim light)
            Transform oldLamps = propsRoot.Find("BR1_BridgeWarmLamps");
            if (oldLamps != null)
            {
                _bridgeLampBulbs.Clear();
                _bridgeLampMats.Clear();
                foreach (var mr in oldLamps.GetComponentsInChildren<MeshRenderer>(true))
                {
                    _bridgeLampBulbs.Add(mr);
                    _bridgeLampMats.Add(mr.sharedMaterial);
                }
                foreach (var lt in oldLamps.GetComponentsInChildren<Light>(true))
                {
                    if (lt.name == "BridgeSharedWarmLight") _bridgeSharedLight = lt;
                    else if (lt.name == "BridgeHeroRimLight") _bridgeHeroRimLight = lt;
                }
            }
            else
            {
                var lampsRoot = new GameObject("BR1_BridgeWarmLamps");
                lampsRoot.transform.SetParent(propsRoot, false);
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                _bridgeLampBulbs.Clear();
                _bridgeLampMats.Clear();

                for (int i = 0; i < _bridgeLampPositions.Length; i++)
                {
                    var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    bulb.name = $"BridgeLantern_{i}";
                    bulb.transform.SetParent(lampsRoot.transform, false);
                    bulb.transform.localPosition = _bridgeLampPositions[i];
                    bulb.transform.localScale = new Vector3(0.068f, 0.088f, 0.068f);
                    if (bulb.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(bulb.GetComponent<Collider>());

                    var mat = new Material(lit);
                    mat.SetColor("_BaseColor", new Color(0.28f, 0.20f, 0.12f));
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                    var mr = bulb.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    _bridgeLampBulbs.Add(mr);
                    _bridgeLampMats.Add(mat);
                }

                var bLightGo = new GameObject("BridgeSharedWarmLight");
                bLightGo.transform.SetParent(lampsRoot.transform, false);
                bLightGo.transform.localPosition = new Vector3(5.62f, 3.55f, 1.38f);
                _bridgeSharedLight = bLightGo.AddComponent<Light>();
                _bridgeSharedLight.type = LightType.Point;
                _bridgeSharedLight.color = new Color(1.0f, 0.56f, 0.20f);
                _bridgeSharedLight.shadows = LightShadows.None;
                RegisterScaledLight(_bridgeSharedLight, 1.25f, 0.0f);

                var rLightGo = new GameObject("BridgeHeroRimLight");
                rLightGo.transform.SetParent(lampsRoot.transform, false);
                rLightGo.transform.localPosition = new Vector3(5.60f, 3.75f, 2.32f);
                _bridgeHeroRimLight = rLightGo.AddComponent<Light>();
                _bridgeHeroRimLight.type = LightType.Point;
                _bridgeHeroRimLight.color = new Color(1.0f, 0.54f, 0.18f);
                _bridgeHeroRimLight.shadows = LightShadows.None;
                RegisterScaledLight(_bridgeHeroRimLight, 0.72f, 0.0f);
            }

            // 5. Open Central Square 1m2 Uniform Matte Warm-Grey Circle with Delicate Champagne Rim
            Transform oldCircle = propsRoot.Find("Plaza_DryOneSqmCircle");
            if (oldCircle != null)
            {
                plazaDryCircle = oldCircle;
                oldCircle.localPosition = new Vector3(DryCircleCenterLocal.x, 0.036f, DryCircleCenterLocal.z);
                oldCircle.localScale = new Vector3(3.15f, 3.15f, 1f);
                var mr0 = oldCircle.GetComponent<MeshRenderer>();
                if (mr0 != null) _dryCircleMat = mr0.sharedMaterial;
            }
            else
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
                disc.name = "Plaza_DryOneSqmCircle";
                disc.transform.SetParent(propsRoot, false);
                disc.transform.localPosition = new Vector3(DryCircleCenterLocal.x, 0.036f, DryCircleCenterLocal.z);
                disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                disc.transform.localScale = new Vector3(3.15f, 3.15f, 1f);
                if (disc.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(disc.GetComponent<Collider>());
                var mr = disc.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _dryCircleMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                plazaDryCircle = disc.transform;
            }

            // 6. A01 Workshop Beeswax Table Candle + Animated Flame (cleanly seated on oak craft desk top)
            Transform oldCandle = propsRoot.Find("A01_DeskCandle");
            if (oldCandle != null)
            {
                _a01DeskCandleRoot = oldCandle;
                _a01FlamePivot = oldCandle.Find("FlamePivot");
                var outerTf = _a01FlamePivot != null ? _a01FlamePivot.Find("FlameOuter") : null;
                var coreTf = _a01FlamePivot != null ? _a01FlamePivot.Find("FlameCore") : null;
                var outerMr = outerTf != null ? outerTf.GetComponent<MeshRenderer>() : null;
                var coreMr = coreTf != null ? coreTf.GetComponent<MeshRenderer>() : null;
                _a01FlameOuterMat = outerMr != null ? outerMr.sharedMaterial : null;
                _a01FlameCoreMat = coreMr != null ? coreMr.sharedMaterial : null;
            }
            else
            {
                var candleGo = new GameObject("A01_DeskCandle");
                candleGo.transform.SetParent(propsRoot, false);
                candleGo.transform.localPosition = new Vector3(-6.48f, 0.905f, -6.68f);
                _a01DeskCandleRoot = candleGo.transform;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");

                var brassMat = new Material(lit);
                brassMat.SetColor("_BaseColor", new Color(0.76f, 0.56f, 0.24f));
                brassMat.SetFloat("_Metallic", 0.82f);
                brassMat.SetFloat("_Smoothness", 0.55f);

                var waxMat = new Material(lit);
                waxMat.SetColor("_BaseColor", new Color(0.94f, 0.88f, 0.74f));
                waxMat.SetFloat("_Smoothness", 0.28f);
                waxMat.EnableKeyword("_EMISSION");
                waxMat.SetColor("_EmissionColor", new Color(0.32f, 0.16f, 0.05f));

                var wickMat = new Material(lit);
                wickMat.SetColor("_BaseColor", new Color(0.08f, 0.06f, 0.05f));

                _a01FlameOuterMat = new Material(unlit);
                _a01FlameOuterMat.SetColor("_BaseColor", new Color(2.2f, 1.08f, 0.24f, 1f));

                _a01FlameCoreMat = new Material(unlit);
                _a01FlameCoreMat.SetColor("_BaseColor", new Color(3.1f, 2.35f, 1.15f, 1f));

                var dish = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                dish.name = "CandleHolder";
                dish.transform.SetParent(candleGo.transform, false);
                dish.transform.localPosition = new Vector3(0f, 0.010f, 0f);
                dish.transform.localScale = new Vector3(0.14f, 0.010f, 0.14f);
                if (dish.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(dish.GetComponent<Collider>());
                dish.GetComponent<MeshRenderer>().sharedMaterial = brassMat;

                var wax = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wax.name = "CandleWaxBody";
                wax.transform.SetParent(candleGo.transform, false);
                wax.transform.localPosition = new Vector3(0f, 0.115f, 0f);
                wax.transform.localScale = new Vector3(0.060f, 0.105f, 0.060f);
                if (wax.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(wax.GetComponent<Collider>());
                wax.GetComponent<MeshRenderer>().sharedMaterial = waxMat;

                var wick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wick.name = "CandleWick";
                wick.transform.SetParent(candleGo.transform, false);
                wick.transform.localPosition = new Vector3(0f, 0.232f, 0f);
                wick.transform.localScale = new Vector3(0.008f, 0.016f, 0.008f);
                if (wick.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(wick.GetComponent<Collider>());
                wick.GetComponent<MeshRenderer>().sharedMaterial = wickMat;
                wick.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

                var fPivot = new GameObject("FlamePivot");
                fPivot.transform.SetParent(candleGo.transform, false);
                fPivot.transform.localPosition = new Vector3(0f, 0.244f, 0f);
                _a01FlamePivot = fPivot.transform;

                var outerFlame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                outerFlame.name = "FlameOuter";
                outerFlame.transform.SetParent(fPivot.transform, false);
                outerFlame.transform.localPosition = new Vector3(0f, 0.052f, 0f);
                outerFlame.transform.localScale = new Vector3(0.048f, 0.105f, 0.048f);
                if (outerFlame.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(outerFlame.GetComponent<Collider>());
                var omr = outerFlame.GetComponent<MeshRenderer>();
                omr.sharedMaterial = _a01FlameOuterMat;
                omr.shadowCastingMode = ShadowCastingMode.Off;
                omr.receiveShadows = false;

                var coreFlame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                coreFlame.name = "FlameCore";
                coreFlame.transform.SetParent(fPivot.transform, false);
                coreFlame.transform.localPosition = new Vector3(0f, 0.038f, 0f);
                coreFlame.transform.localScale = new Vector3(0.024f, 0.062f, 0.024f);
                if (coreFlame.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(coreFlame.GetComponent<Collider>());
                var cmr = coreFlame.GetComponent<MeshRenderer>();
                cmr.sharedMaterial = _a01FlameCoreMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;
                cmr.receiveShadows = false;
            }
        }

        private void EnsureSunFollowCone()
        {
            if (sunPivot == null) return;
            Transform oldCone = sunPivot.Find("SunWarmBeamCone");
            if (oldCone != null)
            {
                _sunConeRenderer = oldCone.GetComponent<MeshRenderer>();
                if (_sunConeRenderer != null) _sunConeMat = _sunConeRenderer.sharedMaterial;
                _sunFollowLight = sunPivot.GetComponentInChildren<Light>(true);
                return;
            }

            var coneGo = new GameObject("SunWarmBeamCone");
            coneGo.transform.SetParent(sunPivot, false);
            coneGo.transform.localPosition = Vector3.zero;
            var mf = coneGo.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildInvertedConeMesh(0.55f, 3.35f, 9.2f, 24);
            _sunConeRenderer = coneGo.AddComponent<MeshRenderer>();

            Shader beamShader = Shader.Find("WeatherTown/URP_StageSpotBeam") ?? Shader.Find("WeatherTown/StageSpotBeam") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _sunConeMat = new Material(beamShader);
            _sunConeMat.SetColor("_BaseColor", new Color(1.0f, 0.84f, 0.44f, 0.24f));
            if (_sunConeMat.HasProperty("_CoreColor")) _sunConeMat.SetColor("_CoreColor", new Color(1.0f, 0.93f, 0.72f, 1.0f));
            if (_sunConeMat.HasProperty("_Intensity")) _sunConeMat.SetFloat("_Intensity", 0f);
            _sunConeRenderer.sharedMaterial = _sunConeMat;
            _sunConeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _sunConeRenderer.receiveShadows = false;

            var sLightGo = new GameObject("SunFollowWarmSpot");
            sLightGo.transform.SetParent(sunPivot, false);
            sLightGo.transform.localPosition = new Vector3(0f, -0.4f, 0f);
            sLightGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _sunFollowLight = sLightGo.AddComponent<Light>();
            _sunFollowLight.type = LightType.Spot;
            _sunFollowLight.spotAngle = 48f;
            _sunFollowLight.innerSpotAngle = 22f;
            _sunFollowLight.color = new Color(1.0f, 0.80f, 0.44f);
            _sunFollowLight.shadows = UnityEngine.XR.XRSettings.isDeviceActive ? LightShadows.None : LightShadows.Soft;
            _sunFollowLight.shadowStrength = 0.72f;
            _sunFollowLight.shadowBias = 0.055f;
            _sunFollowLight.shadowNormalBias = 0.35f;
            RegisterScaledLight(_sunFollowLight, 1.8f, 0f);
        }

        private void EnsureCloudRainSystems()
        {
            _cloudRainSystems.Clear();
            Transform[] clouds = { cloud1Pivot, cloud2Pivot, cloud3Pivot };
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i] == null) continue;
                Transform existing = clouds[i].Find($"CloudRain_{i}");
                ParticleSystem ps;
                if (existing != null)
                {
                    ps = existing.GetComponent<ParticleSystem>();
                    if (ps != null)
                    {
                        var exMain = ps.main;
                        if (exMain.maxParticles < 220) exMain.maxParticles = 220;
                    }
                }
                else
                {
                    var go = new GameObject($"CloudRain_{i}");
                    go.transform.SetParent(clouds[i], false);
                    go.transform.localPosition = new Vector3(0f, -0.8f, 0f);
                    ps = go.AddComponent<ParticleSystem>();
                    ConfigureRainParticleSystem(ps, 90f, new Vector3(2.4f, 0.25f, 1.8f), 1.45f, _rainParticleMat);
                }
                if (ps != null) _cloudRainSystems.Add(ps);
            }

            if (stageRoot != null)
            {
                Transform propsRoot = stageRoot.Find("Story_Procedural_Props");
                if (propsRoot != null)
                {
                    Transform existingPlaza = propsRoot.Find("Plaza_Act5OuterRain");
                    if (existingPlaza != null)
                    {
                        _plazaOuterRain = existingPlaza.GetComponent<ParticleSystem>();
                        if (_plazaOuterRain != null)
                        {
                            var exPMain = _plazaOuterRain.main;
                            if (exPMain.maxParticles < 840) exPMain.maxParticles = 840;
                        }
                    }
                    else
                    {
                        var pGo = new GameObject("Plaza_Act5OuterRain");
                        pGo.transform.SetParent(propsRoot, false);
                        pGo.transform.localPosition = new Vector3(DryCircleCenterLocal.x + 0.35f, 1.85f, DryCircleCenterLocal.z - 0.55f);
                        _plazaOuterRain = pGo.AddComponent<ParticleSystem>();
                        ConfigureRainParticleSystem(_plazaOuterRain, 744f, new Vector3(6.8f, 3.2f, 6.4f), 0.45f, _plazaRainMat != null ? _plazaRainMat : _rainParticleMat);
                        var pMain = _plazaOuterRain.main;
                        pMain.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.012f);
                        pMain.maxParticles = 840;
                        pMain.startColor = new Color(0.86f, 0.93f, 1.0f, 0.42f);
                        var pVel = _plazaOuterRain.velocityOverLifetime;
                        pVel.x = new ParticleSystem.MinMaxCurve(-1.5f, -1.9f);
                        pVel.y = new ParticleSystem.MinMaxCurve(-5.2f, -6.2f);
                        var pRend = _plazaOuterRain.GetComponent<ParticleSystemRenderer>();
                        pRend.lengthScale = 7.2f;
                        pRend.velocityScale = 0.028f;
                    }
                    if (_plazaOuterRain != null && !_cloudRainSystems.Contains(_plazaOuterRain))
                    {
                        _cloudRainSystems.Add(_plazaOuterRain);
                    }
                }
            }
        }

        public void EnsureFinaleFrozenRain(Transform attachParent)
        {
            if (attachParent == null) return;
            Transform existingLight = attachParent.Find("FinaleUmbrellaWarmFill");
            if (existingLight != null)
            {
                _finaleUmbrellaWarmLight = existingLight.GetComponent<Light>();
            }
            else
            {
                var flGo = new GameObject("FinaleUmbrellaWarmFill");
                flGo.transform.SetParent(attachParent, false);
                _finaleUmbrellaWarmLight = flGo.AddComponent<Light>();
            }
            if (_finaleUmbrellaWarmLight != null)
            {
                // Downward 3000K spotlight positioned lower under canopy so it warms town street below without catching wooden handle
                _finaleUmbrellaWarmLight.transform.localPosition = new Vector3(0f, -0.68f, 0f);
                _finaleUmbrellaWarmLight.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _finaleUmbrellaWarmLight.type = LightType.Spot;
                _finaleUmbrellaWarmLight.spotAngle = 84f;
                _finaleUmbrellaWarmLight.innerSpotAngle = 42f;
                _finaleUmbrellaWarmLight.color = new Color(1.0f, 0.78f, 0.42f);
                _finaleUmbrellaWarmLight.range = 6.8f;
                _finaleUmbrellaWarmLight.intensity = 2.60f;
                _finaleUmbrellaWarmLight.shadows = LightShadows.None;
                _finaleUmbrellaWarmLight.enabled = true;
            }

            Transform existingInner = attachParent.Find("FinaleUmbrellaInnerGlow");
            if (existingInner != null)
            {
                _finaleUmbrellaInnerGlow = existingInner.GetComponent<Light>();
            }
            else
            {
                var igGo = new GameObject("FinaleUmbrellaInnerGlow");
                igGo.transform.SetParent(attachParent, false);
                igGo.transform.localPosition = new Vector3(0f, -0.38f, 0f);
                _finaleUmbrellaInnerGlow = igGo.AddComponent<Light>();
                _finaleUmbrellaInnerGlow.type = LightType.Point;
                _finaleUmbrellaInnerGlow.color = new Color(1.0f, 0.76f, 0.40f);
                _finaleUmbrellaInnerGlow.range = 2.8f;
                _finaleUmbrellaInnerGlow.intensity = 0.62f;
                _finaleUmbrellaInnerGlow.shadows = LightShadows.None;
            }
            if (_finaleUmbrellaInnerGlow != null)
            {
                _finaleUmbrellaInnerGlow.range = 2.8f;
                _finaleUmbrellaInnerGlow.intensity = 0.62f;
                _finaleUmbrellaInnerGlow.enabled = true;
            }

            Transform existing = attachParent.Find("Player_FinaleFrozenRain");
            if (existing != null)
            {
                _finaleFrozenRain = existing.GetComponent<ParticleSystem>();
                if (_finaleFrozenRain != null)
                {
                    var exFMain = _finaleFrozenRain.main;
                    if (exFMain.maxParticles < 240) exFMain.maxParticles = 240;
                    var exFEm = _finaleFrozenRain.emission;
                    exFEm.rateOverTime = 90f;
                }
                return;
            }

            var go = new GameObject("Player_FinaleFrozenRain");
            go.transform.SetParent(attachParent, false);
            go.transform.localPosition = new Vector3(0f, -0.25f, 0f);
            _finaleFrozenRain = go.AddComponent<ParticleSystem>();

            var main = _finaleFrozenRain.main;
            main.loop = true;
            main.startLifetime = 2.4f;
            main.startSpeed = 1.65f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.0042f, 0.0065f);
            main.maxParticles = 240;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.88f, 0.94f, 1.0f, 0.48f);

            var em = _finaleFrozenRain.emission;
            em.rateOverTime = 90f;

            var sh = _finaleFrozenRain.shape;
            sh.shapeType = ParticleSystemShapeType.Donut;
            sh.radius = 1.15f;
            sh.donutRadius = 0.35f;
            sh.rotation = new Vector3(90f, 0f, 0f);

            var rend = _finaleFrozenRain.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.lengthScale = 5.5f;
            rend.velocityScale = 0.025f;
            rend.sharedMaterial = _plazaRainMat != null ? _plazaRainMat : _rainParticleMat;
        }

        public void SetFinaleFrozenRainState(bool active, float freeze01, bool simulateImmediate = false)
        {
            if (_finaleUmbrellaWarmLight != null) _finaleUmbrellaWarmLight.enabled = active;
            if (_finaleUmbrellaInnerGlow != null) _finaleUmbrellaInnerGlow.enabled = active;
            if (_finaleFrozenRain == null) return;
            var go = _finaleFrozenRain.gameObject;
            go.SetActive(active);
            if (!active) return;

            var main = _finaleFrozenRain.main;
            main.simulationSpeed = Mathf.Lerp(1.0f, 0.0f, Mathf.Clamp01(freeze01));
            var rend = _finaleFrozenRain.GetComponent<ParticleSystemRenderer>();
            if (rend != null)
            {
                rend.lengthScale = Mathf.Lerp(6.2f, 5.0f, freeze01);
            }

            if (simulateImmediate)
            {
                main.simulationSpeed = 1.0f;
                _finaleFrozenRain.Clear();
                _finaleFrozenRain.Simulate(1.6f, true, true);
                main.simulationSpeed = Mathf.Lerp(1.0f, 0.0f, Mathf.Clamp01(freeze01));
            }
            else if (!_finaleFrozenRain.isPlaying)
            {
                _finaleFrozenRain.Play();
            }
        }

        private static void ConfigureRainParticleSystem(
            ParticleSystem ps, float rate, Vector3 boxScale, float life, Material mat)
        {
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.72f, life * 1.15f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.026f);
            main.maxParticles = 220;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new Color(0.72f, 0.84f, 0.96f, 0.44f);

            var em = ps.emission;
            em.rateOverTime = rate;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxScale;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(-4.6f, -7.2f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.lengthScale = 5.4f;
            rend.velocityScale = 0.042f;
            rend.sharedMaterial = mat;
        }

        private void CacheGroundWetnessMaterials()
        {
            _wetGroundRenderers.Clear();
            if (_wetMpb == null) _wetMpb = new MaterialPropertyBlock();
            if (stageRoot == null) return;
            foreach (var mr in stageRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.name.StartsWith("05_Town_Ground", StringComparison.Ordinal) ||
                    mr.name.EndsWith("_ContinuousWetSlate", StringComparison.Ordinal))
                {
                    _wetGroundRenderers.Add(mr);
                }
            }
        }

        private void ApplyGroundWetness(float wetness01, float dayBrighten01 = 0f)
        {
            float clamped = Mathf.Clamp01(wetness01);
            float smoothness = Mathf.Lerp(0.18f, 0.76f, clamped);
            float wetParam = Mathf.Lerp(0.24f, 0.90f, clamped);
            if (Mathf.Abs(smoothness - _lastAppliedSmoothness) <= 0.01f && dayBrighten01 <= 0.01f) return;

            _lastAppliedSmoothness = smoothness;
            // Preserve calibrated VR-URP wet-slate materials without overriding smoothness to dull values
            for (int i = 0; i < _wetGroundRenderers.Count; i++)
            {
                var mr = _wetGroundRenderers[i];
                if (mr != null) mr.SetPropertyBlock(null);
            }
            return;
            if (_wetMpb == null) _wetMpb = new MaterialPropertyBlock();
            Color gndTint = Color.Lerp(new Color(0.86f, 0.91f, 0.96f, 1f), new Color(1.22f, 1.18f, 1.08f, 1f), Mathf.Clamp01(dayBrighten01));
            for (int i = 0; i < _wetGroundRenderers.Count; i++)
            {
                var mr = _wetGroundRenderers[i];
                if (mr == null) continue;
                mr.GetPropertyBlock(_wetMpb);
                _wetMpb.SetFloat("_Smoothness", smoothness);
                _wetMpb.SetFloat("_Wetness", wetParam);
                _wetMpb.SetColor("_BaseColor", gndTint);
                mr.SetPropertyBlock(_wetMpb);
            }
        }

        public void SetCloudRain(float intensity01, bool simulateImmediate = false)
        {
            float clamped = Mathf.Clamp01(intensity01);
            for (int i = 0; i < _cloudRainSystems.Count; i++)
            {
                var ps = _cloudRainSystems[i];
                if (ps == null) continue;
                if (ps == _plazaOuterRain)
                {
                    bool usePlazaRain = clamped > 0.02f && _isAct5PlazaRainActive;
                    var emP = ps.emission;
                    // +20% rain density boost (240 -> 288) while keeping miniature town clarity around dry circle
                    emP.rateOverTime = usePlazaRain ? clamped * 288f : 0f;
                    if (usePlazaRain)
                    {
                        if (simulateImmediate)
                        {
                            ps.Clear();
                            ps.Simulate(1.4f, true, true);
                        }
                        else if (!ps.isPlaying)
                        {
                            ps.Play();
                        }
                    }
                    else if (ps.isPlaying)
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                    continue;
                }
                var em = ps.emission;
                em.rateOverTime = clamped * 41f;
                if (clamped > 0.02f)
                {
                    if (simulateImmediate)
                    {
                        ps.Clear();
                        ps.Simulate(1.8f, true, true);
                    }
                    else if (!ps.isPlaying)
                    {
                        ps.Play();
                    }
                }
                else if (ps.isPlaying)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            if (simulateImmediate && _dryCircleAlpha > 0.05f)
            {
                CullRainInsideDryCircle();
            }
        }

        public void UpdateUmbrellaShelterFootprint()
        {
            if (stageRoot == null) return;
            if (_trackedUmbrellaPivot == null)
            {
                var sd = FindFirstObjectByType<WeatherTownStoryDirector>();
                if (sd != null) _trackedUmbrellaPivot = sd.sharedUmbrellaPivot;
            }

            if (_trackedUmbrellaPivot != null && _trackedUmbrellaPivot.gameObject.activeInHierarchy)
            {
                Vector3 umbStage = stageRoot.InverseTransformPoint(_trackedUmbrellaPivot.position);
                float groundY = Mathf.Max(0.035f, umbStage.y - 1.28f);
                _liveDryCenterLocal = new Vector3(umbStage.x, groundY, umbStage.z);
                _liveCanopyTopYLocal = umbStage.y + 0.36f;
                _liveDryRadiusLocal = 1.68f;
            }
            else
            {
                _liveDryCenterLocal = DryCircleCenterLocal;
                _liveCanopyTopYLocal = 2.05f;
                _liveDryRadiusLocal = DryCircleRadiusLocal;
            }

            if (plazaDryCircle != null)
            {
                plazaDryCircle.localPosition = _liveDryCenterLocal;
            }

            Vector3 dryWorld = stageRoot.TransformPoint(_liveDryCenterLocal);
            float dryWorldRad = _liveDryRadiusLocal * Mathf.Max(0.05f, stageRoot.lossyScale.x);
            SetSunnyDryMaskWorld(dryWorld, dryWorldRad, _dryCircleAlpha);

            if (_dryCircleAlpha > 0.05f)
            {
                CullRainInsideDryCircle();
            }
        }

        public void CullRainInsideDryCircle()
        {
            if (stageRoot == null || _cloudRainSystems.Count == 0) return;
            float rCut = Mathf.Max(1.55f, _liveDryRadiusLocal * 1.12f);
            float rSq = rCut * rCut;
            float canopyCeilingY = _liveCanopyTopYLocal;
            float floorMinY = _liveDryCenterLocal.y - 0.30f;

            for (int i = 0; i < _cloudRainSystems.Count; i++)
            {
                var ps = _cloudRainSystems[i];
                if (ps == null) continue;
                int alive = ps.GetParticles(_rainScratch);
                if (alive <= 0) continue;

                bool modified = false;
                for (int p = 0; p < alive; p++)
                {
                    Vector3 worldP = ps.transform.TransformPoint(_rainScratch[p].position);
                    Vector3 stageP = stageRoot.InverseTransformPoint(worldP);
                    float dx = stageP.x - _liveDryCenterLocal.x;
                    float dz = stageP.z - _liveDryCenterLocal.z;
                    // P1-04 Fix: ONLY cull raindrops strictly BELOW the umbrella canopy plane so rain STILL hits the umbrella roof!
                    if (dx * dx + dz * dz < rSq && stageP.y < canopyCeilingY && stageP.y >= floorMinY)
                    {
                        _rainScratch[p].remainingLifetime = -1f;
                        modified = true;
                    }
                }

                if (modified)
                {
                    ps.SetParticles(_rainScratch, alive);
                }
            }
        }

        public void SetSunBeam(float sunCover01, Vector3 sunLocalPos, Vector3 targetLocalPos)
        {
            float vis = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((sunCover01 - 0.15f) / 0.85f));
            if (_sunConeRenderer != null && _sunConeMat != null)
            {
                _sunConeRenderer.enabled = vis > 0.02f;
                if (_sunConeRenderer.enabled)
                {
                    Vector3 dir = targetLocalPos - sunLocalPos;
                    if (dir.sqrMagnitude > 0.1f)
                    {
                        _sunConeRenderer.transform.rotation = stageRoot != null
                            ? stageRoot.rotation * Quaternion.FromToRotation(Vector3.down, dir.normalized)
                            : Quaternion.FromToRotation(Vector3.down, dir.normalized);
                    }
                    if (_sunConeMat.HasProperty("_Intensity"))
                    {
                        _sunConeMat.SetFloat("_Intensity", vis * 0.78f);
                    }
                }
            }
            if (_sunFollowLight != null)
            {
                Vector3 dir = targetLocalPos - sunLocalPos;
                if (dir.sqrMagnitude > 0.05f && stageRoot != null)
                {
                    _sunFollowLight.transform.rotation = stageRoot.rotation * Quaternion.LookRotation(dir.normalized);
                }
                SetScaledLightParams(_sunFollowLight, new Color(1.0f, 0.84f, 0.48f), 2.1f, vis * 1.65f);
            }
        }

        public void UpdateCurledPages(float curl01)
        {
            float c = Mathf.Clamp01(curl01);
            if (_lastCurl01 >= 0f && Mathf.Abs(c - _lastCurl01) < 0.004f) return;
            _lastCurl01 = c;
            bool visible = c > 0.04f;
            for (int i = 0; i < _curledPageMeshes.Count; i++)
            {
                var mr = _curledPageMeshes[i];
                if (mr == null) continue;
                mr.enabled = visible;
                if (!visible) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    Mesh m = mf.sharedMesh;
                    var verts = m.vertices;
                    for (int vi = 0; vi < verts.Length; vi++)
                    {
                        float t = Mathf.Clamp01((verts[vi].y + 0.16f) / 0.32f);
                        verts[vi].z = -c * 0.16f * (t * t);
                    }
                    m.vertices = verts;
                    m.RecalculateNormals();
                }
                var mat = mr.sharedMaterial;
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", Color.Lerp(new Color(0.74f, 0.66f, 0.52f), new Color(0.80f, 0.72f, 0.56f), c));
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }

        public void UpdateClockHands(float hourAngleDeg, float minuteAngleDeg)
        {
            UpdateClockHands(hourAngleDeg, minuteAngleDeg, CurrentClockSecondDeg);
        }

        public void UpdateClockHands(float hourAngleDeg, float minuteAngleDeg, float secondAngleDeg)
        {
            CurrentClockHourDeg = hourAngleDeg;
            CurrentClockMinuteDeg = minuteAngleDeg;
            CurrentClockSecondDeg = secondAngleDeg;
            if (_clockHourHand != null) _clockHourHand.localRotation = Quaternion.Euler(0f, 0f, -hourAngleDeg);
            if (_clockMinuteHand != null) _clockMinuteHand.localRotation = Quaternion.Euler(0f, 0f, -minuteAngleDeg);
            if (_clockSecondHand != null) _clockSecondHand.localRotation = Quaternion.Euler(0f, 0f, -secondAngleDeg);
        }

        public void UpdateBridgeLamps(Vector3 xiaomanLocalPos, bool allowLighting, float instantFill = -1f)
        {
            float activeBrightnessSum = 0f;
            Vector3 avgActivePos = new Vector3(5.65f, 3.55f, 1.70f);
            int litCount = 0;
            Vector3 weightedSum = Vector3.zero;

            for (int i = 0; i < _bridgeLampPositions.Length; i++)
            {
                float target = 0f;
                if (instantFill >= 0f)
                {
                    target = instantFill >= (i + 0.5f) / _bridgeLampPositions.Length ? 1f : 0f;
                    _bridgeLampGlows[i] = target;
                }
                else if (allowLighting)
                {
                    float d = Vector2.Distance(
                        new Vector2(xiaomanLocalPos.x, xiaomanLocalPos.z),
                        new Vector2(_bridgeLampPositions[i].x, _bridgeLampPositions[i].z));
                    if (d < 1.35f) _bridgeLampGlows[i] = 1f;
                }
                else
                {
                    _bridgeLampGlows[i] = Mathf.MoveTowards(_bridgeLampGlows[i], 0f, Time.deltaTime * 2f);
                }

                float g = _bridgeLampGlows[i];
                if (g > 0.05f)
                {
                    litCount++;
                    weightedSum += _bridgeLampPositions[i];
                    activeBrightnessSum += g;
                }
                if (i < _bridgeLampMats.Count && _bridgeLampMats[i] != null)
                {
                    _bridgeLampMats[i].SetColor("_BaseColor", Color.Lerp(new Color(0.28f, 0.20f, 0.12f), new Color(0.92f, 0.56f, 0.18f), g));
                    _bridgeLampMats[i].SetColor("_EmissionColor", new Color(1.0f, 0.44f, 0.10f) * (g * 0.78f));
                }
            }

            if (litCount > 0) avgActivePos = weightedSum / litCount;
            if (_bridgeSharedLight != null)
            {
                _bridgeSharedLight.transform.localPosition = new Vector3(5.62f, 3.55f, 1.38f);
                float norm = activeBrightnessSum / _bridgeLampPositions.Length;
                SetScaledLightParams(_bridgeSharedLight, new Color(1.0f, 0.72f, 0.38f), 1.35f, norm * 0.10f);
            }
            if (_bridgeHeroRimLight != null)
            {
                _bridgeHeroRimLight.transform.localPosition = new Vector3(5.60f, 3.75f, 2.32f);
                float rimActive = (allowLighting || instantFill >= 0.4f) ? (activeBrightnessSum / _bridgeLampPositions.Length) : 0f;
                SetScaledLightParams(_bridgeHeroRimLight, new Color(1.0f, 0.74f, 0.40f), 1.05f, rimActive * 0.05f);
            }
        }

        public void SetUmbrellaRimDrops(bool active, Vector3 stageLocalCenter)
        {
            EnsureInitialized();
            if (stageRoot == null) return;
            if (_umbrellaRimDrops == null)
            {
                Transform propsRoot = stageRoot.Find("Story_Procedural_Props");
                if (propsRoot == null) return;
                Transform old = propsRoot.Find("Umbrella_SuspendedRimDrops");
                if (old != null)
                {
                    _umbrellaRimDrops = old.gameObject;
                }
                else
                {
                    var ring = new GameObject("Umbrella_SuspendedRimDrops");
                    ring.transform.SetParent(propsRoot, false);
                    Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                    var dMat = new Material(unlit);
                    dMat.SetTexture("_BaseMap", BuildSoftDotTexture(64, new Color(0.80f, 0.93f, 1.0f, 0.78f)));
                    dMat.SetColor("_BaseColor", new Color(0.80f, 0.93f, 1.0f, 0.78f));
                    MakeTransparentUnlit(dMat);
                    dMat.renderQueue = (int)RenderQueue.Transparent + 6;
                    for (int i = 0; i < 20; i++)
                    {
                        float a = i * (Mathf.PI * 2f / 20f);
                        float r = 0.82f + (i % 2) * 0.07f;
                        float dy = (i % 3) * 0.04f - 0.08f;
                        var drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        drop.name = $"RimDrop_{i:00}";
                        drop.transform.SetParent(ring.transform, false);
                        drop.transform.localPosition = new Vector3(Mathf.Cos(a) * r, dy, Mathf.Sin(a) * r);
                        drop.transform.localScale = new Vector3(0.022f, 0.056f, 0.022f);
                        if (drop.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(drop.GetComponent<Collider>());
                        var dmr = drop.GetComponent<MeshRenderer>();
                        dmr.sharedMaterial = dMat;
                        dmr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    _umbrellaRimDrops = ring;
                }
            }
            _umbrellaRimDrops.transform.localPosition = stageLocalCenter;
            _umbrellaRimDrops.transform.localRotation = Quaternion.Euler(26f, 6f, -6f);
            _umbrellaRimDrops.SetActive(active);
        }

        public void SetTailScarfOverlay(bool active, Vector3 xmStageLocalPos, float yawDeg)
        {
            EnsureInitialized();
            if (stageRoot == null) return;
            if (_tailScarfOverlay == null)
            {
                Transform propsRoot = stageRoot.Find("Story_Procedural_Props");
                if (propsRoot == null) return;
                Transform old = propsRoot.Find("TailScarf_FrontOverlay");
                if (old != null)
                {
                    _tailScarfOverlay = old.gameObject;
                }
                else
                {
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "TailScarf_FrontOverlay";
                    quad.transform.SetParent(propsRoot, false);
                    if (quad.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(quad.GetComponent<Collider>());
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                    var mat = new Material(lit);
#if UNITY_EDITOR
                    var tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/WeatherTown/Textures/PuppetPoses/xx_tail_scarf_overlay.png");
                    if (tex != null) mat.SetTexture("_BaseMap", tex);
#endif
                    mat.SetColor("_BaseColor", new Color(0.84f, 0.78f, 0.74f, 1f));
                    mat.SetFloat("_Smoothness", 0.02f);
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", 0.38f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", 0f);
                    var mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                    _tailScarfOverlay = quad;
                }
            }
            var scarfMr = _tailScarfOverlay.GetComponent<MeshRenderer>();
            if (scarfMr != null && scarfMr.sharedMaterial != null)
            {
                bool onBridge = xmStageLocalPos.y > 1.5f;
                scarfMr.sharedMaterial.SetColor("_BaseColor", onBridge ? new Color(0.46f, 0.36f, 0.32f, 1f) : new Color(0.84f, 0.78f, 0.74f, 1f));
            }
            // Hover 0.06m in front (-z) of Xiaoman's chest so wide fluffy fox tail drapes diagonally from Xiaoxia's shoulder across Xiaoman below chin/whiskers
            _tailScarfOverlay.transform.localPosition = xmStageLocalPos + new Vector3(0.16f, 0.80f, -0.06f);
            _tailScarfOverlay.transform.localRotation = Quaternion.Euler(0f, yawDeg, 16f);
            _tailScarfOverlay.transform.localScale = new Vector3(0.98f, 0.50f, 1f);
            _tailScarfOverlay.SetActive(active);
        }

        public void SetDryOneSqmCircleAlpha(float alpha01)
        {
            _dryCircleAlpha = Mathf.Clamp01(alpha01);
            // P1-04 Fix: Track live umbrella footprint dynamically (works both on plaza AND BR1 bridge!)
            if (plazaDryCircle != null && _dryCircleMat != null)
            {
                var mr = plazaDryCircle.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = _dryCircleAlpha > 0.02f;
                if (_dryCircleMat.HasProperty("_Alpha"))
                {
                    _dryCircleMat.SetFloat("_Alpha", _dryCircleAlpha * 0.30f);
                    _dryCircleMat.SetFloat("_RimIntensity", 0.72f);
                }
            }
            UpdateUmbrellaShelterFootprint();
        }

        public void UpdateNoteSlipState(float peekOut01)
        {
            if (a01NoteSlip == null) return;
            var mr = a01NoteSlip.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = peekOut01 > 0.01f;
            float p = Mathf.Clamp01(peekOut01);
            Vector3 flutter = new Vector3(0.08f * p, 0.08f * p, -0.14f * p);
            a01NoteSlip.localPosition = _noteAnchorLocal + flutter;
            a01NoteSlip.localRotation = Quaternion.Euler(36f - 10f * p, 153f, -4f + Mathf.Sin(Time.time * 5f) * 3f * p);
        }

        private VolumeProfile GetEditableProfile()
        {
            if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();
            if (globalVolume == null) return null;
            return Application.isPlaying ? globalVolume.profile : globalVolume.sharedProfile;
        }

        private bool _loggedLdrParity;
        private static Texture2D _cachedLdrParityLut;

        private static bool IsUrpLdrColorGrading()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return false;
            return !urp.supportsHDR || urp.colorGradingMode == ColorGradingMode.LowDynamicRange;
        }

        private static Texture2D GetLdrParityLut()
        {
            if (_cachedLdrParityLut == null)
            {
                _cachedLdrParityLut = Resources.Load<Texture2D>("LUT_LDR_ACES_Parity_32");
            }
            return _cachedLdrParityLut;
        }

        private void ApplyVolumeOverrides(float postExposure, float contrast, float saturation, float temperature, float vignette)
        {
            var prof = GetEditableProfile();
            if (prof == null) return;

            bool isLdrGrading = IsUrpLdrColorGrading();

            if (!isLdrGrading)
            {
                // HDR pipeline (PC / Quest HDR): keep exact HDRP-matched ACES Filmic & LiftGammaGain grading untouched
                if (prof.TryGet<Tonemapping>(out var tone))
                {
                    tone.active = true;
                    tone.mode.Override(TonemappingMode.ACES);
                }
                if (prof.TryGet<ColorAdjustments>(out var colAdj))
                {
                    colAdj.active = true;
                    colAdj.postExposure.Override(Mathf.Clamp(postExposure - 0.30f, -0.45f, 0.05f));
                    colAdj.contrast.Override(-1.0f);
                    colAdj.saturation.Override(Mathf.Clamp(saturation - 2.0f, -18f, 4f));
                    colAdj.colorFilter.Override(Color.white);
                }
                if (prof.TryGet<WhiteBalance>(out var wb))
                {
                    wb.active = Mathf.Abs(temperature) > 0.01f;
                    wb.temperature.Override(temperature);
                    wb.tint.Override(0f);
                }
                if (prof.TryGet<SplitToning>(out var split))
                {
                    split.active = false;
                }
                if (prof.TryGet<LiftGammaGain>(out var lgg))
                {
                    lgg.active = true;
                    lgg.lift.Override(new Vector4(1.018f, 1.002f, 0.986f, 0.012f));
                    lgg.gamma.Override(new Vector4(1.005f, 1.000f, 0.990f, 0.015f));
                    lgg.gain.Override(new Vector4(1.005f, 0.990f, 0.965f, -0.10f));
                }
                if (prof.TryGet<ShadowsMidtonesHighlights>(out var smh))
                {
                    smh.active = true;
                }
                if (prof.TryGet<ColorCurves>(out var cc))
                {
                    cc.active = false;
                }
                if (prof.TryGet<ColorLookup>(out var clHdr))
                {
                    clHdr.active = false;
                }
            }
            else
            {
                // LDR pipeline (PICO Vulkan OpenXR Known Issue #1 fix: m_SupportsHDR=false, ColorGradingMode=LDR).
                // Use our Unity-baked 32x32x32 sRGB 3D ColorLookup LUT (LUT_LDR_ACES_Parity_32.png), which encodes the
                // exact HDR+ACES+LiftGammaGain+SMH+WhiteBalance transform in the true HDR order (grading BEFORE ACES!),
                // giving 1:1 warm candlelight, deep sculptural light-dark contrast, 0.00% pure black, and ZERO yellow fog!
                Texture2D parityLut = GetLdrParityLut();
                if (parityLut != null)
                {
                    if (!prof.TryGet<ColorLookup>(out var cl))
                    {
                        cl = prof.Add<ColorLookup>(true);
                    }
                    cl.active = true;
                    cl.texture.Override(parityLut);
                    cl.contribution.Override(1.0f);

                    if (prof.TryGet<Tonemapping>(out var tone))
                    {
                        // Baked inside parityLut — disable here to avoid double-ACES
                        tone.active = false;
                    }
                    if (prof.TryGet<ColorAdjustments>(out var colAdj))
                    {
                        // Apply ONLY act delta relative to Act0/Act1 baseline (postExposure=0.037, saturation=3.4)
                        float actExpDelta = Mathf.Clamp(postExposure - 0.037f, -0.20f, 0.20f);
                        float actSatDelta = Mathf.Clamp(saturation - 3.4f, -22.0f, 10.0f);
                        colAdj.active = Mathf.Abs(actExpDelta) > 0.005f || Mathf.Abs(actSatDelta) > 0.1f;
                        colAdj.postExposure.Override(actExpDelta);
                        colAdj.contrast.Override(0f);
                        colAdj.saturation.Override(actSatDelta);
                        colAdj.colorFilter.Override(Color.white);
                    }
                    if (prof.TryGet<WhiteBalance>(out var wb))
                    {
                        float actTempDelta = Mathf.Clamp(temperature - 1.17f, -10f, 10f);
                        wb.active = Mathf.Abs(actTempDelta) > 0.1f;
                        wb.temperature.Override(actTempDelta);
                        wb.tint.Override(0f);
                    }
                    if (prof.TryGet<SplitToning>(out var split)) split.active = false;
                    if (prof.TryGet<LiftGammaGain>(out var lgg)) lgg.active = false;
                    if (prof.TryGet<ShadowsMidtonesHighlights>(out var smh)) smh.active = false;
                    if (prof.TryGet<ColorCurves>(out var cc)) cc.active = false;
                    if (prof.TryGet<Bloom>(out var bloom))
                    {
                        bloom.highQualityFiltering.Override(false);
                        bloom.maxIterations.Override(3);
                        bloom.threshold.Override(0.90f);
                        bloom.intensity.Override(0.14f);
                        bloom.scatter.Override(0.45f);
                        bloom.tint.Override(new Color(1.0f, 0.94f, 0.84f));
                    }
                    if (!_loggedLdrParity)
                    {
                        _loggedLdrParity = true;
                        Debug.Log($"[VRLdrColorParity] Applied baked 32x32x32 sRGB HDR+ACES parity 3D LUT ({parityLut.width}x{parityLut.height} fmt={parityLut.graphicsFormat} valid={cl.ValidateLUT()})");
                    }
                }
                else
                {
                    // Safe fallback if LUT resource missing
                    if (prof.TryGet<Tonemapping>(out var tone)) { tone.active = true; tone.mode.Override(TonemappingMode.Neutral); }
                    if (prof.TryGet<LiftGammaGain>(out var lgg)) lgg.active = false;
                    if (prof.TryGet<ShadowsMidtonesHighlights>(out var smh)) smh.active = false;
                    if (!_loggedLdrParity)
                    {
                        _loggedLdrParity = true;
                        Debug.LogWarning("[VRLdrColorParity] LUT_LDR_ACES_Parity_32 not found in Resources; falling back to Neutral LDR.");
                    }
                }
            }

            if (prof.TryGet<Vignette>(out var vig))
            {
                float targetVig = Mathf.Clamp(vignette * 0.55f, 0.02f, 0.04f);
                vig.active = targetVig > 0.001f;
                vig.intensity.Override(targetVig);
            }
        }

        private void SetWetReflectionIntensity(float intensity)
        {
            // Disabled fake amber sticker strips cleanly so HD2D planar mirror reflections + GGX water glints take over
            for (int i = 0; i < _wetReflectionRenderers.Count; i++)
            {
                var mr = _wetReflectionRenderers[i];
                if (mr != null) mr.enabled = false;
            }
        }

        private void SetSunHighlight(float highlight01)
        {
            // Reference photo keeps top rigging Sun as matte gilded brass/wood theatrical prop (NEVER glowing to compete with the umbrella sun inside!)
            if (_sunMeshRenderer == null) return;
            _sunMeshRenderer.SetPropertyBlock(null);
        }

        public void SetHeroCenterFillPosition(Vector3 stageLocalPos)
        {
            if (_baseLights.TryGetValue("Point_UmbrellaHero", out var spec) && spec != null && spec.light != null)
            {
                stageLocalPos.y = Mathf.Max(stageLocalPos.y, 3.35f);
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, spec.light.transform, stageLocalPos);
                spec.baseLocalPos = spec.light.transform.localPosition;
            }
        }

        public void GetFlameTelemetry(out int flameCount, out float deskInt, out Color deskCol, out Vector3 deskLocalPos, out bool candleActive)
        {
            flameCount = _flameLamps.Count;
            deskInt = _lastDeskFlameIntensity;
            deskCol = _lastDeskFlameColor;
            deskLocalPos = _lastDeskFlameLocalPos;
            if (_baseLights.TryGetValue("Point_A01_DeskHero", out var deskSpec) && deskSpec != null && deskSpec.light != null)
            {
                deskInt = deskSpec.light.intensity;
                deskCol = deskSpec.light.color;
                deskLocalPos = StagePivotNormalizer.StageLocalPosition(stageRoot, deskSpec.light.transform);
            }
            candleActive = _a01DeskCandleRoot != null && _a01DeskCandleRoot.gameObject.activeInHierarchy;
        }

        private static bool TryGetFlameLightSpec(string lightName, out FlameLightProfile profile, out float intAmp, out float colAmp, out float posJitter, out float speedMul)
        {
            if (lightName == "Point_A01_DeskHero")
            {
                profile = FlameLightProfile.OpenCandle;
                intAmp = 0.22f; colAmp = 0.45f; posJitter = 0.042f; speedMul = 1.25f;
                return true;
            }
            if (lightName.StartsWith("Spot_Lamp_", StringComparison.Ordinal))
            {
                profile = FlameLightProfile.StreetLantern;
                intAmp = 0.16f; colAmp = 0.34f; posJitter = 0.026f; speedMul = 1.05f;
                return true;
            }
            if (lightName == "Point_C01_WarmSpill" || lightName == "Point_MarketB04_Spill" || lightName == "Point_MarketWest_Spill")
            {
                profile = FlameLightProfile.InteriorHearth;
                intAmp = 0.15f; colAmp = 0.32f; posJitter = 0.024f; speedMul = 0.92f;
                return true;
            }
            if (lightName == "Point_WorkshopEast" || lightName == "Point_B01_GalleryWarm" ||
                lightName == "Point_C02_EastLaneWarm" || lightName == "Point_ClockPlazaWarm" ||
                lightName == "Point_WorkshopWest" || lightName == "Point_A01_WarmSpill")
            {
                profile = FlameLightProfile.SubtleSpill;
                intAmp = 0.12f; colAmp = 0.25f; posJitter = 0f; speedMul = 0.85f;
                return true;
            }
            profile = FlameLightProfile.SubtleSpill;
            intAmp = 0f; colAmp = 0f; posJitter = 0f; speedMul = 1f;
            return false;
        }

        public void ApplyAmbientLampBreathing(float timeSec, float amplitude = 0.045f)
        {
            ApplyFlameLightFlicker(timeSec, 0.5f);
        }

        public void ApplyFlameLightFlicker(float timeSec, float gustStrength = 0.5f)
        {
            _lastFlickerTime = timeSec;
            _lastFlickerGust = gustStrength;
            if (_flameLamps.Count == 0) return;

            float scaleRatio = (stageController != null && stageController.dioramaScale > 0.001f)
                ? stageController.CurrentScale / stageController.dioramaScale
                : 1.0f;
            float scaleSq = scaleRatio * scaleRatio;
            float gustBoost = Mathf.Lerp(0.84f, 1.32f, Mathf.Clamp01((gustStrength - 0.65f) / 0.75f));

            Color deepFlameCol = new Color(1.00f, 0.44f, 0.12f);
            Color brightFlameCol = new Color(1.00f, 0.90f, 0.58f);

            for (int i = 0; i < _flameLamps.Count; i++)
            {
                var entry = _flameLamps[i];
                if (entry.light == null || entry.baseIntensityDiorama <= 1e-5f) continue;

                float t = timeSec * entry.speedMul;
                float s = entry.seed;
                float nSlow = Mathf.PerlinNoise(s + t * 1.45f, s * 0.71f) * 2f - 1f;
                float nMid = Mathf.PerlinNoise(s * 1.73f + t * 4.25f, s * 1.31f) * 2f - 1f;
                float nFast = Mathf.PerlinNoise(s * 2.91f + t * 9.80f, s * 2.13f) * 2f - 1f;

                float raw = 0.50f * nSlow + 0.34f * nMid + 0.16f * nFast;
                float asym = raw < 0f ? raw * 1.18f : raw * 0.88f;

                float intMul = Mathf.Clamp(1f + entry.intensityAmp * gustBoost * asym, 0.42f, 1.45f);
                // P1-07 Visual Focal Hierarchy: gently pull down central market-stall spill lights (~ -0.7 EV)
                // so tiny Xiaoman/Xiaoxia and the A01 umbrella workshop read clearly as primary plaza focal heroes!
                float hierarchyMul = (entry.light.name == "Point_MarketB04_Spill" || entry.light.name == "Point_MarketWest_Spill") ? 0.62f : 1.0f;
                entry.light.intensity = Mathf.Max(0.001f, entry.baseIntensityDiorama * scaleSq * intMul * hierarchyMul);

                Color c = asym < 0f
                    ? Color.Lerp(entry.baseColor, deepFlameCol, Mathf.Clamp01(-asym) * entry.colorShiftAmp)
                    : Color.Lerp(entry.baseColor, brightFlameCol, Mathf.Clamp01(asym) * entry.colorShiftAmp * 0.72f);
                entry.light.color = c;

                if (entry.posJitterStage > 0f)
                {
                    float jx = (Mathf.PerlinNoise(s * 3.1f + t * 5.2f, 1.4f) * 2f - 1f) * entry.posJitterStage * gustBoost;
                    float jy = (Mathf.PerlinNoise(s * 3.7f + t * 6.4f, 4.9f) * 2f - 1f) * (entry.posJitterStage * 0.45f) * gustBoost;
                    float jz = (Mathf.PerlinNoise(s * 4.3f + t * 4.8f, 8.2f) * 2f - 1f) * entry.posJitterStage * gustBoost;
                    entry.light.transform.localPosition = entry.baseLocalPos + new Vector3(jx, jy, jz);
                }

                if (entry.name == "Point_A01_DeskHero")
                {
                    _lastDeskFlameIntensity = entry.light.intensity;
                    _lastDeskFlameColor = c;
                    _lastDeskFlameLocalPos = StagePivotNormalizer.StageLocalPosition(stageRoot, entry.light.transform);

                    if (_a01FlamePivot != null)
                    {
                        float leanX = (Mathf.PerlinNoise(s * 5.1f + t * 5.8f, 2.7f) * 2f - 1f) * 14f * gustBoost;
                        float leanZ = (Mathf.PerlinNoise(s * 6.3f + t * 5.1f, 6.1f) * 2f - 1f) * 18f * gustBoost;
                        float sy = Mathf.Clamp(1f + 0.28f * asym * gustBoost, 0.72f, 1.38f);
                        float sxz = Mathf.Clamp(1f - 0.12f * asym * gustBoost, 0.82f, 1.16f);
                        _a01FlamePivot.localRotation = Quaternion.Euler(leanX, 0f, leanZ);
                        _a01FlamePivot.localScale = new Vector3(sxz, sy, sxz);
                    }
                    if (_a01FlameOuterMat != null)
                    {
                        Color outerHdr = Color.Lerp(new Color(1.9f, 0.65f, 0.12f, 1f), new Color(2.5f, 1.32f, 0.34f, 1f), 0.5f + 0.5f * asym);
                        _a01FlameOuterMat.SetColor("_BaseColor", outerHdr * intMul);
                    }
                    if (_a01FlameCoreMat != null)
                    {
                        Color coreHdr = Color.Lerp(new Color(2.6f, 1.65f, 0.55f, 1f), new Color(3.4f, 2.75f, 1.45f, 1f), 0.5f + 0.5f * asym);
                        _a01FlameCoreMat.SetColor("_BaseColor", coreHdr * intMul);
                    }
                }
            }
        }

        public void ApplyActLighting(int actNumber, float overExpose01, float blackout01 = 0f)
        {
            EnsureInitialized();
            _lastActNumber = actNumber;
            _lastOverExpose01 = overExpose01;
            _lastBlackout01 = blackout01;
            if (Application.isPlaying) WeatherTownUserSettings.EnsureLoaded();
            _lastLightingRev = WeatherTownUserSettings.LightingRevision;

            float surroundBright = Application.isPlaying ? WeatherTownUserSettings.SurroundBrightness : 0.16f;
            float keyUserMul = Application.isPlaying ? WeatherTownUserSettings.StageKeyIntensity : 1.48f;
            float shadowContrast = Application.isPlaying ? WeatherTownUserSettings.ShadowContrast : 0.60f;
            float keyAzimuth = Application.isPlaying ? WeatherTownUserSettings.KeyAzimuthDeg : -52f;
            float keyElevation = Application.isPlaying ? WeatherTownUserSettings.KeyElevationDeg : 33f;
            float colorTempShift = Application.isPlaying ? WeatherTownUserSettings.StageColorTemp : 0.26f;
            float spotBeamMul = Application.isPlaying ? WeatherTownUserSettings.SpotBeamIntensity : 1.00f;
            float practicalMul = Application.isPlaying ? WeatherTownUserSettings.PracticalGlowMul : 1.24f;

            float surround01 = Mathf.Clamp01((surroundBright - 0.02f) / 0.98f);
            float blk = 1f - Mathf.Clamp01(blackout01);
            float sunMix = (actNumber == 2) ? Mathf.Clamp01(overExpose01) : 0f;
            float bleachMix = (actNumber == 3) ? Mathf.Clamp01(overExpose01) : 0f;
            bool isFinale = (actNumber == 6);
            _isAct5PlazaRainActive = (actNumber == 5);

            SetFinaleCanopyMaterialActive(isFinale);
            SetDaySkyState(false, 0f);

            // Push global stage-pool masking & sculptural shadow controls to PaperLit / HD2DWetGround / PaperPuppetCard
            Vector3 centerWS = stageRoot != null ? stageRoot.position : new Vector3(0f, 0.86f, 0f);
            float stageScale = stageRoot != null ? Mathf.Max(0.01f, stageRoot.lossyScale.x) : 0.085f;
            Shader.SetGlobalVector("_WeatherStageCenterWS", new Vector4(centerWS.x, centerWS.y, centerWS.z, stageScale));
            Shader.SetGlobalFloat("_WeatherStageFocus", 1.0f);
            Shader.SetGlobalFloat("_WeatherSurroundMin", Mathf.Lerp(0.028f, 1.00f, Mathf.Pow(surround01, 1.15f)));
            Shader.SetGlobalFloat("_WeatherShadowFloorScale", Mathf.Lerp(1.22f, 0.22f, Mathf.Pow(shadowContrast, 0.95f)));
            Shader.SetGlobalFloat("_WeatherWrapScale", Mathf.Lerp(1.18f, 0.28f, shadowContrast));

            Color warmTint = new Color(1.00f, 0.82f, 0.56f);
            Color coolTint = new Color(0.66f, 0.84f, 1.08f);
            Color userKeyTint = colorTempShift >= 0f
                ? Color.Lerp(Color.white, warmTint, Mathf.Clamp01(colorTempShift * 1.35f))
                : Color.Lerp(Color.white, coolTint, -colorTempShift * 0.85f);
            Color spotKeyTint = Color.Lerp(Color.white, userKeyTint, 0.45f);

            Color dirCol = _dirBaseColor;
            float dirInt = _dirBaseIntensity;
            LightShadows dirShadows = LightShadows.Soft;
            float dirShadowStr = Mathf.Lerp(0.50f, 0.82f, shadowContrast);
            float actAzDelta = 0f;
            float actElDelta = 0f;

            float postExp = Mathf.Lerp(-0.02f, 0.08f, Mathf.Clamp01((keyUserMul - 0.8f) / 1.2f));
            float contrast = Mathf.Lerp(0f, 7.5f, shadowContrast);
            float saturation = Mathf.Lerp(1f, 5f, shadowContrast);
            float temp = colorTempShift * 4.5f;
            float vignette = 0.0f;

            Color fogCol = Color.Lerp(new Color(0.015f, 0.014f, 0.018f), new Color(0.042f, 0.044f, 0.056f), surround01);
            float fogDensDiorama = 0.008f;
            float groundWet01 = 0.72f;
            float sceneLightMul = 1.0f;
            float act5DrySpotInt = 0.0f;

            if (actNumber == 2)
            {
                dirCol = Color.Lerp(_dirBaseColor, new Color(1.0f, 0.90f, 0.76f), sunMix);
                dirInt = Mathf.Lerp(_dirBaseIntensity, 1.56f, sunMix);
                actAzDelta = 8f * sunMix;
                actElDelta = -3f * sunMix;

                postExp += 0.05f * sunMix;
                contrast += 1.5f;
                saturation += 1.0f;
                temp += 2.5f * sunMix;

                fogCol = new Color(0.058f, 0.076f, 0.142f);
                groundWet01 = Mathf.Lerp(0.72f, 0.30f, sunMix);
                sceneLightMul = 1.04f;
                SetSunHighlight(0f);
            }
            else if (actNumber == 3)
            {
                dirCol = Color.Lerp(_dirBaseColor, new Color(0.95f, 0.93f, 0.90f), bleachMix);
                dirInt = Mathf.Lerp(_dirBaseIntensity, 1.82f, bleachMix);
                dirShadowStr = Mathf.Max(dirShadowStr, 0.88f);
                actAzDelta = 14f * bleachMix;
                actElDelta = 18f * bleachMix;

                postExp += 0.08f * bleachMix;
                contrast += 4.5f * bleachMix;
                saturation = Mathf.Lerp(saturation, -18f, bleachMix);
                temp -= 3.0f * bleachMix;

                fogCol = Color.Lerp(fogCol, new Color(0.10f, 0.115f, 0.165f), bleachMix);
                groundWet01 = 0.18f;
                sceneLightMul = Mathf.Lerp(1.0f, 1.18f, bleachMix);
                SetSunHighlight(0f);
            }
            else if (actNumber == 4)
            {
                dirInt = _dirBaseIntensity * 0.94f;
                groundWet01 = 0.78f;
                SetSunHighlight(0f);
            }
            else if (actNumber == 5)
            {
                dirInt = _dirBaseIntensity * 0.84f;
                groundWet01 = 0.78f;
                sceneLightMul = 0.86f;
                act5DrySpotInt = 0.16f;
                SetSunHighlight(0f);
            }
            else if (actNumber == 6)
            {
                dirInt = _dirBaseIntensity * 0.98f;
                groundWet01 = 0.78f;
                sceneLightMul = 1.08f;
                act5DrySpotInt = 0.0f;
                SetSunHighlight(0f);
            }
            else
            {
                SetSunHighlight(0f);
            }

            Quaternion dirRot = Quaternion.Euler(Mathf.Clamp(keyElevation + actElDelta, 10f, 82f), keyAzimuth + actAzDelta, 0f);

            bool isBleachOverlay = actNumber == 3 && bleachMix > 0.25f;
            if (_act3BleachOverlay != null) _act3BleachOverlay.enabled = false;
            if (_clockGhostHands != null) _clockGhostHands.SetActive(isBleachOverlay);
            if (_act3GiantScroll != null) _act3GiantScroll.SetActive(false);
            if (_act5FoldedUmbrella != null) _act5FoldedUmbrella.SetActive(false);
            if (_act5RainSplashes != null) _act5RainSplashes.SetActive(actNumber == 5);

            if (_dirKey != null)
            {
                _dirKey.color = dirCol * userKeyTint;
                _dirKey.intensity = dirInt * keyUserMul * 1.04f * blk;
                _dirKey.shadows = (UnityEngine.XR.XRSettings.isDeviceActive && dirShadows == LightShadows.Soft) ? LightShadows.Hard : dirShadows;
                _dirKey.shadowStrength = Mathf.Clamp(dirShadowStr, 0.40f, 0.92f);
                _dirKey.shadowBias = 0.008f;
                _dirKey.shadowNormalBias = 0.06f;
                _dirKey.transform.localRotation = dirRot;
            }
            if (_dirRim != null)
            {
                float rimMul = Mathf.Lerp(1.50f, 0.75f, shadowContrast) * Mathf.Lerp(0.75f, 1.15f, surround01);
                Color rimCol = colorTempShift < 0f
                    ? Color.Lerp(new Color(0.62f, 0.68f, 0.88f), new Color(0.56f, 0.70f, 0.96f), -colorTempShift * 0.5f)
                    : Color.Lerp(new Color(0.66f, 0.70f, 0.86f), new Color(0.74f, 0.74f, 0.84f), Mathf.Clamp01(colorTempShift * 1.2f));
                _dirRim.color = rimCol;
                _dirRim.intensity = Mathf.Min(Mathf.Max(_dirRimBaseIntensity, 0.045f), 0.065f) * rimMul * blk;
            }

            if (_moonMeshRenderer != null)
            {
                if (_moonMpb == null) _moonMpb = new MaterialPropertyBlock();
                if (isFinale)
                {
                    _moonMpb.SetColor("_BaseColor", new Color(1.0f, 0.98f, 0.92f));
                    _moonMpb.SetColor("_EmissionColor", new Color(2.95f, 2.78f, 2.35f, 1.0f));
                    _moonMeshRenderer.SetPropertyBlock(_moonMpb);
                }
                else
                {
                    _moonMeshRenderer.SetPropertyBlock(null);
                }
            }

            // Warm-hearth translucent twilight ambient: cozy honey-lantern horizontal/ground bounce + gentle starry twilight sky (zero cold ice, zero muddy brown)
            float ambientScale = Mathf.Lerp(1.38f, 0.62f, shadowContrast) * Mathf.Lerp(0.48f, 1.00f, surround01);
            Color nightSky = new Color(0.219f, 0.211f, 0.258f);
            Color nightEq = new Color(0.270f, 0.203f, 0.145f);
            Color nightGnd = new Color(0.184f, 0.141f, 0.102f);
            if (actNumber == 2)
            {
                RenderSettings.ambientSkyColor = Color.Lerp(nightSky, new Color(0.14f, 0.16f, 0.24f), sunMix) * ambientScale * blk;
                RenderSettings.ambientEquatorColor = Color.Lerp(nightEq, new Color(0.18f, 0.14f, 0.13f), sunMix) * ambientScale * blk;
                RenderSettings.ambientGroundColor = nightGnd * ambientScale * blk;
            }
            else if (actNumber == 3)
            {
                RenderSettings.ambientSkyColor = Color.Lerp(nightSky, new Color(0.20f, 0.20f, 0.22f), bleachMix) * ambientScale * blk;
                RenderSettings.ambientEquatorColor = Color.Lerp(nightEq, new Color(0.22f, 0.22f, 0.24f), bleachMix) * ambientScale * blk;
                RenderSettings.ambientGroundColor = nightGnd * ambientScale * blk;
            }
            else if (actNumber == 5)
            {
                RenderSettings.ambientSkyColor = nightSky * 0.88f * ambientScale * blk;
                RenderSettings.ambientEquatorColor = nightEq * 0.92f * ambientScale * blk;
                RenderSettings.ambientGroundColor = nightGnd * ambientScale * blk;
            }
            else
            {
                RenderSettings.ambientSkyColor = nightSky * ambientScale * blk;
                RenderSettings.ambientEquatorColor = nightEq * ambientScale * blk;
                RenderSettings.ambientGroundColor = nightGnd * ambientScale * blk;
            }

            float fillMul = Mathf.Lerp(1.55f, 0.62f, shadowContrast);
            float hallMul = Mathf.Lerp(0.015f, 2.50f, surround01);
            float apronMul = Mathf.Lerp(0.06f, 1.65f, surround01);
            float backdropMul = Mathf.Lerp(0.75f, 1.25f, surround01);

            var computedDioramaInts = new Dictionary<string, float>(_baseLights.Count);
            foreach (var kv in _baseLights)
            {
                string lname = kv.Key;
                BaseLightSpec spec = kv.Value;
                if (spec.light != null) spec.light.transform.localPosition = spec.baseLocalPos;
                Color col = spec.baseColor;
                float rng = spec.baseRangeDiorama;
                float mul = sceneLightMul;

                if (lname == "Spot_Act5_DryCircle")
                {
                    float dryInt = act5DrySpotInt * practicalMul * blk;
                    computedDioramaInts[lname] = dryInt;
                    SetScaledLightParams(spec.light, col * spotKeyTint, 0.78f, dryInt);
                    continue;
                }
                if (lname == "Point_Act5_HeroFill")
                {
                    float fillInt = (actNumber == 5 ? 0.018f : 0.0f) * practicalMul * blk;
                    computedDioramaInts[lname] = fillInt;
                    SetScaledLightParams(spec.light, col, 1.15f, fillInt);
                    continue;
                }

                bool isHeroSpot = lname == "Spot_Pool_PlazaCenter" || lname == "Spot_Pool_A01Workshop" || lname == "Spot_Pool_BR1Bridge";
                bool isFillLight = lname == "Spot_WarmWest" || lname == "Spot_CoolPlaza" || lname == "Point_SkyWarmBounce";
                bool isPractical = lname.Contains("Desk") || lname.Contains("Workshop") || lname.Contains("Spill") ||
                                   lname.Contains("Warm") || lname.StartsWith("Spot_Lamp_", StringComparison.Ordinal) ||
                                   lname == "Point_UmbrellaHero";

                if (isHeroSpot)
                {
                    mul *= keyUserMul;
                    col *= spotKeyTint;
                    if (spec.light != null && spec.light.shadows != LightShadows.None)
                    {
                        spec.light.shadowStrength = Mathf.Clamp(Mathf.Lerp(0.48f, 0.80f, shadowContrast), 0.40f, 0.88f);
                    }
                }
                else if (lname == "Point_HallSoftWarm")
                {
                    mul *= hallMul;
                }
                else if (lname.StartsWith("Point_CurtainGraze_", StringComparison.Ordinal))
                {
                    mul *= Mathf.Lerp(0.72f, 1.45f, surround01);
                }
                else if (lname.StartsWith("Point_HallGallery_", StringComparison.Ordinal) ||
                         lname == "Point_BoothWarmAccent" ||
                         lname.StartsWith("Point_CeilingWash_", StringComparison.Ordinal))
                {
                    mul *= Mathf.Lerp(0.48f, 1.55f, surround01);
                }
                else if (lname.StartsWith("Point_ApronFoot_", StringComparison.Ordinal))
                {
                    mul *= apronMul;
                }
                else if (lname == "Point_BackstageForestFill")
                {
                    mul *= backdropMul;
                }
                else if (isFillLight)
                {
                    mul *= fillMul;
                }
                else if (isPractical)
                {
                    mul *= practicalMul;
                }

                // Prevent inverse-square face overexposure on Xiaoman & Xiaoxia right beneath Point_UmbrellaHero
                if (lname == "Point_UmbrellaHero")
                {
                    mul *= 0.13f;
                }

                if (actNumber == 1)
                {
                    if (lname == "Spot_Pool_PlazaCenter") mul *= 0.85f;
                    else if (lname == "Spot_Pool_A01Workshop") mul *= 0.45f;
                    else if (lname == "Point_A01_DeskHero") mul *= 1.15f;
                    else if (lname == "Point_WorkshopWest" || lname == "Point_A01_WarmSpill") mul *= 0.08f;
                }
                else if (actNumber == 2)
                {
                    if (lname == "Spot_WarmWest") { col = Color.Lerp(spec.baseColor, new Color(1.0f, 0.90f, 0.76f), sunMix); mul *= Mathf.Lerp(1f, 0.60f, sunMix); }
                    else if (lname == "Point_SkyWarmBounce") mul *= Mathf.Lerp(1f, 0.70f, sunMix);
                    else if (lname == "Point_BackstageForestFill") { col = Color.Lerp(spec.baseColor, new Color(0.62f, 0.72f, 0.88f), sunMix); mul *= Mathf.Lerp(1f, 1.35f, sunMix); }
                    else if (lname == "Point_HallSoftWarm") mul *= Mathf.Lerp(1f, 1.20f, sunMix);
                    else if (lname == "Spot_Pool_A01Workshop" || lname == "Point_A01_DeskHero" || lname == "Point_WorkshopWest" || lname == "Point_A01_WarmSpill") mul *= 0.12f;
                }
                else if (actNumber == 3)
                {
                    if (lname == "Spot_WarmWest") { col = Color.Lerp(spec.baseColor, new Color(0.96f, 0.98f, 1.0f), bleachMix); mul *= Mathf.Lerp(1f, 1.45f, bleachMix); }
                    else if (lname == "Point_SkyWarmBounce") { col = Color.Lerp(spec.baseColor, Color.white, bleachMix); mul *= Mathf.Lerp(1f, 2.00f, bleachMix); }
                    else if (lname == "Point_C01_WarmSpill") mul *= 1.40f;
                    else if (lname == "Spot_Pool_A01Workshop" || lname == "Point_A01_DeskHero" || lname == "Point_WorkshopWest" || lname == "Point_A01_WarmSpill") mul *= 0.12f;
                }
                else if (actNumber == 4)
                {
                    if (lname == "Spot_WarmWest") mul *= 0.85f;
                    else if (lname == "Spot_CoolPlaza") mul *= 1.05f;
                }
                else if (actNumber == 5)
                {
                    if (lname == "Point_UmbrellaHero") mul *= 0.65f;
                    else if (lname == "Point_HallSoftWarm") mul *= 0.45f;
                }

                float finalDioInt = spec.baseIntensityDiorama * mul * blk;
                computedDioramaInts[lname] = finalDioInt;
                SetScaledLightParams(spec.light, col, rng, finalDioInt);
            }

            _flameLamps.Clear();
            int flameIdx = 0;
            foreach (var kv in _baseLights)
            {
                if (kv.Value == null || kv.Value.light == null) continue;
                if (!TryGetFlameLightSpec(kv.Key, out var prof, out float intAmp, out float colAmp, out float posJitter, out float speedMul)) continue;
                float flameDioInt = computedDioramaInts.TryGetValue(kv.Key, out float dioInt)
                    ? dioInt
                    : kv.Value.baseIntensityDiorama;
                _flameLamps.Add(new FlameLightEntry
                {
                    light = kv.Value.light,
                    name = kv.Key,
                    profile = prof,
                    seed = 3.17f + flameIdx * 11.43f,
                    baseIntensityDiorama = flameDioInt,
                    baseColor = kv.Value.light.color,
                    baseLocalPos = kv.Value.baseLocalPos,
                    intensityAmp = intAmp,
                    colorShiftAmp = colAmp,
                    posJitterStage = posJitter,
                    speedMul = speedMul
                });
                flameIdx++;
            }

            // Modulate surrounding room / plinth / velvet wings / far paper horizon cleanly (HDRP-matched warm readability)
            bool isHdrpSurround = true;
            float exRoomAlbedoScale = (isHdrpSurround ? Mathf.Lerp(0.72f, 0.96f, surround01) : Mathf.Lerp(0.35f, 0.96f, surround01)) * blk;
            if (_exhibitionMpb == null) _exhibitionMpb = new MaterialPropertyBlock();
            for (int i = 0; i < _exhibitionDarkRenderers.Count; i++)
            {
                var r = _exhibitionDarkRenderers[i];
                if (r == null) continue;
                _exhibitionMpb.Clear();
                _exhibitionMpb.SetColor("_BaseColor", _exhibitionDarkBaseCols[i] * exRoomAlbedoScale);
                if (i < _exhibitionDarkHasEmit.Count && _exhibitionDarkHasEmit[i])
                {
                    float exEmitMul = isHdrpSurround ? Mathf.Lerp(0.75f, 1.00f, surround01) : Mathf.Lerp(0.38f, 1.00f, surround01);
                    Color emScaled = _exhibitionDarkBaseEmits[i] * exEmitMul * blk;
                    _exhibitionMpb.SetColor("_EmissiveColor", emScaled);
                    _exhibitionMpb.SetColor("_EmissionColor", emScaled);
                }
                r.SetPropertyBlock(_exhibitionMpb);
            }

            float exLightScale = (isHdrpSurround ? Mathf.Lerp(0.82f, 1.18f, surround01) : Mathf.Lerp(0.55f, 1.00f, surround01)) * blk;
            if (isHdrpSurround && stageController != null && stageController.IsHallDoubleScaleActive)
            {
                exLightScale *= 2.20f;
            }
            for (int i = 0; i < _exhibitionLights.Count; i++)
            {
                var xl = _exhibitionLights[i];
                if (xl == null) continue;
                xl.intensity = _exhibitionLightBaseInts[i] * exLightScale;
            }

            for (int i = 0; i < _surroundMatStates.Count; i++)
            {
                var st = _surroundMatStates[i];
                if (st.mat == null) continue;
                float effectiveFloor = st.darkFloorScale;
                if (isHdrpSurround)
                {
                    effectiveFloor = st.isHallOrWoodTrim
                        ? Mathf.Clamp(st.darkFloorScale, 0.56f, 0.66f)
                        : Mathf.Clamp(st.darkFloorScale, 0.58f, 0.68f);
                }
                float matScale = Mathf.Lerp(effectiveFloor, 1.00f, surround01) * blk;
                st.mat.SetColor("_BaseColor", st.origBaseColor * matScale);
                if (st.hasEmission)
                {
                    if (st.mat.HasProperty("_EmissiveColor")) st.mat.SetColor("_EmissiveColor", st.origEmissionColor * matScale);
                    if (st.mat.HasProperty("_EmissionColor")) st.mat.SetColor("_EmissionColor", st.origEmissionColor * matScale);
                }
                if (st.hasSheen)
                {
                    st.mat.SetColor("_SheenColor", st.origSheenColor * matScale);
                }
                if (st.hasTrim)
                {
                    st.mat.SetColor("_TrimColor", st.origTrimColor * matScale);
                }
            }

            if (_forestCardRenderers.Count > 0)
            {
                if (_forestMpb == null) _forestMpb = new MaterialPropertyBlock();
                float forestScale = Mathf.Lerp(0.34f, 1.00f, surround01) * blk;
                _forestMpb.SetColor("_BaseColor", new Color(0.72f, 0.78f, 0.88f, 1f) * forestScale);
                _forestMpb.SetColor("_EmissionColor", new Color(0.06f, 0.10f, 0.20f) * forestScale);
                for (int i = 0; i < _forestCardRenderers.Count; i++)
                {
                    var mr = _forestCardRenderers[i];
                    if (mr != null) mr.SetPropertyBlock(_forestMpb);
                }
            }

            if (_finaleUmbrellaWarmLight != null)
            {
                _finaleUmbrellaWarmLight.intensity = 2.60f * practicalMul * blk;
            }
            if (_finaleUmbrellaInnerGlow != null)
            {
                _finaleUmbrellaInnerGlow.intensity = 0.62f * practicalMul * blk;
            }

            ApplyVolumeOverrides(postExp, contrast, saturation, temp, vignette);
            float wetInt = (actNumber == 3 ? 0.06f : (actNumber == 2 ? 0.08f : 0.10f)) * practicalMul;
            SetWetReflectionIntensity(wetInt * blk);
            ApplyGroundWetness(groundWet01, actNumber == 2 ? sunMix : 0f);
            stageController?.SetActFog(fogCol * blk, fogDensDiorama);

            // Stage Spot Beam volumetric cones per act + SpotBeamIntensity + StageColorTemp control
            CacheVolumetricSpotBeams();
            bool isHdrpPipeline = true;
            float baseBeamInt = (actNumber == 3 ? 0.62f : (actNumber == 0 || actNumber == 1 ? 0.56f : (actNumber == 5 ? 0.52f : 0.48f)));
            float beamInt = baseBeamInt * spotBeamMul * blk;
            float temp01 = Mathf.Clamp01((colorTempShift + 1f) * 0.5f);

            int volCount = _volWarmOuterBeams.Count + _volWarmInnerBeams.Count + _volMoonOuterBeams.Count + _volMoonInnerBeams.Count;
            if (volCount > 0)
            {
                if (_spotBeamMpb == null) _spotBeamMpb = new MaterialPropertyBlock();
                if (stageSpotBeamsRenderer != null && stageSpotBeamsRenderer.enabled)
                {
                    stageSpotBeamsRenderer.enabled = false;
                }

                void ApplyVolLayer(List<MeshRenderer> list, Material rtMat, Color baseCol, Color coreCol, float intensity)
                {
                    if (Application.isPlaying && rtMat != null)
                    {
                        rtMat.SetColor("_BaseColor", baseCol);
                        rtMat.SetColor("_CoreColor", coreCol);
                        rtMat.SetFloat("_Intensity", intensity);
                        for (int i = 0; i < list.Count; i++)
                        {
                            var r = list[i];
                            if (r == null) continue;
                            r.SetPropertyBlock(null);
                            r.enabled = intensity > 0.002f;
                        }
                    }
                    else
                    {
                        _spotBeamMpb.SetColor("_BaseColor", baseCol);
                        _spotBeamMpb.SetColor("_CoreColor", coreCol);
                        _spotBeamMpb.SetFloat("_Intensity", intensity);
                        for (int i = 0; i < list.Count; i++)
                        {
                            var r = list[i];
                            if (r == null) continue;
                            r.enabled = intensity > 0.002f;
                            if (r.enabled) r.SetPropertyBlock(_spotBeamMpb);
                        }
                    }
                }

                if (isHdrpPipeline)
                {
                    // Cohesive warm theatrical champagne & soft pearl-ivory shafts (zero harsh blue wash)
                    Color wOutBase = new Color(1.00f, 0.88f, 0.62f, 0.16f);
                    Color wOutCore = new Color(1.00f, 0.95f, 0.80f, 1.0f);
                    Color wInBase  = new Color(1.00f, 0.92f, 0.72f, 0.13f);
                    Color wInCore  = new Color(1.00f, 0.97f, 0.86f, 1.0f);
                    Color mOutBase = new Color(0.96f, 0.91f, 0.80f, 0.12f);
                    Color mOutCore = new Color(1.00f, 0.97f, 0.89f, 1.0f);
                    Color mInBase  = new Color(0.98f, 0.94f, 0.84f, 0.10f);
                    Color mInCore  = new Color(1.00f, 0.98f, 0.92f, 1.0f);

                    ApplyVolLayer(_volWarmOuterBeams, _rtWarmOuterMat, wOutBase, wOutCore, beamInt * 1.55f);
                    ApplyVolLayer(_volWarmInnerBeams, _rtWarmInnerMat, wInBase, wInCore, beamInt * 1.25f);
                    ApplyVolLayer(_volMoonOuterBeams, _rtMoonOuterMat, mOutBase, mOutCore, beamInt * 1.15f);
                    ApplyVolLayer(_volMoonInnerBeams, _rtMoonInnerMat, mInBase, mInCore, beamInt * 0.90f);
                }
                else
                {
                    Color wOutBase = Color.Lerp(new Color(0.84f, 0.87f, 0.94f), new Color(1.00f, 0.79f, 0.48f), temp01);
                    wOutBase.a = _warmOuterBaseAlpha;
                    Color wOutCore = Color.Lerp(new Color(0.92f, 0.95f, 1.00f), new Color(1.00f, 0.90f, 0.70f), temp01);

                    Color wInBase = Color.Lerp(new Color(0.90f, 0.92f, 0.98f), new Color(1.00f, 0.86f, 0.62f), temp01);
                    wInBase.a = _warmInnerBaseAlpha;
                    Color wInCore = Color.Lerp(new Color(0.95f, 0.97f, 1.00f), new Color(1.00f, 0.95f, 0.80f), temp01);

                    Color mOutBase = Color.Lerp(new Color(0.68f, 0.80f, 0.98f), new Color(0.86f, 0.90f, 0.97f), temp01);
                    mOutBase.a = _moonOuterBaseAlpha;
                    Color mOutCore = Color.Lerp(new Color(0.84f, 0.91f, 1.00f), new Color(0.94f, 0.96f, 1.00f), temp01);

                    Color mInBase = Color.Lerp(new Color(0.78f, 0.88f, 1.00f), new Color(0.92f, 0.94f, 0.98f), temp01);
                    mInBase.a = _moonInnerBaseAlpha;
                    Color mInCore = Color.Lerp(new Color(0.90f, 0.95f, 1.00f), new Color(0.97f, 0.98f, 1.00f), temp01);

                    ApplyVolLayer(_volWarmOuterBeams, _rtWarmOuterMat, wOutBase, wOutCore, beamInt);
                    ApplyVolLayer(_volWarmInnerBeams, _rtWarmInnerMat, wInBase, wInCore, beamInt * 0.82f);
                    ApplyVolLayer(_volMoonOuterBeams, _rtMoonOuterMat, mOutBase, mOutCore, beamInt * 0.76f);
                    ApplyVolLayer(_volMoonInnerBeams, _rtMoonInnerMat, mInBase, mInCore, beamInt * 0.62f);
                }
            }
            else if (stageSpotBeamsRenderer != null)
            {
                if (_runtimeSpotBeamMats == null)
                {
                    var src = stageSpotBeamsRenderer.sharedMaterials;
                    _runtimeSpotBeamMats = new Material[src.Length];
                    for (int i = 0; i < src.Length; i++)
                    {
                        _runtimeSpotBeamMats[i] = src[i] != null ? new Material(src[i]) : null;
                    }
                    stageSpotBeamsRenderer.sharedMaterials = _runtimeSpotBeamMats;
                }
                for (int i = 0; i < _runtimeSpotBeamMats.Length; i++)
                {
                    var m = _runtimeSpotBeamMats[i];
                    if (m == null) continue;
                    if (m.HasProperty("_Intensity"))
                    {
                        m.SetFloat("_Intensity", beamInt * 0.25f);
                    }
                }
            }

            stageController?.UpdatePhotometricLights();
            if (Application.isPlaying)
            {
                ApplyFlameLightFlicker(_lastFlickerTime, _lastFlickerGust);
            }
        }

        private static void DestroyImmediateOrRuntime(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private static Texture2D BuildStreakTexture(int w, int h, Color tint)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < h; y++)
            {
                float ny = (float)y / (h - 1);
                float vy = Mathf.Sin(ny * Mathf.PI);
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs((x - (w - 1) * 0.5f) / ((w - 1) * 0.5f));
                    float vx = Mathf.Clamp01(1f - nx);
                    float a = Mathf.Pow(vx, 3.2f) * vy * tint.a;
                    tex.SetPixel(x, y, new Color(tint.r, tint.g, tint.b, a));
                }
            }
            tex.Apply();
            return tex;
        }

        public void SetAct4GripPaw(Transform handlePivot, bool active)
        {
            if (handlePivot == null) return;
            Transform existing = _act4GripPaw != null ? _act4GripPaw.transform : handlePivot.Find("Act4_XiaomanGripPaw");
            if (!active)
            {
                if (existing != null) existing.gameObject.SetActive(false);
                return;
            }
            if (existing == null)
            {
                var pawRoot = new GameObject("Act4_XiaomanGripPaw");
                pawRoot.transform.SetParent(handlePivot, false);
                pawRoot.transform.localPosition = new Vector3(0f, 0.04f, 0f);
                pawRoot.transform.localRotation = Quaternion.identity;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                var pawMat = new Material(lit);
                pawMat.SetColor("_BaseColor", new Color(0.84f, 0.72f, 0.56f));
                pawMat.SetFloat("_Smoothness", 0.08f);
                var cuffMat = new Material(lit);
                cuffMat.SetColor("_BaseColor", new Color(0.14f, 0.21f, 0.34f));
                cuffMat.SetFloat("_Smoothness", 0.08f);

                var paw = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                paw.name = "TabbyPawGrip";
                paw.transform.SetParent(pawRoot.transform, false);
                paw.transform.localPosition = Vector3.zero;
                paw.transform.localScale = new Vector3(0.085f, 0.072f, 0.085f);
                if (paw.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(paw.GetComponent<Collider>());
                var pmr = paw.GetComponent<MeshRenderer>();
                pmr.sharedMaterial = pawMat;
                pmr.shadowCastingMode = ShadowCastingMode.Off;

                var cuff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cuff.name = "NavyCoatCuff";
                cuff.transform.SetParent(pawRoot.transform, false);
                cuff.transform.localPosition = new Vector3(0.065f, -0.055f, 0.02f);
                cuff.transform.localRotation = Quaternion.Euler(0f, 0f, 48f);
                cuff.transform.localScale = new Vector3(0.088f, 0.075f, 0.075f);
                if (cuff.GetComponent<Collider>() != null) DestroyImmediateOrRuntime(cuff.GetComponent<Collider>());
                var cmr = cuff.GetComponent<MeshRenderer>();
                cmr.sharedMaterial = cuffMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;

                _act4GripPaw = pawRoot;
            }
            else
            {
                _act4GripPaw = existing.gameObject;
                _act4GripPaw.SetActive(true);
            }
        }

        private static Texture2D BuildSplashRingTexture(int size, Color tint)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float arcBreak = Mathf.SmoothStep(0.15f, 0.90f, 0.5f + 0.5f * Mathf.Sin(ang * 3f + 0.9f) * Mathf.Cos(ang * 2f - 0.4f));
                float ring = Mathf.Exp(-Mathf.Pow((d - 0.66f) / 0.14f, 2f)) * arcBreak;
                float outer = Mathf.Exp(-Mathf.Pow((d - 0.86f) / 0.10f, 2f)) * 0.45f * Mathf.SmoothStep(0.3f, 0.95f, Mathf.Sin(ang * 4f + 2.1f));
                float dot = Mathf.Exp(-d * d * 18f) * 0.60f;
                float a = Mathf.Clamp01(ring + outer + dot) * tint.a;
                tex.SetPixel(x, y, new Color(tint.r, tint.g, tint.b, a));
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildSoftDotTexture(int size, Color tint)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                float a = Mathf.SmoothStep(1f, 0.25f, d) * tint.a;
                tex.SetPixel(x, y, new Color(tint.r, tint.g, tint.b, a));
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildFeatheredPaperCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float paperNoise = Mathf.PerlinNoise(x * 0.11f + 3.1f, y * 0.11f + 7.4f);
                float fiber = Mathf.PerlinNoise(x * 0.35f, y * 0.06f) * 0.14f;
                Color warmPaper = Color.Lerp(new Color(0.84f, 0.74f, 0.56f), new Color(0.98f, 0.90f, 0.72f), Mathf.Clamp01(paperNoise + fiber));
                tex.SetPixel(x, y, new Color(warmPaper.r, warmPaper.g, warmPaper.b, 1f));
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildSunNoteTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.08f, y * 0.08f);
                Color col = Color.Lerp(new Color(0.92f, 0.86f, 0.72f), new Color(0.98f, 0.93f, 0.82f), n);
                bool border = x < 8 || x > w - 9 || y < 8 || y > h - 9;
                if (border) col *= 0.78f;
                tex.SetPixel(x, y, col);
            }
            Color ink = new Color(0.24f, 0.20f, 0.18f);
            Color gold = new Color(0.92f, 0.64f, 0.16f);

            DrawRect(tex, 68, 28, 124, 120, ink, 4);
            DrawLine(tex, 62, 120, 96, 158, ink, 4);
            DrawLine(tex, 130, 120, 96, 158, ink, 4);
            DrawCircle(tex, 96, 94, 16, ink, 3);
            DrawLine(tex, 96, 94, 96, 106, ink, 3);
            DrawLine(tex, 96, 94, 106, 94, ink, 3);

            DrawCircleFilled(tex, 186, 132, 20, gold);
            for (int a = 0; a < 8; a++)
            {
                float ang = a * Mathf.PI * 0.25f;
                DrawLine(tex,
                    186 + Mathf.RoundToInt(Mathf.Cos(ang) * 24),
                    132 + Mathf.RoundToInt(Mathf.Sin(ang) * 24),
                    186 + Mathf.RoundToInt(Mathf.Cos(ang) * 34),
                    132 + Mathf.RoundToInt(Mathf.Sin(ang) * 34), gold, 3);
            }
            DrawLine(tex, 140, 62, 198, 62, ink, 3);
            DrawLine(tex, 140, 44, 198, 44, ink, 3);
            tex.Apply();
            return tex;
        }

        private static void DrawRect(Texture2D tex, int x0, int y0, int x1, int y1, Color c, int thick)
        {
            DrawLine(tex, x0, y0, x1, y0, c, thick);
            DrawLine(tex, x1, y0, x1, y1, c, thick);
            DrawLine(tex, x1, y1, x0, y1, c, thick);
            DrawLine(tex, x0, y1, x0, y0, c, thick);
        }

        private static void DrawCircle(Texture2D tex, int cx, int cy, int r, Color c, int thick)
        {
            for (int a = 0; a < 72; a++)
            {
                float t0 = a * Mathf.PI * 2f / 72f;
                float t1 = (a + 1) * Mathf.PI * 2f / 72f;
                DrawLine(tex,
                    cx + Mathf.RoundToInt(Mathf.Cos(t0) * r), cy + Mathf.RoundToInt(Mathf.Sin(t0) * r),
                    cx + Mathf.RoundToInt(Mathf.Cos(t1) * r), cy + Mathf.RoundToInt(Mathf.Sin(t1) * r), c, thick);
            }
        }

        private static void DrawCircleFilled(Texture2D tex, int cx, int cy, int r, Color c)
        {
            for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (x >= 0 && x < tex.width && y >= 0 && y < tex.height)
                {
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) tex.SetPixel(x, y, c);
                }
            }
        }

        private static void DrawLine(Texture2D tex, int x0, int y0, int x1, int y1, Color c, int thick)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) + 1;
            int ht = thick / 2;
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                for (int dy = -ht; dy <= ht; dy++)
                for (int dx = -ht; dx <= ht; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px >= 0 && px < tex.width && py >= 0 && py < tex.height) tex.SetPixel(px, py, c);
                }
            }
        }

        private static Mesh BuildSegmentedSheetMesh(float w, float h, int segs)
        {
            var m = new Mesh();
            int rows = segs + 1;
            var verts = new Vector3[rows * 2];
            var uvs = new Vector2[rows * 2];
            var tris = new int[segs * 6];
            for (int r = 0; r < rows; r++)
            {
                float ny = (float)r / segs;
                float py = Mathf.Lerp(-h * 0.5f, h * 0.5f, ny);
                verts[r * 2 + 0] = new Vector3(-w * 0.5f, py, 0f);
                verts[r * 2 + 1] = new Vector3(w * 0.5f, py, 0f);
                uvs[r * 2 + 0] = new Vector2(0f, ny);
                uvs[r * 2 + 1] = new Vector2(1f, ny);
            }
            for (int s = 0; s < segs; s++)
            {
                int i = s * 2;
                int b = s * 6;
                tris[b + 0] = i; tris[b + 1] = i + 2; tris[b + 2] = i + 1;
                tris[b + 3] = i + 1; tris[b + 4] = i + 2; tris[b + 5] = i + 3;
            }
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            return m;
        }

        private static Mesh BuildInvertedConeMesh(float rTop, float rBot, float height, int segs)
        {
            int radSegs = Mathf.Max(48, segs);
            const int rings = 12;
            int cols = radSegs + 1;
            int rows = rings + 1;
            var verts = new Vector3[rows * cols];
            var norms = new Vector3[rows * cols];
            var uvs = new Vector2[rows * cols];
            var tris = new int[rings * radSegs * 6];

            float slopeY = (rBot - rTop) / Mathf.Max(0.01f, height);
            for (int r = 0; r < rows; r++)
            {
                float v = (float)r / rings;
                float y = -v * height;
                float rad = Mathf.Lerp(rTop, rBot, v);
                for (int i = 0; i < cols; i++)
                {
                    float u = (float)i / radSegs;
                    float a = u * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    int idx = r * cols + i;
                    verts[idx] = new Vector3(ca * rad, y, sa * rad);
                    norms[idx] = new Vector3(ca, slopeY, sa).normalized;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int ti = 0;
            for (int r = 0; r < rings; r++)
            {
                for (int i = 0; i < radSegs; i++)
                {
                    int v00 = r * cols + i;
                    int v01 = v00 + 1;
                    int v10 = v00 + cols;
                    int v11 = v10 + 1;
                    tris[ti++] = v00; tris[ti++] = v01; tris[ti++] = v10;
                    tris[ti++] = v01; tris[ti++] = v11; tris[ti++] = v10;
                }
            }

            var m = new Mesh { name = "SunFollowBeamConeMesh" };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        private void CacheVolumetricSpotBeams()
        {
            if (_spotBeamMpb == null) _spotBeamMpb = new MaterialPropertyBlock();
            if (_volSpotBeamsRoot == null && stageRoot != null)
            {
                _volSpotBeamsRoot = stageRoot.Find("Stage_VolumetricSpotBeams");
            }
            if (_volSpotBeamsRoot == null) return;
            if (_volWarmOuterBeams.Count + _volWarmInnerBeams.Count + _volMoonOuterBeams.Count + _volMoonInnerBeams.Count > 0)
            {
                if (stageSpotBeamsRenderer != null && stageSpotBeamsRenderer.enabled)
                {
                    stageSpotBeamsRenderer.enabled = false;
                }
                return;
            }

            Material EnsureRtMat(ref Material rtMat, Material src, ref float alphaOut)
            {
                if (src == null) return null;
                if (src.HasProperty("_BaseColor"))
                {
                    alphaOut = src.GetColor("_BaseColor").a;
                }
                if (!Application.isPlaying) return src;
                if (rtMat == null)
                {
                    rtMat = new Material(src) { name = src.name + "_RuntimeBeam" };
                }
                return rtMat;
            }

            foreach (var mr in _volSpotBeamsRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.sharedMaterial == null) continue;
                string mn = mr.sharedMaterial.name;
                bool isMoon = mn.IndexOf("Moon", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isInner = mn.IndexOf("Inner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               mr.name.IndexOf("Inner", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isMoon && isInner)
                {
                    var m = EnsureRtMat(ref _rtMoonInnerMat, mr.sharedMaterial, ref _moonInnerBaseAlpha);
                    if (Application.isPlaying && m != null) mr.sharedMaterial = m;
                    _volMoonInnerBeams.Add(mr);
                }
                else if (isMoon)
                {
                    var m = EnsureRtMat(ref _rtMoonOuterMat, mr.sharedMaterial, ref _moonOuterBaseAlpha);
                    if (Application.isPlaying && m != null) mr.sharedMaterial = m;
                    _volMoonOuterBeams.Add(mr);
                }
                else if (isInner)
                {
                    var m = EnsureRtMat(ref _rtWarmInnerMat, mr.sharedMaterial, ref _warmInnerBaseAlpha);
                    if (Application.isPlaying && m != null) mr.sharedMaterial = m;
                    _volWarmInnerBeams.Add(mr);
                }
                else
                {
                    var m = EnsureRtMat(ref _rtWarmOuterMat, mr.sharedMaterial, ref _warmOuterBaseAlpha);
                    if (Application.isPlaying && m != null) mr.sharedMaterial = m;
                    _volWarmOuterBeams.Add(mr);
                }
            }

            if (stageSpotBeamsRenderer != null && (_volWarmOuterBeams.Count + _volMoonOuterBeams.Count) > 0)
            {
                stageSpotBeamsRenderer.enabled = false;
            }
        }
    }
}
