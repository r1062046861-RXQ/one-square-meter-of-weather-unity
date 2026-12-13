using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace WeatherTown
{
    public class WeatherPropInteractable : MonoBehaviour
    {
        [Header("Stage & Rig References")]
        public Transform stageRoot;
        public string propId = "";
        public float flyBarLocalY = 14.2f;
        public bool createRopeLine = true;

        [Header("Ellipsoid Hooke Soft Boundary (Sun)")]
        public bool useSoftEllipsoidClamp = false;
        public Vector3 clampMin = new Vector3(-9.0f, 6.5f, -8.0f);
        public Vector3 clampMax = new Vector3(9.0f, 11.5f, 8.0f);

        [Header("Desktop & Proximity Catch")]
        public bool allowDesktopMouseDrag = true;
        public float dragPlaneOffsetY = 0f;
        public bool enableHandHoverCatch = false;
        public float handHoverRadiusWorld = 0.14f;
        public float handHoverDurationRequired = 0.5f;

        public event Action<WeatherPropInteractable> OnGrabStarted;
        public event Action<WeatherPropInteractable> OnGrabEnded;
        public event Action<WeatherPropInteractable> OnHoverCaught;

        private static int _activeMouseDragCount;
        public static bool IsAnyMouseDragging => _activeMouseDragCount > 0;

        public bool IsGrabbed => _xrGrabbed || _mouseDragging;
        public float GrabSpeed { get; private set; }
        public Vector3 StageLocalVelocity { get; private set; }
        public Vector3 StageLocalPosition
        {
            get => StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
            set => StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, value);
        }

        private XRGrabInteractable _grabInteractable;
        private SkyPropGentleSway _sway;
        private PhysicsHangingProp _physicsHanging;
        private LineRenderer _ropeLine;
        private MeshRenderer _meshRenderer;
        private Vector3 _ropeAttachTopLocal = new Vector3(0f, 0.9f, 0f);

        private bool _xrGrabbed;
        private bool _mouseDragging;
        private bool _mouseHovering;
        private Plane _mouseDragPlane;
        private Vector3 _mouseGrabOffset;
        private Vector3 _prevLocalPos;
        private float _hoverTimer;
        private bool _highlightActive;
        private bool _externalHighlightCue;
        private float _highlightPhase;
        private Material[] _runtimeHighlightMats;
        private Color[] _origEmissionColors;
        private Transform _cachedLeftHand;
        private Transform _cachedRightHand;
        private Material _ropeMat;

        private void Awake()
        {
            _grabInteractable = GetComponent<XRGrabInteractable>();
            _sway = GetComponentInChildren<SkyPropGentleSway>();
            _physicsHanging = GetComponent<PhysicsHangingProp>();
            _meshRenderer = GetComponentInChildren<MeshRenderer>();

            if (_meshRenderer != null)
            {
                var mf = _meshRenderer.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    _ropeAttachTopLocal = new Vector3(0f, mf.sharedMesh.bounds.extents.y * 0.85f, 0f);
                }
            }

            if (_physicsHanging != null)
            {
                createRopeLine = false;
                if (_sway != null) _sway.enabled = false;
                var oldRope = transform.Find($"{name}_FlyRope");
                if (oldRope != null) Destroy(oldRope.gameObject);
            }

            CacheHandControllers();
            if (createRopeLine)
            {
                CreateRopeRenderer();
            }
            _prevLocalPos = StageLocalPosition;
        }

        private void CacheHandControllers()
        {
            if (_cachedLeftHand == null)
            {
                var go = GameObject.Find("LeftHand Controller");
                if (go != null) _cachedLeftHand = go.transform;
            }
            if (_cachedRightHand == null)
            {
                var go = GameObject.Find("RightHand Controller");
                if (go != null) _cachedRightHand = go.transform;
            }
        }

        private void Start()
        {
            if (_physicsHanging == null) _physicsHanging = GetComponent<PhysicsHangingProp>();
            if (_physicsHanging != null)
            {
                createRopeLine = false;
                if (_sway != null) _sway.enabled = false;
                if (_ropeLine != null) _ropeLine.enabled = false;
                return;
            }
            if (Application.isPlaying && createRopeLine && _ropeLine == null)
            {
                CreateRopeRenderer();
            }
        }

        private void OnEnable()
        {
            if (_grabInteractable != null)
            {
                _grabInteractable.selectEntered.AddListener(HandleXrSelectEntered);
                _grabInteractable.selectExited.AddListener(HandleXrSelectExited);
            }
        }

        private void SetMouseDragging(bool dragging)
        {
            if (_mouseDragging == dragging) return;
            _mouseDragging = dragging;
            _activeMouseDragCount = Mathf.Max(0, _activeMouseDragCount + (dragging ? 1 : -1));
        }

        private void OnDisable()
        {
            SetMouseDragging(false);
            if (_grabInteractable != null)
            {
                _grabInteractable.selectEntered.RemoveListener(HandleXrSelectEntered);
                _grabInteractable.selectExited.RemoveListener(HandleXrSelectExited);
            }
        }

        private void CreateRopeRenderer()
        {
            var existing = transform.Find($"{name}_FlyRope");
            GameObject ropeObj = existing != null ? existing.gameObject : new GameObject($"{name}_FlyRope");
            if (existing == null) ropeObj.transform.SetParent(transform, false);
            _ropeLine = ropeObj.GetComponent<LineRenderer>();
            if (_ropeLine == null) _ropeLine = ropeObj.AddComponent<LineRenderer>();
            _ropeLine.positionCount = 2;
            _ropeLine.useWorldSpace = true;
            _ropeLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ropeLine.receiveShadows = false;
            _ropeLine.numCapVertices = 2;

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                if (_ropeMat == null)
                {
                    _ropeMat = new Material(unlit);
                    _ropeMat.SetColor("_UnlitColor", new Color(0.56f, 0.45f, 0.32f, 0.90f));
                }
                _ropeLine.sharedMaterial = _ropeMat;
            }
            UpdateRopeVisual();
        }

        public void SetRopeVisible(bool visible)
        {
            if (_ropeLine != null)
            {
                _ropeLine.enabled = visible;
            }
        }

        public void SetInteractive(bool interactive)
        {
            if (_grabInteractable != null)
            {
                _grabInteractable.enabled = interactive;
            }
            var col = GetComponentInChildren<Collider>();
            if (col != null)
            {
                col.enabled = interactive || enableHandHoverCatch;
            }
        }

        public void SetExternalSwayOverride(bool overridden)
        {
            if (_sway != null)
            {
                _sway.externalOverride = overridden;
                if (!overridden)
                {
                    _sway.SyncAnchorFromTransform();
                }
            }
        }

        public void SetHighlightCue(bool active)
        {
            _externalHighlightCue = active;
            ApplyEffectiveHighlight();
        }

        private void ApplyEffectiveHighlight()
        {
            bool active = _externalHighlightCue || (_mouseHovering && !IsGrabbed);
            if (_highlightActive == active) return;
            _highlightActive = active;
            if (_meshRenderer == null) return;

            if (active && _runtimeHighlightMats == null)
            {
                var src = _meshRenderer.sharedMaterials;
                _runtimeHighlightMats = new Material[src.Length];
                _origEmissionColors = new Color[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    if (src[i] != null)
                    {
                        _runtimeHighlightMats[i] = new Material(src[i]);
                        _origEmissionColors[i] = _runtimeHighlightMats[i].HasProperty("_EmissionColor")
                            ? _runtimeHighlightMats[i].GetColor("_EmissionColor")
                            : Color.black;
                    }
                }
                _meshRenderer.sharedMaterials = _runtimeHighlightMats;
            }

            if (!active && _runtimeHighlightMats != null)
            {
                for (int i = 0; i < _runtimeHighlightMats.Length; i++)
                {
                    if (_runtimeHighlightMats[i] != null && _runtimeHighlightMats[i].HasProperty("_EmissionColor"))
                    {
                        _runtimeHighlightMats[i].SetColor("_EmissionColor", _origEmissionColors[i]);
                    }
                }
            }
        }

        private void HandleXrSelectEntered(SelectEnterEventArgs _)
        {
            _xrGrabbed = true;
            SetExternalSwayOverride(true);
            _physicsHanging?.NotifyGrabStarted();
            OnGrabStarted?.Invoke(this);
        }

        private void HandleXrSelectExited(SelectExitEventArgs _)
        {
            _xrGrabbed = false;
            SetExternalSwayOverride(false);
            _physicsHanging?.NotifyGrabEnded(StageLocalVelocity);
            OnGrabEnded?.Invoke(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt > 0f && allowDesktopMouseDrag && (_grabInteractable == null || _grabInteractable.enabled))
            {
                UpdateDesktopMouseDrag();
            }

            if (useSoftEllipsoidClamp && (IsGrabbed || _sway == null || _sway.externalOverride))
            {
                ApplySoftEllipsoidClamp(dt);
            }

            if (enableHandHoverCatch && !IsGrabbed)
            {
                CheckHandHoverCatch(dt);
            }

            Vector3 curLocal = StageLocalPosition;
            if (dt > 1e-4f)
            {
                Vector3 instVel = (curLocal - _prevLocalPos) / dt;
                StageLocalVelocity = Vector3.Lerp(StageLocalVelocity, instVel, Mathf.Clamp01(dt * 14f));
                float instSpeed = instVel.magnitude;
                GrabSpeed = Mathf.Lerp(GrabSpeed, IsGrabbed ? instSpeed : 0f, Mathf.Clamp01(dt * 10f));
            }
            _prevLocalPos = curLocal;

            if (_highlightActive && _runtimeHighlightMats != null)
            {
                _highlightPhase += dt * 3.2f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(_highlightPhase);
                for (int i = 0; i < _runtimeHighlightMats.Length; i++)
                {
                    var m = _runtimeHighlightMats[i];
                    if (m == null) continue;
                    m.EnableKeyword("_EMISSION");
                    Color boost = new Color(1.0f, 0.78f, 0.36f) * (0.28f * pulse);
                    m.SetColor("_EmissionColor", _origEmissionColors[i] + boost);
                }
            }

            UpdateRopeVisual();
        }

        private void UpdateDesktopMouseDrag()
        {
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding)
            {
                if (_mouseDragging)
                {
                    SetMouseDragging(false);
                    SetExternalSwayOverride(false);
                    OnGrabEnded?.Invoke(this);
                }
                if (_mouseHovering)
                {
                    _mouseHovering = false;
                    ApplyEffectiveHighlight();
                }
                return;
            }
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null) return;

            var col = GetComponent<Collider>();
            if (col == null) col = GetComponentInChildren<Collider>();
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());

            if (!_mouseDragging && col != null && col.enabled)
            {
                bool hitSelf = col.Raycast(ray, out RaycastHit _, 80f);
                if (hitSelf != _mouseHovering)
                {
                    _mouseHovering = hitSelf;
                    ApplyEffectiveHighlight();
                }
            }
            else if (_mouseHovering && !_mouseDragging)
            {
                _mouseHovering = false;
                ApplyEffectiveHighlight();
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (col != null && col.enabled && col.Raycast(ray, out RaycastHit hit, 80f))
                {
                    SetMouseDragging(true);
                    _mouseHovering = false;
                    ApplyEffectiveHighlight();
                    Vector3 planeNormal = (Vector3.up * 0.45f - cam.transform.forward * 0.85f).normalized;
                    if (planeNormal.sqrMagnitude < 0.01f) planeNormal = Vector3.up;
                    Vector3 pivotAnchor = transform.position + Vector3.up * dragPlaneOffsetY;
                    _mouseDragPlane = new Plane(planeNormal, pivotAnchor);
                    _mouseGrabOffset = _mouseDragPlane.Raycast(ray, out float initEnter)
                        ? pivotAnchor - ray.GetPoint(initEnter)
                        : Vector3.zero;
                    SetExternalSwayOverride(true);
                    _physicsHanging?.NotifyGrabStarted();
                    OnGrabStarted?.Invoke(this);
                }
            }
            else if (_mouseDragging && mouse.leftButton.isPressed)
            {
                if (_mouseDragPlane.Raycast(ray, out float enter))
                {
                    Vector3 worldPt = ray.GetPoint(enter) + _mouseGrabOffset;
                    float scrollY = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.01f)
                    {
                        Vector3 camFwdFlat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                        if (camFwdFlat.sqrMagnitude > 0.01f)
                        {
                            float step = Mathf.Sign(scrollY) * 0.06f;
                            _mouseDragPlane.Translate(-camFwdFlat * step);
                            worldPt += camFwdFlat * step;
                        }
                    }
                    transform.position = Vector3.Lerp(transform.position, worldPt, Mathf.Clamp01(Time.deltaTime * 18f));
                }
            }
            else if (_mouseDragging && mouse.leftButton.wasReleasedThisFrame)
            {
                SetMouseDragging(false);
                SetExternalSwayOverride(false);
                _physicsHanging?.NotifyGrabEnded(StageLocalVelocity);
                OnGrabEnded?.Invoke(this);
            }
        }

        private void ApplySoftEllipsoidClamp(float dt)
        {
            Vector3 p = StageLocalPosition;
            Vector3 clamped = new Vector3(
                Mathf.Clamp(p.x, clampMin.x, clampMax.x),
                Mathf.Clamp(p.y, clampMin.y, clampMax.y),
                Mathf.Clamp(p.z, clampMin.z, clampMax.z)
            );
            if ((p - clamped).sqrMagnitude > 1e-5f)
            {
                float k = IsGrabbed ? Mathf.Clamp01(dt * 12f) : Mathf.Clamp01(dt * 6f);
                StageLocalPosition = Vector3.Lerp(p, clamped, k);
            }
        }

        private void CheckHandHoverCatch(float dt)
        {
            if (_cachedLeftHand == null || _cachedRightHand == null) CacheHandControllers();
            bool near = false;
            if (_cachedLeftHand != null && Vector3.Distance(_cachedLeftHand.position, transform.position) <= handHoverRadiusWorld)
            {
                near = true;
            }
            if (!near && _cachedRightHand != null && Vector3.Distance(_cachedRightHand.position, transform.position) <= handHoverRadiusWorld)
            {
                near = true;
            }

            if (near)
            {
                _hoverTimer += dt;
                if (_hoverTimer >= handHoverDurationRequired)
                {
                    _hoverTimer = 0f;
                    enableHandHoverCatch = false;
                    OnHoverCaught?.Invoke(this);
                }
            }
            else
            {
                _hoverTimer = Mathf.Max(0f, _hoverTimer - dt * 1.5f);
            }
        }

        private void UpdateRopeVisual()
        {
            if (_ropeLine == null || !_ropeLine.enabled || stageRoot == null) return;

            float scale = stageRoot.lossyScale.y;
            float w = Mathf.Clamp(0.024f * scale, 0.002f, 0.015f);
            _ropeLine.startWidth = w;
            _ropeLine.endWidth = w * 0.85f;

            Vector3 topWorldOffset = stageRoot.TransformVector(_ropeAttachTopLocal);
            Vector3 pBottom = transform.position + topWorldOffset;
            Vector3 bottomInStage = stageRoot.InverseTransformPoint(pBottom);
            Vector3 pTop = stageRoot.TransformPoint(new Vector3(bottomInStage.x, flyBarLocalY, bottomInStage.z));

            _ropeLine.SetPosition(0, pBottom);
            _ropeLine.SetPosition(1, pTop);
        }
    }
}
