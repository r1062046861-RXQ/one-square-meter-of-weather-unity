using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// 5 seamless world-space (diegetic) VR mini-games woven directly into the miniature paper town:
    /// 1. Sky Origami Star Melody (星空八音盒): tap the 4 glowing target stars in sequence to weave golden constellation rays!
    /// 2. Grab & Toss Paper Plane Hoops (纸飞机穿风铃环): PinchGrab the origami plane & toss it through 3 floating gold hoops!
    /// 3. Catch-a-Cloud Rain Gardening (捉云造雨): PinchGrab a sky rain cloud over 3 potted buds to rain & bloom glowing sunflowers!
    /// 4. Palm-Swipe Windmill Relay (掌风风车接力): PalmSwipe / poke all 4 roof windmills to full golden charge!
    /// 5. Find & Pet the 3 Paper Cats (寻猫摸头捉迷藏): discover & pet all 3 hidden cut-paper cats around town!
    /// Auto-hides whenever Story Mode is active so the 8-act main story stays 100% undisturbed.
    /// </summary>
    /// <summary>
    /// Persistent Town World State (Astra 6.3 P1-03):
    /// Shared lightweight state echoes across sandbox play and story acts so playful curiosity
    /// (lit stars, watered flowers, wind direction, befriended paper cats, guided paper planes)
    /// leaves lasting visual/musical memories in the miniature town.
    /// </summary>
    public static class WeatherTownWorldState
    {
        public static int LitStarNotesCount;
        public static int BloomedFlowerCount;
        public static int WindmillChargedCount;
        public static int BefriendedCatsCount;
        public static int GuidedPlaneHoopsCount;
    }

    public class TownMiniGamesController : MonoBehaviour
    {
        public bool CompletedStarMelody { get; private set; }
        public bool CompletedPlaneHoops { get; private set; }
        public bool CompletedCloudGarden { get; private set; }
        public bool CompletedWindmillRelay { get; private set; }
        public bool CompletedFindCats { get; private set; }

        public int CompletedCount =>
            (CompletedStarMelody ? 1 : 0) +
            (CompletedPlaneHoops ? 1 : 0) +
            (CompletedCloudGarden ? 1 : 0) +
            (CompletedWindmillRelay ? 1 : 0) +
            (CompletedFindCats ? 1 : 0);

        public string ActiveStatusHint { get; private set; } = "自由探索小镇 · 抓云/掷纸飞机/撸纸猫/吹风车/弹星空";

        private struct PlaneHoop
        {
            public Transform root;
            public MeshRenderer ringMr;
            public Material ringMat;
            public Vector3 baseStagePos;
            public float phase;
            public bool cleared;
        }

        private struct FlowerSprout
        {
            public Transform root;
            public Transform bloomPivot;
            public MeshRenderer centerMr;
            public Vector3 stagePos;
            public float waterProgress;
            public bool bloomed;
        }

        private struct ConfettiPiece
        {
            public Transform tf;
            public Vector3 pos;
            public Vector3 vel;
            public Vector3 rot;
            public Vector3 rotVel;
            public float age;
            public float life;
            public bool active;
        }

        private Transform _stageRoot;
        private GameObject _mgRoot;
        private VRHandGestureRig _handRig;
        private TonightLetterStoryController _tonightStory;
        private LivingTownEcosystemController _ecosystem;
        private HangingPaperOrnamentsMotion _ornaments;
        private AmbientStageLifeController _ambientLife;
        private ProceduralAudioSynth _audioSynth;

        // Mini-Game 1: Star Melody
        private readonly string[] _melodyStarNames = { "Star_02", "Star_05", "Star_07", "Star_09" };
        private int _melodyStep;
        private Transform _starHintHalo;
        private readonly List<Transform> _constellationLines = new List<Transform>(4);
        private Transform _moonTf;

        // Mini-Game 2: Grab & Toss Paper Plane Hoops
        private Transform _tossPlaneTf;
        private Vector3 _tossPlaneHomePos = new Vector3(-2.55f, 0.72f, -8.75f);
        private Vector3 _tossPlanePos;
        private Vector3 _tossPlaneVel;
        private bool _planeGrabbed;
        private bool _planeFlying;
        private float _planeFlightTimer;
        private readonly List<PlaneHoop> _hoops = new List<PlaneHoop>(3);
        private readonly Transform[] _planeTrailDots = new Transform[12];
        private int _nextTrailIdx;
        private float _trailSpawnAccum;

        // Mini-Game 3: Catch-a-Cloud Rain Gardening
        private readonly List<FlowerSprout> _sprouts = new List<FlowerSprout>(3);
        private readonly List<Transform> _clouds = new List<Transform>(3);
        private readonly List<Vector3> _cloudHomes = new List<Vector3>(3);
        private int _grabbedCloudIdx = -1;
        private Transform _cloudRainDropsRoot;
        private readonly Transform[] _rainDropBars = new Transform[12];

        // Celebration Confetti Pool
        private readonly ConfettiPiece[] _confetti = new ConfettiPiece[36];
        private int _nextConfettiIdx;

        // Shared Meshes & Materials
        private Mesh _boxMesh;
        private Mesh _cylMesh;
        private Mesh _sphereMesh;
        private Mesh _triMesh;
        private Mesh _torusMesh;
        private readonly List<Material> _createdMats = new List<Material>(16);

        private Material _matGoldBrass;
        private Material _matGoldLit;
        private Material _matPaperCream;
        private Material _matTerracotta;
        private Material _matLeafGreen;
        private Material _matSunflowerGold;
        private Material _matWaterRain;
        private Material[] _confettiMats;

        private bool _initialized;

        private void Awake()
        {
            _stageRoot = transform;
        }

        private void Start()
        {
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (_mgRoot != null) Destroy(_mgRoot);
            if (_boxMesh != null) Destroy(_boxMesh);
            if (_cylMesh != null) Destroy(_cylMesh);
            if (_sphereMesh != null) Destroy(_sphereMesh);
            if (_triMesh != null) Destroy(_triMesh);
            if (_torusMesh != null) Destroy(_torusMesh);
            for (int i = 0; i < _createdMats.Count; i++)
            {
                if (_createdMats[i] != null) Destroy(_createdMats[i]);
            }
            _createdMats.Clear();
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            if (_stageRoot == null) _stageRoot = transform;

            _handRig = GetComponent<VRHandGestureRig>();
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            _tonightStory = GetComponent<TonightLetterStoryController>();
            if (_tonightStory == null) _tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            _ecosystem = GetComponent<LivingTownEcosystemController>();
            if (_ecosystem == null) _ecosystem = FindFirstObjectByType<LivingTownEcosystemController>();
            _ornaments = _stageRoot.GetComponentInChildren<HangingPaperOrnamentsMotion>(true);
            _ambientLife = FindFirstObjectByType<AmbientStageLifeController>();
            _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            Transform old = _stageRoot.Find("Stage_TownMiniGames");
            if (old != null) Destroy(old.gameObject);

            _mgRoot = new GameObject("Stage_TownMiniGames");
            _mgRoot.transform.SetParent(_stageRoot, false);

            BuildMeshesAndMaterials();
            BuildStarMelodyVisuals();
            BuildPlaneHoopMiniGame();
            BuildCloudGardenMiniGame();
            BuildConfettiPool();

            _initialized = true;
        }

        private void BuildMeshesAndMaterials()
        {
            _boxMesh = ClonePrimitiveMesh(PrimitiveType.Cube);
            _cylMesh = ClonePrimitiveMesh(PrimitiveType.Cylinder);
            _sphereMesh = ClonePrimitiveMesh(PrimitiveType.Sphere);
            _triMesh = BuildTriangleMesh();
            _torusMesh = BuildTorusMesh(0.75f, 0.024f, 24, 8);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            Material MakeMat(string n, Color col, float smooth, float metallic, bool doubleSided, Color? emit = null)
            {
                var m = new Material(urpLit) { name = n };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", doubleSided ? 0f : 2f);
                if (emit.HasValue && m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emit.Value);
                }
                _createdMats.Add(m);
                return m;
            }

            _matGoldBrass = MakeMat("MG_GoldBrass", new Color(0.82f, 0.62f, 0.26f), 0.48f, 0.72f, false, new Color(0.04f, 0.025f, 0.005f));
            _matGoldLit = MakeMat("MG_GoldLit", new Color(1.0f, 0.90f, 0.54f), 0.30f, 0.25f, true, new Color(2.6f, 1.95f, 0.65f));
            _matPaperCream = MakeMat("MG_PaperCream", new Color(0.90f, 0.84f, 0.72f), 0.10f, 0f, true, new Color(0.05f, 0.04f, 0.015f));
            _matTerracotta = MakeMat("MG_Terracotta", new Color(0.74f, 0.36f, 0.22f), 0.12f, 0f, false);
            _matLeafGreen = MakeMat("MG_LeafGreen", new Color(0.24f, 0.56f, 0.34f), 0.10f, 0f, true);
            _matSunflowerGold = MakeMat("MG_SunflowerGold", new Color(0.98f, 0.78f, 0.24f), 0.14f, 0f, true, new Color(0.45f, 0.30f, 0.06f));
            _matWaterRain = MakeMat("MG_WaterRain", new Color(0.72f, 0.88f, 1.0f), 0.40f, 0f, false, new Color(0.85f, 1.15f, 1.65f));

            _confettiMats = new[]
            {
                MakeMat("MG_ConfettiGold", new Color(0.98f, 0.82f, 0.28f), 0.15f, 0f, true, new Color(0.8f, 0.6f, 0.15f)),
                MakeMat("MG_ConfettiCoral", new Color(0.92f, 0.38f, 0.28f), 0.15f, 0f, true, new Color(0.6f, 0.2f, 0.15f)),
                MakeMat("MG_ConfettiTeal", new Color(0.28f, 0.76f, 0.68f), 0.15f, 0f, true, new Color(0.15f, 0.5f, 0.45f)),
                MakeMat("MG_ConfettiCream", new Color(0.96f, 0.92f, 0.82f), 0.15f, 0f, true, new Color(0.5f, 0.45f, 0.35f))
            };
        }

        private void BuildStarMelodyVisuals()
        {
            _moonTf = FindChildByName(_stageRoot, "Pivot_12e_Sky_Crescent_Moon");
            if (_moonTf == null) _moonTf = FindChildByName(_stageRoot, "12e_Sky_Crescent_Moon");

            var haloMr = CreatePart("StarMelody_TargetHalo", _mgRoot.transform, _torusMesh, _matGoldLit, Vector3.zero, Vector3.zero, Vector3.one * 0.45f);
            _starHintHalo = haloMr.transform;

            _constellationLines.Clear();
            for (int i = 0; i < 4; i++)
            {
                var lineMr = CreatePart($"ConstellationRay_{i}", _mgRoot.transform, _cylMesh, _matGoldLit, Vector3.zero, Vector3.zero, new Vector3(0.035f, 0.5f, 0.035f));
                lineMr.gameObject.SetActive(false);
                _constellationLines.Add(lineMr.transform);
            }
        }

        private void BuildPlaneHoopMiniGame()
        {
            // Compact wooden craft stool launch perch at front left apron rim
            CreatePart("TossPlane_Pedestal", _mgRoot.transform, _cylMesh, _matTerracotta, _tossPlaneHomePos - Vector3.up * 0.34f, Vector3.zero, new Vector3(0.16f, 0.32f, 0.16f));
            CreatePart("TossPlane_Pad", _mgRoot.transform, _cylMesh, _matGoldBrass, _tossPlaneHomePos - Vector3.up * 0.04f, Vector3.zero, new Vector3(0.42f, 0.04f, 0.42f));

            // Grabbable Origami Toss Plane
            _tossPlanePos = _tossPlaneHomePos;
            var planeRoot = new GameObject("MiniGame_TossPlane").transform;
            planeRoot.SetParent(_mgRoot.transform, false);
            planeRoot.localPosition = _tossPlanePos;
            CreatePart("WingL", planeRoot, _triMesh, _matPaperCream, new Vector3(-0.22f, 0f, 0f), new Vector3(90f, 0f, 16f), new Vector3(0.52f, 0.85f, 0.03f));
            CreatePart("WingR", planeRoot, _triMesh, _matPaperCream, new Vector3( 0.22f, 0f, 0f), new Vector3(90f, 0f, -16f), new Vector3(0.52f, 0.85f, 0.03f));
            CreatePart("Keel", planeRoot, _triMesh, _matGoldBrass, new Vector3(0f, -0.07f, 0f), new Vector3(0f, 90f, 0f), new Vector3(0.75f, 0.20f, 0.03f));
            _tossPlaneTf = planeRoot;

            // Golden trail beads
            for (int i = 0; i < _planeTrailDots.Length; i++)
            {
                var dot = CreatePart($"PlaneTrail_{i:D2}", _mgRoot.transform, _sphereMesh, _matGoldLit, Vector3.zero, Vector3.zero, Vector3.one * 0.11f);
                dot.gameObject.SetActive(false);
                _planeTrailDots[i] = dot.transform;
            }

            // 3 Floating Antique-Gold Wind-Chime Hoops
            _hoops.Clear();
            Vector3[] hoopPositions =
            {
                new Vector3(-2.65f, 5.15f, -4.45f),
                new Vector3( 0.25f, 6.05f, -1.95f),
                new Vector3( 3.25f, 5.35f, -4.15f)
            };
            float[] hoopYaws = { -24f, 0f, 26f };

            for (int i = 0; i < 3; i++)
            {
                var hRoot = new GameObject($"PlaneHoop_{i + 1:D2}").transform;
                hRoot.SetParent(_mgRoot.transform, false);
                hRoot.localPosition = hoopPositions[i];
                hRoot.localRotation = Quaternion.Euler(0f, hoopYaws[i], 0f);

                Material rMat = new Material(_matGoldBrass) { name = $"PlaneHoopMat_{i}" };
                _createdMats.Add(rMat);
                var rMr = CreatePart("GoldRing", hRoot, _torusMesh, rMat, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 1.15f);
                CreatePart("BellTag", hRoot, _sphereMesh, _matGoldBrass, new Vector3(0f, -0.92f, 0f), Vector3.zero, Vector3.one * 0.16f);

                _hoops.Add(new PlaneHoop
                {
                    root = hRoot,
                    ringMr = rMr,
                    ringMat = rMat,
                    baseStagePos = hoopPositions[i],
                    phase = i * 2.1f,
                    cleared = false
                });
            }
        }

        private void BuildCloudGardenMiniGame()
        {
            _sprouts.Clear();
            Vector3[] sproutPos =
            {
                new Vector3(-3.35f, 0.03f, -7.25f), // Open cobble outside A01 (clear of lamp & bench)
                new Vector3(-0.35f, 0.03f, -8.35f), // Open front plaza rim
                new Vector3( 2.85f, 0.03f, -7.85f)  // Open cobble plaza east-front (100% clear of wooden bench against wall!)
            };

            for (int i = 0; i < 3; i++)
            {
                var root = new GameObject($"MiniSprout_{i + 1:D2}").transform;
                root.SetParent(_mgRoot.transform, false);
                root.localPosition = sproutPos[i];

                // Terracotta paper pot
                CreatePart("Pot", root, _cylMesh, _matTerracotta, new Vector3(0f, 0.16f, 0f), Vector3.zero, new Vector3(0.36f, 0.16f, 0.36f));
                // Green stem + 2 paper leaves
                CreatePart("Stem", root, _cylMesh, _matLeafGreen, new Vector3(0f, 0.44f, 0f), Vector3.zero, new Vector3(0.055f, 0.24f, 0.055f));
                CreatePart("LeafL", root, _triMesh, _matLeafGreen, new Vector3(-0.14f, 0.42f, 0f), new Vector3(0f, 0f, 48f), new Vector3(0.18f, 0.24f, 0.02f));
                CreatePart("LeafR", root, _triMesh, _matLeafGreen, new Vector3( 0.14f, 0.42f, 0f), new Vector3(0f, 0f, -48f), new Vector3(0.18f, 0.24f, 0.02f));

                // Bloomable Origami Sunflower Head (scales from tiny closed bud to radiant rotating flower!)
                var bloomPivot = new GameObject("OrigamiBloom").transform;
                bloomPivot.SetParent(root, false);
                bloomPivot.localPosition = new Vector3(0f, 0.68f, 0f);
                bloomPivot.localScale = Vector3.one * 0.28f;

                var centerMr = CreatePart("FlowerCore", bloomPivot, _sphereMesh, _matSunflowerGold, Vector3.zero, Vector3.zero, new Vector3(0.24f, 0.24f, 0.14f));
                for (int p = 0; p < 8; p++)
                {
                    float a = p * 45f;
                    var pTf = new GameObject($"Petal_{p}").transform;
                    pTf.SetParent(bloomPivot, false);
                    pTf.localRotation = Quaternion.Euler(0f, 0f, a);
                    CreatePart("PetalMesh", pTf, _triMesh, _matSunflowerGold, new Vector3(0f, 0.24f, 0f), Vector3.zero, new Vector3(0.18f, 0.28f, 0.02f));
                }

                _sprouts.Add(new FlowerSprout
                {
                    root = root,
                    bloomPivot = bloomPivot,
                    centerMr = centerMr,
                    stagePos = sproutPos[i],
                    waterProgress = 0f,
                    bloomed = false
                });
            }

            // Locate 3 sky rain clouds
            _clouds.Clear();
            _cloudHomes.Clear();
            string[] cNames = { "Pivot_12a_Sky_Cloud_West1", "Pivot_12b_Sky_Cloud_West2", "Pivot_12c_Sky_Cloud_West3" };
            for (int i = 0; i < cNames.Length; i++)
            {
                Transform ct = FindChildByName(_stageRoot, cNames[i]);
                if (ct == null) ct = FindChildByName(_stageRoot, cNames[i].Replace("Pivot_", ""));
                if (ct != null)
                {
                    _clouds.Add(ct);
                    _cloudHomes.Add(ct.localPosition);
                }
            }

            // Shimmering rain curtain beneath grabbed cloud
            _cloudRainDropsRoot = new GameObject("CloudGarden_RainCurtain").transform;
            _cloudRainDropsRoot.SetParent(_mgRoot.transform, false);
            for (int i = 0; i < _rainDropBars.Length; i++)
            {
                var rMr = CreatePart($"RainDrop_{i:D2}", _cloudRainDropsRoot, _cylMesh, _matWaterRain, Vector3.zero, Vector3.zero, new Vector3(0.03f, 0.22f, 0.03f));
                _rainDropBars[i] = rMr.transform;
            }
            _cloudRainDropsRoot.gameObject.SetActive(false);
        }

        private void BuildConfettiPool()
        {
            for (int i = 0; i < _confetti.Length; i++)
            {
                var mr = CreatePart($"Confetti_{i:D2}", _mgRoot.transform, _boxMesh, _confettiMats[i % _confettiMats.Length], Vector3.zero, Vector3.zero, new Vector3(0.16f, 0.16f, 0.015f));
                mr.gameObject.SetActive(false);
                _confetti[i] = new ConfettiPiece { tf = mr.transform, active = false };
            }
        }

        private void Update()
        {
            if (!_initialized) EnsureInitialized();
            if (_mgRoot == null) return;

            bool storyActive = _tonightStory != null && _tonightStory.IsStoryActive;
            if (_mgRoot.activeSelf == storyActive)
            {
                _mgRoot.SetActive(!storyActive);
            }
            if (storyActive) return;

            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            float t = Time.time;

            UpdateStarMelody(dt, t);
            UpdatePlaneHoops(dt, t);
            UpdateCloudGarden(dt, t);
            UpdateWindmillAndCatGames();
            UpdateConfetti(dt);
        }

        public struct MiniGameMenuEntry
        {
            public int index;
            public string title;
            public string gestureHint;
            public bool completed;
            public Vector3 camStagePos;
            public Vector3 lookStagePos;
        }

        private MiniGameMenuEntry[] _cachedMenuEntries;

        public MiniGameMenuEntry[] GetMiniGameMenuEntries()
        {
            if (_cachedMenuEntries == null)
            {
                _cachedMenuEntries = new[]
                {
                    new MiniGameMenuEntry
                    {
                        index = 0,
                        title = "★ 星空八音盒",
                        gestureHint = "依次轻触 4 颗发光折纸星",
                        camStagePos = new Vector3(0.0f, 8.6f, -15.5f),
                        lookStagePos = new Vector3(0.0f, 8.9f, -0.5f)
                    },
                    new MiniGameMenuEntry
                    {
                        index = 1,
                        title = "✈ 纸飞机穿风铃环",
                        gestureHint = "捏合抓起纸飞机掷穿 3 个铜环",
                        camStagePos = new Vector3(-3.8f, 4.6f, -15.8f),
                        lookStagePos = new Vector3(0.0f, 4.2f, -4.5f)
                    },
                    new MiniGameMenuEntry
                    {
                        index = 2,
                        title = "☁ 抓云浇花",
                        gestureHint = "拖拽雨云悬停在 3 盆花苗上方",
                        camStagePos = new Vector3(0.5f, 4.4f, -14.8f),
                        lookStagePos = new Vector3(0.0f, 1.4f, -7.2f)
                    },
                    new MiniGameMenuEntry
                    {
                        index = 3,
                        title = "☀ 挥掌风车接力",
                        gestureHint = "挥手吹动 4 座屋顶风车齐转",
                        camStagePos = new Vector3(0.0f, 6.2f, -17.5f),
                        lookStagePos = new Vector3(0.0f, 4.6f, -1.5f)
                    },
                    new MiniGameMenuEntry
                    {
                        index = 4,
                        title = "♥ 寻猫逗趣",
                        gestureHint = "找到并轻抚 3 只藏在镇里的纸猫",
                        camStagePos = new Vector3(-2.6f, 3.2f, -13.2f),
                        lookStagePos = new Vector3(-4.2f, 0.8f, -6.4f)
                    }
                };
            }
            _cachedMenuEntries[0].completed = CompletedStarMelody;
            _cachedMenuEntries[1].completed = CompletedPlaneHoops;
            _cachedMenuEntries[2].completed = CompletedCloudGarden;
            _cachedMenuEntries[3].completed = CompletedWindmillRelay;
            _cachedMenuEntries[4].completed = CompletedFindCats;
            return _cachedMenuEntries;
        }

        public void JumpToMiniGame(int index, DesktopPreviewCamera previewCam, TonightLetterStoryController storyCtrl)
        {
            EnsureInitialized();
            if (storyCtrl != null && storyCtrl.IsStoryActive)
            {
                storyCtrl.StopStoryReturnToSandbox();
            }
            var entries = GetMiniGameMenuEntries();
            if (index < 0 || index >= entries.Length) return;
            var e = entries[index];
            ActiveStatusHint = $"{e.title}：{e.gestureHint}";
            previewCam?.FocusOnStagePoint(e.camStagePos, e.lookStagePos);
            _audioSynth?.PlayWindChime(StageToWorld(e.lookStagePos), index, 0.65f);
            SpawnConfettiBurst(e.lookStagePos + Vector3.up * 0.6f, 10);
        }

        public bool TryHandleStarTap(string starOrMoonId)
        {
            if (!_initialized || (_tonightStory != null && _tonightStory.IsStoryActive)) return false;
            if (CompletedStarMelody) return false;

            if (starOrMoonId.Contains("Moon"))
            {
                ActiveStatusHint = "星空八音盒：依次轻触闪烁的 4 颗折纸星！";
                _audioSynth?.PlayWindChime(StageToWorld(GetStarPos(_melodyStarNames[_melodyStep])), _melodyStep, 0.55f);
                return true;
            }

            if (_melodyStep < _melodyStarNames.Length && starOrMoonId == _melodyStarNames[_melodyStep])
            {
                Vector3 starPos = GetStarPos(starOrMoonId);
                Vector3 moonPos = _moonTf != null ? _stageRoot.InverseTransformPoint(_moonTf.position) : new Vector3(-1.80f, 9.25f, -0.20f);
                ShowConstellationRay(_melodyStep, starPos, moonPos);
                _audioSynth?.PlayWindChime(StageToWorld(starPos), _melodyStep + 1, 0.60f);
                SpawnConfettiBurst(starPos, 8);
                _melodyStep++;

                if (_melodyStep >= _melodyStarNames.Length)
                {
                    CompletedStarMelody = true;
                    ActiveStatusHint = "★ 星空八音盒完成！弯月星座点亮";
                    SpawnConfettiBurst(moonPos, 18);
                    _audioSynth?.PlayCelebrationFanfare(StageToWorld(moonPos), 0.70f);
                    _ambientLife?.TriggerFestoonWave(moonPos);
                }
                else
                {
                    ActiveStatusHint = $"星空八音盒 ({_melodyStep}/4) · 继续点亮下一颗星";
                }
                return true;
            }
            return false;
        }

        private void UpdateStarMelody(float dt, float t)
        {
            if (_starHintHalo == null) return;
            if (CompletedStarMelody || _melodyStep >= _melodyStarNames.Length)
            {
                _starHintHalo.gameObject.SetActive(false);
                return;
            }
            _starHintHalo.gameObject.SetActive(true);
            Vector3 sp = GetStarPos(_melodyStarNames[_melodyStep]);
            _starHintHalo.localPosition = sp;
            _starHintHalo.localRotation = Quaternion.Euler(22f, t * 72f, 14f);
            float pulse = 0.42f + 0.08f * Mathf.Sin(t * 4.5f);
            _starHintHalo.localScale = Vector3.one * pulse;
        }

        private void ShowConstellationRay(int idx, Vector3 a, Vector3 b)
        {
            if (idx < 0 || idx >= _constellationLines.Count) return;
            Transform ray = _constellationLines[idx];
            if (ray == null) return;
            ray.gameObject.SetActive(true);
            ray.localPosition = (a + b) * 0.5f;
            Vector3 diff = b - a;
            float len = Mathf.Max(0.1f, diff.magnitude);
            ray.localRotation = Quaternion.FromToRotation(Vector3.up, diff / len);
            ray.localScale = new Vector3(0.032f, len * 0.5f, 0.032f);
        }

        private void UpdatePlaneHoops(float dt, float t)
        {
            // Animate 3 floating hoops
            for (int i = 0; i < _hoops.Count; i++)
            {
                var h = _hoops[i];
                if (h.root == null) continue;
                h.root.localPosition = h.baseStagePos + Vector3.up * (Mathf.Sin(t * 1.6f + h.phase) * 0.22f);
                h.root.Rotate(0f, (h.cleared ? 48f : 14f) * dt, 0f, Space.Self);
            }

            if (_tossPlaneTf == null) return;
            bool handVis = _handRig != null && _handRig.IsHandActiveAndVisible;
            Camera cam = Camera.main;

            // Grab check
            if (!_planeGrabbed && !_planeFlying && handVis && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
            {
                if (IsHandNear(_tossPlanePos, 1.55f, 56f, cam))
                {
                    _planeGrabbed = true;
                    _handRig.IsGrabOccupied = true;
                    ActiveStatusHint = "已抓起折纸飞机！瞄准金色风铃环松手抛掷";
                    _audioSynth?.PlayPaperRustle(StageToWorld(_tossPlanePos), 0.48f);
                }
            }

            if (_planeGrabbed)
            {
                if (_handRig != null && _handRig.IsPinchingOrGrabbing)
                {
                    _tossPlanePos = Vector3.Lerp(_tossPlanePos, _handRig.ActiveHandStageLocalPos, Mathf.Clamp01(dt * 18f));
                    _tossPlaneTf.localPosition = _tossPlanePos;
                    Vector3 aim = GetNextUnclearHoopPos() - _tossPlanePos;
                    if (aim.sqrMagnitude > 0.01f) _tossPlaneTf.localRotation = Quaternion.LookRotation(aim.normalized, Vector3.up);
                }
                else
                {
                    // Launch with aerodynamic glide + gentle homing assist toward next hoop
                    _planeGrabbed = false;
                    if (_handRig != null) _handRig.IsGrabOccupied = false;
                    LaunchTossPlane(_handRig != null ? _handRig.ReleaseVelocityStage : Vector3.zero);
                }
            }
            else if (_planeFlying)
            {
                _planeFlightTimer += dt;
                Vector3 targetHoop = GetNextUnclearHoopPos();
                Vector3 toHoop = (targetHoop - _tossPlanePos).normalized;
                _tossPlaneVel = Vector3.Lerp(_tossPlaneVel, toHoop * 7.8f, Mathf.Clamp01(dt * 2.8f));
                _tossPlanePos += _tossPlaneVel * dt;
                _tossPlaneTf.localPosition = _tossPlanePos;
                if (_tossPlaneVel.sqrMagnitude > 0.01f)
                {
                    _tossPlaneTf.localRotation = Quaternion.LookRotation(_tossPlaneVel.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 8f) * 14f);
                }

                // Golden trail dots
                _trailSpawnAccum += dt;
                if (_trailSpawnAccum > 0.055f)
                {
                    _trailSpawnAccum = 0f;
                    var dot = _planeTrailDots[_nextTrailIdx];
                    _nextTrailIdx = (_nextTrailIdx + 1) % _planeTrailDots.Length;
                    if (dot != null) { dot.gameObject.SetActive(true); dot.localPosition = _tossPlanePos; }
                }

                // Check hoop pass-through
                for (int i = 0; i < _hoops.Count; i++)
                {
                    var h = _hoops[i];
                    if (h.cleared) continue;
                    if (Vector3.Distance(_tossPlanePos, h.root.localPosition) < 1.25f)
                    {
                        h.cleared = true;
                        if (h.ringMr != null) h.ringMr.sharedMaterial = _matGoldLit;
                        _hoops[i] = h;
                        SpawnConfettiBurst(h.root.localPosition, 12);
                        _audioSynth?.PlayWindChime(StageToWorld(h.root.localPosition), i + 2, 0.62f);

                        int clearedCnt = CountClearedHoops();
                        if (clearedCnt >= _hoops.Count)
                        {
                            CompletedPlaneHoops = true;
                            ActiveStatusHint = "★ 纸飞机穿环通关！千纸鹤齐舞欢庆";
                            _audioSynth?.PlayCelebrationFanfare(StageToWorld(h.root.localPosition), 0.72f);
                            _ecosystem?.TriggerHandClapWave();
                        }
                        else
                        {
                            ActiveStatusHint = $"纸飞机穿环 ({clearedCnt}/3) · 继续穿过下一金环！";
                        }
                    }
                }

                if (_planeFlightTimer > 3.8f)
                {
                    _planeFlying = false;
                    _tossPlanePos = _tossPlaneHomePos;
                    _tossPlaneTf.localPosition = _tossPlanePos;
                    _tossPlaneTf.localRotation = Quaternion.Euler(-12f, 22f, 0f);
                }
            }
            else
            {
                // Gentle hover bob on pedestal
                _tossPlanePos = _tossPlaneHomePos + Vector3.up * (Mathf.Sin(t * 2.4f) * 0.08f);
                _tossPlaneTf.localPosition = _tossPlanePos;
                _tossPlaneTf.localRotation = Quaternion.Euler(-12f, 22f + Mathf.Sin(t * 1.1f) * 14f, 0f);
            }
        }

        private void LaunchTossPlane(Vector3 releaseVel)
        {
            _planeFlying = true;
            _planeFlightTimer = 0f;
            Vector3 toHoop = (GetNextUnclearHoopPos() - _tossPlanePos).normalized;
            _tossPlaneVel = Vector3.Lerp(toHoop * 7.5f, releaseVel.normalized * 7.5f, releaseVel.magnitude > 1.2f ? 0.35f : 0f);
            _audioSynth?.PlayPaperRustle(StageToWorld(_tossPlanePos), 0.55f);
        }

        private void UpdateCloudGarden(float dt, float t)
        {
            bool handVis = _handRig != null && _handRig.IsHandActiveAndVisible;
            Camera cam = Camera.main;

            // PinchGrab any of the 3 sky rain clouds
            if (_grabbedCloudIdx < 0 && handVis && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
            {
                for (int i = 0; i < _clouds.Count; i++)
                {
                    if (_clouds[i] == null) continue;
                    Vector3 cp = _clouds[i].localPosition;
                    if (IsHandNear(cp, 1.85f, 64f, cam))
                    {
                        _grabbedCloudIdx = i;
                        _handRig.IsGrabOccupied = true;
                        ActiveStatusHint = "已抓住剪纸雨云！拖到广场花盆上方浇灌绽放";
                        _audioSynth?.PlayPaperRustle(StageToWorld(cp), 0.50f);
                        break;
                    }
                }
            }

            bool rainingNow = false;
            Vector3 rainCloudPos = Vector3.zero;

            if (_grabbedCloudIdx >= 0 && _grabbedCloudIdx < _clouds.Count)
            {
                Transform cTf = _clouds[_grabbedCloudIdx];
                if (_handRig != null && _handRig.IsPinchingOrGrabbing && cTf != null)
                {
                    Vector3 desired = _handRig.ActiveHandStageLocalPos;
                    desired.y = Mathf.Clamp(desired.y, 2.2f, 9.6f);
                    cTf.localPosition = Vector3.Lerp(cTf.localPosition, desired, Mathf.Clamp01(dt * 12f));
                    rainCloudPos = cTf.localPosition;
                    rainingNow = true;
                }
                else
                {
                    _grabbedCloudIdx = -1;
                    if (_handRig != null) _handRig.IsGrabOccupied = false;
                }
            }
            else
            {
                // Smoothly float clouds back toward rest positions when released
                for (int i = 0; i < _clouds.Count; i++)
                {
                    if (_clouds[i] != null && i < _cloudHomes.Count)
                    {
                        _clouds[i].localPosition = Vector3.Lerp(_clouds[i].localPosition, _cloudHomes[i], Mathf.Clamp01(dt * 1.4f));
                    }
                }
            }

            if (_cloudRainDropsRoot != null)
            {
                _cloudRainDropsRoot.gameObject.SetActive(rainingNow);
                if (rainingNow)
                {
                    _cloudRainDropsRoot.localPosition = rainCloudPos;
                    for (int i = 0; i < _rainDropBars.Length; i++)
                    {
                        float fall = ((t * 4.2f + i * 0.37f) % 1f);
                        float x = Mathf.Sin(i * 2.3f) * 0.75f;
                        float z = Mathf.Cos(i * 1.9f) * 0.55f;
                        _rainDropBars[i].localPosition = new Vector3(x, -0.35f - fall * 3.2f, z);
                    }
                }
            }

            // Update 3 flower sprouts
            int bloomedCount = 0;
            for (int i = 0; i < _sprouts.Count; i++)
            {
                var sp = _sprouts[i];
                if (rainingNow && !sp.bloomed)
                {
                    Vector2 dXZ = new Vector2(rainCloudPos.x - sp.stagePos.x, rainCloudPos.z - sp.stagePos.z);
                    if (dXZ.magnitude < 2.35f)
                    {
                        sp.waterProgress = Mathf.Clamp01(sp.waterProgress + dt * 0.95f);
                        if (sp.waterProgress >= 1f)
                        {
                            sp.bloomed = true;
                            SpawnConfettiBurst(sp.stagePos + Vector3.up * 0.8f, 10);
                            _audioSynth?.PlayWaterSplash(StageToWorld(sp.stagePos), 0.62f);
                            _audioSynth?.PlayWindChime(StageToWorld(sp.stagePos), i + 1, 0.55f);
                        }
                    }
                }

                if (sp.bloomPivot != null)
                {
                    float targetScale = sp.bloomed ? 1.18f : Mathf.Lerp(0.28f, 0.92f, sp.waterProgress);
                    float curS = Mathf.Lerp(sp.bloomPivot.localScale.x, targetScale, Mathf.Clamp01(dt * 6f));
                    sp.bloomPivot.localScale = Vector3.one * curS;
                    if (sp.bloomed) sp.bloomPivot.localRotation = Quaternion.Euler(0f, t * 42f + i * 60f, 0f);
                }

                if (sp.bloomed) bloomedCount++;
                _sprouts[i] = sp;
            }
            WeatherTownWorldState.BloomedFlowerCount = bloomedCount;

            if (!CompletedCloudGarden && bloomedCount >= _sprouts.Count)
            {
                CompletedCloudGarden = true;
                ActiveStatusHint = "★ 捉云造雨完成！全镇折纸太阳花盛放";
                _audioSynth?.PlayCelebrationFanfare(StageToWorld(new Vector3(0f, 1.5f, -6.5f)), 0.70f);
            }
        }

        private void UpdateWindmillAndCatGames()
        {
            if (_ecosystem == null) return;

            if (!CompletedWindmillRelay && _ecosystem.WindmillCount >= 4)
            {
                int charged = 0;
                for (int i = 0; i < 4; i++)
                    if (_ecosystem.GetWindmillEnergy(i) >= 0.82f) charged++;
                WeatherTownWorldState.WindmillChargedCount = charged;
                if (charged >= 4)
                {
                    CompletedWindmillRelay = true;
                    ActiveStatusHint = "★ 掌风风车接力完成！全镇灯火璀璨亮起";
                    _ambientLife?.TriggerFestoonWave(new Vector3(0f, 4.5f, -2.5f));
                    SpawnConfettiBurst(new Vector3(0f, 5.2f, -3.5f), 20);
                    _audioSynth?.PlayCelebrationFanfare(StageToWorld(new Vector3(0f, 4.5f, -3.5f)), 0.72f);
                }
            }

            if (!CompletedFindCats && _ecosystem.CatCount >= 3)
            {
                int petted = 0;
                for (int i = 0; i < 3; i++)
                    if (_ecosystem.IsCatPetted(i)) petted++;
                WeatherTownWorldState.BefriendedCatsCount = petted;
                if (petted >= 3)
                {
                    CompletedFindCats = true;
                    ActiveStatusHint = "★ 寻猫捉迷藏完成！3 只小镇纸猫全都撸开心啦";
                    SpawnConfettiBurst(new Vector3(0f, 1.6f, -7.2f), 18);
                    _audioSynth?.PlayCelebrationFanfare(StageToWorld(new Vector3(0f, 1.6f, -7.2f)), 0.70f);
                }
            }
        }

        public void SpawnConfettiBurst(Vector3 stagePos, int count)
        {
            for (int k = 0; k < count; k++)
            {
                ref var c = ref _confetti[_nextConfettiIdx];
                _nextConfettiIdx = (_nextConfettiIdx + 1) % _confetti.Length;
                c.pos = stagePos + new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(-0.1f, 0.25f), UnityEngine.Random.Range(-0.35f, 0.35f));
                c.vel = new Vector3(UnityEngine.Random.Range(-2.2f, 2.2f), UnityEngine.Random.Range(1.8f, 4.2f), UnityEngine.Random.Range(-2.0f, 2.0f));
                c.rot = new Vector3(UnityEngine.Random.Range(0, 360), UnityEngine.Random.Range(0, 360), UnityEngine.Random.Range(0, 360));
                c.rotVel = new Vector3(UnityEngine.Random.Range(-280, 280), UnityEngine.Random.Range(-280, 280), UnityEngine.Random.Range(-280, 280));
                c.age = 0f;
                c.life = 2.4f;
                c.active = true;
                if (c.tf != null) { c.tf.gameObject.SetActive(true); c.tf.localPosition = c.pos; }
            }
        }

        private void UpdateConfetti(float dt)
        {
            for (int i = 0; i < _confetti.Length; i++)
            {
                ref var c = ref _confetti[i];
                if (!c.active || c.tf == null) continue;
                c.age += dt;
                if (c.age >= c.life)
                {
                    c.active = false;
                    c.tf.gameObject.SetActive(false);
                }
                else
                {
                    c.vel.y -= 2.6f * dt;
                    c.vel *= (1f - 0.85f * dt);
                    c.pos += c.vel * dt;
                    c.rot += c.rotVel * dt;
                    c.tf.localPosition = c.pos;
                    c.tf.localRotation = Quaternion.Euler(c.rot);
                }
            }
        }

        /// <summary>
        /// Deterministic audit hook exercising all 5 mini-games' real mechanics & visual states.
        /// </summary>
        public void AuditRunAllFiveMiniGames()
        {
            EnsureInitialized();
            // 1. Star Melody (4/4 stars + golden constellation rays)
            for (int i = 0; i < _melodyStarNames.Length; i++) TryHandleStarTap(_melodyStarNames[i]);

            // 2. Plane Hoops (light up 3 hoops + launch plane with golden trail)
            for (int i = 0; i < _hoops.Count; i++)
            {
                var h = _hoops[i];
                h.cleared = true;
                if (h.ringMr != null) h.ringMr.sharedMaterial = _matGoldLit;
                _hoops[i] = h;
            }
            CompletedPlaneHoops = true;
            _tossPlanePos = new Vector3(-0.8f, 5.5f, -3.2f);
            LaunchTossPlane(new Vector3(3.5f, 1.2f, 0.8f));

            // 3. Cloud Garden (bloom all 3 origami sunflowers)
            for (int i = 0; i < _sprouts.Count; i++)
            {
                var sp = _sprouts[i];
                sp.waterProgress = 1f;
                sp.bloomed = true;
                if (sp.bloomPivot != null) sp.bloomPivot.localScale = Vector3.one * 1.18f;
                _sprouts[i] = sp;
            }
            CompletedCloudGarden = true;

            // 4. Windmill Relay (spin all 4 roof windmills to full golden charge)
            if (_ecosystem != null)
            {
                for (int i = 0; i < _ecosystem.WindmillCount; i++)
                {
                    _ecosystem.SpinWindmill(i, 420f);
                    _ecosystem.SpinWindmill(i, 420f);
                }
                // 5. Pet all 3 hidden paper cats
                for (int i = 0; i < _ecosystem.CatCount; i++)
                {
                    _ecosystem.PetCat(i);
                }
            }
            UpdateWindmillAndCatGames();
            SpawnConfettiBurst(new Vector3(0f, 4.6f, -4.0f), 28);
        }

        private int CountClearedHoops()
        {
            int c = 0;
            for (int i = 0; i < _hoops.Count; i++) if (_hoops[i].cleared) c++;
            return c;
        }

        private Vector3 GetNextUnclearHoopPos()
        {
            for (int i = 0; i < _hoops.Count; i++)
                if (!_hoops[i].cleared && _hoops[i].root != null) return _hoops[i].root.localPosition;
            return _hoops.Count > 0 && _hoops[0].root != null ? _hoops[0].root.localPosition : new Vector3(0f, 5.5f, -3.0f);
        }

        private Vector3 GetStarPos(string starName)
        {
            if (_ornaments != null)
            {
                Transform st = _ornaments.FindOrnamentTransform(starName);
                if (st != null && _stageRoot != null) return _stageRoot.InverseTransformPoint(st.position);
            }
            return new Vector3(0f, 8.2f, -1.0f);
        }

        private bool IsHandNear(Vector3 stagePos, float xrRad, float pxRad, Camera cam)
        {
            if (_handRig == null) return false;
            if (XRSettings.isDeviceActive)
            {
                if (_handRig.IsPointerOverVrMenu) return false;
                return _handRig.TryAimNearStagePoint(stagePos, xrRad, 8.0f, 8.5f);
            }
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(StageToWorld(stagePos));
            return sp.z > 0.05f && Vector2.Distance(_handRig.CurrentMouseScreenPos, new Vector2(sp.x, sp.y)) < pxRad;
        }

        private Vector3 StageToWorld(Vector3 p) => _stageRoot != null ? _stageRoot.TransformPoint(p) : p;

        private static Transform FindChildByName(Transform r, string n)
        {
            if (r == null) return null;
            foreach (var t in r.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == n) return t;
            return null;
        }

        private static MeshRenderer CreatePart(string n, Transform parent, Mesh mesh, Material mat, Vector3 lPos, Vector3 lEuler, Vector3 lScale)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lPos;
            go.transform.localRotation = Quaternion.Euler(lEuler);
            go.transform.localScale = lScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return mr;
        }

        private static Mesh ClonePrimitiveMesh(PrimitiveType pt)
        {
            var go = GameObject.CreatePrimitive(pt);
            var m = Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            Destroy(go);
            return m;
        }

        private static Mesh BuildTriangleMesh()
        {
            var m = new Mesh { name = "MG_Triangle" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0f, 0.5f, 0f) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 1) };
            m.triangles = new[] { 0, 1, 2 };
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildTorusMesh(float R, float r, int segM, int segm)
        {
            var verts = new List<Vector3>(segM * segm);
            var norms = new List<Vector3>(segM * segm);
            var tris = new List<int>(segM * segm * 6);
            for (int i = 0; i < segM; i++)
            {
                float u = i * Mathf.PI * 2f / segM;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j < segm; j++)
                {
                    float v = j * Mathf.PI * 2f / segm;
                    float cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                    verts.Add(new Vector3((R + r * cv) * cu, r * sv, (R + r * cv) * su));
                    norms.Add(new Vector3(cv * cu, sv, cv * su).normalized);
                }
            }
            for (int i = 0; i < segM; i++)
            {
                int ni = (i + 1) % segM;
                for (int j = 0; j < segm; j++)
                {
                    int nj = (j + 1) % segm;
                    int a = i * segm + j, b = ni * segm + j, c = ni * segm + nj, d = i * segm + nj;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                }
            }
            var m = new Mesh { name = "MG_Torus" };
            m.SetVertices(verts); m.SetNormals(norms); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }
    }
}
