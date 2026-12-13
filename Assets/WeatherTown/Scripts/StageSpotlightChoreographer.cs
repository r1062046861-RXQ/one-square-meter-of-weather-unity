using UnityEngine;

namespace WeatherTown
{
    public enum SpotlightChoreoMode
    {
        RestSandbox = 0,
        CurtainClosed = 1,
        DualWingFollow = 2,
        A01AndMoon = 3,
        CraftDualFocus = 4,
        TrackTargetSingle = 5,
        DualChoiceSplit = 6,
        ImbalanceWhip = 7,
        OneSqmConverge = 8,
        BridgeWalkFollow = 9,
        SplitFarewell = 10,
        FinaleCraneFan = 11
    }

    /// <summary>
    /// Dynamically choreographs the 4 overhead volumetric spotlight beams (VolSpotBeam_0..3)
    /// and 3 real HDRP stage pool spotlights (Spot_Pool_A01Workshop, Spot_Pool_PlazaCenter, Spot_Pool_BR1Bridge)
    /// to physically swivel, sweep, converge, and follow characters/props to drive theatrical narrative.
    /// Restores exact original resting rotations immediately on RestoreRestImmediate() for zero sandbox regression.
    /// </summary>
    public class StageSpotlightChoreographer : MonoBehaviour
    {
        private Transform _stageRoot;
        private readonly Transform[] _beams = new Transform[4];
        private readonly Quaternion[] _origBeamRots = new Quaternion[4];
        private readonly Transform[] _spots = new Transform[3]; // 0=A01, 1=Plaza, 2=Bridge
        private readonly Quaternion[] _origSpotRots = new Quaternion[3];

        private SpotlightChoreoMode _mode = SpotlightChoreoMode.RestSandbox;
        private Vector3 _focusA = new Vector3(-2f, 1.0f, -7.2f);
        private Vector3 _focusB = new Vector3( 2f, 1.0f, -7.2f);
        private float _trackSpeed = 3.2f;
        private float _choreoTime;
        private bool _initialized;

        public SpotlightChoreoMode CurrentMode => _mode;

        public void Initialize(Transform stageRoot)
        {
            if (_initialized || stageRoot == null) return;
            _stageRoot = stageRoot;
            _initialized = true;

            Transform volRoot = _stageRoot.Find("Stage_VolumetricSpotBeams");
            if (volRoot != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    Transform bt = volRoot.Find($"VolSpotBeam_{i}");
                    if (bt != null)
                    {
                        _beams[i] = bt;
                        _origBeamRots[i] = bt.localRotation;
                    }
                }
            }

            foreach (var l in _stageRoot.GetComponentsInChildren<Light>(true))
            {
                if (l == null) continue;
                int idx = l.name == "Spot_Pool_A01Workshop" ? 0
                        : (l.name == "Spot_Pool_PlazaCenter" ? 1
                        : (l.name == "Spot_Pool_BR1Bridge" ? 2 : -1));
                if (idx >= 0 && _spots[idx] == null)
                {
                    _spots[idx] = l.transform;
                    _origSpotRots[idx] = l.transform.localRotation;
                }
            }
        }

        public void SetChoreography(SpotlightChoreoMode mode, Vector3 focusA, Vector3 focusB, float trackSpeed = 3.2f)
        {
            _mode = mode;
            _focusA = focusA;
            _focusB = focusB;
            _trackSpeed = Mathf.Max(0.5f, trackSpeed);
        }

        public void RestoreRestImmediate()
        {
            _mode = SpotlightChoreoMode.RestSandbox;
            if (!_initialized) return;
            for (int i = 0; i < 4; i++)
            {
                if (_beams[i] != null) _beams[i].localRotation = _origBeamRots[i];
            }
            for (int i = 0; i < 3; i++)
            {
                if (_spots[i] != null) _spots[i].localRotation = _origSpotRots[i];
            }
        }

        public float GetMaxBeamDeviationDeg()
        {
            if (!_initialized) return 0f;
            float maxDeg = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (_beams[i] != null)
                {
                    maxDeg = Mathf.Max(maxDeg, Quaternion.Angle(_origBeamRots[i], _beams[i].localRotation));
                }
            }
            return maxDeg;
        }

        private readonly Vector3[] _beamTargets = new Vector3[4];
        private readonly Vector3[] _spotTargets = new Vector3[3];

        private void LateUpdate()
        {
            if (!_initialized || _stageRoot == null) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            _choreoTime += dt;
            float lerpK = Mathf.Clamp01(dt * _trackSpeed);

            if (_mode == SpotlightChoreoMode.RestSandbox)
            {
                for (int i = 0; i < 4; i++)
                    if (_beams[i] != null) _beams[i].localRotation = Quaternion.Slerp(_beams[i].localRotation, _origBeamRots[i], lerpK);
                for (int i = 0; i < 3; i++)
                    if (_spots[i] != null) _spots[i].localRotation = Quaternion.Slerp(_spots[i].localRotation, _origSpotRots[i], lerpK);
                return;
            }

            Vector3[] beamTargets = _beamTargets;
            Vector3[] spotTargets = _spotTargets;
            float t = _choreoTime;

            switch (_mode)
            {
                case SpotlightChoreoMode.CurtainClosed:
                    beamTargets[0] = new Vector3(-3.2f, 5.2f, -1.3f);
                    beamTargets[1] = new Vector3(-0.8f, 5.8f, -1.3f);
                    beamTargets[2] = new Vector3( 0.8f, 5.8f, -1.3f);
                    beamTargets[3] = new Vector3( 3.2f, 5.2f, -1.3f);
                    spotTargets[0] = new Vector3(-3.0f, 3.0f, -1.5f);
                    spotTargets[1] = new Vector3( 0.0f, 3.5f, -1.5f);
                    spotTargets[2] = new Vector3( 3.0f, 3.0f, -1.5f);
                    break;

                case SpotlightChoreoMode.DualWingFollow:
                    beamTargets[0] = _focusA;
                    beamTargets[1] = Vector3.Lerp(_focusA, new Vector3(-1.5f, 0.8f, -7.0f), 0.22f);
                    beamTargets[2] = Vector3.Lerp(_focusB, new Vector3( 1.5f, 0.8f, -7.0f), 0.22f);
                    beamTargets[3] = _focusB;
                    spotTargets[0] = _focusA;
                    spotTargets[1] = new Vector3(0.0f, 0.5f, -7.2f);
                    spotTargets[2] = _focusB;
                    break;

                case SpotlightChoreoMode.A01AndMoon:
                    beamTargets[0] = new Vector3(-6.6f, 1.2f, -6.2f);
                    beamTargets[1] = new Vector3(-5.8f, 1.4f, -6.5f);
                    beamTargets[2] = new Vector3(-1.8f, 8.6f, -0.2f); // Moon highlight
                    beamTargets[3] = new Vector3( 1.8f + Mathf.Sin(t * 0.6f) * 1.4f, 0.6f, -6.8f);
                    spotTargets[0] = new Vector3(-6.6f, 1.0f, -6.2f);
                    spotTargets[1] = new Vector3(-1.2f, 1.0f, -6.5f);
                    spotTargets[2] = new Vector3( 2.0f, 1.0f, -6.5f);
                    break;

                case SpotlightChoreoMode.CraftDualFocus:
                    // focusA = flying token (or B01), focusB = C01
                    beamTargets[0] = new Vector3(-6.6f, 1.2f, -6.2f); // A01
                    beamTargets[1] = _focusA;
                    beamTargets[2] = _focusB;
                    beamTargets[3] = new Vector3( 6.4f, 3.2f, -6.0f); // C01
                    spotTargets[0] = new Vector3(-6.6f, 1.2f, -6.2f);
                    spotTargets[1] = _focusA;
                    spotTargets[2] = _focusB;
                    break;

                case SpotlightChoreoMode.TrackTargetSingle:
                    beamTargets[0] = Vector3.Lerp(new Vector3(-6.4f, 1.2f, -6.2f), _focusA, 0.55f);
                    beamTargets[1] = _focusA;
                    beamTargets[2] = _focusA;
                    beamTargets[3] = Vector3.Lerp(new Vector3( 4.5f, 1.5f, -4.5f), _focusA, 0.45f);
                    spotTargets[0] = new Vector3(-6.0f, 1.2f, -6.4f);
                    spotTargets[1] = _focusA;
                    spotTargets[2] = Vector3.Lerp(new Vector3(2.5f, 1.0f, -5.0f), _focusA, 0.5f);
                    break;

                case SpotlightChoreoMode.DualChoiceSplit:
                    beamTargets[0] = _focusA; // Paper Plane
                    beamTargets[1] = _focusA;
                    beamTargets[2] = _focusB; // Festoon Plaza
                    beamTargets[3] = new Vector3(0.95f, 0.8f, -7.9f); // Xiaoxia waiting
                    spotTargets[0] = new Vector3(-5.2f, 1.2f, -7.5f);
                    spotTargets[1] = _focusB;
                    spotTargets[2] = new Vector3(0.95f, 0.8f, -7.9f);
                    break;

                case SpotlightChoreoMode.ImbalanceWhip:
                {
                    float w0 = Mathf.Sin(t * 4.4f);
                    float w1 = Mathf.Cos(t * 3.7f);
                    Vector3 sunP = new Vector3(0.6f, 6.8f, -3.5f);
                    Vector3 clkP = new Vector3(0.0f, 6.4f,  9.2f);
                    beamTargets[0] = Vector3.Lerp(sunP, clkP, 0.5f + 0.5f * w0) + new Vector3(-2.5f * w1, 0f, 0f);
                    beamTargets[1] = Vector3.Lerp(clkP, sunP, 0.5f + 0.5f * w1);
                    beamTargets[2] = Vector3.Lerp(sunP, clkP, 0.5f - 0.5f * w0);
                    beamTargets[3] = Vector3.Lerp(clkP, sunP, 0.5f - 0.5f * w1) + new Vector3( 2.5f * w0, 0f, 0f);
                    spotTargets[0] = new Vector3(-4.6f, 0.8f, -8.0f);
                    spotTargets[1] = sunP;
                    spotTargets[2] = clkP;
                    break;
                }

                case SpotlightChoreoMode.OneSqmConverge:
                {
                    Vector3 sway = new Vector3(Mathf.Sin(t * 0.9f) * 0.45f, 0f, Mathf.Cos(t * 0.7f) * 0.35f);
                    Vector3 halo = _focusA + sway;
                    beamTargets[0] = halo + new Vector3(-0.6f, 0f, 0f);
                    beamTargets[1] = halo;
                    beamTargets[2] = halo;
                    beamTargets[3] = halo + new Vector3( 0.6f, 0f, 0f);
                    spotTargets[0] = halo;
                    spotTargets[1] = halo;
                    spotTargets[2] = halo;
                    break;
                }

                case SpotlightChoreoMode.BridgeWalkFollow:
                {
                    Vector3 mid = (_focusA + _focusB) * 0.5f;
                    beamTargets[0] = Vector3.Lerp(new Vector3(-1.5f, 1.0f, -5.0f), _focusA, 0.75f);
                    beamTargets[1] = _focusA;
                    beamTargets[2] = _focusB;
                    beamTargets[3] = new Vector3(5.2f, 2.9f, 2.2f); // BR1 Bridge ahead
                    spotTargets[0] = _focusA;
                    spotTargets[1] = mid;
                    spotTargets[2] = new Vector3(5.2f, 2.9f, 2.2f);
                    break;
                }

                case SpotlightChoreoMode.SplitFarewell:
                    // focusA = Xiaoman on BR1 Bridge, focusB = Xiaoxia on S5 Farewell Terrace
                    beamTargets[0] = _focusB;
                    beamTargets[1] = Vector3.Lerp(_focusB, new Vector3(0f, 6.2f, 9.0f), 0.35f);
                    beamTargets[2] = _focusA;
                    beamTargets[3] = _focusA;
                    spotTargets[0] = _focusB;
                    spotTargets[1] = new Vector3(0.0f, 5.0f, 7.5f);
                    spotTargets[2] = _focusA;
                    break;

                case SpotlightChoreoMode.FinaleCraneFan:
                default:
                {
                    float s0 = Mathf.Sin(t * 0.55f);
                    float c0 = Mathf.Cos(t * 0.45f);
                    beamTargets[0] = new Vector3(-5.5f + s0 * 2.2f, 6.5f,  1.5f);
                    beamTargets[1] = new Vector3(-1.5f + c0 * 2.5f, 7.8f,  0.5f);
                    beamTargets[2] = new Vector3( 1.5f - c0 * 2.5f, 7.8f,  0.5f);
                    beamTargets[3] = new Vector3( 5.5f - s0 * 2.2f, 6.5f,  1.5f);
                    spotTargets[0] = new Vector3(-3.8f, 4.2f, 7.6f);
                    spotTargets[1] = new Vector3( 0.0f, 4.0f, 0.0f);
                    spotTargets[2] = new Vector3( 4.85f, 2.85f, 2.45f);
                    break;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                if (_beams[i] == null) continue;
                Vector3 dir = beamTargets[i] - _beams[i].localPosition;
                if (dir.sqrMagnitude < 1e-4f) continue;
                Quaternion targetRot = Quaternion.FromToRotation(Vector3.down, dir.normalized);
                _beams[i].localRotation = Quaternion.Slerp(_beams[i].localRotation, targetRot, lerpK);
            }
            for (int i = 0; i < 3; i++)
            {
                if (_spots[i] == null) continue;
                Vector3 dir = spotTargets[i] - _spots[i].localPosition;
                if (dir.sqrMagnitude < 1e-4f) continue;
                Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                _spots[i].localRotation = Quaternion.Slerp(_spots[i].localRotation, targetRot, lerpK);
            }
        }
    }
}
