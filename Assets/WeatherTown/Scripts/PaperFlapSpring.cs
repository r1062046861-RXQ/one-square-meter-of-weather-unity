using UnityEngine;
using UnityEngine.InputSystem;

namespace WeatherTown
{
    /// <summary>
    /// 二阶阻尼弹簧百叶窗与轻机关组件（升级版物料动力学，Item 11）：
    /// 1) 每片百叶拥有独立阻尼铰链角速度、相邻叶片绳索耦合惯性（i-1 / i+1 传递）、逐片重力瀑布展开与倾斜闭合；
    /// 2) VR 手势拂动、PC 鼠标划过/点击推摆、以及角色（小满）进出时均能自然推开叶片产生回弹波纹，绝不卡死角色；
    /// 3) 支持 EditMode 快照定格（Snap）与 PlayMode 实时微风呼吸。
    /// </summary>
    public class PaperFlapSpring : MonoBehaviour
    {
        [Header("Hinge Axis & Limits (Local Euler Degrees)")]
        public Vector3 hingeAxis = new Vector3(1f, 0f, 0f);
        public float openAngle = 0f;
        public float closedAngle = 86f;
        public bool verticalAccordion = false;

        [Header("Second-Order Spring")]
        public float stiffness = 145f;
        public float damping = 12f;
        public float swayAmplitudeDeg = 0f;
        public float swaySpeedHz = 0.42f;
        public float swayPhase = 0f;

        private Quaternion _baseLocalRot;
        private bool _baseCaptured;
        private float _angle;
        private float _targetAngle;
        private float _vel;

        // Per-slat physical dynamics: staggered drop, louver blade tilt, neighbor cord coupling & push swing
        private Transform[] _slats;
        private Vector3[] _slatRestPos;
        private Quaternion[] _slatRestRots;
        private BoxCollider[] _slatColliders;
        private float[] _slatSwingDeg;
        private float[] _slatSwingVel;
        private VRHandGestureRig _handRig;
        private PaperPuppetActor[] _puppets;
        private ProceduralAudioSynth _audioSynth;
        private float _lastClackTime = -5f;
        private Vector2 _prevMousePos;
        private bool _hasPrevMouse;

        public bool IsClosed => Mathf.Abs(_targetAngle - closedAngle) < Mathf.Abs(_targetAngle - openAngle);

        private void Awake()
        {
            CaptureBase();
            SnapAngle(openAngle);
        }

        public void CaptureBase()
        {
            if (_baseCaptured) return;
            _baseLocalRot = transform.localRotation;
            _baseCaptured = true;
            if (verticalAccordion && transform.childCount > 0)
            {
                int n = transform.childCount;
                _slats = new Transform[n];
                _slatRestPos = new Vector3[n];
                _slatRestRots = new Quaternion[n];
                _slatColliders = new BoxCollider[n];
                _slatSwingDeg = new float[n];
                _slatSwingVel = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Transform ch = transform.GetChild(i);
                    _slats[i] = ch;
                    _slatRestPos[i] = ch.localPosition;
                    _slatRestRots[i] = ch.localRotation;
                    var bc = ch.GetComponent<BoxCollider>();
                    if (bc == null)
                    {
                        bc = ch.gameObject.AddComponent<BoxCollider>();
                        var mf = ch.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            Bounds b = mf.sharedMesh.bounds;
                            bc.center = b.center;
                            bc.size = new Vector3(Mathf.Max(0.08f, b.size.x), Mathf.Max(0.08f, b.size.y), Mathf.Max(0.08f, b.size.z));
                        }
                    }
                    // Always keep slat colliders as non-blocking triggers so Xiaoman can physically push slats open without ever getting trapped!
                    bc.isTrigger = true;
                    _slatColliders[i] = bc;
                }
            }
        }

        public void SetClosedTarget(bool closed)
        {
            CaptureBase();
            bool changing = Mathf.Abs(_targetAngle - (closed ? closedAngle : openAngle)) > 1f;
            _targetAngle = closed ? closedAngle : openAngle;
            if (changing && verticalAccordion && _slatSwingVel != null)
            {
                // Cascade kick through slats as the cord drops/lifts the blind!
                for (int i = 0; i < _slatSwingVel.Length; i++)
                {
                    _slatSwingVel[i] += (closed ? 145f : -165f) * (0.65f + 0.35f * ((float)i / Mathf.Max(1, _slatSwingVel.Length - 1)));
                }
            }
        }

        public void SnapClosed(bool closed)
        {
            CaptureBase();
            SnapAngle(closed ? closedAngle : openAngle);
        }

        public void SnapAngle(float angleDeg)
        {
            CaptureBase();
            _angle = angleDeg;
            _targetAngle = angleDeg;
            _vel = 0f;
            ApplyRotation(_angle);
        }

        public void TriggerShutterSnapImpulse(float impulseVel = 220f)
        {
            _vel += impulseVel;
            if (_slatSwingVel != null)
            {
                for (int i = 0; i < _slatSwingVel.Length; i++)
                {
                    _slatSwingVel[i] += impulseVel * (0.7f + 0.5f * Mathf.Sin(i * 0.9f));
                }
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(0.033f, Time.deltaTime);
            if (dt <= 0f) return;

            float force = stiffness * (_targetAngle - _angle) - damping * _vel;
            _vel += force * dt;
            _angle += _vel * dt;

            float sway = swayAmplitudeDeg > 0.001f
                ? swayAmplitudeDeg * Mathf.Sin((Time.time + swayPhase) * swaySpeedHz * Mathf.PI * 2f)
                : 0f;

            ApplyRotation(_angle + sway);
            UpdateSlatBrushPhysics(dt);
        }

        private void UpdateSlatBrushPhysics(float dt)
        {
            if (!verticalAccordion || _slats == null || _slats.Length == 0) return;
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_puppets == null || _puppets.Length == 0) _puppets = FindObjectsByType<PaperPuppetActor>(FindObjectsSortMode.None);
            if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            float denom = Mathf.Abs(closedAngle - openAngle) > 1e-3f ? (closedAngle - openAngle) : 1f;
            float closeFrac = Mathf.Clamp01((_angle - openAngle) / denom);
            float tNow = Time.time;

            // Optional desktop mouse swipe-through ray interaction on slats
            Vector3 mouseHitWorld = Vector3.zero;
            bool hasMouseBrush = false;
            float mouseSpeed = 0f;
            var mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse != null && cam != null && closeFrac > 0.12f)
            {
                Vector2 mp = mouse.position.ReadValue();
                if (_hasPrevMouse)
                {
                    mouseSpeed = (mp - _prevMousePos).magnitude / Mathf.Max(0.004f, dt);
                    if (mouseSpeed > 180f || mouse.leftButton.isPressed)
                    {
                        Ray ray = cam.ScreenPointToRay(mp);
                        if (Physics.Raycast(ray, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Collide))
                        {
                            if (hit.transform != null && hit.transform.IsChildOf(transform))
                            {
                                hasMouseBrush = true;
                                mouseHitWorld = hit.point;
                            }
                        }
                    }
                }
                _prevMousePos = mp;
                _hasPrevMouse = true;
            }

            Vector3 breeze = AmbientStageLifeController.CurrentBreezeStageAccel;
            float windPush = (breeze.x + breeze.z) * 14f;
            int n = _slats.Length;

            for (int i = 0; i < n; i++)
            {
                Transform slat = _slats[i];
                if (slat == null) continue;
                if (_slatColliders[i] != null)
                {
                    _slatColliders[i].enabled = closeFrac >= 0.08f;
                    _slatColliders[i].isTrigger = true;
                }

                // Staggered gravity accordion drop + louver blade tilt (horizontal when raised, vertical when closed!)
                float slatU = n > 1 ? (float)i / (n - 1) : 0f;
                float slatDeploy = Mathf.Clamp01((closeFrac - slatU * 0.16f) / 0.84f);
                float louverRestTilt = Mathf.Lerp(-72f, 0f, slatDeploy);

                float targetImpulse = windPush * (0.55f + 0.45f * Mathf.Sin(tNow * 2.4f + i * 0.72f));
                Vector3 slatWorld = slat.position;
                float worldRadius = 0.095f;
                bool strongHit = false;

                if (_handRig != null && _handRig.IsHandActiveAndVisible)
                {
                    Vector3 handW = _handRig.ActiveHandWorldPos;
                    float d = Vector3.Distance(handW, slatWorld);
                    if (d < worldRadius * 2.1f)
                    {
                        float sign = Vector3.Dot(handW - slatWorld, slat.forward) >= 0f ? -1f : 1f;
                        float mag = (1f - d / (worldRadius * 2.1f)) * 560f;
                        targetImpulse += sign * mag;
                        if (mag > 160f) strongHit = true;
                    }
                }

                if (hasMouseBrush)
                {
                    float dm = Vector3.Distance(mouseHitWorld, slatWorld);
                    if (dm < worldRadius * 2.2f)
                    {
                        targetImpulse += (1f - dm / (worldRadius * 2.2f)) * Mathf.Clamp(mouseSpeed * 0.65f, 180f, 640f);
                        strongHit = true;
                    }
                }

                if (_puppets != null)
                {
                    for (int pi = 0; pi < _puppets.Length; pi++)
                    {
                        var pup = _puppets[pi];
                        if (pup == null || !pup.gameObject.activeInHierarchy || !pup.IsMovingOnRoute) continue;
                        Vector3 pW = pup.transform.position + Vector3.up * 0.06f;
                        float d = Vector3.Distance(pW, slatWorld);
                        if (d < worldRadius * 1.85f)
                        {
                            // Push slat cleanly outward ONLY while puppet is genuinely walking through the shutter (fixes constant standing "沙沙沙" loop!)
                            float sign = Vector3.Dot(pW - slatWorld, slat.forward) >= 0f ? -1f : 1f;
                            targetImpulse += sign * (1f - d / (worldRadius * 1.85f)) * 540f;
                            strongHit = true;
                        }
                    }
                }

                // Cord-linked coupling from neighboring slats (i-1 and i+1) for authentic venetian-blind ripple
                float neighborTorque = 0f;
                if (i > 0) neighborTorque += (_slatSwingDeg[i - 1] - _slatSwingDeg[i]) * 26f;
                if (i + 1 < n) neighborTorque += (_slatSwingDeg[i + 1] - _slatSwingDeg[i]) * 26f;

                float springForce = -92f * _slatSwingDeg[i] - 7.8f * _slatSwingVel[i] + neighborTorque + targetImpulse;
                _slatSwingVel[i] += springForce * dt;
                _slatSwingDeg[i] = Mathf.Clamp(_slatSwingDeg[i] + _slatSwingVel[i] * dt, -58f, 58f);

                // Apply realistic louver tilt + dynamic swing + subtle horizontal cord sway
                slat.localRotation = _slatRestRots[i] * Quaternion.Euler(louverRestTilt + _slatSwingDeg[i], 0f, _slatSwingDeg[i] * 0.08f);
                if (_slatRestPos != null)
                {
                    float zKick = Mathf.Sin(_slatSwingDeg[i] * Mathf.Deg2Rad) * 0.045f;
                    slat.localPosition = _slatRestPos[i] + new Vector3(0f, 0f, zKick);
                }

                if (strongHit && (tNow - _lastClackTime) > 0.72f && _audioSynth != null)
                {
                    _lastClackTime = tNow;
                    _audioSynth.PlayPaperRustle(slatWorld, 0.16f);
                }
            }
        }

        private void ApplyRotation(float deg)
        {
            if (verticalAccordion)
            {
                float denom = Mathf.Abs(closedAngle - openAngle) > 1e-3f ? (closedAngle - openAngle) : 1f;
                float t = Mathf.Clamp01((deg - openAngle) / denom);
                transform.localRotation = _baseLocalRot;
                transform.localScale = new Vector3(1f, Mathf.Lerp(0.04f, 1.0f, t), 1f);
                bool showSlats = t >= 0.04f;
                for (int ci = 0; ci < transform.childCount; ci++)
                {
                    var mr = transform.GetChild(ci).GetComponent<MeshRenderer>();
                    if (mr != null && mr.enabled != showSlats) mr.enabled = showSlats;
                }
                return;
            }
            Vector3 ax = hingeAxis.sqrMagnitude > 1e-6f ? hingeAxis.normalized : Vector3.right;
            transform.localRotation = _baseLocalRot * Quaternion.AngleAxis(deg, ax);
        }
    }
}
