using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Tactile Diegetic Props for Story & Sandbox (Issues #5 & #7 — Flush Architectural Mounting):
    /// 1) A01_ExteriorShutterLampCord: Braided linen pull-cord with warm glowing wooden-brass lamp bead
    ///    mounted 0mm FLUSH into A01's actual front-right timber roof-eave corner (dynamically sampled from
    ///    06a_Building_A01_UmbrellaWorkshop / V25_A01_PaperShutter_Front & Pivot — ZERO floating gap!).
    /// 2) D01_InteractiveClockDial: Rotatable antique-brass mechanical clockface mounted 1:1 FLUSH ON
    ///    06c_Building_D01_ClockTower's real clockface (replacing D01_ClockHands static face directly on the tower,
    ///    NEVER floating in mid-air!). Supports both direct hand reach and effortless Trigger-ray dialing.
    /// </summary>
    public class A01ShutterAndClockDialController : MonoBehaviour
    {
        // Fallback coordinates (overridden dynamically from actual A01 & D01 scene transforms on EnsureBuilt!)
        public static readonly Vector3 DefaultExteriorShutterCordTopStage = new Vector3(-5.32f, 2.48f, -7.52f);
        public static readonly Vector3 DefaultClockDialCenterStage = new Vector3(0.0924f, 6.650f, 7.745f);

        public static Vector3 ActiveShutterCordTopStage { get; private set; } = DefaultExteriorShutterCordTopStage;
        public static Vector3 ActiveShutterBeadRestStage { get; private set; } = DefaultExteriorShutterCordTopStage + new Vector3(0f, -0.96f, 0f);
        public static Vector3 ActiveClockDialStagePos { get; private set; } = DefaultClockDialCenterStage;

        // Legacy static aliases kept for compatibility with callers
        public static Vector3 ExteriorShutterBeadRestStage => ActiveShutterBeadRestStage;
        public static Vector3 ClockDialCenterStage => ActiveClockDialStagePos;

        private Transform _stageRoot;
        private VRHandGestureRig _handRig;
        private TonightLetterStoryController _story;
        private TheatreLightingDirector _lighting;
        private ProceduralAudioSynth _audio;

        // 1. Flush-mounted Exterior A01 Shutter Lamp-Pull Cord
        private GameObject _shutterCordRoot;
        private Transform _shutterStringShaft;
        private Transform _shutterBeadRoot;
        private Material _shutterBeadMat;
        private float _shutterPull01;
        private float _shutterPullVel;
        private bool _shutterGrabbed;
        private bool _shutterGrabLeft;
        private bool _shutterGrabRay;
        private float _shutterGrabStartYWorld;
        private bool _shutterLatched;
        private float _shutterCooldown;
        private const float ShutterRestDrop = 0.96f;
        private const float ShutterMaxTravel = 0.68f;

        // 2. Clocktower-mounted Interactive D01 Mechanical Clock Dial
        private GameObject _clockDialRoot;
        private Transform _clockDialSpinPivot;
        private Transform _clockHourPivot;
        private Material _clockBrassMat;
        private Material _clockFaceMat;
        private Vector3 _clockBaseStagePos = DefaultClockDialCenterStage;
        private Quaternion _clockBaseStageRot = Quaternion.Euler(0f, -4f, 0f);
        private float _clockBaseScale = 0.58f; // Exact 0.98m dial diameter replacing D01's 0.945m tower face!
        private float _clockMinuteDeg = 0f;
        private bool _clockAct5Prepared;
        private bool _clockAct5Solved;
        private bool _clockGrabbed;
        private bool _clockGrabLeft;
        private bool _clockGrabRay;
        private float _clockPrevHandAngleDeg;
        private int _clockLastTickStep;
        private float _clockBellCooldown;
        private float _clockFlashTimer;
        private bool _legacyClockFaceHidden;

        private Mesh _cylMesh;
        private Mesh _sphereMesh;
        private Mesh _boxMesh;
        private Mesh _torusMesh;
        private bool _built;

        private void Start()
        {
            _stageRoot = transform;
            EnsureBuilt();
        }

        public void EnsureBuilt()
        {
            if (_built) return;
            if (_stageRoot == null) _stageRoot = transform;
            _built = true;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _cylMesh = CreatePrimitiveMeshCopy(PrimitiveType.Cylinder);
            _sphereMesh = CreatePrimitiveMeshCopy(PrimitiveType.Sphere);
            _boxMesh = CreatePrimitiveMeshCopy(PrimitiveType.Cube);
            _torusMesh = BuildTorusMesh(0.86f, 0.085f, 32, 10);

            BuildExteriorShutterLampCord(lit);
            BuildInteractiveClockDial(lit);
        }

        private void EnsureRefs()
        {
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_story == null) _story = FindFirstObjectByType<TonightLetterStoryController>();
            if (_lighting == null) _lighting = FindFirstObjectByType<TheatreLightingDirector>();
            if (_audio == null) _audio = FindFirstObjectByType<ProceduralAudioSynth>();
        }

        private Transform FindDescendant(string exactName)
        {
            if (_stageRoot == null) return null;
            foreach (var tf in _stageRoot.GetComponentsInChildren<Transform>(true))
            {
                if (tf != null && string.Equals(tf.name, exactName, StringComparison.Ordinal)) return tf;
            }
            return null;
        }

        private void BuildExteriorShutterLampCord(Shader lit)
        {
            Transform old = _stageRoot.Find("A01_ExteriorShutterLampCord");
            if (old != null) Destroy(old.gameObject);

            // Sample A01's actual front-right timber post / roof eave corner (ZERO floating gap!)
            Vector3 wallAnchorStage = DefaultExteriorShutterCordTopStage;
            Vector3 outwardDirStage = new Vector3(0.45f, 0f, -0.89f).normalized;

            Transform a01Tf = FindDescendant("06a_Building_A01_UmbrellaWorkshop");
            Transform shutterFront = FindDescendant("V25_A01_PaperShutter_Front");
            Transform shutterSide = FindDescendant("V25_A01_PaperShutter_Pivot");

            if (shutterFront != null && shutterSide != null)
            {
                Vector3 fPos = _stageRoot.InverseTransformPoint(shutterFront.position);
                Vector3 sPos = _stageRoot.InverseTransformPoint(shutterSide.position);
                // Corner post sits cleanly at the outer meeting edge of the front & east shutters at eave height
                Vector3 cornerProbe = new Vector3(Mathf.Lerp(fPos.x, sPos.x, 0.78f), Mathf.Max(fPos.y, sPos.y) + 0.16f, Mathf.Min(fPos.z, sPos.z) - 0.10f);
                wallAnchorStage = cornerProbe;
                if (a01Tf != null)
                {
                    var cols = a01Tf.GetComponentsInChildren<Collider>(true);
                    Vector3 probeW = _stageRoot.TransformPoint(cornerProbe);
                    float bestD = float.MaxValue;
                    Vector3 bestPtW = probeW;
                    for (int ci = 0; ci < cols.Length; ci++)
                    {
                        var c = cols[ci];
                        if (c == null || !c.enabled) continue;
                        if (c is MeshCollider mc && !mc.convex) continue; // ClosestPoint requires convex/primitive
                        Vector3 cp = c.ClosestPoint(probeW);
                        float d = (cp - probeW).sqrMagnitude;
                        if (d < bestD) { bestD = d; bestPtW = cp; }
                    }
                    // Also raycast horizontally inward from probe toward A01 center to hit exact non-convex wall/beam mesh!
                    Vector3 a01CenterStage = new Vector3(-6.60f, cornerProbe.y, -6.20f);
                    Vector3 rayStartStage = cornerProbe + (cornerProbe - a01CenterStage).normalized * 0.85f;
                    Vector3 rayDirStage = (a01CenterStage - rayStartStage).normalized;
                    Vector3 rayStartW = _stageRoot.TransformPoint(rayStartStage);
                    Vector3 rayDirW = _stageRoot.TransformDirection(rayDirStage).normalized;
                    float rayLenW = 2.8f * Mathf.Max(0.02f, _stageRoot.lossyScale.x);
                    var hits = Physics.RaycastAll(rayStartW, rayDirW, rayLenW, ~0, QueryTriggerInteraction.Ignore);
                    float bestHitDist = float.MaxValue;
                    for (int hi = 0; hi < hits.Length; hi++)
                    {
                        if (hits[hi].collider != null && hits[hi].collider.transform.IsChildOf(a01Tf) && hits[hi].distance < bestHitDist)
                        {
                            bestHitDist = hits[hi].distance;
                            wallAnchorStage = _stageRoot.InverseTransformPoint(hits[hi].point);
                            Vector3 nStage = _stageRoot.InverseTransformDirection(hits[hi].normal);
                            nStage.y = 0f;
                            if (nStage.sqrMagnitude > 0.01f) outwardDirStage = nStage.normalized;
                        }
                    }
                    if (bestHitDist >= float.MaxValue && bestD < 0.5f)
                    {
                        wallAnchorStage = _stageRoot.InverseTransformPoint(bestPtW);
                    }
                }
            }

            // Place pulley ring just 0.16m outside the wall surface while the brass bracket embeds 0.18m flush INTO A01's beam!
            Vector3 pulleyTopStage = wallAnchorStage + outwardDirStage * 0.16f;
            pulleyTopStage.y = Mathf.Clamp(pulleyTopStage.y, 2.22f, 2.65f);
            ActiveShutterCordTopStage = pulleyTopStage;
            ActiveShutterBeadRestStage = pulleyTopStage + new Vector3(0f, -ShutterRestDrop, 0f);

            _shutterCordRoot = new GameObject("A01_ExteriorShutterLampCord");
            _shutterCordRoot.transform.SetParent(_stageRoot, false);
            _shutterCordRoot.transform.localPosition = pulleyTopStage;
            _shutterCordRoot.transform.localRotation = Quaternion.LookRotation(outwardDirStage, Vector3.up);

            Material brassMat = MakeMat(lit, "A01Cord_Brass", new Color(0.84f, 0.66f, 0.32f, 1f), 0.78f, 0.56f, new Color(0.24f, 0.16f, 0.05f, 1f));
            Material linenMat = MakeMat(lit, "A01Cord_Linen", new Color(0.92f, 0.86f, 0.72f, 1f), 0.0f, 0.18f, new Color(0.18f, 0.15f, 0.10f, 1f));
            _shutterBeadMat = MakeMat(lit, "A01Cord_LampBead", new Color(0.96f, 0.72f, 0.34f, 1f), 0.25f, 0.48f, new Color(0.72f, 0.44f, 0.12f, 1f));

            // Brass wall flange plate seated flush against A01's corner post + horizontal arm extending cleanly to pulley eyelet
            AddPart("WallFlangePlate", _shutterCordRoot.transform, _cylMesh, brassMat, new Vector3(0f, 0.01f, -0.17f), new Vector3(0.18f, 0.03f, 0.18f), new Vector3(90f, 0f, 0f));
            AddPart("EaveBracketArm", _shutterCordRoot.transform, _cylMesh, brassMat, new Vector3(0f, 0.01f, -0.14f), new Vector3(0.05f, 0.18f, 0.05f), new Vector3(90f, 0f, 0f));
            AddPart("PulleyRing", _shutterCordRoot.transform, _sphereMesh, brassMat, Vector3.zero, new Vector3(0.12f, 0.12f, 0.12f), Vector3.zero);

            GameObject shaftGo = AddPart("BraidedCordShaft", _shutterCordRoot.transform, _cylMesh, linenMat,
                new Vector3(0f, -ShutterRestDrop * 0.5f, 0f), new Vector3(0.032f, ShutterRestDrop * 0.5f, 0.032f), Vector3.zero);
            _shutterStringShaft = shaftGo.transform;

            _shutterBeadRoot = new GameObject("LampPullBead").transform;
            _shutterBeadRoot.SetParent(_shutterCordRoot.transform, false);
            _shutterBeadRoot.localPosition = new Vector3(0f, -ShutterRestDrop, 0f);

            // Warm glowing carved wooden/brass teardrop lamp-pull bead
            AddPart("BeadCap", _shutterBeadRoot, _cylMesh, brassMat, new Vector3(0f, 0.12f, 0f), new Vector3(0.095f, 0.055f, 0.095f), Vector3.zero);
            AddPart("BeadBody", _shutterBeadRoot, _sphereMesh, _shutterBeadMat, new Vector3(0f, -0.02f, 0f), new Vector3(0.22f, 0.32f, 0.22f), Vector3.zero);
            AddPart("BeadTip", _shutterBeadRoot, _sphereMesh, brassMat, new Vector3(0f, -0.19f, 0f), new Vector3(0.085f, 0.085f, 0.085f), Vector3.zero);

            var col = _shutterBeadRoot.gameObject.AddComponent<SphereCollider>();
            col.radius = 0.48f;
            col.isTrigger = true;
            Debug.Log($"[A01ExteriorLampCord] Flush-mounted onto A01 corner post: wallAnchor={wallAnchorStage:F2} pulleyTop={pulleyTopStage:F2}");
        }

        private void BuildInteractiveClockDial(Shader lit)
        {
            Transform old = _stageRoot.Find("D01_InteractiveClockDial");
            if (old != null) Destroy(old.gameObject);

            // Locate D01 Clocktower's REAL clockface (D01_ClockHands) so our interactive dial replaces it 1:1 on the tower!
            Transform d01Hands = FindDescendant("D01_ClockHands");
            if (d01Hands != null)
            {
                Vector3 handsStage = _stageRoot.InverseTransformPoint(d01Hands.position);
                Quaternion handsRot = Quaternion.Inverse(_stageRoot.rotation) * d01Hands.rotation;
                // Sit 0.025m flush in front of the tower clockface (zero floating, zero Z-fighting!)
                Vector3 frontOut = handsRot * Vector3.back;
                _clockBaseStagePos = handsStage + frontOut * 0.025f;
                _clockBaseStageRot = handsRot;
                HideLegacyClockFaceRenderers(d01Hands);
            }
            else
            {
                _clockBaseStagePos = DefaultClockDialCenterStage;
                _clockBaseStageRot = Quaternion.Euler(0f, -4f, 0f);
            }
            ActiveClockDialStagePos = _clockBaseStagePos;

            _clockDialRoot = new GameObject("D01_InteractiveClockDial");
            _clockDialRoot.transform.SetParent(_stageRoot, false);
            _clockDialRoot.transform.localPosition = _clockBaseStagePos;
            _clockDialRoot.transform.localRotation = _clockBaseStageRot;
            _clockDialRoot.transform.localScale = Vector3.one * _clockBaseScale;

            _clockBrassMat = MakeMat(lit, "ClockDial_Brass", new Color(0.88f, 0.70f, 0.34f, 1f), 0.80f, 0.58f, new Color(0.28f, 0.19f, 0.06f, 1f));
            _clockFaceMat = MakeMat(lit, "ClockDial_IvoryFace", new Color(0.98f, 0.93f, 0.80f, 1f), 0.04f, 0.25f, new Color(0.56f, 0.44f, 0.24f, 1f));
            Material handMat = MakeMat(lit, "ClockDial_DarkHand", new Color(0.14f, 0.10f, 0.08f, 1f), 0.45f, 0.52f, new Color(0.12f, 0.08f, 0.03f, 1f));
            Material midnightMarkMat = MakeMat(lit, "ClockDial_MidnightGold", new Color(1.0f, 0.86f, 0.36f, 1f), 0.6f, 0.6f, new Color(1.9f, 1.35f, 0.36f, 1f));

            // Antique-brass circular bezel + illuminated warm parchment face built directly into D01 tower!
            AddPart("ClockBezelRim", _clockDialRoot.transform, _torusMesh, _clockBrassMat, Vector3.zero, Vector3.one, new Vector3(90f, 0f, 0f));
            AddPart("ClockParchmentFace", _clockDialRoot.transform, _cylMesh, _clockFaceMat, new Vector3(0f, 0f, 0.04f), new Vector3(1.66f, 0.04f, 1.66f), new Vector3(90f, 0f, 0f));

            for (int h = 0; h < 12; h++)
            {
                float rad = h * 30f * Mathf.Deg2Rad;
                Vector3 tickPos = new Vector3(Mathf.Sin(rad) * 0.68f, Mathf.Cos(rad) * 0.68f, -0.02f);
                bool isMidnight = (h == 0);
                Vector3 tickScale = isMidnight ? new Vector3(0.11f, 0.24f, 0.05f) : new Vector3(0.055f, 0.13f, 0.04f);
                AddPart($"Tick_{h:D2}", _clockDialRoot.transform, _boxMesh, isMidnight ? midnightMarkMat : handMat, tickPos, tickScale, new Vector3(0f, 0f, -h * 30f));
            }

            _clockHourPivot = new GameObject("HourHandPivot").transform;
            _clockHourPivot.SetParent(_clockDialRoot.transform, false);
            _clockHourPivot.localPosition = new Vector3(0f, 0f, -0.05f);
            AddPart("HourHandBar", _clockHourPivot, _boxMesh, handMat, new Vector3(0f, 0.22f, 0f), new Vector3(0.09f, 0.46f, 0.04f), Vector3.zero);

            _clockDialSpinPivot = new GameObject("MinuteHandSpinPivot").transform;
            _clockDialSpinPivot.SetParent(_clockDialRoot.transform, false);
            _clockDialSpinPivot.localPosition = new Vector3(0f, 0f, -0.08f);
            AddPart("MinuteHandBar", _clockDialSpinPivot, _boxMesh, handMat, new Vector3(0f, 0.34f, 0f), new Vector3(0.07f, 0.68f, 0.045f), Vector3.zero);
            AddPart("MinuteHandGripKnob", _clockDialSpinPivot, _sphereMesh, midnightMarkMat, new Vector3(0f, 0.72f, -0.08f), new Vector3(0.24f, 0.24f, 0.24f), Vector3.zero);
            AddPart("CenterPin", _clockDialRoot.transform, _sphereMesh, _clockBrassMat, new Vector3(0f, 0f, -0.10f), new Vector3(0.18f, 0.18f, 0.18f), Vector3.zero);

            var col = _clockDialRoot.AddComponent<SphereCollider>();
            col.radius = 1.15f;
            col.isTrigger = true;
            Debug.Log($"[D01ClockDial] Mounted 1:1 flush on D01 Clocktower facade at {_clockBaseStagePos:F3} (scale={_clockBaseScale:F2})");
        }

        private void HideLegacyClockFaceRenderers(Transform d01Hands)
        {
            if (d01Hands == null) return;
            foreach (var r in d01Hands.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null) r.enabled = false;
            }
            _legacyClockFaceHidden = true;
        }

        private void Update()
        {
            if (!_built || _stageRoot == null) return;
            EnsureRefs();
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);

            // Re-hide legacy static clock face if TheatreLightingDirector lazily created/re-enabled it
            if (!_legacyClockFaceHidden && _lighting != null && _lighting.clockHandsRoot != null)
            {
                HideLegacyClockFaceRenderers(_lighting.clockHandsRoot);
            }

            UpdateExteriorShutterCord(dt);
            UpdateInteractiveClockDial(dt);
        }

        private void UpdateExteriorShutterCord(float dt)
        {
            if (_shutterBeadRoot == null || _shutterCordRoot == null || !_shutterCordRoot.activeInHierarchy) return;
            if (_shutterCooldown > 0f) _shutterCooldown -= dt;

            bool hovered = false;
            if (_handRig != null && _handRig.IsHandActiveAndVisible)
            {
                Vector3 beadW = _shutterBeadRoot.position;
                float directR = 0.15f;
                bool rightNear = _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f && (_handRig.RightHandWorldPos - beadW).sqrMagnitude < directR * directR;
                bool leftNear = _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f && (_handRig.LeftHandWorldPos - beadW).sqrMagnitude < directR * directR;
                bool rayNear = !_handRig.IsPointerOverVrMenu && _handRig.HasActiveAimRay && DistancePointToRay(beadW, _handRig.ActiveAimRayWorld) < 0.12f;
                hovered = rightNear || leftNear || rayNear;

                if (!_shutterGrabbed)
                {
                    if (rightNear && _handRig.IsRightHandGrabbing && !_handRig.IsGrabOccupied)
                        BeginShutterCordGrab(left: false, byRay: false, _handRig.RightHandWorldPos.y);
                    else if (leftNear && _handRig.IsLeftHandGrabbing && !_handRig.IsGrabOccupied)
                        BeginShutterCordGrab(left: true, byRay: false, _handRig.LeftHandWorldPos.y);
                    else if (rayNear && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
                        BeginShutterCordGrab(left: !_handRig.IsRightHandActive, byRay: true, GetRayYAtPoint(_handRig.ActiveAimRayWorld, beadW));
                }
                else
                {
                    bool stillHeld = _shutterGrabRay ? _handRig.IsPinchingOrGrabbing : (_shutterGrabLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);
                    if (!stillHeld)
                    {
                        EndShutterCordGrab();
                    }
                    else
                    {
                        float curY = _shutterGrabRay
                            ? GetRayYAtPoint(_handRig.ActiveAimRayWorld, beadW)
                            : (_shutterGrabLeft ? _handRig.LeftHandWorldPos.y : _handRig.RightHandWorldPos.y);
                        float stageScale = Mathf.Max(0.02f, _stageRoot.lossyScale.y);
                        float maxPullW = ShutterMaxTravel * stageScale;
                        float deltaDown = _shutterGrabStartYWorld - curY;
                        _shutterPull01 = Mathf.Clamp(deltaDown / Mathf.Max(0.03f, maxPullW), 0f, 1.05f);
                        _shutterPullVel = 0f;

                        if (!_shutterLatched && _shutterPull01 >= 0.58f && _shutterCooldown <= 0f)
                        {
                            _shutterLatched = true;
                            _shutterCooldown = 0.9f;
                            TriggerExteriorShutterPull();
                        }
                    }
                }
            }
            else if (_shutterGrabbed)
            {
                EndShutterCordGrab();
            }

            if (!_shutterGrabbed)
            {
                float acc = -220f * _shutterPull01 - 20f * _shutterPullVel;
                _shutterPullVel += acc * dt;
                _shutterPull01 += _shutterPullVel * dt;
                if (_shutterPull01 < 0f) { _shutterPull01 = 0f; _shutterPullVel = -_shutterPullVel * 0.25f; }
                if (_shutterPull01 < 0.002f && Mathf.Abs(_shutterPullVel) < 0.01f) { _shutterPull01 = 0f; _shutterPullVel = 0f; _shutterLatched = false; }
            }

            float drop = ShutterRestDrop + _shutterPull01 * ShutterMaxTravel;
            _shutterBeadRoot.localPosition = new Vector3(0f, -drop, 0f);
            if (_shutterStringShaft != null)
            {
                _shutterStringShaft.localPosition = new Vector3(0f, -drop * 0.5f, 0f);
                _shutterStringShaft.localScale = new Vector3(0.032f, drop * 0.5f, 0.032f);
            }
            if (_shutterBeadMat != null && _shutterBeadMat.HasProperty("_EmissionColor"))
            {
                bool isAct2 = _story != null && _story.IsStoryActive && _story.CurrentAct == TonightAct.Act2_WindowMisunderstanding;
                float pulse = isAct2 ? (1.35f + 0.45f * Mathf.Sin(Time.time * 4.6f)) : (hovered || _shutterGrabbed ? 1.75f : 0.85f);
                _shutterBeadMat.SetColor("_EmissionColor", new Color(0.95f, 0.62f, 0.18f, 1f) * pulse);
            }
        }

        private void BeginShutterCordGrab(bool left, bool byRay, float startYWorld)
        {
            _shutterGrabbed = true;
            _shutterGrabLeft = left;
            _shutterGrabRay = byRay;
            _shutterGrabStartYWorld = startYWorld;
            _shutterLatched = false;
            if (_handRig != null)
            {
                _handRig.IsGrabOccupied = true;
                _handRig.SendHapticPulseForNode(left ? XRNode.LeftHand : XRNode.RightHand, 0.22f, 0.03f);
            }
            _audio?.PlayCordPullCreak(_shutterBeadRoot.position, 1.15f, 0.45f);
        }

        private void EndShutterCordGrab()
        {
            _shutterGrabbed = false;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
        }

        private void TriggerExteriorShutterPull()
        {
            Vector3 wp = _shutterBeadRoot.position;
            _handRig?.SendHapticPulseForNode(_shutterGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.48f, 0.065f);
            _audio?.PlayBrassDetentClick(wp, 1.25f, 0.60f);
            _audio?.PlayPaperRustle(wp, 0.52f);

            bool triggeredStory = _story != null && _story.IsStoryActive && _story.RehearsalTriggerBeaconExact("act2_shutter");
            if (!triggeredStory && _lighting != null)
            {
                _lighting.SetA01ShutterClosed(!_lighting.IsA01ShutterClosed, false);
            }
            Debug.Log("[A01ExteriorLampCord] Pulled flush-mounted exterior shutter lamp-cord!");
        }

        private void UpdateInteractiveClockDial(float dt)
        {
            if (_clockDialRoot == null || !_clockDialRoot.activeInHierarchy) return;
            if (_clockBellCooldown > 0f) _clockBellCooldown -= dt;
            if (_clockFlashTimer > 0f) _clockFlashTimer -= dt;

            bool inAct5 = _story != null && _story.IsStoryActive && _story.CurrentAct == TonightAct.Act5_BridgeAndClocktower;
            if (inAct5 && !_clockAct5Prepared)
            {
                _clockAct5Prepared = true;
                _clockAct5Solved = false;
                _clockMinuteDeg = -144f; // 11:36 misaligned
                ApplyClockDialAngles();
            }
            else if (!inAct5)
            {
                _clockAct5Prepared = false;
                _clockAct5Solved = false;
            }

            // Stay strictly FLUSH on the D01 clocktower facade at all times (ZERO floating into mid-air!)
            float targetScale = (inAct5 && !_clockAct5Solved) ? (_clockBaseScale * 1.12f) : _clockBaseScale;
            _clockDialRoot.transform.localScale = Vector3.Lerp(_clockDialRoot.transform.localScale, Vector3.one * targetScale, Mathf.Clamp01(dt * 4.5f));
            _clockDialRoot.transform.localPosition = _clockBaseStagePos;
            _clockDialRoot.transform.localRotation = _clockBaseStageRot;

            bool hovered = false;
            if (_handRig != null && _handRig.IsHandActiveAndVisible)
            {
                Vector3 centerW = _clockDialRoot.transform.position;
                float directR = 0.22f;
                bool rightNear = _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f && (_handRig.RightHandWorldPos - centerW).sqrMagnitude < directR * directR;
                bool leftNear = _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f && (_handRig.LeftHandWorldPos - centerW).sqrMagnitude < directR * directR;
                bool rayNear = !_handRig.IsPointerOverVrMenu && _handRig.HasActiveAimRay && DistancePointToRay(centerW, _handRig.ActiveAimRayWorld) < 0.22f;
                hovered = rightNear || leftNear || rayNear;

                if (!_clockGrabbed)
                {
                    if (rightNear && _handRig.IsRightHandGrabbing && !_handRig.IsGrabOccupied)
                        BeginClockDialGrab(left: false, byRay: false, _handRig.RightHandWorldPos);
                    else if (leftNear && _handRig.IsLeftHandGrabbing && !_handRig.IsGrabOccupied)
                        BeginClockDialGrab(left: true, byRay: false, _handRig.LeftHandWorldPos);
                    else if (rayNear && _handRig.JustPinchedThisFrame && !_handRig.IsGrabOccupied)
                        BeginClockDialGrab(left: !_handRig.IsRightHandActive, byRay: true, ProjectOntoDialPlane(_handRig.ActiveAimRayWorld));
                }
                else
                {
                    bool stillHeld = _clockGrabRay ? _handRig.IsPinchingOrGrabbing : (_clockGrabLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);
                    if (!stillHeld)
                    {
                        EndClockDialGrab();
                    }
                    else
                    {
                        Vector3 handW = _clockGrabRay
                            ? ProjectOntoDialPlane(_handRig.ActiveAimRayWorld)
                            : (_clockGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos);
                        float angDeg = ComputeClockLocalAngleDeg(handW);
                        float delta = Mathf.DeltaAngle(_clockPrevHandAngleDeg, angDeg);
                        _clockPrevHandAngleDeg = angDeg;

                        if (Mathf.Abs(delta) > 0.2f && Mathf.Abs(delta) < 60f)
                        {
                            _clockMinuteDeg += delta * 0.85f;
                            ApplyClockDialAngles();

                            int tickStep = Mathf.FloorToInt(_clockMinuteDeg / 15f);
                            if (tickStep != _clockLastTickStep)
                            {
                                _clockLastTickStep = tickStep;
                                _audio?.PlayBrassDetentClick(_clockDialRoot.transform.position, 1.32f + (Mathf.Abs(tickStep) % 4) * 0.04f, 0.62f);
                                _handRig?.SendHapticPulseForNode(_clockGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.24f, 0.024f);
                            }

                            float distToMidnight = Mathf.Abs(Mathf.DeltaAngle(_clockMinuteDeg, 0f));
                            if (distToMidnight <= 12f && _clockBellCooldown <= 0f)
                            {
                                _clockMinuteDeg = 0f;
                                ApplyClockDialAngles();
                                _clockBellCooldown = 2.0f;
                                _clockFlashTimer = 1.2f;
                                _audio?.PlayClockBell(_clockDialRoot.transform.position, 0.96f);
                                _handRig?.SendHapticPulseForNode(_clockGrabLeft ? XRNode.LeftHand : XRNode.RightHand, 0.58f, 0.09f);
                                if (inAct5 && !_clockAct5Solved)
                                {
                                    _clockAct5Solved = true;
                                    EndClockDialGrab();
                                    _story.RehearsalTriggerBeaconExact("act5_clock");
                                    Debug.Log("[D01ClockDial] Player dialed tower clockface to 00:00 -> Completed Act 5!");
                                }
                            }
                        }
                    }
                }
            }
            else if (_clockGrabbed)
            {
                EndClockDialGrab();
            }

            if (_clockBrassMat != null && _clockBrassMat.HasProperty("_EmissionColor"))
            {
                float glow = _clockFlashTimer > 0f ? 2.4f : (_clockGrabbed ? 1.55f : (inAct5 && !_clockAct5Solved ? 1.15f + 0.35f * Mathf.Sin(Time.time * 4f) : (hovered ? 1.1f : 0.45f)));
                _clockBrassMat.SetColor("_EmissionColor", new Color(0.58f, 0.40f, 0.12f, 1f) * glow);
            }
        }

        private void BeginClockDialGrab(bool left, bool byRay, Vector3 handW)
        {
            _clockGrabbed = true;
            _clockGrabLeft = left;
            _clockGrabRay = byRay;
            _clockPrevHandAngleDeg = ComputeClockLocalAngleDeg(handW);
            _clockLastTickStep = Mathf.FloorToInt(_clockMinuteDeg / 15f);
            if (_handRig != null)
            {
                _handRig.IsGrabOccupied = true;
                _handRig.SendHapticPulseForNode(left ? XRNode.LeftHand : XRNode.RightHand, 0.25f, 0.03f);
            }
            _audio?.PlayBrassDetentClick(_clockDialRoot.transform.position, 1.18f, 0.52f);
        }

        private void EndClockDialGrab()
        {
            _clockGrabbed = false;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
        }

        private void ApplyClockDialAngles()
        {
            if (_clockDialSpinPivot != null) _clockDialSpinPivot.localRotation = Quaternion.Euler(0f, 0f, _clockMinuteDeg);
            float hourDeg = _clockMinuteDeg / 12f;
            if (_clockHourPivot != null) _clockHourPivot.localRotation = Quaternion.Euler(0f, 0f, hourDeg);
            _lighting?.UpdateClockHands(360f - hourDeg, -_clockMinuteDeg);
        }

        private float ComputeClockLocalAngleDeg(Vector3 worldPos)
        {
            Vector3 local = _clockDialRoot.transform.InverseTransformPoint(worldPos);
            return Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
        }

        private Vector3 ProjectOntoDialPlane(Ray ray)
        {
            Plane p = new Plane(-_clockDialRoot.transform.forward, _clockDialRoot.transform.position);
            if (p.Raycast(ray, out float enter) && enter > 0.05f && enter < 8f) return ray.GetPoint(enter);
            return _clockDialRoot.transform.position + _clockDialRoot.transform.up * 0.05f;
        }

        private static float DistancePointToRay(Vector3 point, Ray ray)
        {
            Vector3 toP = point - ray.origin;
            float along = Vector3.Dot(toP, ray.direction);
            if (along < 0f || along > 7.5f) return 99f;
            return Vector3.Distance(point, ray.origin + ray.direction * along);
        }

        private static float GetRayYAtPoint(Ray ray, Vector3 refPoint)
        {
            float along = Mathf.Clamp(Vector3.Dot(refPoint - ray.origin, ray.direction), 0.1f, 6.0f);
            return (ray.origin + ray.direction * along).y;
        }

        private GameObject AddPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localScale, Vector3 localEuler)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return go;
        }

        private static Material MakeMat(Shader sh, string name, Color albedo, float metallic, float smooth, Color emission)
        {
            var m = new Material(sh) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", albedo);
            if (m.HasProperty("_Color")) m.SetColor("_Color", albedo);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (emission.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        private static Mesh CreatePrimitiveMeshCopy(PrimitiveType type)
        {
            var tmp = GameObject.CreatePrimitive(type);
            var mf = tmp.GetComponent<MeshFilter>();
            Mesh copy = mf != null && mf.sharedMesh != null ? Instantiate(mf.sharedMesh) : new Mesh();
            Destroy(tmp);
            return copy;
        }

        private static Mesh BuildTorusMesh(float majorR, float minorR, int segs, int sides)
        {
            var mesh = new Mesh { name = "ClockDialTorus" };
            var verts = new Vector3[segs * sides];
            var norms = new Vector3[segs * sides];
            var tris = new int[segs * sides * 6];
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                for (int j = 0; j < sides; j++)
                {
                    float b = (float)j / sides * Mathf.PI * 2f;
                    float cb = Mathf.Cos(b), sb = Mathf.Sin(b);
                    int idx = i * sides + j;
                    float r = majorR + minorR * cb;
                    verts[idx] = new Vector3(r * ca, minorR * sb, r * sa);
                    norms[idx] = new Vector3(cb * ca, sb, cb * sa).normalized;
                    int nextI = (i + 1) % segs;
                    int nextJ = (j + 1) % sides;
                    int t = idx * 6;
                    tris[t] = idx;
                    tris[t + 1] = nextI * sides + j;
                    tris[t + 2] = nextI * sides + nextJ;
                    tris[t + 3] = idx;
                    tris[t + 4] = nextI * sides + nextJ;
                    tris[t + 5] = i * sides + nextJ;
                }
            }
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
