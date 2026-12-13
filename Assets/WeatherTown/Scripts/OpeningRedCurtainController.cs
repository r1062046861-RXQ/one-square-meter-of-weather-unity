using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WeatherTown
{
    /// <summary>
    /// Procedural pleated crimson-red velvet grand curtain with antique gold hem trim
    /// tucked cleanly inside the V40 proscenium arch (z = -2.02 in StageRoot space).
    /// Parts smoothly to the left & right wings with cloth fold compression and tie-back swag,
    /// plus a dedicated warm front grazing spotlight that fades out completely once open.
    /// </summary>
    public class OpeningRedCurtainController : MonoBehaviour
    {
        private const int Cols = 44;
        private const int Rows = 20;
        private const float BaseZ = -1.32f;
        private const float BottomY = -0.10f;
        private const float HemTopY = 0.46f;
        private const float TopY = 14.55f;
        private const float OuterX = 15.65f;
        private const float ClosedInnerOverlap = -0.18f;
        private const float OpenInnerX = 14.20f;

        private Transform _stageRoot;
        private GameObject _curtainRoot;
        private Mesh _leftMesh;
        private Mesh _rightMesh;
        private Vector3[] _leftVerts;
        private Vector3[] _rightVerts;
        private Material _velvetMat;
        private Material _goldTrimMat;

        private Light _washSpotLight;

        private float _open01 = 1f;
        private float _openVel;
        private float _startOpen01 = 1f;
        private float _targetOpen01 = 1f;
        private float _animElapsed;
        private float _animDuration;
        private bool _animating;
        private Action _onAnimComplete;
        private float _clothTime;
        private bool _initialized;

        // Interactive cloth-dynamics hand grab state (Item 8)
        private bool _grabActive;
        private float _grabSide; // -1 = left panel, +1 = right panel
        private float _grabU = 0.85f;
        private float _grabV = 0.45f;
        private Vector3 _grabPullStage;
        private Vector3 _grabPullSmooth;
        private float _waveAmp;
        private float _wavePhase;
        private float _waveOriginV = 0.45f;
        // #2 Heavy handwheel winch cloth inertia (bottom velvet hem trails behind top rail pull & ripples organically!)
        private float _crankHemLagX;
        private float _crankHemLagVel;
        private float _crankTension01;

        public float Open01 => _open01;
        public bool IsAnimating => _animating;
        public bool IsHandGrabbingCurtain => _grabActive;

        public Vector3 GetCurtainCenterStagePos() => new Vector3(0f, 5.8f, -2.55f);

        public bool ApplyPhysicalClothBrush(Vector3 handStagePos, Vector3 handVelStage)
        {
            if (!_initialized || _open01 >= 0.85f) return false;
            if (Mathf.Abs(handStagePos.z - BaseZ) > 1.85f) return false;
            if (handStagePos.y < BottomY - 0.3f || handStagePos.y > TopY + 0.3f) return false;
            float innerEdge = Mathf.Lerp(ClosedInnerOverlap, OpenInnerX, _open01);
            if (Mathf.Abs(handStagePos.x) < innerEdge - 0.4f || Mathf.Abs(handStagePos.x) > OuterX + 0.4f) return false;

            float spd = handVelStage.magnitude;
            if (spd < 0.35f) return false;
            _waveAmp = Mathf.Clamp(_waveAmp + spd * 0.08f, 0.14f, 0.95f);
            _waveOriginV = Mathf.Clamp01(Mathf.InverseLerp(BottomY, TopY, handStagePos.y));
            return true;
        }

        public bool TryGrabCurtain(Vector3 handStagePos)
        {
            if (!_initialized || _open01 >= 0.85f) return false;
            // Must be reasonably near the curtain plane Z and within stage height
            if (Mathf.Abs(handStagePos.z - BaseZ) > 4.5f) return false;
            if (handStagePos.y < -0.5f || handStagePos.y > TopY + 1.0f) return false;

            _grabActive = true;
            _animating = false;
            _grabSide = handStagePos.x < 0f ? -1f : 1f;
            float innerEdge = Mathf.Lerp(ClosedInnerOverlap, OpenInnerX, _open01);
            float xAbs = Mathf.Abs(handStagePos.x);
            _grabU = Mathf.Clamp01(Mathf.InverseLerp(OuterX, innerEdge, xAbs));
            _grabV = Mathf.Clamp01(Mathf.InverseLerp(BottomY, TopY, handStagePos.y));
            _grabPullStage = Vector3.zero;
            _waveAmp = Mathf.Max(_waveAmp, 0.22f);
            _waveOriginV = _grabV;
            return true;
        }

        public void UpdateCurtainGrab(Vector3 handStagePos, Vector3 handVelStage, float dt)
        {
            if (!_grabActive) return;
            float innerEdge = Mathf.Lerp(ClosedInnerOverlap, OpenInnerX, _open01);
            float anchorX = _grabSide * Mathf.Lerp(OuterX, innerEdge, _grabU);
            float anchorY = Mathf.Lerp(BottomY, TopY, _grabV);
            Vector3 anchor = new Vector3(anchorX, anchorY, BaseZ);

            // Outward pull along the panel's opening direction drives _open01 smoothly with rail friction
            float outwardDrag = (handStagePos.x - anchorX) * _grabSide;
            if (outwardDrag > 0.05f)
            {
                float openDelta = (outwardDrag / Mathf.Max(3.5f, OpenInnerX - ClosedInnerOverlap)) * Mathf.Clamp01(dt * 5.5f);
                _open01 = Mathf.Clamp01(_open01 + openDelta);
                _openVel = Mathf.Lerp(_openVel, openDelta / Mathf.Max(0.005f, dt), 0.35f);
            }
            else if (outwardDrag < -0.15f && _open01 > 0.02f)
            {
                float closeDelta = (outwardDrag / Mathf.Max(4.5f, OpenInnerX - ClosedInnerOverlap)) * Mathf.Clamp01(dt * 3.0f);
                _open01 = Mathf.Clamp01(_open01 + closeDelta);
            }

            Vector3 delta = handStagePos - anchor;
            _grabPullStage = new Vector3(
                Mathf.Clamp(delta.x, -2.4f, 2.4f),
                Mathf.Clamp(delta.y, -1.6f, 1.4f),
                Mathf.Clamp(delta.z, -2.6f, 1.8f));
            _waveAmp = Mathf.Clamp(_waveAmp + handVelStage.magnitude * dt * 0.25f, 0.15f, 0.85f);
            _waveOriginV = _grabV;
        }

        public bool ReleaseCurtainGrab(Vector3 releaseVelStage)
        {
            if (!_grabActive) return false;
            _grabActive = false;
            float outwardSpeed = releaseVelStage.x * _grabSide;
            _openVel = Mathf.Clamp(_openVel + outwardSpeed * 0.08f, -0.4f, 1.4f);
            _waveAmp = Mathf.Clamp(_waveAmp + Mathf.Abs(outwardSpeed) * 0.08f + 0.28f, 0.25f, 1.0f);

            // If dragged past 35% or flicked briskly outward, complete the theatrical sweep open with cloth momentum!
            bool shouldFinishOpen = _open01 >= 0.35f || outwardSpeed > 1.8f;
            if (shouldFinishOpen)
            {
                float remDur = Mathf.Lerp(2.8f, 0.9f, _open01);
                AnimateToOpen(1.0f, remDur);
            }
            return shouldFinishOpen;
        }

        public void Initialize(Transform stageRoot)
        {
            if (_initialized || stageRoot == null) return;
            _stageRoot = stageRoot;
            _initialized = true;

            Transform existing = _stageRoot.Find("Stage_OpeningRedCurtain");
            if (existing != null) Destroy(existing.gameObject);

            _curtainRoot = new GameObject("Stage_OpeningRedCurtain");
            _curtainRoot.transform.SetParent(_stageRoot, false);
            _curtainRoot.transform.localPosition = Vector3.zero;
            _curtainRoot.transform.localRotation = Quaternion.identity;
            _curtainRoot.transform.localScale = Vector3.one;

            Shader velvetShader = Shader.Find("WeatherTown/URP/DoubleSidedVelvet");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _velvetMat = new Material(velvetShader != null ? velvetShader : urpLit) { name = "Runtime_OpeningRedVelvet" };
            if (_velvetMat.HasProperty("_BaseColor")) _velvetMat.SetColor("_BaseColor", new Color(0.46f, 0.048f, 0.056f, 1.0f));
            if (_velvetMat.HasProperty("_Color")) _velvetMat.SetColor("_Color", new Color(0.46f, 0.048f, 0.056f, 1.0f));
            if (_velvetMat.HasProperty("_Smoothness")) _velvetMat.SetFloat("_Smoothness", 0.12f);
            if (_velvetMat.HasProperty("_VelvetSheen")) _velvetMat.SetFloat("_VelvetSheen", 0.32f);
            if (_velvetMat.HasProperty("_WrapDiffuse")) _velvetMat.SetFloat("_WrapDiffuse", 0.22f);
            if (_velvetMat.HasProperty("_Metallic")) _velvetMat.SetFloat("_Metallic", 0.0f);
            if (_velvetMat.HasProperty("_Cull")) _velvetMat.SetFloat("_Cull", 0.0f);

            _goldTrimMat = new Material(urpLit) { name = "Runtime_OpeningGoldHem" };
            if (_goldTrimMat.HasProperty("_BaseColor")) _goldTrimMat.SetColor("_BaseColor", new Color(0.82f, 0.62f, 0.24f, 1.0f));
            if (_goldTrimMat.HasProperty("_Color")) _goldTrimMat.SetColor("_Color", new Color(0.82f, 0.62f, 0.24f, 1.0f));
            if (_goldTrimMat.HasProperty("_Metallic")) _goldTrimMat.SetFloat("_Metallic", 0.68f);
            if (_goldTrimMat.HasProperty("_Smoothness")) _goldTrimMat.SetFloat("_Smoothness", 0.46f);
            if (_goldTrimMat.HasProperty("_Cull")) _goldTrimMat.SetFloat("_Cull", 0.0f);

            _leftMesh = CreatePanelObject("RedCurtain_Left", -1f, out _leftVerts);
            _rightMesh = CreatePanelObject("RedCurtain_Right", +1f, out _rightVerts);

            // Dedicated warm grazing spotlight illuminating the closed crimson velvet folds (fades to 0 when open!)
            var lightGo = new GameObject("Spot_OpeningRedCurtainWash");
            lightGo.transform.SetParent(_curtainRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 10.6f, -18.5f);
            lightGo.transform.localRotation = Quaternion.LookRotation((new Vector3(0f, 6.0f, BaseZ) - lightGo.transform.localPosition).normalized, Vector3.up);
            _washSpotLight = lightGo.AddComponent<Light>();
            _washSpotLight.type = LightType.Spot;
            _washSpotLight.color = new Color(1.0f, 0.88f, 0.72f, 1f);
            _washSpotLight.spotAngle = 92f;
            _washSpotLight.innerSpotAngle = 44f;
            _washSpotLight.shadows = LightShadows.None;
            _washSpotLight.useColorTemperature = false;

            SetOpenImmediate(1.0f);
        }

        private Mesh CreatePanelObject(string panelName, float side, out Vector3[] verts)
        {
            var go = new GameObject(panelName);
            go.transform.SetParent(_curtainRoot.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { _velvetMat, _goldTrimMat };
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

            int vCount = (Cols + 1) * (Rows + 1);
            verts = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            for (int r = 0; r <= Rows; r++)
            {
                float v = (float)r / Rows;
                for (int c = 0; c <= Cols; c++)
                {
                    float u = (float)c / Cols;
                    uvs[r * (Cols + 1) + c] = new Vector2(u * 3f, v * 2f);
                }
            }

            // Row 0..1 = gold hem trim (submesh 1); rows 2..Rows-1 = crimson velvet body (submesh 0)
            int bodyRows = Rows - 2;
            var bodyTris = new int[Cols * bodyRows * 6];
            var hemTris = new int[Cols * 2 * 6];
            int bi = 0;
            int hi = 0;
            int stride = Cols + 1;

            for (int r = 0; r < Rows; r++)
            {
                bool isHem = r < 2;
                for (int c = 0; c < Cols; c++)
                {
                    int a = r * stride + c;
                    int b = a + 1;
                    int d = a + stride;
                    int e = d + 1;

                    bool flipWinding = side > 0f;
                    if (isHem)
                    {
                        if (!flipWinding)
                        {
                            hemTris[hi++] = a; hemTris[hi++] = d; hemTris[hi++] = b;
                            hemTris[hi++] = b; hemTris[hi++] = d; hemTris[hi++] = e;
                        }
                        else
                        {
                            hemTris[hi++] = a; hemTris[hi++] = b; hemTris[hi++] = d;
                            hemTris[hi++] = b; hemTris[hi++] = e; hemTris[hi++] = d;
                        }
                    }
                    else
                    {
                        if (!flipWinding)
                        {
                            bodyTris[bi++] = a; bodyTris[bi++] = d; bodyTris[bi++] = b;
                            bodyTris[bi++] = b; bodyTris[bi++] = d; bodyTris[bi++] = e;
                        }
                        else
                        {
                            bodyTris[bi++] = a; bodyTris[bi++] = b; bodyTris[bi++] = d;
                            bodyTris[bi++] = b; bodyTris[bi++] = e; bodyTris[bi++] = d;
                        }
                    }
                }
            }

            var mesh = new Mesh { name = panelName + "_Mesh" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(bodyTris, 0);
            mesh.SetTriangles(hemTris, 1);
            mf.sharedMesh = mesh;
            return mesh;
        }

        public void SetOpenImmediate(float open01)
        {
            _open01 = Mathf.Clamp01(open01);
            _startOpen01 = _open01;
            _targetOpen01 = _open01;
            _animating = false;
            _onAnimComplete = null;
            RebuildBothPanels();
            UpdateCurtainWashLight();
        }

        /// <summary>
        /// #2 Heavy tactile handwheel winch cloth dynamics:
        /// Parts the heavy crimson velvet inch-by-inch while imparting visible hem lag, upward draw tension, and traveling cloth waves!
        /// </summary>
        public void ApplyCrankWindDelta(float deltaOpen01, float crankIntensity01)
        {
            if (!_initialized) return;
            _animating = false;
            float prev = _open01;
            _open01 = Mathf.Clamp01(_open01 + deltaOpen01);
            float actual = _open01 - prev;
            if (Mathf.Abs(actual) > 1e-5f)
            {
                // Lower heavy velvet hem lags inward behind the top rail, creating dramatic diagonal winch-pull drape!
                _crankHemLagX = Mathf.Clamp(_crankHemLagX + actual * 18.0f, -1.6f, 2.35f);
                _crankTension01 = Mathf.Clamp01(_crankTension01 + Mathf.Clamp01(crankIntensity01) * 0.45f + Mathf.Abs(actual) * 5.0f);
                _waveAmp = Mathf.Clamp(_waveAmp + Mathf.Abs(actual) * 6.5f + 0.14f, 0.22f, 1.05f);
                _waveOriginV = 0.78f; // Ripples propagate downward from top brass winch rings!
                RebuildBothPanels();
                UpdateCurtainWashLight();
            }
        }

        public void ApplyCrankReleaseSag()
        {
            if (!_initialized || _open01 <= 0.02f || _open01 >= 0.90f) return;
            // Subtle heavy-velvet settle recoil when player pauses mid-crank
            _openVel = -0.045f;
            _waveAmp = Mathf.Clamp(_waveAmp + 0.26f, 0.26f, 0.92f);
            _waveOriginV = 0.55f;
        }

        public void AnimateToOpen(float targetOpen01, float durationSec = 4.8f, Action onComplete = null)
        {
            _startOpen01 = _open01;
            _targetOpen01 = Mathf.Clamp01(targetOpen01);
            _animDuration = Mathf.Max(0.2f, durationSec);
            _animElapsed = 0f;
            _animating = true;
            _onAnimComplete = onComplete;
        }

        private void Update()
        {
            if (!_initialized) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            _clothTime += dt;
            _wavePhase += dt * 7.5f;
            _waveAmp = Mathf.MoveTowards(_waveAmp, 0f, dt * 0.36f);
            _crankTension01 = Mathf.MoveTowards(_crankTension01, 0f, dt * 1.4f);
            // Underdamped spring on heavy bottom velvet hem lag -> realistic swaying settle after each crank click!
            float lagAcc = -28f * _crankHemLagX - 4.8f * _crankHemLagVel;
            _crankHemLagVel += lagAcc * dt;
            _crankHemLagX += _crankHemLagVel * dt;
            if (Mathf.Abs(_crankHemLagX) < 0.002f && Mathf.Abs(_crankHemLagVel) < 0.005f) { _crankHemLagX = 0f; _crankHemLagVel = 0f; }
            _grabPullSmooth = Vector3.Lerp(_grabPullSmooth, _grabActive ? _grabPullStage : Vector3.zero, Mathf.Clamp01(dt * (_grabActive ? 14f : 7.5f)));

            if (!_animating && !_grabActive && Mathf.Abs(_openVel) > 0.002f)
            {
                _open01 = Mathf.Clamp01(_open01 + _openVel * dt);
                _openVel *= Mathf.Exp(-3.6f * dt);
            }

            if (_animating)
            {
                _animElapsed += dt;
                float rawT = Mathf.Clamp01(_animElapsed / _animDuration);
                // Smooth theatrical cubic ease-in-out
                float eased = rawT < 0.5f
                    ? 4f * rawT * rawT * rawT
                    : 1f - Mathf.Pow(-2f * rawT + 2f, 3f) * 0.5f;
                _open01 = Mathf.Lerp(_startOpen01, _targetOpen01, eased);
                RebuildBothPanels();
                UpdateCurtainWashLight();

                if (rawT >= 1f)
                {
                    _open01 = _targetOpen01;
                    _animating = false;
                    RebuildBothPanels();
                    UpdateCurtainWashLight();
                    var cb = _onAnimComplete;
                    _onAnimComplete = null;
                    cb?.Invoke();
                }
            }
            else if (_open01 < 0.96f || _grabActive || _waveAmp > 0.01f || _grabPullSmooth.sqrMagnitude > 0.0004f)
            {
                // Living cloth breath, active hand pinch deformation, and decaying wave ripples
                RebuildBothPanels();
                UpdateCurtainWashLight();
            }
        }

        private void RebuildBothPanels()
        {
            RebuildPanel(_leftMesh, _leftVerts, -1f);
            RebuildPanel(_rightMesh, _rightVerts, +1f);
        }

        private void RebuildPanel(Mesh mesh, Vector3[] verts, float side)
        {
            if (mesh == null || verts == null) return;
            float innerEdge = Mathf.Lerp(ClosedInnerOverlap, OpenInnerX, _open01);
            float pleatAmp = Mathf.Lerp(0.28f, 0.34f, _open01);
            float swayAmp = _animating ? 0.08f : 0.02f;
            int stride = Cols + 1;

            for (int r = 0; r <= Rows; r++)
            {
                float v = (float)r / Rows;
                float y = r <= 2
                    ? Mathf.Lerp(BottomY, HemTopY, r / 2f)
                    : Mathf.Lerp(HemTopY, TopY, (r - 2f) / (Rows - 2f));

                // Classic opera tie-back swag curve: pulls middle slightly wider toward the wing as it opens
                float swagBell = Mathf.Sin(v * Mathf.PI);
                float swagPull = 1.45f * swagBell * Mathf.Pow(_open01, 0.85f) * (1f - 0.35f * v);
                float rowInner = Mathf.Min(OuterX - 0.65f, innerEdge + swagPull);
                float bottomSway = (1f - v) * swayAmp * Mathf.Sin(_clothTime * 2.1f + side * 0.7f);

                for (int c = 0; c <= Cols; c++)
                {
                    float u = (float)c / Cols; // 0 = outer wing, 1 = inner center edge
                    // Non-linear pleat bunching toward the inner pull edge when opening
                    float bunchU = Mathf.Lerp(u, Mathf.Pow(u, 0.82f), _open01 * 0.6f);
                    float xMag = Mathf.Lerp(OuterX, rowInner, bunchU);
                    // Heavy bottom velvet hem inertia lag while winding the brass winch handwheel!
                    float hemWeight = (1f - v) * (1f - v) * Mathf.Lerp(0.25f, 1.0f, u);
                    xMag = Mathf.Clamp(xMag - _crankHemLagX * hemWeight, ClosedInnerOverlap, OuterX);
                    float x = side * xMag;

                    float foldPhase = u * Mathf.PI * 20f; // 10 deep vertical velvet pleats
                    float microFold = 0.055f * Mathf.Sin(u * Mathf.PI * 44f + v * 1.4f);
                    float topPin = Mathf.Lerp(1.0f, 0.55f, v * v);
                    float z = BaseZ + (pleatAmp * Mathf.Sin(foldPhase) + microFold) * topPin + bottomSway * Mathf.Sin(u * Mathf.PI);

                    // Interactive cloth-dynamics pinch-pull & traveling ripple wave on the grabbed panel
                    float dy = _crankTension01 * 0.26f * (1f - v) * Mathf.Pow(u, 1.2f);
                    if (_grabSide * side > 0f && _grabPullSmooth.sqrMagnitude > 0.0001f)
                    {
                        float du = (u - _grabU) / 0.28f;
                        float dv = (v - _grabV) / 0.36f;
                        float topRailLock = 1f - Mathf.Pow(v, 3.0f); // Top curtain rings stay on the brass rail
                        float gauss = Mathf.Exp(-(du * du + dv * dv)) * topRailLock;
                        x += _grabPullSmooth.x * gauss;
                        dy += _grabPullSmooth.y * gauss * 0.65f - (1f - v) * 0.14f * gauss * _grabPullSmooth.magnitude;
                        z += _grabPullSmooth.z * gauss;
                    }
                    if (_waveAmp > 0.005f)
                    {
                        float distV = Mathf.Abs(v - _waveOriginV);
                        float ripple = Mathf.Sin(_wavePhase - distV * 9.5f - u * 4.0f) * _waveAmp * 0.38f * (1f - v * 0.75f);
                        z += ripple;
                    }

                    verts[r * stride + c] = new Vector3(x, y + dy, z);
                }
            }

            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void UpdateCurtainWashLight()
        {
            if (_washSpotLight == null || _stageRoot == null) return;
            float closeWeight = Mathf.Pow(Mathf.Clamp01(1f - _open01), 1.35f);
            bool active = closeWeight > 0.015f;
            _washSpotLight.enabled = active;
            if (!active) return;

            float s = Mathf.Max(0.02f, _stageRoot.lossyScale.x);
            float scaleRatio = s / 0.085f;
            _washSpotLight.range = 42f * s;
            // Calibrated for URP DioramaTable (0.085x) so closed crimson velvet pleats read lush & rich on both halves
            _washSpotLight.intensity = 10.5f * scaleRatio * scaleRatio * closeWeight;
        }

        private void OnDestroy()
        {
            if (_velvetMat != null) Destroy(_velvetMat);
            if (_goldTrimMat != null) Destroy(_goldTrimMat);
            if (_leftMesh != null) Destroy(_leftMesh);
            if (_rightMesh != null) Destroy(_rightMesh);
            if (_curtainRoot != null) Destroy(_curtainRoot);
        }
    }
}
