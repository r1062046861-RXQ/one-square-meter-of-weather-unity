using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// Individual damped pendulum physics for each paper raindrop hanging under a cloud.
    /// Reacts independently to parent cloud linear acceleration (inertia lag), ambient wind gusts,
    /// and VR hand / PC cursor brush impulses so raindrops never swing as a single rigid block.
    /// Zero per-frame heap allocations.
    /// </summary>
    public class HangingRaindropPhysics : MonoBehaviour
    {
        [Header("Pendulum Parameters")]
        public float naturalFreqHz = 2.05f;
        public float dampingRatio = 0.24f;
        public float phaseOffset = 0f;
        public float maxTiltDeg = 34f;
        public float inertiaGain = 4.5f;
        public float windGain = 11.5f;

        private Transform _stageRoot;
        private VRHandGestureRig _handRig;
        private Quaternion _restLocalRot;
        private Vector3 _localPitchAxis = Vector3.right;
        private Vector3 _localRollAxis = Vector3.forward;
        private Vector3 _prevWorldPos;
        private Vector3 _prevWorldVel;
        private bool _initialized;

        private float _pitchDeg;
        private float _rollDeg;
        private float _pitchVel;
        private float _rollVel;
        private float _lastHandBrushTime = -10f;

        private void Awake()
        {
            InitializeIfNeeded();
        }

        public void InitializeIfNeeded()
        {
            if (_initialized) return;
            _restLocalRot = transform.localRotation;
            _prevWorldPos = transform.position;
            _prevWorldVel = Vector3.zero;
            var stageCtrl = FindFirstObjectByType<WeatherTownVRStageController>();
            if (stageCtrl != null) _stageRoot = stageCtrl.stageRoot;
            if (transform.parent != null && _stageRoot != null)
            {
                Vector3 pa = transform.parent.InverseTransformDirection(_stageRoot.right);
                Vector3 ra = transform.parent.InverseTransformDirection(_stageRoot.forward);
                if (pa.sqrMagnitude > 1e-4f) _localPitchAxis = pa.normalized;
                if (ra.sqrMagnitude > 1e-4f) _localRollAxis = ra.normalized;
            }
            _handRig = FindFirstObjectByType<VRHandGestureRig>();
            _initialized = true;
        }

        public void ApplyBrushImpulse(Vector3 stageDir, float strengthDeg = 95f)
        {
            _rollVel += Mathf.Clamp(-stageDir.x * strengthDeg, -180f, 180f);
            _pitchVel += Mathf.Clamp(stageDir.z * strengthDeg, -180f, 180f);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            InitializeIfNeeded();
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.033f);

            // 1. Parent cloud linear acceleration -> opposite inertial swing torque
            Vector3 curWorldPos = transform.position;
            Vector3 worldVel = (curWorldPos - _prevWorldPos) / dt;
            Vector3 worldAccel = Vector3.ClampMagnitude((worldVel - _prevWorldVel) / dt, 18f);
            _prevWorldPos = curWorldPos;
            _prevWorldVel = worldVel;

            Vector3 stageAccel = _stageRoot != null
                ? Vector3.ClampMagnitude(_stageRoot.InverseTransformVector(worldAccel), 12f)
                : Vector3.ClampMagnitude(worldAccel, 12f);

            // 2. Ambient breeze + unique per-drop flutter phase
            Vector3 breeze = AmbientStageLifeController.CurrentBreezeStageAccel;
            float t = Time.time;
            float flutter = 0.65f + 0.35f * Mathf.Sin(t * (naturalFreqHz * 2.1f) + phaseOffset);
            float gustX = breeze.x * flutter + 0.08f * Mathf.Sin(t * (naturalFreqHz * 1.35f) + phaseOffset * 1.7f);
            float gustZ = breeze.z * flutter + 0.06f * Mathf.Cos(t * (naturalFreqHz * 1.15f) + phaseOffset * 0.9f);

            // 3. VR hand / PC gesture brush proximity impulse
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_handRig != null && _handRig.IsHandActiveAndVisible && _stageRoot != null && (t - _lastHandBrushTime) > 0.22f)
            {
                Vector3 dropStagePos = _stageRoot.InverseTransformPoint(curWorldPos);
                Vector3 handPos = _handRig.ActiveHandStageLocalPos;
                float dSq = (handPos - dropStagePos).sqrMagnitude;
                if (dSq < 1.35f * 1.35f)
                {
                    Vector3 swipe = _handRig.LastSwipeDirStage;
                    if (swipe.sqrMagnitude < 0.04f) swipe = (dropStagePos - handPos).normalized;
                    ApplyBrushImpulse(swipe, 125f);
                    _lastHandBrushTime = t;
                }
            }

            // 4. Second-order damped pendulum integration (pitch around X, roll around Z)
            float omega = naturalFreqHz * Mathf.PI * 2f;
            float k = omega * omega;
            float c = 2f * dampingRatio * omega;

            float torqueRoll = (-stageAccel.x * inertiaGain) - (gustX * windGain);
            float torquePitch = (stageAccel.z * inertiaGain) + (gustZ * windGain);

            float accRoll = -k * _rollDeg - c * _rollVel + torqueRoll * 12f;
            float accPitch = -k * _pitchDeg - c * _pitchVel + torquePitch * 12f;

            _rollVel += accRoll * dt;
            _pitchVel += accPitch * dt;
            _rollDeg = Mathf.Clamp(_rollDeg + _rollVel * dt, -maxTiltDeg, maxTiltDeg);
            _pitchDeg = Mathf.Clamp(_pitchDeg + _pitchVel * dt, -maxTiltDeg, maxTiltDeg);

            transform.localRotation = Quaternion.AngleAxis(_rollDeg, _localRollAxis) * Quaternion.AngleAxis(_pitchDeg, _localPitchAxis) * _restLocalRot;
        }
    }
}
