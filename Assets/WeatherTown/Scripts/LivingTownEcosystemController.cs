using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Brings the miniature paper-craft town alive with 10 cohesive hand-crafted dynamic systems:
    /// 1. 4 Rooftop Origami Windmills (spin with wind & VR PalmSwipe; hub glows gold when charged)
    /// 2. 3 Swaying Gouache Paper Bunting / Laundry Lines (18 double-sided flags with physical wave propagation)
    /// 3. 3 Interactive Cut-Paper Cats (breathe, wag tails, look at hand, pet for hearts & purr, PinchGrab & carry!)
    /// 4. 3 Interactive Paper Sparrows (hop/peck on eaves, fly to player's OpenPalm, circle town on clap/swipe)
    /// 5. 2 Origami Butterflies (figure-8 flight near lanterns, gently chase fingertip)
    /// 6. 2 Origami Paper Boats (bob on wet cobblestone puddles, spin with splash ripples when nudged)
    /// 7. 2 Hanging Brass Wind Chimes (sway & ring pentatonically when brushed)
    /// 8. Chimney Paper Smoke Rings (12 pooled soft rings rising from A01 & C01 chimneys)
    /// 9. 28 Drifting Cut-Paper Autumn Leaves (gentle alley breeze + PalmSwipe vortex)
    /// 10. Balloon Burner Glow Pulse & Sandbox Puppet Daily Reactions (Xiaoman & Xiaoxia react to your play!)
    /// Also handles Two-Hand Clap (or PC 'F') town-wide celebration wave.
    /// Automatically hides when Story Mode closed red curtain is active so Act 00 stays 100% clean.
    /// </summary>
    public class LivingTownEcosystemController : MonoBehaviour
    {
        public int WindmillCount => _windmills.Count;
        public int CatCount => _cats.Count;
        public int BirdCount => _birds.Count;
        public int ButterflyCount => _butterflies.Count;
        public int BoatCount => _boats.Count;
        public int BuntingCount => _buntings.Count;
        public int ChimeCount => _chimes.Count;
        public int ClapTriggerCount { get; private set; }
        public string LastEcosystemEvent { get; private set; } = string.Empty;

        private struct WindmillEntry
        {
            public Transform root;
            public Transform rotor;
            public MeshRenderer hubRenderer;
            public Material hubMat;
            public Vector3 stagePos;
            public float angleDeg;
            public float angularSpeed;
            public float energy01;
            public float chargedHoldTimer;
        }

        private struct BuntingFlag
        {
            public Transform tf;
            public Vector3 baseLocalPos;
            public Quaternion baseLocalRot;
            public float u;
            public float phase;
        }

        private struct BuntingLine
        {
            public Transform root;
            public Vector3 startStage;
            public Vector3 endStage;
            public List<BuntingFlag> flags;
            public float waveAmp;
            public float waveTime;
        }

        private struct PaperCat
        {
            public Transform root;
            public Transform body;
            public Transform head;
            public Transform tail;
            public MeshRenderer sparkleRenderer;
            public Vector3 homeStagePos;
            public Vector3 currentStagePos;
            public float baseYaw;
            public float phase;
            public float happyTimer;
            public bool everPetted;
            public bool grabbed;
            public Vector3 dropVelocity;
        }

        private struct PaperBird
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public Vector3 perchStagePos;
            public Vector3 currentStagePos;
            public float phase;
            public float flapPhase;
            public float orbitTimer;
            public float orbitAngle;
            public float orbitRadius;
            public float orbitHeight;
            public bool flyingToPalm;
        }

        private struct PaperButterfly
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public Vector3 centerStagePos;
            public Vector3 currentStagePos;
            public float phase;
            public float speed;
        }

        private struct OrigamiBoat
        {
            public Transform root;
            public Vector3 homeStagePos;
            public Vector3 offsetXZ;
            public Vector3 velXZ;
            public float yaw;
            public float yawVel;
            public float phase;
        }

        private struct WindChime
        {
            public Transform root;
            public Transform[] rods;
            public Vector3 stagePos;
            public float swayAngle;
            public float swayVel;
            public float cooldown;
        }

        private struct SmokeRing
        {
            public Transform tf;
            public Vector3 pos;
            public Vector3 vel;
            public float age;
            public float life;
            public bool active;
        }

        private struct PaperLeaf
        {
            public Transform tf;
            public Vector3 pos;
            public Vector3 vel;
            public Vector3 rotEuler;
            public Vector3 rotVel;
            public float phase;
        }

        private struct FloatingHeart
        {
            public Transform tf;
            public Vector3 pos;
            public float age;
            public float life;
            public bool active;
        }

        private Transform _stageRoot;
        private GameObject _ecoRoot;
        private VRHandGestureRig _handRig;
        private StageProgressiveRevealController _stageReveal;
        private TonightAct _lastStoryActForChoreo = TonightAct.Inactive;
        private TonightLetterStoryController _tonightStory;
        private AmbientStageLifeController _ambientLife;
        private ProceduralAudioSynth _audioSynth;

        private struct PaperPuppy
        {
            public Transform root;
            public Transform body;
            public Transform head;
            public Transform tail;
            public Transform earL;
            public Transform earR;
            public Transform[] legs;
            public Vector3 patrolCenterStage;
            public float patrolRadiusX;
            public float patrolRadiusZ;
            public Vector3 currentStagePos;
            public float patrolAngle;
            public float patrolSpeed;
            public float phase;
            public float happyTimer;
            public float pauseTimer;
        }

        private readonly List<WindmillEntry> _windmills = new List<WindmillEntry>(4);
        private readonly List<BuntingLine> _buntings = new List<BuntingLine>(3);
        private readonly List<PaperCat> _cats = new List<PaperCat>(3);
        private readonly List<PaperPuppy> _puppies = new List<PaperPuppy>(2);
        private readonly List<PaperBird> _birds = new List<PaperBird>(5);
        private readonly List<PaperButterfly> _butterflies = new List<PaperButterfly>(6);
        private readonly List<OrigamiBoat> _boats = new List<OrigamiBoat>(2);
        private readonly List<WindChime> _chimes = new List<WindChime>(2);
        private readonly SmokeRing[] _smokeRings = new SmokeRing[12];
        private readonly PaperLeaf[] _leaves = new PaperLeaf[28];
        private readonly FloatingHeart[] _hearts = new FloatingHeart[12];
        private int _nextRingIdx;
        private int _nextHeartIdx;
        private float _smokeSpawnTimer;

        // Balloon burner accent
        private Transform _balloonWest;
        private Transform _balloonEast;
        private MeshRenderer _burnerWestMr;
        private MeshRenderer _burnerEastMr;
        private Material _burnerMat;
        private Vector3 _balloonWestRest;
        private Vector3 _balloonEastRest;

        // Sandbox daily puppet life
        private PaperPuppetActor _xiaoman;
        private PaperPuppetActor _xiaoxia;
        private float _sandboxWaveTimer = 3.5f;

        // Reusable meshes & materials (cleaned up in OnDestroy)
        private Mesh _boxMesh;
        private Mesh _cylMesh;
        private Mesh _sphereMesh;
        private Mesh _triMesh;
        private Mesh _torusMesh;
        private readonly List<Material> _createdMats = new List<Material>(24);

        private Material _matWoodDark;
        private Material _matBrass;
        private Material _matPaperCream;
        private Material _matPaperVermilion;
        private Material _matPaperTeal;
        private Material _matPaperOchre;
        private Material _matCatGinger;
        private Material _matCatCalico;
        private Material _matCatTuxedo;
        private Material _matGoldGlow;
        private Material _matHeartGlow;
        private Material _matSmokeCream;

        [Header("High-Craft Tripo 3D Storybook Prop Prefabs (auto-wired by V42VrUrpMigrator)")]
        public GameObject tripoCatPrefab;
        public GameObject tripoBoatPrefab;
        public GameObject tripoBirdPrefab;
        public GameObject tripoPuppyPrefab;

        private int _grabbedCatIndex = -1;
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
            if (_ecoRoot != null) Destroy(_ecoRoot);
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
            _stageReveal = GetComponent<StageProgressiveRevealController>();
            if (_stageReveal == null) _stageReveal = FindFirstObjectByType<StageProgressiveRevealController>();
            _tonightStory = GetComponent<TonightLetterStoryController>();
            if (_tonightStory == null) _tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            _ambientLife = FindFirstObjectByType<AmbientStageLifeController>();
            _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            Transform old = _stageRoot.Find("Stage_LivingTownEcosystem");
            if (old != null) Destroy(old.gameObject);

            _ecoRoot = new GameObject("Stage_LivingTownEcosystem");
            _ecoRoot.transform.SetParent(_stageRoot, false);

            BuildSharedMeshesAndMaterials();
            BuildWindmills();
            BuildBuntingLines();
            BuildPaperCats();
            BuildPaperPuppies();
            BuildPaperBirds();
            BuildPaperButterflies();
            BuildOrigamiBoats();
            BuildWindChimes();
            BuildSmokeRings();
            BuildDriftingLeaves();
            BuildHeartPool();
            WireBalloonsAndPuppets();

            _initialized = true;
        }

        private void BuildSharedMeshesAndMaterials()
        {
            _boxMesh = ClonePrimitiveMesh(PrimitiveType.Cube);
            _cylMesh = ClonePrimitiveMesh(PrimitiveType.Cylinder);
            _sphereMesh = ClonePrimitiveMesh(PrimitiveType.Sphere);
            _triMesh = BuildTrianglePaperMesh();
            _torusMesh = BuildTorusMesh(0.24f, 0.055f, 16, 8);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            Material MakePaper(string n, Color col, float smooth = 0.12f, float metallic = 0f, bool doubleSided = true, Color? emit = null)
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

            _matWoodDark = MakePaper("Living_WoodDark", new Color(0.24f, 0.15f, 0.09f), 0.22f, 0f, false);
            _matBrass = MakePaper("Living_AntiqueBrass", new Color(0.78f, 0.58f, 0.24f), 0.52f, 0.72f, false);
            _matPaperCream = MakePaper("Living_PaperCream", new Color(0.94f, 0.89f, 0.78f), 0.08f, 0f, true);
            _matPaperVermilion = MakePaper("Living_PaperVermilion", new Color(0.84f, 0.28f, 0.18f), 0.08f, 0f, true);
            _matPaperTeal = MakePaper("Living_PaperTeal", new Color(0.22f, 0.58f, 0.54f), 0.08f, 0f, true);
            _matPaperOchre = MakePaper("Living_PaperOchre", new Color(0.88f, 0.64f, 0.22f), 0.10f, 0f, true);
            _matCatGinger = MakePaper("Living_CatGinger", new Color(0.86f, 0.52f, 0.24f), 0.10f, 0f, false);
            _matCatCalico = MakePaper("Living_CatCalico", new Color(0.80f, 0.72f, 0.60f), 0.10f, 0f, false);
            _matCatTuxedo = MakePaper("Living_CatTuxedo", new Color(0.18f, 0.21f, 0.26f), 0.12f, 0f, false);
            _matGoldGlow = MakePaper("Living_GoldGlow", new Color(1.0f, 0.88f, 0.52f), 0.25f, 0.2f, true, new Color(2.4f, 1.85f, 0.65f));
            _matHeartGlow = MakePaper("Living_HeartGlow", new Color(1.0f, 0.52f, 0.44f), 0.15f, 0f, true, new Color(2.2f, 0.85f, 0.65f));
            _matSmokeCream = MakePaper("Living_SmokeCream", new Color(0.90f, 0.88f, 0.84f), 0.05f, 0f, false, new Color(0.22f, 0.21f, 0.20f));
            _burnerMat = MakePaper("Living_BalloonBurner", new Color(1.0f, 0.72f, 0.30f), 0.2f, 0f, false, new Color(2.6f, 1.35f, 0.35f));
        }

        private void BuildWindmills()
        {
            _windmills.Clear();
            // 4 roof windmills physically anchored onto A01, B01, C01, D01 roof slopes (NEVER floating at chimney-top height!)
            Vector3[] targetStageXZAndFallbackY =
            {
                new Vector3(-6.25f, 3.22f, -6.15f), // A01 Umbrella Workshop roof ridge (clear of chimney)
                new Vector3(-4.55f, 4.95f,  2.75f), // B01 Red Art Studio roof ridge
                new Vector3( 6.15f, 3.85f, -6.10f), // C01 Paper Workshop roof ridge
                new Vector3( 0.15f, 7.20f,  8.65f)  // D01 Clocktower pitched roof
            };
            string[] bldNames =
            {
                "06a_Building_A01_UmbrellaWorkshop",
                "RevealBld_B01",
                "06b_Building_C01_PaperWorkshop",
                "06c_Building_D01_ClockTower"
            };
            float[] yaws = { -22f, 16f, 28f, 0f };
            Material[] sailMats = { _matPaperCream, _matPaperOchre, _matPaperTeal, _matPaperVermilion };

            for (int i = 0; i < 4; i++)
            {
                Vector3 pos = targetStageXZAndFallbackY[i];
                Transform bld = FindChildByName(_stageRoot, bldNames[i]);
                if (bld != null)
                {
                    Bounds b = ComputeStageLocalBounds(bld);
                    if (b.size.sqrMagnitude > 0.1f)
                    {
                        // Aim slightly away from chimneys toward the solid roof slope center
                        float probeX = b.center.x + (i == 0 ? 0.35f : (i == 2 ? -0.35f : 0f));
                        float probeZ = b.center.z - b.extents.z * 0.22f;
                        float roofY = SampleBuildingRoofStageY(bld, probeX, probeZ, b.max.y + 1.2f, b.min.y + b.size.y * 0.35f, pos.y);
                        pos = new Vector3(probeX, roofY - 0.16f, probeZ);
                    }
                }

                var root = new GameObject($"TownWindmill_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = pos;
                root.localRotation = Quaternion.Euler(0f, yaws[i], 0f);

                // Snug timber roof collar + rooted mast extending cleanly down into roof rafters (zero floating gap!)
                CreatePart("RoofCollar", root, _boxMesh, _matWoodDark, new Vector3(0f, 0.08f, 0f), Vector3.zero, new Vector3(0.24f, 0.22f, 0.24f));
                CreatePart("Mast", root, _cylMesh, _matWoodDark, new Vector3(0f, 0.56f, 0f), Vector3.zero, new Vector3(0.095f, 0.74f, 0.095f));
                // Brass bearing hub (emissive increases with energy01)
                Material hubMat = new Material(_matBrass) { name = $"WindmillHub_{i}" };
                _createdMats.Add(hubMat);
                var hubMr = CreatePart("Hub", root, _sphereMesh, hubMat, new Vector3(0f, 1.22f, -0.09f), Vector3.zero, new Vector3(0.22f, 0.22f, 0.22f));

                var rotor = new GameObject("Rotor").transform;
                rotor.SetParent(root, false);
                rotor.localPosition = new Vector3(0f, 1.22f, -0.14f);

                // 4 angled origami paper windmill sails
                for (int s = 0; s < 4; s++)
                {
                    var arm = new GameObject($"Sail_{s}").transform;
                    arm.SetParent(rotor, false);
                    arm.localRotation = Quaternion.Euler(0f, 0f, s * 90f);
                    CreatePart("Spar", arm, _boxMesh, _matWoodDark, new Vector3(0f, 0.42f, 0f), Vector3.zero, new Vector3(0.045f, 0.84f, 0.035f));
                    CreatePart("PaperBlade", arm, _triMesh, sailMats[(i + s) % sailMats.Length], new Vector3(0.16f, 0.56f, 0.02f), new Vector3(0f, 18f, -12f), new Vector3(0.42f, 0.56f, 0.04f));
                }

                _windmills.Add(new WindmillEntry
                {
                    root = root,
                    rotor = rotor,
                    hubRenderer = hubMr,
                    hubMat = hubMat,
                    stagePos = pos + Vector3.up * 1.18f,
                    angleDeg = i * 37f,
                    angularSpeed = 48f + i * 8f,
                    energy01 = 0f
                });
            }
        }

        private float SampleBuildingRoofStageY(Transform bld, float stageX, float stageZ, float topStageY, float minStageY, float fallbackY)
        {
            if (_stageRoot == null || bld == null) return fallbackY;
            Vector3 originW = _stageRoot.TransformPoint(new Vector3(stageX, topStageY, stageZ));
            Vector3 downW = _stageRoot.TransformDirection(Vector3.down).normalized;
            float rayLenW = Mathf.Max(0.2f, (topStageY - minStageY) * Mathf.Max(0.02f, _stageRoot.lossyScale.y));

            RaycastHit[] hits = Physics.RaycastAll(originW, downW, rayLenW, ~0, QueryTriggerInteraction.Ignore);
            float bestRoofY = float.MinValue;
            for (int hi = 0; hi < hits.Length; hi++)
            {
                var h = hits[hi];
                if (h.collider == null || !h.collider.transform.IsChildOf(bld)) continue;
                Vector3 hs = _stageRoot.InverseTransformPoint(h.point);
                // Ignore tiny vertical chimney top spikes by accepting hits with upward normal (roof slope)
                Vector3 nStage = _stageRoot.InverseTransformDirection(h.normal).normalized;
                if (nStage.y >= 0.35f && hs.y >= minStageY && hs.y > bestRoofY)
                {
                    bestRoofY = hs.y;
                }
            }
            if (bestRoofY > minStageY) return bestRoofY;
            return fallbackY;
        }

        private GameObject InstantiateNormalizedTripoProp(GameObject prefab, Transform parent, float targetMaxDimStage, Color? subtleTint = null)
        {
            var inst = Instantiate(prefab, parent);
            inst.name = prefab.name + "_Visual";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            // Remove any colliders inside visual prop so it never interferes with cameras or puppets
            foreach (var col in inst.GetComponentsInChildren<Collider>(true)) Destroy(col);

            // Auto-detect Z-up vs Y-up from Tripo pivot_to_center_bottom bounds before normalizing scale!
            Vector3 chosenEuler = Vector3.zero;
            var firstMf = inst.GetComponentInChildren<MeshFilter>(true);
            if (firstMf != null && firstMf.sharedMesh != null)
            {
                // Compute unrotated bounds in inst local space
                Matrix4x4 toInst = inst.transform.worldToLocalMatrix;
                Bounds rawB = new Bounds(Vector3.zero, Vector3.zero);
                bool hasRaw = false;
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds mb = mf.sharedMesh.bounds;
                    Vector3 c = toInst.MultiplyPoint3x4(mf.transform.TransformPoint(mb.center));
                    Vector3 e = toInst.MultiplyVector(mf.transform.TransformVector(mb.extents));
                    Bounds rb = new Bounds(c, new Vector3(Mathf.Abs(e.x) * 2f, Mathf.Abs(e.y) * 2f, Mathf.Abs(e.z) * 2f));
                    if (!hasRaw) { rawB = rb; hasRaw = true; } else rawB.Encapsulate(rb);
                }
                if (hasRaw)
                {
                    // With pivot_to_center_bottom=true, the true UP axis has min≈0 while the other 2 axes straddle 0!
                    bool zPosUp = rawB.size.z > 1e-4f && rawB.min.z >= -0.08f * rawB.size.z && rawB.max.z > 0.55f * rawB.size.z
                                  && !(rawB.size.y > 1e-4f && rawB.min.y >= -0.08f * rawB.size.y && rawB.max.y > 0.55f * rawB.size.y);
                    bool zNegUp = rawB.size.z > 1e-4f && rawB.max.z <= 0.08f * rawB.size.z && rawB.min.z < -0.55f * rawB.size.z
                                  && !(rawB.size.y > 1e-4f && rawB.min.y >= -0.08f * rawB.size.y && rawB.max.y > 0.55f * rawB.size.y);
                    if (zPosUp) chosenEuler = new Vector3(-90f, 0f, 0f);
                    else if (zNegUp) chosenEuler = new Vector3(90f, 0f, 0f);
                    inst.transform.localRotation = Quaternion.Euler(chosenEuler);
                    Debug.Log($"[TripoPropOrient] name={prefab.name} rawMin={rawB.min} rawMax={rawB.max} chosenEuler={chosenEuler}");
                }
            }

            var rends = inst.GetComponentsInChildren<Renderer>(true);
            Bounds localB = new Bounds(Vector3.zero, Vector3.zero);
            bool hasB = false;
            Matrix4x4 toParent = parent.worldToLocalMatrix;
            foreach (var r in rends)
            {
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                if (subtleTint.HasValue)
                {
                    var mats = r.materials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        if (mats[m].HasProperty("_BaseColor")) mats[m].SetColor("_BaseColor", subtleTint.Value);
                        else if (mats[m].HasProperty("_Color")) mats[m].SetColor("_Color", subtleTint.Value);
                        _createdMats.Add(mats[m]);
                    }
                    r.materials = mats;
                }
                Bounds wb = r.bounds;
                Vector3 c = toParent.MultiplyPoint3x4(wb.center);
                Vector3 e = toParent.MultiplyVector(wb.extents);
                Bounds lb = new Bounds(c, new Vector3(Mathf.Abs(e.x) * 2f, Mathf.Abs(e.y) * 2f, Mathf.Abs(e.z) * 2f));
                if (!hasB) { localB = lb; hasB = true; } else localB.Encapsulate(lb);
            }

            if (hasB)
            {
                float maxDim = Mathf.Max(localB.size.x, Mathf.Max(localB.size.y, localB.size.z));
                if (maxDim > 0.0001f)
                {
                    float sc = targetMaxDimStage / maxDim;
                    inst.transform.localScale = Vector3.one * sc;
                    // Seat bottom-center cleanly at y = 0 in parent frame
                    inst.transform.localPosition = new Vector3(-localB.center.x * sc, -localB.min.y * sc, -localB.center.z * sc);
                }
            }
            return inst;
        }

        private Transform FindDescendantByName(string targetName)
        {
            if (_stageRoot == null || string.IsNullOrEmpty(targetName)) return null;
            var all = _stageRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name == targetName) return all[i];
            }
            return null;
        }

        private bool TrySnapBuildingEaveAnchor(string bldName, Vector3 towardStage, float heightFrac, out Vector3 anchorStage)
        {
            anchorStage = Vector3.zero;
            if (_stageRoot == null) return false;
            Transform bld = FindDescendantByName(bldName);
            if (bld == null) return false;

            var mfs = bld.GetComponentsInChildren<MeshFilter>(true);
            Bounds bStage = new Bounds();
            bool hasB = false;
            Matrix4x4 worldToStage = _stageRoot.worldToLocalMatrix;
            for (int i = 0; i < mfs.Length; i++)
            {
                var mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = worldToStage * mf.transform.localToWorldMatrix;
                Vector3 c = m.MultiplyPoint3x4(mb.center);
                Vector3 ex = m.MultiplyVector(new Vector3(mb.extents.x, 0f, 0f));
                Vector3 ey = m.MultiplyVector(new Vector3(0f, mb.extents.y, 0f));
                Vector3 ez = m.MultiplyVector(new Vector3(0f, 0f, mb.extents.z));
                Vector3 ext = new Vector3(
                    Mathf.Abs(ex.x) + Mathf.Abs(ey.x) + Mathf.Abs(ez.x),
                    Mathf.Abs(ex.y) + Mathf.Abs(ey.y) + Mathf.Abs(ez.y),
                    Mathf.Abs(ex.z) + Mathf.Abs(ey.z) + Mathf.Abs(ez.z));
                Bounds tb = new Bounds(c, ext * 2f);
                if (!hasB) { bStage = tb; hasB = true; } else bStage.Encapsulate(tb);
            }
            if (!hasB || bStage.size.y < 0.25f) return false;

            float eaveY = Mathf.Lerp(bStage.min.y, bStage.max.y, Mathf.Clamp(heightFrac, 0.55f, 0.85f));
            Vector3 startProbe = new Vector3(towardStage.x, eaveY, towardStage.z);
            Vector3 centerAtEave = new Vector3(bStage.center.x, eaveY, bStage.center.z);
            Vector3 dirIn = (centerAtEave - startProbe);
            if (dirIn.sqrMagnitude < 1e-4f) return false;
            dirIn.Normalize();

            Vector3 rayStartW = _stageRoot.TransformPoint(startProbe);
            Vector3 rayDirW = _stageRoot.TransformDirection(dirIn).normalized;
            float rayLenW = (Vector3.Distance(startProbe, centerAtEave) + 1.5f) * Mathf.Max(0.02f, _stageRoot.lossyScale.x);
            var hits = Physics.RaycastAll(rayStartW, rayDirW, rayLenW, ~0, QueryTriggerInteraction.Ignore);
            float bestD = float.MaxValue;
            for (int hi = 0; hi < hits.Length; hi++)
            {
                if (hits[hi].collider != null && hits[hi].collider.transform.IsChildOf(bld) && hits[hi].distance < bestD)
                {
                    bestD = hits[hi].distance;
                    anchorStage = _stageRoot.InverseTransformPoint(hits[hi].point);
                }
            }
            if (bestD < float.MaxValue) return true;

            Vector3 d = (towardStage - centerAtEave);
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
            d.Normalize();
            float tx = Mathf.Abs(d.x) > 1e-4f ? (bStage.extents.x * 0.92f) / Mathf.Abs(d.x) : 99f;
            float tz = Mathf.Abs(d.z) > 1e-4f ? (bStage.extents.z * 0.92f) / Mathf.Abs(d.z) : 99f;
            anchorStage = centerAtEave + d * Mathf.Min(tx, tz);
            return true;
        }

        private bool IsCatenaryClearOfBuildings(Vector3 aStage, Vector3 bStage, float sag, Transform ignoreA, Transform ignoreB)
        {
            if (_stageRoot == null) return true;
            float scaleW = Mathf.Max(0.02f, _stageRoot.lossyScale.x);
            float checkR = 0.14f * scaleW;
            for (int s = 1; s <= 5; s++)
            {
                float u = s / 6f;
                Vector3 pStage = EvalCatenary(aStage, bStage, u, sag);
                var cols = Physics.OverlapSphere(_stageRoot.TransformPoint(pStage), checkR, ~0, QueryTriggerInteraction.Ignore);
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    var c = cols[ci];
                    if (c == null) continue;
                    if (ignoreA != null && c.transform.IsChildOf(ignoreA)) continue;
                    if (ignoreB != null && c.transform.IsChildOf(ignoreB)) continue;
                    string cn = c.gameObject.name;
                    if (cn.Contains("Building_") || cn.Contains("RevealBld_") || cn.Contains("RevealEdge_"))
                        return false;
                }
            }
            return true;
        }

        private void BuildBuntingLines()
        {
            _buntings.Clear();
            // #9 Fix: Anchor every bunting pennant cord 0mm FLUSH to real facing building eaves (ZERO floating / ZERO wall clipping!)
            var spanSpecs = new[]
            {
                new { bldA = "06a_Building_A01_UmbrellaWorkshop", bldB = "RevealBld_B02", hA = 0.72f, hB = 0.72f, sag = 0.28f },
                new { bldA = "RevealBld_B04",                     bldB = "06b_Building_C01_PaperWorkshop", hA = 0.74f, hB = 0.72f, sag = 0.28f },
                new { bldA = "RevealBld_B02",                     bldB = "RevealBld_B03", hA = 0.74f, hB = 0.74f, sag = 0.26f }
            };
            Material[] flagMats = { _matPaperVermilion, _matPaperCream, _matPaperTeal, _matPaperOchre };

            for (int l = 0; l < spanSpecs.Length; l++)
            {
                var sp = spanSpecs[l];
                Transform tfA = FindDescendantByName(sp.bldA);
                Transform tfB = FindDescendantByName(sp.bldB);
                if (tfA == null || tfB == null) continue;

                Vector3 roughA = _stageRoot.InverseTransformPoint(tfA.position);
                Vector3 roughB = _stageRoot.InverseTransformPoint(tfB.position);
                if (!TrySnapBuildingEaveAnchor(sp.bldA, roughB, sp.hA, out Vector3 a)) continue;
                if (!TrySnapBuildingEaveAnchor(sp.bldB, roughA, sp.hB, out Vector3 b)) continue;
                TrySnapBuildingEaveAnchor(sp.bldA, b, sp.hA, out a);
                TrySnapBuildingEaveAnchor(sp.bldB, a, sp.hB, out b);

                float spanLen = Vector3.Distance(a, b);
                if (spanLen < 1.2f || spanLen > 8.5f) continue;

                float sag = sp.sag;
                bool clear = IsCatenaryClearOfBuildings(a, b, sag, tfA, tfB);
                if (!clear)
                {
                    a.y += 0.45f; b.y += 0.45f; sag = 0.16f;
                    clear = IsCatenaryClearOfBuildings(a, b, sag, tfA, tfB);
                    if (!clear) continue;
                }

                var lineRoot = new GameObject($"BuntingLine_{l + 1:D2}").transform;
                lineRoot.SetParent(_ecoRoot.transform, false);
                var flags = new List<BuntingFlag>(6);
                Vector3 dir = (b - a).normalized;
                Quaternion baseRot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up).normalized, Vector3.up);

                CreatePart("WallPeg_A", lineRoot, _sphereMesh, _matBrass, a, Vector3.zero, new Vector3(0.09f, 0.09f, 0.09f));
                CreatePart("WallPeg_B", lineRoot, _sphereMesh, _matBrass, b, Vector3.zero, new Vector3(0.09f, 0.09f, 0.09f));

                int segs = 6;
                for (int s = 0; s < segs; s++)
                {
                    float u0 = (float)s / segs;
                    float u1 = (float)(s + 1) / segs;
                    Vector3 p0 = EvalCatenary(a, b, u0, sag);
                    Vector3 p1 = EvalCatenary(a, b, u1, sag);
                    Vector3 mid = (p0 + p1) * 0.5f;
                    var strGo = CreatePart($"Cord_{s}", lineRoot, _cylMesh, _matWoodDark, mid, Vector3.zero, new Vector3(0.016f, Vector3.Distance(p0, p1) * 0.5f, 0.016f));
                    strGo.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (p1 - p0).normalized);
                }

                for (int f = 0; f < 6; f++)
                {
                    float u = (f + 0.5f) / 6f;
                    Vector3 fp = EvalCatenary(a, b, u, sag) - Vector3.up * 0.025f;
                    var flagTf = new GameObject($"Pennant_{f}").transform;
                    flagTf.SetParent(lineRoot, false);
                    flagTf.localPosition = fp;
                    flagTf.localRotation = baseRot;
                    CreatePart("FlagMesh", flagTf, _triMesh, flagMats[(l * 2 + f) % flagMats.Length], new Vector3(0f, -0.16f, 0f), new Vector3(180f, 0f, 0f), new Vector3(0.24f, 0.30f, 0.02f));
                    flags.Add(new BuntingFlag
                    {
                        tf = flagTf,
                        baseLocalPos = fp,
                        baseLocalRot = baseRot,
                        u = u,
                        phase = l * 2.1f + f * 0.72f
                    });
                }

                _buntings.Add(new BuntingLine
                {
                    root = lineRoot,
                    startStage = a,
                    endStage = b,
                    flags = flags,
                    waveAmp = 0f,
                    waveTime = 0f
                });
            }
            SanitizeOverheadStreetWires();
        }

        private void SanitizeOverheadStreetWires()
        {
            Transform oh = FindDescendantByName("OverheadWires");
            if (oh != null && _stageRoot != null)
            {
                for (int ci = 0; ci < oh.childCount; ci++)
                {
                    Transform wire = oh.GetChild(ci);
                    if (wire == null) continue;
                    var rends = wire.GetComponentsInChildren<Renderer>(true);
                    bool clipsWall = false;
                    for (int ri = 1; ri < rends.Length - 1 && !clipsWall; ri++)
                    {
                        if (rends[ri] == null) continue;
                        var hits = Physics.OverlapSphere(rends[ri].bounds.center, 0.03f, ~0, QueryTriggerInteraction.Ignore);
                        for (int hi = 0; hi < hits.Length; hi++)
                        {
                            string hn = hits[hi] != null ? hits[hi].gameObject.name : string.Empty;
                            if (hn.Contains("Building_") || hn.Contains("RevealBld_"))
                            {
                                clipsWall = true;
                                break;
                            }
                        }
                    }
                    if (clipsWall) wire.gameObject.SetActive(false);
                }
            }
            var catWires = _stageRoot != null ? _stageRoot.GetComponentsInChildren<PhysicsCatenaryWire>(true) : null;
            if (catWires != null)
            {
                for (int i = 0; i < catWires.Length; i++)
                {
                    var cw = catWires[i];
                    if (cw == null) continue;
                    if (Mathf.Abs(cw.anchorALocal.x) > 10.45f) cw.anchorALocal.x = Mathf.Sign(cw.anchorALocal.x) * 10.35f;
                    if (Mathf.Abs(cw.anchorBLocal.x) > 10.45f) cw.anchorBLocal.x = Mathf.Sign(cw.anchorBLocal.x) * 10.35f;
                    cw.EnsureInitialized(forceReinit: true);
                }
            }
        }

        private void BuildPaperCats()
        {
            _cats.Clear();
            // Verified 100% clear cobblestone spots (Cat 1 moved well clear of A01 front-left pillar stones!)
            Vector3[] catPos =
            {
                new Vector3(-4.85f, 0.03f, -8.75f), // Cat 1: A01 front open cobble stoop
                new Vector3( 1.75f, 0.03f, -8.25f), // Cat 2: Central plaza open cobble
                new Vector3( 4.05f, 0.03f, -8.05f)  // Cat 3: Open cobble beside C01 steps
            };
            float[] yaws = { 24f, -18f, -34f };
            Color[] coatTints =
            {
                Color.white,                             // Authentic hand-painted calico-ginger Tripo texture
                new Color(1.00f, 0.94f, 0.84f, 1f),      // Warm cream-honey tabby tint
                new Color(0.76f, 0.80f, 0.86f, 1f)       // Soft twilight-blue-gray tabby tint
            };
            Material[] fallbackMats = { _matCatGinger, _matCatCalico, _matCatTuxedo };

            for (int i = 0; i < 3; i++)
            {
                var root = new GameObject($"PaperCat_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = catPos[i];
                root.localRotation = Quaternion.Euler(0f, yaws[i], 0f);

                var body = new GameObject("Body").transform;
                body.SetParent(root, false);
                Transform head = null;
                Transform tail = null;

                if (tripoCatPrefab != null)
                {
                    InstantiateNormalizedTripoProp(tripoCatPrefab, body, targetMaxDimStage: 0.62f, subtleTint: coatTints[i]);
                }
                else
                {
                    CreatePart("Torso", body, _boxMesh, fallbackMats[i], new Vector3(0f, 0.22f, 0f), Vector3.zero, new Vector3(0.26f, 0.34f, 0.36f));
                    head = new GameObject("Head").transform;
                    head.SetParent(body, false);
                    head.localPosition = new Vector3(0f, 0.44f, -0.06f);
                    CreatePart("Skull", head, _boxMesh, fallbackMats[i], Vector3.zero, Vector3.zero, new Vector3(0.25f, 0.23f, 0.24f));
                    tail = new GameObject("Tail").transform;
                    tail.SetParent(body, false);
                    tail.localPosition = new Vector3(0f, 0.16f, 0.18f);
                    CreatePart("TailSeg", tail, _boxMesh, fallbackMats[i], new Vector3(0f, 0.14f, 0.09f), new Vector3(28f, 0f, 0f), new Vector3(0.065f, 0.32f, 0.065f));
                }

                // Tiny pulsing discovery sparkle above unpetted cat
                var spMr = CreatePart("SparkleHint", root, _sphereMesh, _matGoldGlow, new Vector3(0f, 0.82f, 0f), Vector3.zero, new Vector3(0.06f, 0.06f, 0.06f));

                _cats.Add(new PaperCat
                {
                    root = root,
                    body = body,
                    head = head,
                    tail = tail,
                    sparkleRenderer = spMr,
                    homeStagePos = catPos[i],
                    currentStagePos = catPos[i],
                    baseYaw = yaws[i],
                    phase = i * 2.15f
                });
            }
        }

        private void BuildPaperPuppies()
        {
            _puppies.Clear();
            // #4 Unified Sculpted Craft Style: 2 playful Tripo 3D storybook puppies matching TripoCat & TripoBird!
            Vector3[] centers =
            {
                new Vector3(-1.35f, 0.03f, -7.70f),
                new Vector3( 2.25f, 0.03f, -7.25f)
            };
            float[] rx = { 1.35f, 1.25f };
            float[] rz = { 0.85f, 0.95f };
            Color[] coatTints =
            {
                Color.white,
                new Color(0.92f, 0.84f, 0.74f, 1f)
            };
            Material[] coatMats = { _matCatGinger, _matPaperCream };

            for (int i = 0; i < 2; i++)
            {
                var root = new GameObject($"PaperPuppy_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = centers[i];

                var body = new GameObject("Body").transform;
                body.SetParent(root, false);
                Transform head = null, tail = null, earL = null, earR = null;
                Transform[] legs = null;

                if (tripoPuppyPrefab != null)
                {
                    body.localPosition = Vector3.zero;
                    InstantiateNormalizedTripoProp(tripoPuppyPrefab, body, targetMaxDimStage: 0.68f, subtleTint: coatTints[i]);
                }
                else
                {
                    body.localPosition = new Vector3(0f, 0.24f, 0f);
                    CreatePart("Torso", body, _sphereMesh, coatMats[i], Vector3.zero, Vector3.zero, new Vector3(0.24f, 0.21f, 0.42f));
                    head = new GameObject("Head").transform;
                    head.SetParent(body, false);
                    head.localPosition = new Vector3(0f, 0.14f, 0.22f);
                    CreatePart("Skull", head, _sphereMesh, coatMats[i], Vector3.zero, Vector3.zero, new Vector3(0.22f, 0.20f, 0.23f));
                }

                _puppies.Add(new PaperPuppy
                {
                    root = root,
                    body = body,
                    head = head,
                    tail = tail,
                    earL = earL,
                    earR = earR,
                    legs = legs,
                    patrolCenterStage = centers[i],
                    patrolRadiusX = rx[i],
                    patrolRadiusZ = rz[i],
                    currentStagePos = centers[i],
                    patrolAngle = i * 2.8f,
                    patrolSpeed = 0.58f + i * 0.14f,
                    phase = i * 2.4f
                });
            }
        }

        private void BuildPaperBirds()
        {
            _birds.Clear();
            Vector3[] perches =
            {
                new Vector3(-5.25f, 3.30f, -6.95f),
                new Vector3( 0.55f, 3.65f, -4.85f),
                new Vector3(-0.35f, 7.15f,  8.15f),
                new Vector3( 5.85f, 4.90f, -5.85f),
                new Vector3(-4.20f, 5.20f,  2.85f)
            };
            string[] perchBlds = { "06a_Building_A01_UmbrellaWorkshop", "RevealBld_B04", "06c_Building_D01_ClockTower", "06b_Building_C01_PaperWorkshop", "RevealBld_B01" };
            Color[] birdTints = { Color.white, new Color(1.0f, 0.92f, 0.82f, 1f), new Color(0.84f, 0.94f, 0.96f, 1f), new Color(0.98f, 0.86f, 0.72f, 1f), new Color(0.88f, 0.96f, 0.88f, 1f) };
            Material[] fallbackMats = { _matPaperCream, _matPaperOchre, _matPaperTeal, _matPaperVermilion, _matPaperCream };

            for (int i = 0; i < 5; i++)
            {
                Vector3 pPos = perches[i];
                Transform bld = FindChildByName(_stageRoot, perchBlds[i]);
                if (bld != null)
                {
                    Bounds b = ComputeStageLocalBounds(bld);
                    if (b.size.sqrMagnitude > 0.1f)
                        pPos.y = SampleBuildingRoofStageY(bld, pPos.x, pPos.z, b.max.y + 1.0f, b.min.y + b.size.y * 0.35f, pPos.y);
                }

                var root = new GameObject($"PaperBird_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = pPos;

                Transform lw = null;
                Transform rw = null;
                if (tripoBirdPrefab != null)
                {
                    InstantiateNormalizedTripoProp(tripoBirdPrefab, root, targetMaxDimStage: 0.42f, subtleTint: birdTints[i]);
                }
                else
                {
                    CreatePart("Body", root, _boxMesh, fallbackMats[i], Vector3.zero, new Vector3(-8f, 0f, 0f), new Vector3(0.16f, 0.14f, 0.28f));
                    lw = new GameObject("WingL").transform; lw.SetParent(root, false); lw.localPosition = new Vector3(-0.08f, 0.04f, 0f);
                    CreatePart("WingLMesh", lw, _triMesh, _matPaperCream, new Vector3(-0.14f, 0f, 0f), new Vector3(90f, 0f, 90f), new Vector3(0.24f, 0.28f, 0.02f));
                    rw = new GameObject("WingR").transform; rw.SetParent(root, false); rw.localPosition = new Vector3(0.08f, 0.04f, 0f);
                    CreatePart("WingRMesh", rw, _triMesh, _matPaperCream, new Vector3(0.14f, 0f, 0f), new Vector3(90f, 0f, -90f), new Vector3(0.24f, 0.28f, 0.02f));
                }

                _birds.Add(new PaperBird
                {
                    root = root,
                    leftWing = lw,
                    rightWing = rw,
                    perchStagePos = pPos,
                    currentStagePos = pPos,
                    phase = i * 1.9f,
                    orbitTimer = (i == 3 || i == 4) ? 5.5f + i * 2f : 0f,
                    orbitRadius = 3.0f + i * 0.75f,
                    orbitHeight = 5.4f + (i % 3) * 0.75f
                });
            }
        }

        private void BuildPaperButterflies()
        {
            _butterflies.Clear();
            Vector3[] centers =
            {
                new Vector3(-1.85f, 1.85f, -5.85f),
                new Vector3( 2.15f, 2.25f, -4.60f),
                new Vector3(-4.35f, 1.55f, -7.80f),
                new Vector3( 0.40f, 1.45f, -7.65f),
                new Vector3( 4.65f, 2.55f, -6.40f),
                new Vector3(-2.60f, 3.10f, -2.40f)
            };
            Material[] mats = { _matPaperOchre, _matPaperVermilion, _matPaperTeal, _matPaperCream, _matPaperOchre, _matPaperTeal };

            for (int i = 0; i < centers.Length; i++)
            {
                var root = new GameObject($"PaperButterfly_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = centers[i];

                var lw = new GameObject("WingL").transform;
                lw.SetParent(root, false);
                CreatePart("LM", lw, _triMesh, mats[i], new Vector3(-0.08f, 0f, 0f), new Vector3(90f, 0f, 90f), new Vector3(0.16f, 0.16f, 0.015f));

                var rw = new GameObject("WingR").transform;
                rw.SetParent(root, false);
                CreatePart("RM", rw, _triMesh, mats[i], new Vector3(0.08f, 0f, 0f), new Vector3(90f, 0f, -90f), new Vector3(0.16f, 0.16f, 0.015f));

                _butterflies.Add(new PaperButterfly
                {
                    root = root,
                    leftWing = lw,
                    rightWing = rw,
                    centerStagePos = centers[i],
                    currentStagePos = centers[i],
                    phase = i * 2.15f,
                    speed = 0.78f + (i % 4) * 0.16f
                });
            }
        }

        private void BuildOrigamiBoats()
        {
            _boats.Clear();
            Vector3[] homes =
            {
                new Vector3(-1.65f, 0.03f, -6.75f),
                new Vector3( 0.75f, 0.03f, -6.15f)
            };
            Color[] boatTints = { Color.white, new Color(0.95f, 0.98f, 1.0f, 1f) };
            for (int i = 0; i < 2; i++)
            {
                var root = new GameObject($"OrigamiWaterBoat_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = homes[i];

                if (tripoBoatPrefab != null)
                {
                    InstantiateNormalizedTripoProp(tripoBoatPrefab, root, targetMaxDimStage: 0.56f, subtleTint: boatTints[i]);
                }
                else
                {
                    CreatePart("Hull", root, _boxMesh, _matPaperCream, new Vector3(0f, 0.06f, 0f), Vector3.zero, new Vector3(0.24f, 0.10f, 0.44f));
                    CreatePart("Sail", root, _triMesh, i == 0 ? _matPaperTeal : _matPaperVermilion, new Vector3(0f, 0.22f, 0f), new Vector3(0f, 90f, 0f), new Vector3(0.28f, 0.30f, 0.025f));
                }

                _boats.Add(new OrigamiBoat
                {
                    root = root,
                    homeStagePos = homes[i],
                    yaw = i * 52f + 18f,
                    phase = i * 2.4f
                });
            }
        }

        private void BuildWindChimes()
        {
            _chimes.Clear();
            Vector3[] pos =
            {
                new Vector3(-4.55f, 2.52f, -7.85f), // Hanging cleanly under A01 front eave
                new Vector3( 5.25f, 3.65f, -6.55f)  // Hanging cleanly under C01 balcony
            };
            for (int i = 0; i < 2; i++)
            {
                var root = new GameObject($"BridgeWindChime_{i + 1:D2}").transform;
                root.SetParent(_ecoRoot.transform, false);
                root.localPosition = pos[i];

                CreatePart("TopRing", root, _torusMesh, _matBrass, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 0.72f);
                var rods = new Transform[5];
                for (int r = 0; r < 5; r++)
                {
                    float a = r * Mathf.PI * 2f / 5f;
                    float len = 0.26f + (r % 3) * 0.07f;
                    var rod = CreatePart($"Rod_{r}", root, _cylMesh, _matBrass,
                        new Vector3(Mathf.Cos(a) * 0.13f, -len * 0.55f - 0.05f, Mathf.Sin(a) * 0.13f),
                        Vector3.zero, new Vector3(0.025f, len * 0.5f, 0.025f));
                    rods[r] = rod.transform;
                }
                CreatePart("PaperTag", root, _boxMesh, _matPaperVermilion, new Vector3(0f, -0.52f, 0f), Vector3.zero, new Vector3(0.11f, 0.16f, 0.015f));

                _chimes.Add(new WindChime
                {
                    root = root,
                    rods = rods,
                    stagePos = pos[i] - Vector3.up * 0.25f
                });
            }
        }

        private void BuildSmokeRings()
        {
            for (int i = 0; i < _smokeRings.Length; i++)
            {
                var mr = CreatePart($"ChimneySmokeRing_{i:D2}", _ecoRoot.transform, _torusMesh, _matSmokeCream, Vector3.zero, new Vector3(90f, 0f, 0f), Vector3.one * 0.2f);
                mr.gameObject.SetActive(false);
                _smokeRings[i] = new SmokeRing { tf = mr.transform, active = false };
            }
        }

        private void BuildDriftingLeaves()
        {
            Material[] leafMats = { _matPaperOchre, _matPaperVermilion, _matPaperTeal, _matPaperCream };
            var rng = new System.Random(42077);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            for (int i = 0; i < _leaves.Length; i++)
            {
                Vector3 p = new Vector3(R(-7.2f, 7.2f), R(0.6f, 6.8f), R(-7.5f, 4.5f));
                var mr = CreatePart($"PaperLeaf_{i:D2}", _ecoRoot.transform, _triMesh, leafMats[i % leafMats.Length], p, Vector3.zero, new Vector3(0.16f, 0.14f, 0.015f));
                _leaves[i] = new PaperLeaf
                {
                    tf = mr.transform,
                    pos = p,
                    vel = new Vector3(R(0.18f, 0.42f), R(-0.34f, -0.16f), R(-0.15f, 0.15f)),
                    rotEuler = new Vector3(R(0, 360), R(0, 360), R(0, 360)),
                    rotVel = new Vector3(R(-95, 95), R(-110, 110), R(-90, 90)),
                    phase = R(0f, 6.28f)
                };
            }
        }

        private void BuildHeartPool()
        {
            for (int i = 0; i < _hearts.Length; i++)
            {
                var mr = CreatePart($"HeartFlake_{i:D2}", _ecoRoot.transform, _triMesh, _matHeartGlow, Vector3.zero, Vector3.zero, Vector3.one * 0.16f);
                mr.gameObject.SetActive(false);
                _hearts[i] = new FloatingHeart { tf = mr.transform, active = false };
            }
        }

        private void WireBalloonsAndPuppets()
        {
            _balloonWest = FindChildByName(_stageRoot, "12f_Sky_Balloon_West");
            _balloonEast = FindChildByName(_stageRoot, "12g_Sky_Balloon_East");
            if (_balloonWest != null)
            {
                _balloonWestRest = _balloonWest.localPosition;
                _burnerWestMr = CreatePart("BalloonBurnerGlow_W", _balloonWest, _sphereMesh, _burnerMat, new Vector3(0f, -0.35f, 0f), Vector3.zero, Vector3.one * 0.20f);
            }
            if (_balloonEast != null)
            {
                _balloonEastRest = _balloonEast.localPosition;
                _burnerEastMr = CreatePart("BalloonBurnerGlow_E", _balloonEast, _sphereMesh, _burnerMat, new Vector3(0f, -0.35f, 0f), Vector3.zero, Vector3.one * 0.20f);
            }

            foreach (var p in _stageRoot.GetComponentsInChildren<PaperPuppetActor>(true))
            {
                if (p == null) continue;
                if (p.name.IndexOf("Xiaoman", StringComparison.OrdinalIgnoreCase) >= 0) _xiaoman = p;
                else if (p.name.IndexOf("Xiaoxia", StringComparison.OrdinalIgnoreCase) >= 0) _xiaoxia = p;
            }
        }

        private void Update()
        {
            if (!_initialized) EnsureInitialized();
            if (_ecoRoot == null) return;

            bool storyActive = _tonightStory != null && _tonightStory.IsStoryActive;
            bool curtainClosed = _tonightStory != null && _tonightStory.GetCurtainOpen01() < 0.35f;
            if (_ecoRoot.activeSelf == curtainClosed)
            {
                _ecoRoot.SetActive(!curtainClosed);
            }
            if (curtainClosed) return;

            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            float t = Time.time;

            // Item 12: Synchronize every Living World element cleanly with the 12-layer progressive reveal & story acts!
            SyncLivingWorldWithStoryReveal(storyActive, dt);

            // Handle Two-Hand Clap / F key celebration
            if (_handRig != null && _handRig.JustClappedThisFrame)
            {
                TriggerHandClapWave();
            }

            // Handle PalmSwipe wind burst across windmills, bunting, leaves, birds, chimes
            if (_handRig != null && _handRig.IsHandActiveAndVisible && _handRig.JustSwipedThisFrame)
            {
                ApplySwipeWindAt(_handRig.ActiveHandStageLocalPos, _handRig.LastSwipeDirStage);
            }

            UpdateWindmills(dt);
            UpdateBuntingLines(dt, t);
            UpdatePaperCats(dt, t);
            UpdatePaperPuppies(dt, t);
            UpdatePaperBirds(dt, t);
            UpdatePaperButterflies(dt, t);
            UpdateOrigamiBoats(dt, t);
            UpdateWindChimes(dt, t);
            UpdateSmokeRings(dt);
            UpdateDriftingLeaves(dt, t);
            UpdateHearts(dt);
            UpdateBalloonsAndSandboxPuppets(dt, t, storyActive);
        }

        private int _currentRevealWave = StageProgressiveRevealController.MaxLayer;

        private void SyncLivingWorldWithStoryReveal(bool storyActive, float dt)
        {
            if (_stageReveal == null && _stageRoot != null)
                _stageReveal = _stageRoot.GetComponent<StageProgressiveRevealController>();

            int wave = (storyActive && _stageReveal != null) ? _stageReveal.UnlockedWave : StageProgressiveRevealController.MaxLayer;
            _currentRevealWave = wave;
            float rate = Mathf.Clamp01(dt * 4.5f);

            void GateTf(Transform tf, int reqLayer)
            {
                if (tf == null) return;
                bool show = !storyActive || (_stageReveal == null ? (wave >= reqLayer) : _stageReveal.IsLayerFullyRevealed(reqLayer));
                if (tf.gameObject.activeSelf != show) tf.gameObject.SetActive(show);
                if (show) tf.localScale = Vector3.Lerp(tf.localScale, Vector3.one, rate);
                else tf.localScale = Vector3.one * 0.02f;
            }

            // Windmills: 0=A01(L1), 1=B01(L3), 2=C01(L3), 3=D01(L6)
            int[] wmLayers = { 1, 3, 3, 6 };
            for (int i = 0; i < _windmills.Count; i++) GateTf(_windmills[i].root, wmLayers[Mathf.Min(i, wmLayers.Length - 1)]);

            // Wind chimes: 0=A01(L1), 1=C01(L3)
            int[] chLayers = { 1, 3 };
            for (int i = 0; i < _chimes.Count; i++) GateTf(_chimes[i].root, chLayers[Mathf.Min(i, chLayers.Length - 1)]);

            // Paper cats & puppies: Layer 1/3/4/6
            int[] catLayers = { 1, 3, 6 };
            for (int i = 0; i < _cats.Count; i++) GateTf(_cats[i].root, catLayers[Mathf.Min(i, catLayers.Length - 1)]);
            for (int i = 0; i < _puppies.Count; i++) GateTf(_puppies[i].root, 4);

            // Bunting lines, origami boats: Layer 5 (Central Market & Festoons)
            for (int i = 0; i < _buntings.Count; i++) GateTf(_buntings[i].root, 5);
            for (int i = 0; i < _boats.Count; i++) GateTf(_boats[i].root, 5);

            // Birds, butterflies & drifting autumn paper leaves: Layer 8 (Front Rim & Foliage)
            for (int i = 0; i < _birds.Count; i++) GateTf(_birds[i].root, 8);
            bool stormShelter = storyActive && _tonightStory != null &&
                                (_tonightStory.CurrentAct == TonightAct.Act2_WindowMisunderstanding || _tonightStory.CurrentAct == TonightAct.Act3_ThresholdAndPlane);
            for (int i = 0; i < _butterflies.Count; i++) GateTf(_butterflies[i].root, stormShelter ? 99 : 8);
            bool showLeaves = wave >= 8;
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (_leaves[i].tf != null && _leaves[i].tf.gameObject.activeSelf != showLeaves)
                    _leaves[i].tf.gameObject.SetActive(showLeaves);
            }

            // Story-beat emotional choreography hooks
            if (storyActive && _tonightStory != null && _tonightStory.CurrentAct != _lastStoryActForChoreo)
            {
                _lastStoryActForChoreo = _tonightStory.CurrentAct;
                if (_lastStoryActForChoreo == TonightAct.Act2_WindowMisunderstanding || _lastStoryActForChoreo == TonightAct.Act3_ThresholdAndPlane)
                {
                    for (int i = 0; i < _windmills.Count; i++) if (wave >= wmLayers[Mathf.Min(i, wmLayers.Length - 1)]) SpinWindmill(i, 240f);
                }
                else if (_lastStoryActForChoreo == TonightAct.Act4_PartCloudsAndOneSqm || _lastStoryActForChoreo == TonightAct.Act7_LiftLastCloudFinale)
                {
                    for (int i = 0; i < _birds.Count; i++) { var b = _birds[i]; b.orbitTimer = 6.0f; _birds[i] = b; }
                    for (int i = 0; i < _buntings.Count; i++) { var bl = _buntings[i]; bl.waveAmp = 0.85f; bl.waveTime = 0f; _buntings[i] = bl; }
                }
            }
            else if (!storyActive)
            {
                _lastStoryActForChoreo = TonightAct.Inactive;
            }
        }

        public void TriggerHandClapWave()
        {
            ClapTriggerCount++;
            LastEcosystemEvent = "双手拍掌 · 全镇唤灵波";
            Vector3 center = new Vector3(0f, 3.2f, -3.5f);
            _ambientLife?.TriggerFestoonWave(center);
            _ambientLife?.TriggerForestWindGust(center, Vector3.right);
            _audioSynth?.PlayCelebrationFanfare(StageToWorld(center), 0.58f);

            for (int i = 0; i < _windmills.Count; i++) SpinWindmill(i, 320f);
            if (_xiaoman != null && !_xiaoman.IsMovingOnRoute) _xiaoman.motionState = PuppetMotionState.CheerJump;
            if (_xiaoxia != null && !_xiaoxia.IsMovingOnRoute) _xiaoxia.motionState = PuppetMotionState.ClapHappy;
            for (int i = 0; i < _buntings.Count; i++)
            {
                var bl = _buntings[i];
                bl.waveAmp = 1.0f;
                bl.waveTime = 0f;
                _buntings[i] = bl;
            }
            for (int i = 0; i < _birds.Count; i++)
            {
                var b = _birds[i];
                b.orbitTimer = 5.5f;
                b.orbitAngle = i * 2.1f;
                _birds[i] = b;
            }
            for (int i = 0; i < _chimes.Count; i++)
            {
                var ch = _chimes[i];
                ch.swayVel += 120f;
                _chimes[i] = ch;
            }
            SpawnSmokeRing(new Vector3(-5.8f, 4.6f, -5.6f));
            SpawnSmokeRing(new Vector3(5.6f, 5.2f, -5.2f));
        }

        public bool ApplyPhysicalHandCollision(Vector3 handStagePos, Vector3 handVelStage)
        {
            if (!_initialized || _ecoRoot == null || !_ecoRoot.activeInHierarchy) return false;
            bool touched = false;
            float speed = handVelStage.magnitude;
            Vector3 pushDir = speed > 0.2f ? handVelStage.normalized : Vector3.right;

            for (int i = 0; i < _windmills.Count; i++)
            {
                if (_windmills[i].root != null && _windmills[i].root.gameObject.activeSelf &&
                    Vector3.Distance(_windmills[i].stagePos, handStagePos) < 1.35f)
                {
                    SpinWindmill(i, Mathf.Clamp(220f + speed * 45f, 220f, 520f));
                    touched = true;
                }
            }
            for (int i = 0; i < _chimes.Count; i++)
            {
                if (_chimes[i].root != null && _chimes[i].root.gameObject.activeSelf &&
                    Vector3.Distance(_chimes[i].stagePos, handStagePos) < 1.15f)
                {
                    RingChime(i, (pushDir.x >= 0f ? 1f : -1f) * Mathf.Clamp(100f + speed * 25f, 100f, 220f));
                    touched = true;
                }
            }
            for (int i = 0; i < _boats.Count; i++)
            {
                if (_boats[i].root != null && _boats[i].root.gameObject.activeSelf &&
                    Vector3.Distance(_boats[i].homeStagePos + _boats[i].offsetXZ, handStagePos) < 1.15f)
                {
                    NudgeBoat(i, pushDir);
                    touched = true;
                }
            }
            for (int i = 0; i < _buntings.Count; i++)
            {
                var bl = _buntings[i];
                if (bl.root == null || !bl.root.gameObject.activeSelf) continue;
                Vector3 mid = (bl.startStage + bl.endStage) * 0.5f;
                if (Vector3.Distance(mid, handStagePos) < 2.2f)
                {
                    bl.waveAmp = Mathf.Max(bl.waveAmp, 0.85f);
                    bl.waveTime = 0f;
                    _buntings[i] = bl;
                    touched = true;
                }
            }
            for (int i = 0; i < _cats.Count; i++)
            {
                var cat = _cats[i];
                if (cat.root == null || !cat.root.gameObject.activeSelf || cat.grabbed) continue;
                if (Vector3.Distance(cat.currentStagePos, handStagePos) < 1.15f && cat.happyTimer <= 0.1f)
                {
                    cat.happyTimer = 2.8f;
                    cat.everPetted = true;
                    _cats[i] = cat;
                    SpawnHeartBurst(cat.currentStagePos + Vector3.up * 0.65f);
                    _audioSynth?.PlayPluckNote(5, StageToWorld(cat.currentStagePos), 0.44f);
                    touched = true;
                }
            }
            for (int i = 0; i < _puppies.Count; i++)
            {
                var p = _puppies[i];
                if (p.root == null || !p.root.gameObject.activeSelf) continue;
                if (Vector3.Distance(p.currentStagePos, handStagePos) < 1.25f && p.happyTimer <= 0.1f)
                {
                    p.happyTimer = 3.2f;
                    _puppies[i] = p;
                    SpawnHeartBurst(p.currentStagePos + Vector3.up * 0.65f);
                    _audioSynth?.PlayPluckNote(7, StageToWorld(p.currentStagePos), 0.46f);
                    LastEcosystemEvent = "轻抚小狗 · 摇尾欢跳";
                    touched = true;
                }
            }
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (_leaves[i].tf != null && _leaves[i].tf.gameObject.activeSelf &&
                    Vector3.Distance(_leaves[i].pos, handStagePos) < 1.85f)
                {
                    _leaves[i].vel += new Vector3(pushDir.x * 2.2f, 1.0f, pushDir.z * 1.8f);
                }
            }
            return touched;
        }

        public void ApplySwipeWindAt(Vector3 handStagePos, Vector3 swipeDir)
        {
            for (int i = 0; i < _windmills.Count; i++)
            {
                if (Vector3.Distance(_windmills[i].stagePos, handStagePos) < 7.5f)
                {
                    SpinWindmill(i, 420f);
                }
            }
            for (int i = 0; i < _buntings.Count; i++)
            {
                var bl = _buntings[i];
                Vector3 mid = (bl.startStage + bl.endStage) * 0.5f;
                if (Vector3.Distance(mid, handStagePos) < 7.0f)
                {
                    bl.waveAmp = 1.0f;
                    bl.waveTime = 0f;
                    _buntings[i] = bl;
                }
            }
            for (int i = 0; i < _chimes.Count; i++)
            {
                if (Vector3.Distance(_chimes[i].stagePos, handStagePos) < 5.5f)
                {
                    RingChime(i, swipeDir.x >= 0f ? 140f : -140f);
                }
            }
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (Vector3.Distance(_leaves[i].pos, handStagePos) < 6.5f)
                {
                    _leaves[i].vel += new Vector3(swipeDir.x * 2.8f, 1.35f, swipeDir.z * 2.2f);
                }
            }
            for (int i = 0; i < _boats.Count; i++)
            {
                if (Vector3.Distance(_boats[i].homeStagePos + _boats[i].offsetXZ, handStagePos) < 4.5f)
                {
                    NudgeBoat(i, swipeDir);
                }
            }
        }

        public bool TryHandleHandInteract(Vector3 handStagePos, Vector2 mouseScreenPos, bool isXr)
        {
            Camera cam = Camera.main;
            // 1. Check Paper Cats (Pet or PinchGrab)
            for (int i = 0; i < _cats.Count; i++)
            {
                if (IsNearTarget(_cats[i].currentStagePos + Vector3.up * 0.35f, handStagePos, mouseScreenPos, isXr, cam, 1.35f, 48f))
                {
                    PetCat(i);
                    if (_handRig != null && _handRig.IsPinchingOrGrabbing && _grabbedCatIndex < 0)
                    {
                        var c = _cats[i];
                        c.grabbed = true;
                        _cats[i] = c;
                        _grabbedCatIndex = i;
                        _handRig.IsGrabOccupied = true;
                    }
                    return true;
                }
            }

            // 2. Check Windmills (Poke to spin)
            for (int i = 0; i < _windmills.Count; i++)
            {
                if (IsNearTarget(_windmills[i].stagePos, handStagePos, mouseScreenPos, isXr, cam, 1.65f, 52f))
                {
                    SpinWindmill(i, 440f);
                    return true;
                }
            }

            // 3. Check Wind Chimes
            for (int i = 0; i < _chimes.Count; i++)
            {
                if (IsNearTarget(_chimes[i].stagePos, handStagePos, mouseScreenPos, isXr, cam, 1.45f, 48f))
                {
                    RingChime(i, 155f);
                    return true;
                }
            }

            // 4. Check Origami Boats
            for (int i = 0; i < _boats.Count; i++)
            {
                if (IsNearTarget(_boats[i].homeStagePos + _boats[i].offsetXZ, handStagePos, mouseScreenPos, isXr, cam, 1.35f, 44f))
                {
                    NudgeBoat(i, new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)));
                    return true;
                }
            }

            return false;
        }

        public void SpinWindmill(int idx, float impulseDegPerSec)
        {
            if (idx < 0 || idx >= _windmills.Count) return;
            var w = _windmills[idx];
            w.angularSpeed = Mathf.Clamp(w.angularSpeed + impulseDegPerSec, 40f, 680f);
            w.energy01 = Mathf.Clamp01(w.energy01 + 0.58f);
            if (w.energy01 >= 0.95f) w.chargedHoldTimer = 22f;
            _windmills[idx] = w;
            LastEcosystemEvent = $"屋顶风车 #{idx + 1} 疾转充能";
            _audioSynth?.PlayWindChime(StageToWorld(w.stagePos), idx, 0.42f);
        }

        public float GetWindmillEnergy(int idx) => (idx >= 0 && idx < _windmills.Count) ? _windmills[idx].energy01 : 0f;
        public Vector3 GetWindmillStagePos(int idx) => (idx >= 0 && idx < _windmills.Count) ? _windmills[idx].stagePos : Vector3.zero;
        public bool IsCatPetted(int idx) => (idx >= 0 && idx < _cats.Count) && _cats[idx].everPetted;
        public Vector3 GetCatStagePos(int idx) => (idx >= 0 && idx < _cats.Count) ? _cats[idx].currentStagePos : Vector3.zero;

        public void PetCat(int idx)
        {
            if (idx < 0 || idx >= _cats.Count) return;
            var c = _cats[idx];
            c.everPetted = true;
            c.happyTimer = 1.65f;
            _cats[idx] = c;
            LastEcosystemEvent = $"抚摸剪纸小猫 #{idx + 1} · 咕噜呼噜";
            SpawnHeartBurst(c.currentStagePos + Vector3.up * 0.65f);
            _audioSynth?.PlayCatPurrChime(StageToWorld(c.currentStagePos), 0.58f);
        }

        public void TriggerPalmBirdSummon(Vector3 stagePos)
        {
            if (_birds.Count == 0) return;
            for (int i = 0; i < _birds.Count; i++)
            {
                var b = _birds[i];
                b.flyingToPalm = true;
                _birds[i] = b;
            }
            LastEcosystemEvent = "掌心停落 · 纸麻雀飞来";
            _audioSynth?.PlayBirdChirp(StageToWorld(stagePos), 0.48f);
        }

        private void RingChime(int idx, float impulse)
        {
            if (idx < 0 || idx >= _chimes.Count) return;
            var ch = _chimes[idx];
            if (ch.cooldown > 0f) return;
            ch.swayVel += impulse;
            ch.cooldown = 0.28f;
            _chimes[idx] = ch;
            LastEcosystemEvent = $"屋檐铜铃风铃 #{idx + 1}";
            _audioSynth?.PlayWindChime(StageToWorld(ch.stagePos), UnityEngine.Random.Range(0, 6), 0.52f);
        }

        private void NudgeBoat(int idx, Vector3 dir)
        {
            if (idx < 0 || idx >= _boats.Count) return;
            var b = _boats[idx];
            Vector3 d = new Vector3(dir.x, 0f, dir.z);
            if (d.sqrMagnitude < 0.01f) d = Vector3.right;
            d.Normalize();
            b.velXZ += d * 1.45f;
            b.yawVel += 160f;
            _boats[idx] = b;
            LastEcosystemEvent = $"水洼折纸小船 #{idx + 1} 推波打转";
            _audioSynth?.PlayWaterSplash(StageToWorld(b.homeStagePos + b.offsetXZ), 0.50f);
        }

        private void UpdateWindmills(float dt)
        {
            float gust = _ambientLife != null ? _ambientLife.CurrentGustStrength : 1f;
            for (int i = 0; i < _windmills.Count; i++)
            {
                var w = _windmills[i];
                float baseSpeed = (48f + i * 7f) * gust;
                w.angularSpeed = Mathf.Lerp(w.angularSpeed, baseSpeed, dt * 0.65f);
                if (w.chargedHoldTimer > 0f)
                {
                    w.chargedHoldTimer -= dt;
                    w.energy01 = Mathf.Max(w.energy01, 0.96f);
                }
                else
                {
                    w.energy01 = Mathf.MoveTowards(w.energy01, Mathf.Clamp01((w.angularSpeed - 120f) / 360f), dt * 0.25f);
                }

                w.angleDeg = (w.angleDeg + w.angularSpeed * dt) % 360f;
                if (w.rotor != null) w.rotor.localRotation = Quaternion.Euler(0f, 0f, -w.angleDeg);
                if (w.hubMat != null && w.hubMat.HasProperty("_EmissionColor"))
                {
                    if (w.energy01 > 0.05f) w.hubMat.EnableKeyword("_EMISSION");
                    w.hubMat.SetColor("_EmissionColor", new Color(2.4f, 1.75f, 0.45f) * w.energy01);
                }
                _windmills[i] = w;
            }
        }

        private void UpdateBuntingLines(float dt, float t)
        {
            float gust = _ambientLife != null ? _ambientLife.CurrentGustStrength : 1f;
            for (int l = 0; l < _buntings.Count; l++)
            {
                var bl = _buntings[l];
                if (bl.waveAmp > 0.001f)
                {
                    bl.waveAmp = Mathf.MoveTowards(bl.waveAmp, 0f, dt * 0.65f);
                    bl.waveTime += dt * 5.2f;
                }
                for (int f = 0; f < bl.flags.Count; f++)
                {
                    var fl = bl.flags[f];
                    if (fl.tf == null) continue;
                    float idleSwing = Mathf.Sin(t * 2.4f * gust + fl.phase) * 14f * gust;
                    float waveSwing = Mathf.Sin(bl.waveTime - fl.u * 6.5f) * 34f * bl.waveAmp;
                    fl.tf.localRotation = fl.baseLocalRot * Quaternion.Euler(idleSwing + waveSwing, 0f, Mathf.Cos(t * 1.9f + fl.phase) * 6f);
                }
                _buntings[l] = bl;
            }
        }

        private void UpdatePaperCats(float dt, float t)
        {
            bool handVis = _handRig != null && _handRig.IsHandActiveAndVisible;
            Vector3 handPos = handVis ? _handRig.ActiveHandStageLocalPos : Vector3.zero;

            for (int i = 0; i < _cats.Count; i++)
            {
                var c = _cats[i];
                if (c.root == null) continue;

                if (c.grabbed)
                {
                    if (_handRig != null && _handRig.IsPinchingOrGrabbing)
                    {
                        c.currentStagePos = Vector3.Lerp(c.currentStagePos, handPos - Vector3.up * 0.35f, Mathf.Clamp01(dt * 18f));
                        c.root.localPosition = c.currentStagePos;
                        c.body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 9f) * 14f);
                    }
                    else
                    {
                        c.grabbed = false;
                        if (_grabbedCatIndex == i)
                        {
                            _grabbedCatIndex = -1;
                            if (_handRig != null) _handRig.IsGrabOccupied = false;
                        }
                        c.happyTimer = 0.8f;
                        _audioSynth?.PlayCatPurrChime(StageToWorld(c.currentStagePos), 0.45f);
                    }
                }
                else
                {
                    // Gentle living cat stroll along safe mini-arc around home stoop (pauses gracefully to sniff & watch your hand!)
                    float strollCycle = Mathf.Sin(t * 0.42f + c.phase);
                    float strollX = strollCycle * 0.45f;
                    float strollZ = Mathf.Cos(t * 0.42f + c.phase) * 0.22f;
                    Vector3 strollGoal = c.homeStagePos + new Vector3(strollX, 0f, strollZ);
                    Vector3 prevCatPos = c.currentStagePos;
                    c.currentStagePos = Vector3.Lerp(c.currentStagePos, strollGoal, Mathf.Clamp01(dt * 2.2f));
                    Vector3 catMove = c.currentStagePos - prevCatPos;
                    float walkBob = catMove.magnitude > 0.001f ? Mathf.Abs(Mathf.Sin(t * 7.5f + c.phase)) * 0.032f : 0f;
                    float hopY = walkBob;
                    float spinYaw = 0f;
                    if (c.happyTimer > 0f)
                    {
                        c.happyTimer -= dt;
                        float h = Mathf.Clamp01(c.happyTimer / 1.65f);
                        hopY = Mathf.Abs(Mathf.Sin(t * 12f)) * 0.28f * h;
                        spinYaw = Mathf.Sin(t * 9f) * 35f * h;
                    }
                    c.root.localPosition = c.currentStagePos + Vector3.up * hopY;
                    float faceYaw = c.baseYaw + Mathf.Sin(t * 0.42f + c.phase) * 28f + spinYaw;
                    c.root.localRotation = Quaternion.Euler(0f, faceYaw, 0f);

                    float breath = 1f + 0.032f * Mathf.Sin(t * 2.5f + c.phase);
                    if (c.body != null)
                    {
                        c.body.localScale = new Vector3(1f, breath, 1f);
                        float bodyTilt = Mathf.Sin(t * 1.4f + c.phase) * 3.5f;
                        float trackYaw = 0f;
                        if (handVis && Vector3.Distance(handPos, c.currentStagePos) < 4.5f)
                        {
                            Vector3 toH = handPos - c.currentStagePos;
                            trackYaw = Mathf.Clamp(Mathf.Atan2(toH.x, -toH.z) * Mathf.Rad2Deg - c.baseYaw, -38f, 38f);
                        }
                        c.body.localRotation = Quaternion.Euler(0f, c.head == null ? trackYaw * 0.55f : 0f, bodyTilt);
                    }

                    // Head/tail procedural tracking (if split-part fallback is active)
                    float headYaw = Mathf.Sin(t * 1.1f + c.phase) * 10f;
                    if (handVis && Vector3.Distance(handPos, c.currentStagePos) < 4.5f)
                    {
                        Vector3 toH = handPos - c.currentStagePos;
                        headYaw = Mathf.Clamp(Mathf.Atan2(toH.x, -toH.z) * Mathf.Rad2Deg - c.baseYaw, -42f, 42f);
                    }
                    if (c.head != null) c.head.localRotation = Quaternion.Euler(Mathf.Sin(t * 2f + c.phase) * 4f, headYaw, 0f);
                    if (c.tail != null) c.tail.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * (c.happyTimer > 0f ? 11f : 3.2f) + c.phase) * 28f, 0f);
                }

                if (c.sparkleRenderer != null)
                {
                    bool showHint = !c.everPetted && (Mathf.Sin(t * 2.5f + c.phase) > 0.35f);
                    c.sparkleRenderer.enabled = showHint;
                }
                _cats[i] = c;
            }
        }

        private void UpdatePaperPuppies(float dt, float t)
        {
            bool handVis = _handRig != null && _handRig.IsHandActiveAndVisible;
            Vector3 handPos = handVis ? _handRig.ActiveHandStageLocalPos : Vector3.zero;

            for (int i = 0; i < _puppies.Count; i++)
            {
                var p = _puppies[i];
                if (p.root == null || !p.root.gameObject.activeSelf) continue;

                bool handClose = handVis && Vector3.Distance(handPos, p.currentStagePos) < 3.6f;
                if (p.happyTimer > 0f) p.happyTimer -= dt;

                bool isMoving = !handClose && p.happyTimer <= 0.1f;
                if (isMoving)
                {
                    p.patrolAngle += dt * p.patrolSpeed;
                }
                Vector3 goal = p.patrolCenterStage + new Vector3(
                    Mathf.Cos(p.patrolAngle) * p.patrolRadiusX,
                    0f,
                    Mathf.Sin(p.patrolAngle * 1.5f) * p.patrolRadiusZ);

                Vector3 prev = p.currentStagePos;
                p.currentStagePos = Vector3.Lerp(p.currentStagePos, goal, Mathf.Clamp01(dt * (isMoving ? 3.2f : 1.0f)));
                Vector3 move = p.currentStagePos - prev;
                float speed = move.magnitude / Mathf.Max(0.005f, dt);

                float happyHop = p.happyTimer > 0f ? Mathf.Abs(Mathf.Sin(t * 14f + p.phase)) * 0.26f * Mathf.Clamp01(p.happyTimer / 2.2f) : 0f;
                float trotBounce = isMoving ? Mathf.Abs(Mathf.Sin(t * 11f + p.phase)) * 0.045f : 0f;
                p.root.localPosition = p.currentStagePos + Vector3.up * (happyHop + trotBounce);

                if (handClose)
                {
                    Vector3 toH = new Vector3(handPos.x - p.currentStagePos.x, 0f, handPos.z - p.currentStagePos.z);
                    if (toH.sqrMagnitude > 1e-4f)
                        p.root.localRotation = Quaternion.Slerp(p.root.localRotation, Quaternion.LookRotation(toH.normalized, Vector3.up), Mathf.Clamp01(dt * 8f));
                }
                else if (move.sqrMagnitude > 1e-6f)
                {
                    Vector3 flatDir = new Vector3(move.x, 0f, move.z);
                    if (flatDir.sqrMagnitude > 1e-6f)
                        p.root.localRotation = Quaternion.Slerp(p.root.localRotation, Quaternion.LookRotation(flatDir.normalized, Vector3.up), Mathf.Clamp01(dt * 7f));
                }

                float wagFreq = (p.happyTimer > 0f || handClose) ? 18f : 8.5f;
                float wagAmp = (p.happyTimer > 0f || handClose) ? 38f : 22f;
                if (p.tail != null) p.tail.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * wagFreq + p.phase) * wagAmp, 0f);
                if (p.head != null)
                {
                    float pitchUp = (handClose || p.happyTimer > 0f) ? -18f : Mathf.Sin(t * 2.5f + p.phase) * 5f;
                    float headTilt = handClose ? 14f * Mathf.Sin(t * 2.1f + p.phase) : Mathf.Sin(t * 1.8f + p.phase) * 6f;
                    p.head.localRotation = Quaternion.Euler(pitchUp, 0f, headTilt);
                }
                float earBounce = (isMoving || p.happyTimer > 0f) ? Mathf.Sin(t * 11f + p.phase) * 14f : 0f;
                if (p.earL != null) p.earL.localRotation = Quaternion.Euler(0f, 0f, earBounce);
                if (p.earR != null) p.earR.localRotation = Quaternion.Euler(0f, 0f, -earBounce);
                if (p.legs != null)
                {
                    float stride = Mathf.Clamp01(speed * 1.2f) * 28f;
                    for (int l = 0; l < p.legs.Length; l++)
                    {
                        if (p.legs[l] == null) continue;
                        float sgn = (l == 0 || l == 3) ? 1f : -1f;
                        p.legs[l].localRotation = Quaternion.Euler(Mathf.Sin(t * 11f + p.phase) * stride * sgn, 0f, 0f);
                    }
                }
                if (p.body != null && p.legs == null)
                {
                    float rockRoll = isMoving ? Mathf.Sin(t * 10f + p.phase) * 5.5f : (handClose || p.happyTimer > 0f ? Mathf.Sin(t * 14f + p.phase) * 7.5f : 0f);
                    float rockPitch = isMoving ? Mathf.Cos(t * 10f + p.phase) * 3.5f : (handClose ? -8f : 0f);
                    p.body.localRotation = Quaternion.Euler(rockPitch, 0f, rockRoll);
                }
                _puppies[i] = p;
            }
        }

        private void UpdatePaperBirds(float dt, float t)
        {
            bool palmSummon = _handRig != null && _handRig.IsHandActiveAndVisible && _handRig.IsOpenPalmSummoning;
            Vector3 handPos = palmSummon ? _handRig.ActiveHandStageLocalPos : Vector3.zero;

            for (int i = 0; i < _birds.Count; i++)
            {
                var b = _birds[i];
                if (b.root == null) continue;

                Vector3 targetPos;
                bool airborne;

                if (palmSummon)
                {
                    if (!b.flyingToPalm && i == 0) _audioSynth?.PlayBirdChirp(StageToWorld(b.currentStagePos), 0.42f);
                    b.flyingToPalm = true;
                    airborne = true;
                    float a = t * 2.6f + i * 2.09f;
                    targetPos = handPos + new Vector3(Mathf.Cos(a) * (0.45f + i * 0.22f), 0.55f + i * 0.16f, Mathf.Sin(a) * (0.45f + i * 0.22f));
                }
                else if (b.orbitTimer > 0f)
                {
                    b.flyingToPalm = false;
                    b.orbitTimer -= dt;
                    b.orbitAngle += dt * 1.45f;
                    airborne = true;
                    targetPos = new Vector3(
                        Mathf.Cos(b.orbitAngle) * b.orbitRadius,
                        b.orbitHeight + Mathf.Sin(t * 3.1f + b.phase) * 0.45f,
                        -2.2f + Mathf.Sin(b.orbitAngle) * (b.orbitRadius * 0.72f));
                }
                else
                {
                    b.flyingToPalm = false;
                    if (Mathf.Sin(t * 0.22f + b.phase * 1.7f) > 0.96f && b.orbitTimer <= 0f)
                    {
                        b.orbitTimer = 6.5f;
                        b.orbitAngle = b.phase;
                    }
                    float distToPerch = Vector3.Distance(b.currentStagePos, b.perchStagePos);
                    airborne = distToPerch > 0.12f;
                    float hop = (!airborne && Mathf.Sin(t * 2.1f + b.phase) > 0.78f) ? Mathf.Abs(Mathf.Sin(t * 14f)) * 0.14f : 0f;
                    targetPos = b.perchStagePos + Vector3.up * hop;
                }

                Vector3 prev = b.currentStagePos;
                b.currentStagePos = Vector3.Lerp(b.currentStagePos, targetPos, Mathf.Clamp01(dt * (airborne ? 4.2f : 8f)));
                b.root.localPosition = b.currentStagePos;

                Vector3 move = b.currentStagePos - prev;
                if (airborne && move.sqrMagnitude > 1e-6f)
                {
                    Quaternion look = Quaternion.LookRotation(move.normalized, Vector3.up);
                    b.root.localRotation = Quaternion.Slerp(b.root.localRotation, look, Mathf.Clamp01(dt * 10f));
                }
                else
                {
                    b.root.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.9f + b.phase) * 45f, 0f);
                }

                b.flapPhase += dt * (airborne ? 24f : 3.5f);
                float flapDeg = airborne ? Mathf.Sin(b.flapPhase) * 44f : 10f;
                if (b.leftWing != null) b.leftWing.localRotation = Quaternion.Euler(0f, 0f, flapDeg);
                if (b.rightWing != null) b.rightWing.localRotation = Quaternion.Euler(0f, 0f, -flapDeg);

                _birds[i] = b;
            }
        }

        private void UpdatePaperButterflies(float dt, float t)
        {
            bool handVis = _handRig != null && _handRig.IsHandActiveAndVisible;
            Vector3 handPos = handVis ? _handRig.ActiveHandStageLocalPos : Vector3.zero;

            for (int i = 0; i < _butterflies.Count; i++)
            {
                var bf = _butterflies[i];
                if (bf.root == null) continue;
                float a = t * bf.speed + bf.phase;
                Vector3 fig8 = bf.centerStagePos + new Vector3(Mathf.Sin(a) * 1.65f, Mathf.Sin(a * 2.1f) * 0.48f, Mathf.Sin(a * 2f) * 1.05f);
                if (handVis && Vector3.Distance(handPos, bf.centerStagePos) < 4.8f)
                {
                    fig8 = Vector3.Lerp(fig8, handPos + new Vector3(Mathf.Cos(a * 2f) * 0.42f, 0.28f, Mathf.Sin(a * 2f) * 0.42f), 0.62f);
                }
                Vector3 prev = bf.currentStagePos;
                bf.currentStagePos = Vector3.Lerp(bf.currentStagePos, fig8, Mathf.Clamp01(dt * 3.8f));
                bf.root.localPosition = bf.currentStagePos;

                Vector3 dir = bf.currentStagePos - prev;
                if (dir.sqrMagnitude > 1e-6f) bf.root.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

                float flap = Mathf.Sin(t * 20f + bf.phase) * 52f;
                if (bf.leftWing != null) bf.leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
                if (bf.rightWing != null) bf.rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);
                _butterflies[i] = bf;
            }
        }

        private void UpdateOrigamiBoats(float dt, float t)
        {
            for (int i = 0; i < _boats.Count; i++)
            {
                var b = _boats[i];
                if (b.root == null) continue;
                b.offsetXZ += b.velXZ * dt;
                b.offsetXZ = Vector3.ClampMagnitude(b.offsetXZ, 0.85f);
                b.velXZ = Vector3.Lerp(b.velXZ, -b.offsetXZ * 0.9f, dt * 2.2f);
                b.yaw += b.yawVel * dt;
                b.yawVel = Mathf.Lerp(b.yawVel, 0f, dt * 2.5f);

                float bob = Mathf.Sin(t * 2.2f + b.phase) * 0.025f;
                float roll = Mathf.Sin(t * 1.8f + b.phase) * 6f;
                b.root.localPosition = b.homeStagePos + b.offsetXZ + Vector3.up * bob;
                b.root.localRotation = Quaternion.Euler(Mathf.Cos(t * 1.5f + b.phase) * 4f, b.yaw, roll);
                _boats[i] = b;
            }
        }

        private void UpdateWindChimes(float dt, float t)
        {
            for (int i = 0; i < _chimes.Count; i++)
            {
                var ch = _chimes[i];
                if (ch.cooldown > 0f) ch.cooldown -= dt;
                float spring = -ch.swayAngle * 18f - ch.swayVel * 2.8f;
                ch.swayVel += spring * dt;
                ch.swayAngle = Mathf.Clamp(ch.swayAngle + ch.swayVel * dt, -32f, 32f);
                float breeze = Mathf.Sin(t * 1.8f + i * 2.1f) * 3.5f;
                if (ch.root != null) ch.root.localRotation = Quaternion.Euler(breeze, 0f, ch.swayAngle);
                _chimes[i] = ch;
            }
        }

        private void UpdateSmokeRings(float dt)
        {
            // During Story Mode, ChimneyWisp_A01/C01 particle wisps handle chimney smoke cleanly without hard torus rings floating mid-air
            bool storyOn = _tonightStory != null && _tonightStory.IsStoryActive;
            if (storyOn || _currentRevealWave < 1)
            {
                for (int i = 0; i < _smokeRings.Length; i++)
                {
                    if (_smokeRings[i].active)
                    {
                        _smokeRings[i].active = false;
                        if (_smokeRings[i].tf != null) _smokeRings[i].tf.gameObject.SetActive(false);
                    }
                }
                return;
            }
            _smokeSpawnTimer -= dt;
            if (_smokeSpawnTimer <= 0f)
            {
                _smokeSpawnTimer = 2.6f;
                bool a01 = (_currentRevealWave < 3) || ((_nextRingIdx % 2) == 0);
                SpawnSmokeRing(a01 ? new Vector3(-5.85f, 4.70f, -5.60f) : new Vector3(5.65f, 5.25f, -5.15f));
            }
            for (int i = 0; i < _smokeRings.Length; i++)
            {
                ref var r = ref _smokeRings[i];
                if (!r.active || r.tf == null) continue;
                r.age += dt;
                if (r.age >= r.life)
                {
                    r.active = false;
                    r.tf.gameObject.SetActive(false);
                }
                else
                {
                    float u = r.age / r.life;
                    r.pos += r.vel * dt;
                    r.tf.localPosition = r.pos;
                    float sc = Mathf.Lerp(0.28f, 1.35f, u) * (1f - u * 0.35f);
                    r.tf.localScale = Vector3.one * sc;
                }
            }
        }

        private void SpawnSmokeRing(Vector3 stagePos)
        {
            ref var r = ref _smokeRings[_nextRingIdx];
            _nextRingIdx = (_nextRingIdx + 1) % _smokeRings.Length;
            r.pos = stagePos;
            r.vel = new Vector3(0.18f, 0.65f, 0.06f);
            r.age = 0f;
            r.life = 3.6f;
            r.active = true;
            if (r.tf != null)
            {
                r.tf.gameObject.SetActive(true);
                r.tf.localPosition = stagePos;
                r.tf.localScale = Vector3.one * 0.28f;
            }
        }

        private void UpdateDriftingLeaves(float dt, float t)
        {
            if (_currentRevealWave < 8) return;
            float gust = _ambientLife != null ? _ambientLife.CurrentGustStrength : 1f;
            for (int i = 0; i < _leaves.Length; i++)
            {
                ref var lf = ref _leaves[i];
                if (lf.tf == null) continue;
                lf.vel.x = Mathf.Lerp(lf.vel.x, 0.28f * gust, dt * 1.2f);
                lf.vel.y = Mathf.Lerp(lf.vel.y, -0.24f, dt * 1.4f);
                lf.vel.z = Mathf.Lerp(lf.vel.z, Mathf.Sin(t * 0.9f + lf.phase) * 0.14f, dt * 1.2f);
                lf.pos += lf.vel * dt;
                if (lf.pos.y < 0.18f || lf.pos.x > 8.5f || lf.pos.x < -8.5f)
                {
                    lf.pos = new Vector3(UnityEngine.Random.Range(-7.2f, 6.2f), UnityEngine.Random.Range(5.8f, 7.6f), UnityEngine.Random.Range(-7.2f, 4.0f));
                }
                lf.rotEuler += lf.rotVel * dt;
                lf.tf.localPosition = lf.pos;
                lf.tf.localRotation = Quaternion.Euler(lf.rotEuler);
            }
        }

        private void SpawnHeartBurst(Vector3 stagePos)
        {
            for (int k = 0; k < 3; k++)
            {
                ref var h = ref _hearts[_nextHeartIdx];
                _nextHeartIdx = (_nextHeartIdx + 1) % _hearts.Length;
                h.pos = stagePos + new Vector3(UnityEngine.Random.Range(-0.22f, 0.22f), k * 0.10f, UnityEngine.Random.Range(-0.18f, 0.18f));
                h.age = 0f;
                h.life = 1.25f;
                h.active = true;
                if (h.tf != null)
                {
                    h.tf.gameObject.SetActive(true);
                    h.tf.localPosition = h.pos;
                }
            }
        }

        private void UpdateHearts(float dt)
        {
            for (int i = 0; i < _hearts.Length; i++)
            {
                ref var h = ref _hearts[i];
                if (!h.active || h.tf == null) continue;
                h.age += dt;
                if (h.age >= h.life)
                {
                    h.active = false;
                    h.tf.gameObject.SetActive(false);
                }
                else
                {
                    float u = h.age / h.life;
                    h.pos.y += 0.65f * dt;
                    h.tf.localPosition = h.pos;
                    h.tf.localRotation = Quaternion.Euler(0f, h.age * 160f, 0f);
                    h.tf.localScale = Vector3.one * (0.18f * (1f - u * 0.65f));
                }
            }
        }

        private void UpdateBalloonsAndSandboxPuppets(float dt, float t, bool storyActive)
        {
            float pulseW = 0.45f + 0.55f * Mathf.Pow(Mathf.Clamp01(Mathf.Sin(t * 0.85f)), 4f);
            float pulseE = 0.45f + 0.55f * Mathf.Pow(Mathf.Clamp01(Mathf.Sin(t * 0.85f + 2.4f)), 4f);
            if (_burnerWestMr != null) _burnerWestMr.transform.localScale = Vector3.one * (0.14f + 0.12f * pulseW);
            if (_burnerEastMr != null) _burnerEastMr.transform.localScale = Vector3.one * (0.14f + 0.12f * pulseE);

            if (!storyActive)
            {
                _sandboxWaveTimer -= dt;
                if (_sandboxWaveTimer <= 0f)
                {
                    _sandboxWaveTimer = UnityEngine.Random.Range(4.5f, 7.5f);
                    PuppetMotionState[] sandboxPool =
                    {
                        PuppetMotionState.StandWatch,
                        PuppetMotionState.LookUp,
                        PuppetMotionState.WaveGreet,
                        PuppetMotionState.ShyFidget,
                        PuppetMotionState.ClapHappy,
                        PuppetMotionState.BowThanks,
                        PuppetMotionState.CheerJump
                    };
                    if (_xiaoman != null && !_xiaoman.IsMovingOnRoute)
                        _xiaoman.motionState = sandboxPool[UnityEngine.Random.Range(0, sandboxPool.Length)];
                    if (_xiaoxia != null && !_xiaoxia.IsMovingOnRoute)
                        _xiaoxia.motionState = sandboxPool[UnityEngine.Random.Range(0, sandboxPool.Length)];
                }
            }
        }

        private bool IsNearTarget(Vector3 targetStage, Vector3 handStage, Vector2 mousePos, bool isXr, Camera cam, float xrRad, float pxRad)
        {
            if (isXr)
            {
                if (Vector3.Distance(handStage, targetStage) < xrRad) return true;
                return _handRig != null && _handRig.TryAimNearStagePoint(targetStage, xrRad, 7.5f, 8.5f);
            }
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(StageToWorld(targetStage));
            return sp.z > 0.05f && Vector2.Distance(mousePos, new Vector2(sp.x, sp.y)) < pxRad;
        }

        private Bounds ComputeStageLocalBounds(Transform root)
        {
            var mrs = root.GetComponentsInChildren<MeshRenderer>(true);
            bool has = false;
            Bounds res = new Bounds();
            for (int i = 0; i < mrs.Length; i++)
            {
                if (mrs[i] == null || !mrs[i].enabled) continue;
                Vector3 c = _stageRoot.InverseTransformPoint(mrs[i].bounds.center);
                Vector3 ext = mrs[i].bounds.extents / Mathf.Max(0.001f, _stageRoot.lossyScale.x);
                var b = new Bounds(c, ext * 2f);
                if (!has) { res = b; has = true; } else res.Encapsulate(b);
            }
            return res;
        }

        private Vector3 StageToWorld(Vector3 p) => _stageRoot != null ? _stageRoot.TransformPoint(p) : p;

        private static Vector3 EvalCatenary(Vector3 a, Vector3 b, float u, float sag)
        {
            Vector3 p = Vector3.Lerp(a, b, u);
            p.y -= 4f * sag * u * (1f - u);
            return p;
        }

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

        private static Mesh BuildTrianglePaperMesh()
        {
            var m = new Mesh { name = "CutPaperTriangle" };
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
            var m = new Mesh { name = "PaperCraftTorus" };
            m.SetVertices(verts); m.SetNormals(norms); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return m;
        }
    }
}
