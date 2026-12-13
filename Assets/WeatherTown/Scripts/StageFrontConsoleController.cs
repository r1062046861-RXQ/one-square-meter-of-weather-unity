using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Diegetic Puppet-Theatre Front Console (Astra 6.3 P0-03):
    /// Mounted flush on the curved front walnut apron (~35-41 cm in front of seated VR chest) so seated players
    /// can physically turn the antique-brass music-box handwheel and pull three weighted linen-cord tassels
    /// without ever leaning uncomfortably or hunting for floating UI menus:
    ///   - Antique-Brass Music-Box Handwheel (right-front curve): 12-deg mechanical detents + brass click SFX + haptics;
    ///     turning parts the velvet curtain & launches/resumes the show smoothly (zero accidental mid-line skip).
    ///   - Cord_Shutter (terracotta tassel): pulls down 8.5 cm with 1D spring-damper -> knocks/flashes A01 umbrella workshop shutter.
    ///   - Cord_RainCloud (slate-teal tassel): pulls down 8.5 cm -> toggles gentle miniature drizzle / lifts storm cloud.
    ///   - Cord_ClockBell (crimson-gold tassel): pulls down 8.5 cm -> rings 3D spatial clocktower bell & ripples golden lamps.
    /// Zero per-frame allocations; shadows disabled on small apron hardware for 72+ FPS standalone VR.
    /// </summary>
    public class StageFrontConsoleController : MonoBehaviour
    {
        private sealed class PullCordUnit
        {
            public string id;
            public Transform anchor;
            public Transform cordShaft;
            public Transform tasselRoot;
            public Transform riggingLine;
            public MeshRenderer tasselRenderer;
            public Material tasselMat;
            public Color baseEmission;
            public Vector3 restTasselLocalPos;
            public float pull01;
            public float pullVel;
            public bool grabbed;
            public bool grabbedByLeft;
            public bool grabbedByRay;
            public bool latched;
            public float grabStartHandYWorld;
            public float grabStartPull01;
            public float hoverGlow;
            public float cooldown;
            public float cordRestLenLocal;
        }

        private Transform _stageRoot;
        private GameObject _consoleRoot;
        private VRHandGestureRig _handRig;
        private TonightLetterStoryController _story;
        private OpeningRedCurtainController _curtain;
        private TheatreLightingDirector _lighting;
        private ProceduralAudioSynth _audio;
        private LivingTownEcosystemController _eco;
        private TownMiniGamesController _miniGames;

        // Handwheel state
        private Transform _wheelPivot;
        private Transform _crankKnob;
        private MeshRenderer _wheelRimRenderer;
        private Material _wheelBrassMat;
        private Color _wheelBaseEmissive;
        private float _wheelAngleDeg;
        private float _wheelTurnAccumDeg;
        private int _lastDetentIndex;
        private bool _wheelGrabbed;
        private bool _wheelGrabLeft;
        private bool _wheelGrabRay;
        private float _wheelGrabPrevAngleDeg;
        private float _wheelHoverGlow;
        private float _wheelCooldown;
        private bool _sandboxRainOn;
        private GameObject _openingGuideRoot;
        private Transform _openingGuideArrow;
        private UnityEngine.UI.Text _openingGuideText;
        private Material _openingGuideMat;
        private bool _auditForceOpeningGuide;
        private int _crankClickCounter;
        private GameObject _consoleToastGo;
        private UnityEngine.UI.Text _consoleToastText;
        private float _consoleToastTimer;

        public void SetAuditForceOpeningGuide(bool show) => _auditForceOpeningGuide = show;

        // Pull-cord units
        private readonly List<PullCordUnit> _cords = new List<PullCordUnit>(3);
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(12);
        private readonly List<Material> _ownedMats = new List<Material>(10);
        private bool _built;

        // Exact stage apron rim sampling: scans real stage deck / plinth vertices once on build so rail & handwheel hug the TRUE curved walnut rim with 0mm gap!
        private const float ArcCenterZ = -1.35f;
        private const float FallbackArcRadius = 13.55f;
        private const float ConsoleMountY = -0.76f;
        private const float CordMaxTravelLocal = 1.24f; // ~8.4 cm at 0.068 diorama scale
        private readonly List<Vector2> _apronRimSamplesXZ = new List<Vector2>(256);

        public void SetAuditPullPreview(int cordIndex, float pull01)
        {
            if (cordIndex < 0 || cordIndex >= _cords.Count) return;
            PullCordUnit c = _cords[cordIndex];
            c.pull01 = Mathf.Clamp01(pull01);
            c.pullVel = 0f;
            float extraDrop = c.pull01 * CordMaxTravelLocal;
            float totalLen = c.cordRestLenLocal + extraDrop;
            c.tasselRoot.localPosition = new Vector3(0f, -totalLen, 0f);
            c.cordShaft.localPosition = new Vector3(0f, -totalLen * 0.5f, 0f);
            c.cordShaft.localScale = new Vector3(0.044f, totalLen * 0.5f, 0.044f);
        }

        public bool IsConsoleInteracting => _wheelGrabbed || AnyCordGrabbed();

        public Vector3 GetConsoleCenterWorld()
        {
            if (_consoleRoot == null) return transform.position;
            return _stageRoot != null
                ? _stageRoot.TransformPoint(SampleApronPoint(-5f, 0.25f, ConsoleMountY, out _))
                : _consoleRoot.transform.position;
        }

        public bool IsHandNearConsole(Vector3 worldPos, float maxDistWorld = 0.24f)
        {
            if (!_built || _consoleRoot == null) return false;
            float sqMax = maxDistWorld * maxDistWorld;
            if (_crankKnob != null && (_crankKnob.position - worldPos).sqrMagnitude <= sqMax) return true;
            for (int i = 0; i < _cords.Count; i++)
            {
                if (_cords[i].tasselRoot != null && (_cords[i].tasselRoot.position - worldPos).sqrMagnitude <= sqMax)
                    return true;
            }
            return false;
        }

        private void Start()
        {
            EnsureBuilt();
        }

        public void EnsureBuilt()
        {
            EnsureReferences();
            if (_built && _consoleRoot != null) return;
            if (_stageRoot == null) return;
            BuildFrontConsole();
        }

        private void EnsureReferences()
        {
            if (_stageRoot == null)
            {
                var sc = FindFirstObjectByType<WeatherTownVRStageController>();
                _stageRoot = sc != null && sc.stageRoot != null ? sc.stageRoot : transform;
            }
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_story == null) _story = FindFirstObjectByType<TonightLetterStoryController>();
            if (_curtain == null) _curtain = FindFirstObjectByType<OpeningRedCurtainController>();
            if (_lighting == null) _lighting = FindFirstObjectByType<TheatreLightingDirector>();
            if (_audio == null) _audio = FindFirstObjectByType<ProceduralAudioSynth>();
            if (_eco == null) _eco = FindFirstObjectByType<LivingTownEcosystemController>();
            if (_miniGames == null) _miniGames = FindFirstObjectByType<TownMiniGamesController>();
        }

        private void OnDestroy()
        {
            if (_consoleRoot != null) Destroy(_consoleRoot);
            if (_openingGuideRoot != null) Destroy(_openingGuideRoot);
            for (int i = 0; i < _ownedMeshes.Count; i++) if (_ownedMeshes[i] != null) Destroy(_ownedMeshes[i]);
            for (int i = 0; i < _ownedMats.Count; i++) if (_ownedMats[i] != null) Destroy(_ownedMats[i]);
            _ownedMeshes.Clear();
            _ownedMats.Clear();
            _cords.Clear();
        }

        private void BuildFrontConsole()
        {
            _built = true;
            Transform old = _stageRoot.Find("Stage_FrontPuppetConsole");
            if (old != null) Destroy(old.gameObject);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Material walnutMat = CreateMat(lit, "Console_Walnut", new Color(0.28f, 0.17f, 0.105f, 1f), 0f, 0.34f, new Color(0.045f, 0.028f, 0.016f, 1f));
            _wheelBrassMat = CreateMat(lit, "Console_AntiqueBrass", new Color(0.88f, 0.70f, 0.36f, 1f), 0.76f, 0.56f, new Color(0.16f, 0.11f, 0.045f, 1f));
            _wheelBaseEmissive = new Color(0.16f, 0.11f, 0.045f, 1f);
            Material linenCordMat = CreateMat(lit, "Console_LinenCord", new Color(0.90f, 0.85f, 0.73f, 1f), 0f, 0.18f, new Color(0.11f, 0.095f, 0.068f, 1f));
            Material riggingMat = CreateMat(lit, "Console_RiggingThread", new Color(0.86f, 0.78f, 0.60f, 1f), 0.15f, 0.25f, new Color(0.10f, 0.085f, 0.055f, 1f));

            _consoleRoot = new GameObject("Stage_FrontPuppetConsole");
            _consoleRoot.transform.SetParent(_stageRoot, false);
            _consoleRoot.transform.localPosition = Vector3.zero;
            _consoleRoot.transform.localRotation = Quaternion.identity;
            _consoleRoot.transform.localScale = Vector3.one;

            Mesh cylMesh = BuildCylinderMesh("Console_Cyl", 14);
            Mesh torusMesh = BuildTorusMesh("Console_WheelRim", 0.92f, 0.12f, 24, 10);
            Mesh tasselMesh = BuildTasselDropMesh("Console_TasselDrop");
            Mesh sphereMesh = BuildSphereMesh("Console_Knob");
            _ownedMeshes.Add(cylMesh);
            _ownedMeshes.Add(torusMesh);
            _ownedMeshes.Add(tasselMesh);
            _ownedMeshes.Add(sphereMesh);

            // 0. Measure TRUE front curved walnut stage deck rim vertices in stage-local space (zero hardcoded radius guesswork, zero protruding box, zero top-deck Z-fighting!)
            BuildApronRimCache();

            // 1. Sleek Curved Antique-Brass Front Rail hugging the exact measured walnut apron face (+0.26 out from real walnut skin)
            //    anchored by 4 sturdy horizontal brass mounting barrels + flush walnut rosettes penetrating 1.15 units straight into the solid dark-walnut rim!
            const float railOutOffset = 0.22f;
            float railY = ConsoleMountY;
            for (int i = 0; i < 8; i++)
            {
                float a0 = Mathf.Lerp(-24.5f, 4.5f, i / 8f);
                float a1 = Mathf.Lerp(-24.5f, 4.5f, (i + 1) / 8f);
                Vector3 p0 = SampleApronPoint(a0, railOutOffset, railY, out _);
                Vector3 p1 = SampleApronPoint(a1, railOutOffset, railY, out _);
                Vector3 mid = (p0 + p1) * 0.5f;
                Vector3 seg = p1 - p0;
                GameObject railSeg = AddMeshPart($"FrontRail_Seg{i}", _consoleRoot.transform, cylMesh, _wheelBrassMat, mid, new Vector3(0.088f, seg.magnitude * 0.53f, 0.088f), addCollider: false);
                railSeg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, seg.normalized);
            }
            float[] bracketAngles = { -24.5f, -14.8f, -5.2f, 4.5f };
            for (int b = 0; b < bracketAngles.Length; b++)
            {
                Vector3 outerPt = SampleApronPoint(bracketAngles[b], railOutOffset, railY, out Vector3 outNorm);
                Vector3 rimPt = SampleApronPoint(bracketAngles[b], -0.04f, railY, out _);
                Vector3 innerPt = rimPt - outNorm * 1.15f;
                Vector3 mid = (outerPt + innerPt) * 0.5f;
                Vector3 dir = outerPt - innerPt;
                GameObject strut = AddMeshPart($"RailBracket_{b}", _consoleRoot.transform, cylMesh, _wheelBrassMat, mid, new Vector3(0.095f, dir.magnitude * 0.50f, 0.095f), addCollider: false);
                strut.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                // Flush antique-brass rosette flange seated squarely on the dark walnut rim face
                GameObject flange = AddMeshPart($"RailFlange_{b}", _consoleRoot.transform, cylMesh, _wheelBrassMat, rimPt + outNorm * 0.03f, new Vector3(0.26f, 0.08f, 0.26f), addCollider: false);
                flange.transform.localRotation = Quaternion.FromToRotation(Vector3.up, outNorm);
                AddMeshPart($"RailFinial_{b}", _consoleRoot.transform, sphereMesh, _wheelBrassMat, outerPt, Vector3.one * 0.165f, addCollider: false);
            }

            // 2. Antique-Brass Music-Box Handwheel mounted flush on right-front measured walnut rim (+18.5 deg)
            Vector3 wheelRimPos = SampleApronPoint(18.5f, 0.02f, ConsoleMountY + 0.04f, out Vector3 wheelOutNorm);
            Vector3 wheelOutDir = (wheelOutNorm + Vector3.up * 0.10f).normalized;

            var wheelMount = new GameObject("FrontConsole_MusicBoxWheel");
            wheelMount.transform.SetParent(_consoleRoot.transform, false);
            wheelMount.transform.localPosition = wheelRimPos;
            wheelMount.transform.localRotation = Quaternion.LookRotation(wheelOutDir, Vector3.up);

            // Solid walnut escutcheon plate seated flush against rim & anchored deep inside apron (-Z)
            GameObject plate = AddMeshPart("Escutcheon_Walnut", wheelMount.transform, cylMesh, walnutMat, new Vector3(0f, 0f, -0.45f), new Vector3(0.84f, 0.56f, 0.84f), addCollider: false);
            plate.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            GameObject axle = AddMeshPart("Axle_Brass", wheelMount.transform, cylMesh, _wheelBrassMat, new Vector3(0f, 0f, 0.24f), new Vector3(0.18f, 0.30f, 0.18f), addCollider: false);
            axle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            _wheelPivot = new GameObject("Handwheel_SpinPivot").transform;
            _wheelPivot.SetParent(wheelMount.transform, false);
            _wheelPivot.localPosition = new Vector3(0f, 0f, 0.48f);

            GameObject rimGo = AddMeshPart("WheelRim_Brass", _wheelPivot, torusMesh, _wheelBrassMat, Vector3.zero, Vector3.one, addCollider: true);
            rimGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _wheelRimRenderer = rimGo.GetComponent<MeshRenderer>();

            // 4 graceful spokes + central hub
            for (int s = 0; s < 4; s++)
            {
                float sa = s * 45f;
                GameObject spoke = AddMeshPart($"WheelSpoke_{s}", _wheelPivot, cylMesh, _wheelBrassMat, Vector3.zero, new Vector3(0.085f, 0.88f, 0.085f), addCollider: false);
                spoke.transform.localRotation = Quaternion.Euler(0f, 0f, sa);
            }
            AddMeshPart("WheelHub", _wheelPivot, sphereMesh, _wheelBrassMat, Vector3.zero, Vector3.one * 0.24f, addCollider: false);

            // Ergonomic walnut crank grip sticking outward toward seated right hand
            var knobRoot = new GameObject("CrankHandle_Grip").transform;
            knobRoot.SetParent(_wheelPivot, false);
            knobRoot.localPosition = new Vector3(0f, 0.88f, 0.30f);
            _crankKnob = knobRoot;
            GameObject handleStem = AddMeshPart("CrankStem_Brass", knobRoot, cylMesh, _wheelBrassMat, new Vector3(0f, 0f, -0.14f), new Vector3(0.09f, 0.16f, 0.09f), addCollider: false);
            handleStem.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject handleCap = AddMeshPart("CrankKnob_Walnut", knobRoot, cylMesh, walnutMat, new Vector3(0f, 0f, 0.12f), new Vector3(0.20f, 0.28f, 0.20f), addCollider: true);
            handleCap.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            AddMeshPart("CrankTip_Brass", knobRoot, sphereMesh, _wheelBrassMat, new Vector3(0f, 0f, 0.36f), Vector3.one * 0.19f, addCollider: false);

            // #1 Diegetic Opening Guide Arrow + Crisp Frosted World-Space Prompt Badge directly above the brass handwheel!
            BuildOpeningHandwheelGuide(wheelMount.transform, lit);

            // 3. Three Weighted Linen Pull-Cord Tassels mounted flush along left-front / center-front rail (with crisp diegetic plaques!)
            BuildPullCord(
                "Cord_Shutter",
                labelZh: "百叶",
                angleDeg: -21f,
                tasselColor: new Color(0.84f, 0.42f, 0.22f, 1f),
                tasselEmissive: new Color(0.24f, 0.11f, 0.045f, 1f),
                stageTargetLocal: new Vector3(-5.8f, 3.6f, -5.2f), // A01 workshop eaves
                lit, cylMesh, tasselMesh, sphereMesh, linenCordMat, riggingMat);

            BuildPullCord(
                "Cord_RainCloud",
                labelZh: "唤雨",
                angleDeg: -10f,
                tasselColor: new Color(0.28f, 0.56f, 0.72f, 1f),
                tasselEmissive: new Color(0.06f, 0.16f, 0.24f, 1f),
                stageTargetLocal: new Vector3(-2.6f, 9.2f, -3.5f), // Overhead raincloud rail
                lit, cylMesh, tasselMesh, sphereMesh, linenCordMat, riggingMat);

            BuildPullCord(
                "Cord_ClockBell",
                labelZh: "敲钟",
                angleDeg: 1f,
                tasselColor: new Color(0.78f, 0.22f, 0.24f, 1f),
                tasselEmissive: new Color(0.24f, 0.06f, 0.06f, 1f),
                stageTargetLocal: new Vector3(0.8f, 9.4f, 4.4f), // Clocktower bell line
                lit, cylMesh, tasselMesh, sphereMesh, linenCordMat, riggingMat);

            BuildConsoleFeedbackToast();

            Debug.Log("[StageFrontConsole] Mounted seated-reach antique-brass music-box handwheel & 3 weighted pull-cord tassels on front apron.");
        }

        private void BuildPullCord(
            string id,
            string labelZh,
            float angleDeg,
            Color tasselColor,
            Color tasselEmissive,
            Vector3 stageTargetLocal,
            Shader lit,
            Mesh cylMesh,
            Mesh tasselMesh,
            Mesh sphereMesh,
            Material linenCordMat,
            Material riggingMat)
        {
            Vector3 anchorPos = SampleApronPoint(angleDeg, 0.22f, ConsoleMountY, out Vector3 outNorm);

            var anchorGo = new GameObject($"FrontConsole_{id}");
            anchorGo.transform.SetParent(_consoleRoot.transform, false);
            anchorGo.transform.localPosition = anchorPos;

            // Brass fairlead collar seated directly on the curved rail + sturdy brass anchor barrel penetrating straight into the real walnut rim!
            AddMeshPart("Fairlead_Brass", anchorGo.transform, sphereMesh, _wheelBrassMat, Vector3.zero, new Vector3(0.20f, 0.18f, 0.20f), addCollider: false);
            Vector3 inwardDir = -outNorm;
            GameObject underLead = AddMeshPart("UnderApronLead", anchorGo.transform, cylMesh, _wheelBrassMat, inwardDir * 0.48f, new Vector3(0.062f, 0.52f, 0.062f), addCollider: false);
            underLead.transform.localRotation = Quaternion.FromToRotation(Vector3.up, inwardDir);

            // #13 Crisp miniature brass-bordered diegetic plaque right above each weighted pull-cord so players know what it controls!
            BuildCordLabelPlaque(anchorGo.transform, labelZh, outNorm, tasselColor);

            float restDrop = 0.78f; // ~5.3 cm clean hanging drop below rail
            GameObject shaft = AddMeshPart("CordShaft", anchorGo.transform, cylMesh, linenCordMat, new Vector3(0f, -restDrop * 0.5f, 0f), new Vector3(0.044f, restDrop * 0.5f, 0.044f), addCollider: false);

            Material tasselMat = CreateMat(lit, $"ConsoleMat_{id}", tasselColor, 0.06f, 0.28f, tasselEmissive);
            var tasselRoot = new GameObject("WeightedTassel").transform;
            tasselRoot.SetParent(anchorGo.transform, false);
            tasselRoot.localPosition = new Vector3(0f, -restDrop, 0f);

            AddMeshPart("TasselCap_Brass", tasselRoot, sphereMesh, _wheelBrassMat, new Vector3(0f, 0.12f, 0f), new Vector3(0.19f, 0.15f, 0.19f), addCollider: false);
            AddMeshPart("TasselCollar_Brass", tasselRoot, cylMesh, _wheelBrassMat, new Vector3(0f, -0.02f, 0f), new Vector3(0.19f, 0.06f, 0.19f), addCollider: false);
            GameObject body = AddMeshPart("TasselBody", tasselRoot, tasselMesh, tasselMat, new Vector3(0f, -0.34f, 0f), new Vector3(0.74f, 0.94f, 0.74f), addCollider: true);

            // Generous invisible grab sphere collider so both ray & hand touch hit effortlessly
            var col = tasselRoot.gameObject.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, -0.26f, 0f);
            col.radius = 0.58f;

            _cords.Add(new PullCordUnit
            {
                id = id,
                anchor = anchorGo.transform,
                cordShaft = shaft.transform,
                tasselRoot = tasselRoot,
                tasselRenderer = body.GetComponent<MeshRenderer>(),
                tasselMat = tasselMat,
                baseEmission = tasselEmissive,
                restTasselLocalPos = tasselRoot.localPosition,
                cordRestLenLocal = restDrop
            });
        }

        private void BuildApronRimCache()
        {
            _apronRimSamplesXZ.Clear();
            if (_stageRoot == null) return;

            // Prefer exact StageDeck rim vertices first (y=[-1.30..-0.05], front apron z < -8.0) so hardware hugs the real walnut deck lip 0mm!
            void CollectFromFilter(bool stageDeckOnly)
            {
                foreach (var mf in _stageRoot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                    string goName = mf.gameObject.name;
                    string mName = mf.sharedMesh.name;
                    bool isDeck = goName.Contains("StageDeck") || mName.Contains("StageDeck") || goName.Contains("Stage_Deck") || goName.Contains("01_Stage");
                    bool isPlinth = goName.Contains("Plinth_UpperWalnut") || mName.Contains("UpperSkirt");
                    if (stageDeckOnly ? !isDeck : !isPlinth) continue;

                    Mesh m = mf.sharedMesh;
                    Vector3[] verts = m.vertices;
                    int[] tris = m.triangles;
                    if (verts == null || tris == null || tris.Length == 0) continue;
                    // CRITICAL: Only sample vertices referenced by active rendered triangles (excludes ghost unreferenced vertices from removed front steps!)
                    bool[] used = new bool[verts.Length];
                    for (int tIdx = 0; tIdx < tris.Length; tIdx++)
                    {
                        int vi = tris[tIdx];
                        if (vi >= 0 && vi < used.Length) used[vi] = true;
                    }
                    Transform t = mf.transform;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        if (!used[i]) continue;
                        Vector3 stageP = _stageRoot.InverseTransformPoint(t.TransformPoint(verts[i]));
                        if (stageP.y < -1.32f || stageP.y > -0.04f) continue;
                        if (stageP.z > -8.0f) continue;
                        _apronRimSamplesXZ.Add(new Vector2(stageP.x, stageP.z));
                    }
                }
            }

            CollectFromFilter(stageDeckOnly: true);
            if (_apronRimSamplesXZ.Count < 16) CollectFromFilter(stageDeckOnly: false);

            float rL = SampleRawRadiusAt(-24.5f, FallbackArcRadius);
            float rC = SampleRawRadiusAt(-10.0f, FallbackArcRadius);
            float rW = SampleRawRadiusAt(18.5f, FallbackArcRadius);
            Debug.Log($"[StageFrontConsole] Sampled {_apronRimSamplesXZ.Count} true front-apron rim verts: r(-24.5)={rL:F2} r(-10)={rC:F2} r(+18.5)={rW:F2}");
        }

        private Vector3 SampleApronPoint(float angleDeg, float outwardOffset, float y, out Vector3 outNormal)
        {
            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 dirXZ = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad)).normalized;
            Vector2 originXZ = new Vector2(0f, ArcCenterZ);

            float bestR = FallbackArcRadius;
            if (_apronRimSamplesXZ.Count > 12)
            {
                float maxR = -1f;
                for (int i = 0; i < _apronRimSamplesXZ.Count; i++)
                {
                    Vector2 rel = _apronRimSamplesXZ[i] - originXZ;
                    float r = rel.magnitude;
                    if (r < 9.5f || r > 18.0f) continue;
                    float cosAng = Vector2.Dot(rel / r, dirXZ);
                    if (cosAng > 0.9965f) // within ~4.8 deg angular cone around exact ray
                    {
                        if (r > maxR) maxR = r;
                    }
                }
                if (maxR > 10.0f) bestR = maxR;
            }

            // Compute exact local tangent normal from ±3 deg neighbors so flanges sit dead-flush!
            float rL = SampleRawRadiusAt(angleDeg - 3.5f, bestR);
            float rR = SampleRawRadiusAt(angleDeg + 3.5f, bestR);
            Vector2 pL = originXZ + new Vector2(Mathf.Sin((angleDeg - 3.5f) * Mathf.Deg2Rad), -Mathf.Cos((angleDeg - 3.5f) * Mathf.Deg2Rad)) * rL;
            Vector2 pR = originXZ + new Vector2(Mathf.Sin((angleDeg + 3.5f) * Mathf.Deg2Rad), -Mathf.Cos((angleDeg + 3.5f) * Mathf.Deg2Rad)) * rR;
            Vector2 tang = (pR - pL).normalized;
            Vector2 normXZ = new Vector2(-tang.y, tang.x);
            if (Vector2.Dot(normXZ, dirXZ) < 0f) normXZ = -normXZ;
            outNormal = new Vector3(normXZ.x, 0f, normXZ.y).normalized;

            Vector2 finalXZ = originXZ + dirXZ * bestR + normXZ * outwardOffset;
            return new Vector3(finalXZ.x, y, finalXZ.y);
        }

        private float SampleRawRadiusAt(float angleDeg, float fallback)
        {
            if (_apronRimSamplesXZ.Count <= 12) return fallback;
            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 dirXZ = new Vector2(Mathf.Sin(rad), -Mathf.Cos(rad)).normalized;
            Vector2 originXZ = new Vector2(0f, ArcCenterZ);
            float maxR = -1f;
            for (int i = 0; i < _apronRimSamplesXZ.Count; i++)
            {
                Vector2 rel = _apronRimSamplesXZ[i] - originXZ;
                float r = rel.magnitude;
                if (r < 9.5f || r > 18.0f) continue;
                if (Vector2.Dot(rel / r, dirXZ) > 0.9965f && r > maxR) maxR = r;
            }
            return maxR > 10.0f ? maxR : fallback;
        }

        private static Vector3 ArcPoint(float rad, float radius, float y)
        {
            return new Vector3(Mathf.Sin(rad) * radius, y, ArcCenterZ - Mathf.Cos(rad) * radius);
        }

        private void Update()
        {
            if (!_built || _consoleRoot == null) return;
            EnsureReferences();
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);

            UpdateHandwheel(dt);
            UpdatePullCords(dt);
            UpdateOpeningGuideVisual(dt);
            if (_consoleToastTimer > 0f)
            {
                _consoleToastTimer -= dt;
                if (_consoleToastTimer <= 0f && _consoleToastGo != null) _consoleToastGo.SetActive(false);
            }
        }

        private void BuildCordLabelPlaque(Transform anchorTf, string labelZh, Vector3 outNorm, Color accentCol)
        {
            var tagGo = new GameObject($"Plaque_{labelZh}");
            tagGo.transform.SetParent(anchorTf, false);
            tagGo.transform.localPosition = outNorm * 0.12f + new Vector3(0f, 0.34f, 0f);
            tagGo.transform.localRotation = Quaternion.LookRotation(-outNorm, Vector3.up) * Quaternion.Euler(22f, 0f, 0f);
            tagGo.transform.localScale = Vector3.one * 0.0082f;
            var cv = tagGo.AddComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.sortingOrder = 52;
            var cs = tagGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            cs.dynamicPixelsPerUnit = 3.0f;
            var rt = tagGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(116f, 44f);
            var bg = tagGo.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = StorybookUiSkin.PillSprite;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = Color.Lerp(new Color(0.10f, 0.08f, 0.06f, 0.90f), accentCol, 0.28f);
            bg.raycastTarget = false;
            var tGo = new GameObject("Txt");
            tGo.transform.SetParent(rt, false);
            var tRt = tGo.AddComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
            tRt.offsetMin = Vector2.zero; tRt.offsetMax = Vector2.zero;
            var txt = tGo.AddComponent<UnityEngine.UI.Text>();
            txt.font = StorybookUiSkin.GetCjkUiFont(22);
            txt.fontSize = 22;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(1.0f, 0.96f, 0.85f, 1f);
            txt.text = labelZh;
            txt.raycastTarget = false;
        }

        private void BuildConsoleFeedbackToast()
        {
            _consoleToastGo = new GameObject("FrontConsole_FeedbackToast");
            _consoleToastGo.transform.SetParent(_consoleRoot.transform, false);
            _consoleToastGo.transform.localPosition = new Vector3(-2.4f, 0.85f, -15.0f);
            _consoleToastGo.transform.localScale = Vector3.one * 0.0095f;
            var cv = _consoleToastGo.AddComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.sortingOrder = 60;
            var cs = _consoleToastGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            cs.dynamicPixelsPerUnit = 3.0f;
            var rt = _consoleToastGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(420f, 64f);
            var bg = _consoleToastGo.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = StorybookUiSkin.BubbleSprite;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.10f, 0.08f, 0.06f, 0.92f);
            bg.raycastTarget = false;
            if (StorybookUiSkin.UiOverlayMaterial != null) bg.material = StorybookUiSkin.UiOverlayMaterial;
            var tGo = new GameObject("ToastText");
            tGo.transform.SetParent(rt, false);
            var tRt = tGo.AddComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(16f, 6f); tRt.offsetMax = new Vector2(-16f, -6f);
            _consoleToastText = tGo.AddComponent<UnityEngine.UI.Text>();
            _consoleToastText.font = StorybookUiSkin.GetCjkUiFont(24);
            _consoleToastText.fontSize = 23;
            _consoleToastText.fontStyle = FontStyle.Bold;
            _consoleToastText.alignment = TextAnchor.MiddleCenter;
            _consoleToastText.color = new Color(1.0f, 0.94f, 0.72f, 1f);
            _consoleToastText.raycastTarget = false;
            if (StorybookUiSkin.UiTextOverlayMaterial != null) _consoleToastText.material = StorybookUiSkin.UiTextOverlayMaterial;
            _consoleToastGo.SetActive(false);
        }

        private void ShowConsoleFeedbackToast(string msg, Vector3 anchorLocalPos)
        {
            if (_consoleToastGo == null || _consoleToastText == null) return;
            _consoleToastText.text = msg;
            _consoleToastGo.transform.localPosition = anchorLocalPos + new Vector3(0f, 1.55f, -0.25f);
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = cam.transform.position - _consoleToastGo.transform.position;
                if (toCam.sqrMagnitude > 0.01f) _consoleToastGo.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
            }
            _consoleToastGo.SetActive(true);
            _consoleToastTimer = 2.6f;
        }

        private void BuildOpeningHandwheelGuide(Transform wheelMountTf, Shader lit)
        {
            _openingGuideRoot = new GameObject("Handwheel_OpeningGuide");
            _openingGuideRoot.transform.SetParent(wheelMountTf, false);
            _openingGuideRoot.transform.localPosition = new Vector3(0f, 1.55f, 0.38f);
            _openingGuideRoot.transform.localRotation = Quaternion.identity;

            // Bold 3D downward glowing golden arrow pointing straight at the antique-brass handwheel!
            Mesh arrowMesh = BuildGuideArrowMesh();
            _ownedMeshes.Add(arrowMesh);
            _openingGuideMat = CreateMat(lit, "Console_OpeningGuideGold", new Color(1.0f, 0.92f, 0.48f, 1f), 0.35f, 0.55f, new Color(3.4f, 2.45f, 0.72f, 1f));
            var arrowGo = AddMeshPart("OpeningGuideArrow_3D", _openingGuideRoot.transform, arrowMesh, _openingGuideMat, Vector3.zero, Vector3.one * 0.95f, addCollider: false);
            _openingGuideArrow = arrowGo.transform;

            // Crisp translucent frosted prompt card floating right above the bouncing arrow
            var cardGo = new GameObject("OpeningGuideCard");
            cardGo.transform.SetParent(_openingGuideRoot.transform, false);
            cardGo.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            cardGo.transform.localScale = Vector3.one * 0.0095f;
            var cv = cardGo.AddComponent<Canvas>();
            cv.renderMode = RenderMode.WorldSpace;
            cv.sortingOrder = 58;
            var cs = cardGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            cs.dynamicPixelsPerUnit = 3.0f;
            var rt = cardGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(450f, 118f);

            var bg = cardGo.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = StorybookUiSkin.BubbleSprite;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;
            if (StorybookUiSkin.UiOverlayMaterial != null) bg.material = StorybookUiSkin.UiOverlayMaterial;

            var txtGo = new GameObject("Prompt");
            txtGo.transform.SetParent(rt, false);
            var tRt = txtGo.AddComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(20f, 12f); tRt.offsetMax = new Vector2(-20f, -12f);
            var txt = txtGo.AddComponent<UnityEngine.UI.Text>();
            txt.font = StorybookUiSkin.GetCjkUiFont(26);
            txt.fontSize = 24;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.lineSpacing = 1.15f;
            txt.color = new Color(1.0f, 0.96f, 0.82f, 1f);
            txt.text = "↻ 伸手握持并用力摇转古铜转盘\n逐格绞开厚重丝绒红幕 · 开启今夜演出";
            txt.raycastTarget = false;
            if (StorybookUiSkin.UiTextOverlayMaterial != null) txt.material = StorybookUiSkin.UiTextOverlayMaterial;
            _openingGuideText = txt;

            _openingGuideRoot.SetActive(false);
        }

        private void UpdateOpeningGuideVisual(float dt)
        {
            if (_openingGuideRoot == null) return;
            bool curtainClosedWaiting = _curtain != null && _curtain.Open01 < 0.84f && (_story == null || !_story.IsStoryActive);
            bool shouldShow = _auditForceOpeningGuide || (XRSettings.isDeviceActive && curtainClosedWaiting);
            if (_openingGuideRoot.activeSelf != shouldShow) _openingGuideRoot.SetActive(shouldShow);
            if (!shouldShow) return;

            if (_openingGuideText != null && _curtain != null && !_auditForceOpeningGuide)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt((_curtain.Open01 / 0.84f) * 100f), 0, 100);
                _openingGuideText.text = pct > 3
                    ? $"↻ 继续用力摇动古铜转盘拉开大幕\n红幕绞升进度：{pct}%（手感越沉越接近启幕）"
                    : "↻ 伸手握持并用力摇转古铜转盘\n逐格绞开厚重丝绒红幕 · 开启今夜演出";
            }

            float t = Time.time;
            if (_openingGuideArrow != null)
            {
                _openingGuideArrow.localPosition = new Vector3(0f, 0.22f * Mathf.Sin(t * 4.2f), 0f);
                _openingGuideArrow.localRotation = Quaternion.Euler(0f, t * 85f, 0f);
            }
            // Billboard the prompt card gently toward camera for crystal readability
            Camera cam = Camera.main;
            if (cam != null && _openingGuideRoot.transform.childCount > 1)
            {
                Transform cardTf = _openingGuideRoot.transform.GetChild(1);
                Vector3 toCam = cam.transform.position - cardTf.position;
                if (toCam.sqrMagnitude > 0.01f)
                {
                    cardTf.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                }
            }
        }

        private static Mesh BuildGuideArrowMesh()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const int sides = 8;
            int tipIdx = verts.Count;
            verts.Add(Vector3.zero);
            int ringStart = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.44f, 0.56f, Mathf.Sin(a) * 0.44f));
            }
            int capIdx = verts.Count;
            verts.Add(new Vector3(0f, 0.56f, 0f));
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
                verts.Add(new Vector3(Mathf.Cos(a) * 0.16f, 0.54f, Mathf.Sin(a) * 0.16f));
            }
            int b1 = verts.Count;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.16f, 1.30f, Mathf.Sin(a) * 0.16f));
            }
            int topC = verts.Count;
            verts.Add(new Vector3(0f, 1.30f, 0f));
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                tris.Add(b0 + s); tris.Add(b0 + n); tris.Add(b1 + n);
                tris.Add(b0 + s); tris.Add(b1 + n); tris.Add(b1 + s);
                tris.Add(topC); tris.Add(b1 + n); tris.Add(b1 + s);
            }
            var m = new Mesh { name = "ConsoleOpeningGuideArrow3D" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void UpdateHandwheel(float dt)
        {
            if (_wheelPivot == null || _crankKnob == null) return;
            if (_wheelCooldown > 0f) _wheelCooldown -= dt;

            bool hovered = false;
            if (_handRig != null && _handRig.IsHandActiveAndVisible)
            {
                Vector3 knobW = _crankKnob.position;
                Vector3 pivotW = _wheelPivot.position;
                float directRadius = 0.145f;

                bool leftNear = _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f &&
                                ((_handRig.LeftHandWorldPos - knobW).sqrMagnitude < directRadius * directRadius ||
                                 (_handRig.LeftHandWorldPos - pivotW).sqrMagnitude < (directRadius + 0.03f) * (directRadius + 0.03f));
                bool rightNear = _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f &&
                                 ((_handRig.RightHandWorldPos - knobW).sqrMagnitude < directRadius * directRadius ||
                                  (_handRig.RightHandWorldPos - pivotW).sqrMagnitude < (directRadius + 0.03f) * (directRadius + 0.03f));
                bool rayNear = !_handRig.IsPointerOverVrMenu && _handRig.HasActiveAimRay &&
                               DistancePointToRay(pivotW, _handRig.ActiveAimRayWorld) < 0.115f;

                hovered = leftNear || rightNear || rayNear;

                if (!_wheelGrabbed && !AnyCordGrabbed())
                {
                    if (rightNear && _handRig.IsRightHandGrabbing && !_handRig.IsGrabOccupied)
                    {
                        BeginWheelGrab(left: false, byRay: false, _handRig.RightHandWorldPos);
                    }
                    else if (leftNear && _handRig.IsLeftHandGrabbing && !_handRig.IsGrabOccupied)
                    {
                        BeginWheelGrab(left: true, byRay: false, _handRig.LeftHandWorldPos);
                    }
                    else if (rayNear && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
                    {
                        BeginWheelGrab(left: !_handRig.IsRightHandActive, byRay: true, ProjectAimOntoWheelPlane(_handRig.ActiveAimRayWorld));
                    }
                }
                else if (_wheelGrabbed)
                {
                    bool stillHeld = _wheelGrabRay
                        ? _handRig.IsPinchingOrGrabbing
                        : (_wheelGrabLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);

                    if (!stillHeld)
                    {
                        EndWheelGrab();
                    }
                    else
                    {
                        Vector3 handW = _wheelGrabRay
                            ? ProjectAimOntoWheelPlane(_handRig.ActiveAimRayWorld)
                            : (_wheelGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos);
                        float angDeg = ComputeWheelLocalAngleDeg(handW);
                        float delta = Mathf.DeltaAngle(_wheelGrabPrevAngleDeg, angDeg);
                        _wheelGrabPrevAngleDeg = angDeg;

                        // #2 Heavy Mechanical Gear Resistance & Tactile Winch Feedback:
                        // Attenuate raw hand spin by heavy brass gear reduction (0.42x) so opening the heavy velvet curtain
                        // takes deliberate, deeply satisfying cranking (~460 deg = ~1.25 full turns) with cloth waves on every notch!
                        if (Mathf.Abs(delta) > 0.15f && Mathf.Abs(delta) < 65f)
                        {
                            bool isOpeningCurtain = _story != null && !_story.IsStoryActive && _curtain != null;
                            float gearResistance = isOpeningCurtain ? 0.42f : 0.72f;
                            float resistedDelta = Mathf.Clamp(delta * gearResistance, -14f, 14f);
                            _wheelAngleDeg += resistedDelta;
                            _wheelTurnAccumDeg += Mathf.Abs(resistedDelta);
                            _wheelPivot.localRotation = Quaternion.Euler(0f, 0f, _wheelAngleDeg);

                            // Heavy 15-degree mechanical brass gear ratchet detents -> escalating haptic weight + brass click + velvet rustle!
                            int detentIdx = Mathf.FloorToInt(_wheelAngleDeg / 15f);
                            if (detentIdx != _lastDetentIndex)
                            {
                                _lastDetentIndex = detentIdx;
                                _crankClickCounter++;
                                float openRatio = _curtain != null ? _curtain.Open01 : 0f;
                                float pitch = 0.84f + (Mathf.Abs(detentIdx) % 6) * 0.042f + openRatio * 0.14f;
                                _audio?.PlayBrassDetentClick(_wheelPivot.position, pitch, 0.72f);
                                float hapticAmp = Mathf.Lerp(0.32f, 0.64f, openRatio);
                                _handRig?.SendHapticPulseForNode(_wheelGrabLeft ? XRNode.LeftHand : XRNode.RightHand, hapticAmp, 0.044f);
                                if (isOpeningCurtain && _crankClickCounter % 3 == 0 && _stageRoot != null)
                                {
                                    _audio?.PlayPaperRustle(_stageRoot.TransformPoint(new Vector3(0f, 4.5f, -2.0f)), 0.48f);
                                }
                            }

                            // Proportional heavy-velvet curtain winching with real cloth inertia, hem lag & traveling ripples!
                            if (isOpeningCurtain)
                            {
                                float openIncrement = Mathf.Abs(resistedDelta) / 460f;
                                _curtain.ApplyCrankWindDelta(openIncrement, Mathf.Clamp01(Mathf.Abs(resistedDelta) / 8f));
                                if (_curtain.Open01 >= 0.84f && _wheelCooldown <= 0f)
                                {
                                    _wheelTurnAccumDeg = 0f;
                                    _wheelCooldown = 2.0f;
                                    TriggerHandwheelAction();
                                }
                            }
                            else if (_wheelTurnAccumDeg >= 95f && _wheelCooldown <= 0f)
                            {
                                _wheelTurnAccumDeg = 0f;
                                _wheelCooldown = 1.6f;
                                TriggerHandwheelAction();
                            }
                        }
                    }
                }
            }
            else if (_wheelGrabbed)
            {
                EndWheelGrab();
            }

            // Gentle idle breathing glow when hovered or turned
            float targetGlow = (_wheelGrabbed ? 1.0f : (hovered ? 0.55f : 0f));
            _wheelHoverGlow = Mathf.MoveTowards(_wheelHoverGlow, targetGlow, dt * 4.5f);
            if (_wheelBrassMat != null && _wheelBrassMat.HasProperty("_EmissionColor"))
            {
                Color c = Color.Lerp(_wheelBaseEmissive, new Color(0.56f, 0.40f, 0.14f, 1f), _wheelHoverGlow);
                _wheelBrassMat.SetColor("_EmissionColor", c);
            }
        }

        private void BeginWheelGrab(bool left, bool byRay, Vector3 handWorldPos)
        {
            _wheelGrabbed = true;
            _wheelGrabLeft = left;
            _wheelGrabRay = byRay;
            _wheelTurnAccumDeg = 0f;
            _wheelGrabPrevAngleDeg = ComputeWheelLocalAngleDeg(handWorldPos);
            _lastDetentIndex = Mathf.FloorToInt(_wheelAngleDeg / 12f);
            if (_handRig != null)
            {
                _handRig.IsGrabOccupied = true;
                _handRig.SendHapticPulseForNode(left ? XRNode.LeftHand : XRNode.RightHand, 0.28f, 0.03f);
            }
            _audio?.PlayBrassDetentClick(_wheelPivot.position, 1.0f, 0.50f);
        }

        private void EndWheelGrab()
        {
            _wheelGrabbed = false;
            if (_handRig != null && !AnyCordGrabbed()) _handRig.IsGrabOccupied = false;
            if (_story != null && !_story.IsStoryActive && _curtain != null && _curtain.Open01 > 0.02f && _curtain.Open01 < 0.84f)
            {
                _curtain.ApplyCrankReleaseSag();
            }
        }

        private float ComputeWheelLocalAngleDeg(Vector3 worldPos)
        {
            Transform mount = _wheelPivot.parent;
            Vector3 local = mount != null ? mount.InverseTransformPoint(worldPos) : worldPos;
            return Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
        }

        private Vector3 ProjectAimOntoWheelPlane(Ray ray)
        {
            Plane p = new Plane(_wheelPivot.forward, _wheelPivot.position);
            if (p.Raycast(ray, out float enter) && enter > 0.05f && enter < 5f)
                return ray.GetPoint(enter);
            return _crankKnob.position;
        }

        private void TriggerHandwheelAction()
        {
            _audio?.PlayPluckNote(2, _wheelPivot.position, 0.65f);
            _handRig?.SendHapticPulseForNode(_wheelGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.48f, 0.07f);

            if (_story != null)
            {
                if (!_story.IsStoryActive)
                {
                    _story.StartStoryFromHandwheel();
                    Debug.Log("[StageFrontConsole] Handwheel wound >= 65deg -> Parted curtain & started TonightLetter story.");
                }
                else if (_story.IsPaused)
                {
                    _story.SetPaused(false);
                    Debug.Log("[StageFrontConsole] Handwheel wound -> Resumed paused story.");
                }
                else
                {
                    // Gentle world feedback only while mid-dialogue (NEVER skips lines accidentally!)
                    _eco?.TriggerHandClapWave();
                }
            }
        }

        private void UpdatePullCords(float dt)
        {
            for (int i = 0; i < _cords.Count; i++)
            {
                PullCordUnit c = _cords[i];
                if (c.cooldown > 0f) c.cooldown -= dt;

                bool hovered = false;
                if (_handRig != null && _handRig.IsHandActiveAndVisible)
                {
                    Vector3 tPosW = c.tasselRoot.position;
                    float grabR = 0.115f;
                    bool leftNear = _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f &&
                                    (_handRig.LeftHandWorldPos - tPosW).sqrMagnitude < grabR * grabR;
                    bool rightNear = _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f &&
                                     (_handRig.RightHandWorldPos - tPosW).sqrMagnitude < grabR * grabR;
                    bool rayNear = !_handRig.IsPointerOverVrMenu && _handRig.HasActiveAimRay &&
                                   DistancePointToRay(tPosW, _handRig.ActiveAimRayWorld) < 0.085f;
                    hovered = leftNear || rightNear || rayNear;

                    if (!c.grabbed && !_wheelGrabbed && !AnyCordGrabbed())
                    {
                        if (rightNear && _handRig.IsRightHandGrabbing && !_handRig.IsGrabOccupied)
                        {
                            BeginCordGrab(c, left: false, byRay: false, _handRig.RightHandWorldPos.y);
                        }
                        else if (leftNear && _handRig.IsLeftHandGrabbing && !_handRig.IsGrabOccupied)
                        {
                            BeginCordGrab(c, left: true, byRay: false, _handRig.LeftHandWorldPos.y);
                        }
                        else if (rayNear && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
                        {
                            Vector3 hitPt = _handRig.ActiveAimRayWorld.GetPoint(Vector3.Distance(_handRig.ActiveAimRayWorld.origin, tPosW));
                            BeginCordGrab(c, left: !_handRig.IsRightHandActive, byRay: true, hitPt.y);
                        }
                    }
                    else if (c.grabbed)
                    {
                        bool stillHeld = c.grabbedByRay
                            ? _handRig.IsPinchingOrGrabbing
                            : (c.grabbedByLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);

                        if (!stillHeld)
                        {
                            EndCordGrab(c);
                        }
                        else
                        {
                            float curY;
                            if (c.grabbedByRay)
                            {
                                float d = Vector3.Distance(_handRig.ActiveAimRayWorld.origin, c.anchor.position);
                                curY = _handRig.ActiveAimRayWorld.GetPoint(d).y;
                            }
                            else
                            {
                                curY = c.grabbedByLeft ? _handRig.LeftHandWorldPos.y : _handRig.RightHandWorldPos.y;
                            }

                            float worldTravel = Mathf.Max(0.045f, CordMaxTravelLocal * (_stageRoot != null ? _stageRoot.lossyScale.x : 0.068f));
                            float downDelta = c.grabStartHandYWorld - curY;
                            float targetPull = Mathf.Clamp01(c.grabStartPull01 + downDelta / worldTravel);
                            float prevPull = c.pull01;
                            c.pull01 = Mathf.Lerp(c.pull01, targetPull, Mathf.Clamp01(dt * 28f));
                            c.pullVel = (c.pull01 - prevPull) / dt;

                            // Latch at 75% travel -> tactile snap + world event!
                            if (!c.latched && c.pull01 >= 0.75f && c.cooldown <= 0f)
                            {
                                c.latched = true;
                                c.cooldown = 1.15f;
                                FireCordAction(c);
                            }
                        }
                    }
                }
                else if (c.grabbed)
                {
                    EndCordGrab(c);
                }

                // 1D critically-damped spring return (~220ms smooth snap-back) when released
                if (!c.grabbed)
                {
                    float stiffness = 210f;
                    float damping = 22f;
                    float acc = -stiffness * c.pull01 - damping * c.pullVel;
                    c.pullVel += acc * dt;
                    c.pull01 += c.pullVel * dt;
                    if (c.pull01 < 0f) { c.pull01 = 0f; c.pullVel = -c.pullVel * 0.25f; }
                    if (c.pull01 > 1.08f) { c.pull01 = 1.08f; c.pullVel = 0f; }
                    if (c.pull01 < 0.002f && Mathf.Abs(c.pullVel) < 0.01f) { c.pull01 = 0f; c.pullVel = 0f; c.latched = false; }
                }

                // Update cord length & tassel transform
                float extraDrop = c.pull01 * CordMaxTravelLocal;
                float totalLen = c.cordRestLenLocal + extraDrop;
                c.tasselRoot.localPosition = new Vector3(0f, -totalLen, 0f);
                c.cordShaft.localPosition = new Vector3(0f, -totalLen * 0.5f, 0f);
                c.cordShaft.localScale = new Vector3(0.048f, totalLen * 0.5f, 0.048f);

                // Hover rim glow
                float targetGlow = c.grabbed ? 1.0f : (hovered ? 0.55f : 0f);
                c.hoverGlow = Mathf.MoveTowards(c.hoverGlow, targetGlow, dt * 5f);
                if (c.tasselMat != null && c.tasselMat.HasProperty("_EmissionColor"))
                {
                    c.tasselMat.SetColor("_EmissionColor", Color.Lerp(c.baseEmission, c.baseEmission * 2.8f + new Color(0.18f, 0.14f, 0.06f, 0f), c.hoverGlow));
                }
            }
        }

        private void BeginCordGrab(PullCordUnit c, bool left, bool byRay, float startHandYWorld)
        {
            c.grabbed = true;
            c.grabbedByLeft = left;
            c.grabbedByRay = byRay;
            c.latched = false;
            c.grabStartHandYWorld = startHandYWorld;
            c.grabStartPull01 = c.pull01;
            if (_handRig != null)
            {
                _handRig.IsGrabOccupied = true;
                _handRig.SendHapticPulseForNode(left ? XRNode.LeftHand : XRNode.RightHand, 0.20f, 0.025f);
            }
            _audio?.PlayCordPullCreak(c.tasselRoot.position, 1.0f, 0.45f);
        }

        private void EndCordGrab(PullCordUnit c)
        {
            c.grabbed = false;
            if (_handRig != null && !_wheelGrabbed && !AnyCordGrabbed())
                _handRig.IsGrabOccupied = false;
        }

        private bool AnyCordGrabbed()
        {
            for (int i = 0; i < _cords.Count; i++) if (_cords[i].grabbed) return true;
            return false;
        }

        private void FireCordAction(PullCordUnit c)
        {
            Vector3 wp = c.tasselRoot.position;
            Vector3 anchorLocal = c.anchor != null ? c.anchor.localPosition : new Vector3(-2.4f, ConsoleMountY, -14.8f);
            _handRig?.SendHapticPulseForNode(c.grabbedByLeft ? XRNode.LeftHand : XRNode.RightHand, 0.56f, 0.08f);

            if (c.id == "Cord_Shutter")
            {
                _audio?.PlayWindowKnock(wp, 0.78f);
                _audio?.PlayCordPullCreak(wp, 1.12f, 0.54f);
                bool triggeredStory = _story != null && _story.IsStoryActive &&
                    (_story.RehearsalTriggerBeaconExact("act2_shutter") || _story.RehearsalTriggerBeaconExact("act2_knock"));
                if (!triggeredStory && _lighting != null)
                {
                    bool nextClosed = !_lighting.IsA01ShutterClosed;
                    _lighting.SetA01ShutterClosed(nextClosed, false);
                    _audio?.PlayPaperRustle(wp, 0.65f);
                    ShowConsoleFeedbackToast(nextClosed ? "✦ 橙色百叶拉绳：已合拢 A01 伞坊纸百叶" : "✦ 橙色百叶拉绳：已拉开 A01 伞坊纸百叶", anchorLocal);
                }
                else
                {
                    ShowConsoleFeedbackToast("✦ 橙色百叶拉绳：已联动 A01 伞坊纸百叶！", anchorLocal);
                }
                Debug.Log("[StageFrontConsole] Pulled Cord_Shutter -> toggled/triggered A01 paper shutter.");
            }
            else if (c.id == "Cord_RainCloud")
            {
                _audio?.PlayCordPullCreak(wp, 0.92f, 0.56f);
                _audio?.PlayWaterSplash(wp, 0.68f);
                // Shake all overhead rain clouds physically so the pull gives instant dramatic stage-wide visual response!
                if (_stageRoot != null)
                {
                    foreach (var hp in _stageRoot.GetComponentsInChildren<PhysicsHangingProp>(true))
                    {
                        if (hp != null && hp.name.Contains("Cloud")) hp.AddTouchImpulse(new Vector3(0f, -1.9f, 0.8f));
                    }
                }
                bool triggeredStory = _story != null && _story.IsStoryActive &&
                    (_story.RehearsalTriggerBeaconExact("act4_cloud1") || _story.RehearsalTriggerBeaconExact("act7_lift_cloud"));
                if (!triggeredStory)
                {
                    _sandboxRainOn = !_sandboxRainOn;
                    _lighting?.SetCloudRain(_sandboxRainOn ? 0.58f : 0f, _sandboxRainOn);
                    _audio?.SetRainAmbience(_sandboxRainOn ? 0.48f : 0f);
                    ShowConsoleFeedbackToast(_sandboxRainOn ? "✦ 蓝色唤雨拉绳：乌云轻颤，落起微缩细雨" : "✦ 蓝色唤雨拉绳：云散雨霁，微缩镇放晴", anchorLocal);
                }
                else
                {
                    ShowConsoleFeedbackToast("✦ 蓝色唤雨拉绳：已联动头顶雨云机关！", anchorLocal);
                }
                Debug.Log($"[StageFrontConsole] Pulled Cord_RainCloud -> sandboxRain={_sandboxRainOn}");
            }
            else if (c.id == "Cord_ClockBell")
            {
                Vector3 clockW = _stageRoot != null ? _stageRoot.TransformPoint(new Vector3(0.8f, 9.4f, 4.4f)) : wp;
                _audio?.PlayClockBell(clockW, 0.96f);
                var amb = FindFirstObjectByType<AmbientStageLifeController>();
                amb?.TriggerFestoonWave(new Vector3(0.5f, 6.2f, 4.5f));
                bool triggeredStory = _story != null && _story.IsStoryActive && _story.RehearsalTriggerBeaconExact("act5_clock");
                if (!triggeredStory)
                {
                    _lighting?.UpdateClockHands(Time.time * 45f, 0f);
                    _eco?.TriggerHandClapWave();
                }
                ShowConsoleFeedbackToast("✦ 红色钟楼拉绳：铛——午夜钟声回荡全镇！", anchorLocal);
                Debug.Log("[StageFrontConsole] Pulled Cord_ClockBell -> rang spatial clocktower bell.");
            }
        }

        private static float DistancePointToRay(Vector3 point, Ray ray)
        {
            Vector3 toP = point - ray.origin;
            float along = Vector3.Dot(toP, ray.direction);
            if (along < 0f || along > 4.2f) return 99f;
            Vector3 closest = ray.origin + ray.direction * along;
            return Vector3.Distance(point, closest);
        }

        private Material CreateMat(Shader lit, string matName, Color albedo, float metallic, float smoothness, Color emissive)
        {
            var m = new Material(lit) { name = matName };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", albedo);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissive);
            }
            _ownedMats.Add(m);
            return m;
        }

        private static GameObject AddMeshPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localScale, bool addCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            if (addCollider)
            {
                var sc = go.AddComponent<SphereCollider>();
                sc.radius = 0.65f;
            }
            return go;
        }

        private static Mesh BuildCylinderMesh(string meshName, int sides)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Mesh copy = Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            copy.name = meshName;
            Destroy(go);
            return copy;
        }

        private static Mesh BuildSphereMesh(string meshName)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh copy = Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            copy.name = meshName;
            Destroy(go);
            return copy;
        }

        private static Mesh BuildTorusMesh(string meshName, float majorR, float minorR, int segMajor, int segMinor)
        {
            var verts = new List<Vector3>((segMajor + 1) * (segMinor + 1));
            var norms = new List<Vector3>((segMajor + 1) * (segMinor + 1));
            var tris = new List<int>(segMajor * segMinor * 6);
            for (int i = 0; i <= segMajor; i++)
            {
                float u = (float)i / segMajor * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j <= segMinor; j++)
                {
                    float v = (float)j / segMinor * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                    float r = majorR + minorR * cv;
                    verts.Add(new Vector3(r * cu, minorR * sv, r * su));
                    norms.Add(new Vector3(cv * cu, sv, cv * su).normalized);
                }
            }
            int stride = segMinor + 1;
            for (int i = 0; i < segMajor; i++)
            {
                for (int j = 0; j < segMinor; j++)
                {
                    int a = i * stride + j;
                    int b = (i + 1) * stride + j;
                    int c = (i + 1) * stride + (j + 1);
                    int d = i * stride + (j + 1);
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }
            var m = new Mesh { name = meshName };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildTasselDropMesh(string meshName)
        {
            // Turned theatrical bell-tassel silhouette (lathe around Y)
            float[] ys = { 0.42f, 0.28f, 0.14f, -0.04f, -0.24f, -0.44f, -0.52f };
            float[] rs = { 0.04f, 0.16f, 0.14f,  0.24f,  0.30f,  0.24f,  0.02f };
            const int sides = 14;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int ring = 0; ring < ys.Length; ring++)
            {
                for (int s = 0; s <= sides; s++)
                {
                    float a = (float)s / sides * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rs[ring], ys[ring], Mathf.Sin(a) * rs[ring]));
                }
            }
            int stride = sides + 1;
            for (int r = 0; r < ys.Length - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int a = r * stride + s;
                    int b = (r + 1) * stride + s;
                    int c = (r + 1) * stride + s + 1;
                    int d = r * stride + s + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }
            var m = new Mesh { name = meshName };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildCurvedCorniceBlockMesh(string meshName, float degStart, float degEnd, float innerR, float outerR, float yTop, float yBot, int segs)
        {
            // Solid curved walnut architectural cornice joining the front pull-cord rail seamlessly into the stage deck & upper plinth!
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            for (int s = 0; s < segs; s++)
            {
                float a0 = Mathf.Lerp(degStart, degEnd, (float)s / segs) * Mathf.Deg2Rad;
                float a1 = Mathf.Lerp(degStart, degEnd, (float)(s + 1) / segs) * Mathf.Deg2Rad;
                Vector3 ot0 = ArcPoint(a0, outerR, yTop);
                Vector3 ot1 = ArcPoint(a1, outerR, yTop);
                Vector3 ob0 = ArcPoint(a0, outerR - 0.14f, yBot);
                Vector3 ob1 = ArcPoint(a1, outerR - 0.14f, yBot);
                Vector3 it0 = ArcPoint(a0, innerR, yTop);
                Vector3 it1 = ArcPoint(a1, innerR, yTop);
                Vector3 ib0 = ArcPoint(a0, innerR, yBot);
                Vector3 ib1 = ArcPoint(a1, innerR, yBot);

                // Outer front curved face
                AddQuad(ot0, ot1, ob1, ob0);
                // Top face (embedded into deck)
                AddQuad(it0, it1, ot1, ot0);
                // Bottom beveled face
                AddQuad(ob0, ob1, ib1, ib0);
                // Inner back face
                AddQuad(it1, it0, ib0, ib1);
                if (s == 0) AddQuad(it0, ot0, ob0, ib0);
                if (s == segs - 1) AddQuad(ot1, it1, ib1, ob1);
            }

            var m = new Mesh { name = meshName };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
