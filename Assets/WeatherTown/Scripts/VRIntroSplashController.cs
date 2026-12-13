using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Two-stage VR & PC Launch Onboarding Sequence for 《一平方米的天气 v1.0.1》:
    ///   Stage 1 (Poster):   16:9 handcrafted gouache theatre Entry Poster with interactive CTA button.
    ///   Stage 2 (Controls): 16:9 Quest 3 / PICO Dual Controller Operation Guide (Left Stick, Right Stick, ABXY, Trigger/Grip).
    ///   Stage 3 (Done):     Smooth fade-out directly into the closed-curtain miniature theatre scene.
    /// Zero scene YAML modification required; auto-attached by VRStandaloneController.
    /// </summary>
    public class VRIntroSplashController : MonoBehaviour
    {
        public enum IntroStage
        {
            Poster = 0,
            Controls = 1,
            FadingOut = 2,
            Done = 3
        }

        public static bool IsSplashActive { get; private set; }
        public static bool IsHoveringSplash { get; private set; }

        public IntroStage CurrentStage => _stage;

        private const string PosterResourcePath = "Branding/Intro_Poster_v101";
        private const string ControlsResourcePath = "Branding/Intro_Controls_v101";

        private IntroStage _stage = IntroStage.Done;
        private GameObject _canvasGo;
        private RectTransform _canvasRect;
        private CanvasGroup _canvasGroup;
        private RawImage _posterImg;
        private RawImage _controlsImg;
        private Texture2D _posterTex;
        private Texture2D _controlsTex;

        private GameObject _posterBtnGroup;
        private GameObject _controlsBtnGroup;

        private struct SplashBtn
        {
            public string id;
            public IntroStage page;
            public RectTransform rect;
            public Image bg;
            public Text label;
            public bool isPrimaryGold;
        }

        private SplashBtn[] _buttons;
        private int _hoveredIdx = -1;

        private VRHandGestureRig _handRig;
        private ProceduralAudioSynth _audioSynth;

        private float _stageElapsed;
        private float _fade01;
        private float _pageCrossfade01; // 0 = Poster, 1 = Controls
        private bool _poseAnchored;
        private float _settleElapsed;
        private Vector3 _anchorPos;
        private Quaternion _anchorRot = Quaternion.identity;

        // Edge-triggered VR controller button states (prevents double-skip on held button)
        private bool _prevAnyAdvanceBtn;
        private bool _prevPrimaryBtn;
        private bool _prevSecondaryBtn;
        private float _inputCooldown;

        private void Awake()
        {
            if (ShouldSkipByLaunchArgs())
            {
                _stage = IntroStage.Done;
                IsSplashActive = false;
                IsHoveringSplash = false;
                return;
            }
            _stage = IntroStage.Poster;
            IsSplashActive = true;
            IsHoveringSplash = false;
            _fade01 = 0f;
            _pageCrossfade01 = 0f;
            _stageElapsed = 0f;
        }

        private void Start()
        {
            if (_stage == IntroStage.Done) return;
            EnsureBuilt();
            ApplyStageVisuals(immediate: true);
        }

        private void OnDisable()
        {
            IsSplashActive = false;
            IsHoveringSplash = false;
        }

        private void OnDestroy()
        {
            IsSplashActive = false;
            IsHoveringSplash = false;
            if (_canvasGo != null) Destroy(_canvasGo);
        }

        private static bool ShouldSkipByLaunchArgs()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (!string.IsNullOrEmpty(args[i]) &&
                            (args[i].StartsWith("-verify", StringComparison.OrdinalIgnoreCase) ||
                             args[i].Equals("-skipIntro", StringComparison.OrdinalIgnoreCase)))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public void RequestRecenter()
        {
            _poseAnchored = false;
            _settleElapsed = 0f;
        }

        public void DismissImmediate()
        {
            _stage = IntroStage.Done;
            IsSplashActive = false;
            IsHoveringSplash = false;
            if (_canvasGo != null) _canvasGo.SetActive(false);
        }

        /// <summary>
        /// Editor-only visual verification helper to capture exact rendered Poster & Controller Guide pages.
        /// </summary>
        public GameObject SetupEditorAuditPage(IntroStage stage)
        {
            _stage = stage;
            EnsureBuilt();
            _fade01 = 1f;
            _pageCrossfade01 = stage == IntroStage.Controls ? 1f : 0f;
            ApplyStageVisuals(immediate: true);
            if (_canvasGo != null) _canvasGo.SetActive(true);
            return _canvasGo;
        }

        private void EnsureBuilt()
        {
            if (_canvasGo != null) return;

            _posterTex = Resources.Load<Texture2D>(PosterResourcePath);
            _controlsTex = Resources.Load<Texture2D>(ControlsResourcePath);
            Font font = StorybookUiSkin.GetCjkUiFont(24);
            Material ovMat = StorybookUiSkin.UiOverlayMaterial;
            Material crispMat = StorybookUiSkin.UiCrispOverlayMaterial;
            Material ovTextMat = StorybookUiSkin.UiTextOverlayMaterial;

            _canvasGo = new GameObject("VR_IntroSplashCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 95;
            _canvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2.0f;
            _canvasGroup = _canvasGo.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 1f;

            _canvasRect = _canvasGo.GetComponent<RectTransform>();
            _canvasRect.sizeDelta = new Vector2(1280f, 720f);
            _canvasGo.transform.localScale = Vector3.one * 0.00105f; // 1.344m x 0.756m hero cinema viewport (~77° HFOV at 0.84m)

            // Dark backing plate (guarantees clean framing even during crossfade)
            var backImg = _canvasGo.AddComponent<Image>();
            backImg.color = new Color(0.03f, 0.055f, 0.10f, 0.98f);
            if (crispMat != null) backImg.material = crispMat;

            // Layer 1: Entry Poster full-bleed 16:9 artwork (crisp 1-tap shader, zero frosted blur)
            _posterImg = CreateFullBleedRawImage("PosterArtwork", _canvasRect, _posterTex, crispMat);

            // Layer 2: Controller Guide full-bleed 16:9 artwork (crisp 1-tap shader, zero frosted blur)
            _controlsImg = CreateFullBleedRawImage("ControlsArtwork", _canvasRect, _controlsTex, crispMat);
            _controlsImg.color = new Color(1f, 1f, 1f, 0f);

            // Page 1 Interactive Controls (Bottom center inside inner gold frame border)
            _posterBtnGroup = new GameObject("PosterButtons");
            _posterBtnGroup.transform.SetParent(_canvasRect, false);
            var pGrRt = _posterBtnGroup.AddComponent<RectTransform>();
            pGrRt.anchorMin = Vector2.zero; pGrRt.anchorMax = Vector2.one;
            pGrRt.offsetMin = Vector2.zero; pGrRt.offsetMax = Vector2.zero;

            var btnNext = CreateSplashButton(
                _posterBtnGroup.transform, "poster_next", IntroStage.Poster,
                "下一步：手柄操作说明  →", 0f, -632f, 360f, 42f,
                font, ovMat, ovTextMat, isPrimaryGold: true);

            CreateHintLabel(_posterBtnGroup.transform, "按任意按键或扣动扳机继续", 0f, -677f, 420f, 18f, font, ovTextMat);

            // Page 2 Interactive Controls (Bottom center below L/R pills, cleanly inside gold frame)
            _controlsBtnGroup = new GameObject("ControlsButtons");
            _controlsBtnGroup.transform.SetParent(_canvasRect, false);
            var cGrRt = _controlsBtnGroup.AddComponent<RectTransform>();
            cGrRt.anchorMin = Vector2.zero; cGrRt.anchorMax = Vector2.one;
            cGrRt.offsetMin = Vector2.zero; cGrRt.offsetMax = Vector2.zero;

            var btnBack = CreateSplashButton(
                _controlsBtnGroup.transform, "controls_back", IntroStage.Controls,
                "← 返回海报", -146f, -632f, 186f, 42f,
                font, ovMat, ovTextMat, isPrimaryGold: false);

            var btnEnter = CreateSplashButton(
                _controlsBtnGroup.transform, "controls_enter", IntroStage.Controls,
                "▶ 进入剧场场景", 99f, -632f, 268f, 42f,
                font, ovMat, ovTextMat, isPrimaryGold: true);

            CreateHintLabel(_controlsBtnGroup.transform, "A / X   ▶      ·      B / Y   ←", 0f, -677f, 520f, 18f, font, ovTextMat);

            _buttons = new[] { btnNext, btnBack, btnEnter };
        }

        private static RawImage CreateFullBleedRawImage(string name, RectTransform parent, Texture2D tex, Material ovMat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var ri = go.AddComponent<RawImage>();
            ri.texture = tex;
            ri.color = Color.white;
            if (ovMat != null) ri.material = ovMat;
            return ri;
        }

        private static SplashBtn CreateSplashButton(
            Transform parent, string id, IntroStage page, string label,
            float anchoredX, float anchoredY, float width, float height,
            Font font, Material ovMat, Material ovTextMat, bool isPrimaryGold)
        {
            var go = new GameObject($"Btn_{id}");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f); rt.anchorMax = new Vector2(0.5f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(anchoredX, anchoredY);
            rt.sizeDelta = new Vector2(width, height);

            var img = go.AddComponent<Image>();
            img.sprite = isPrimaryGold ? StorybookUiSkin.PillGoldSprite : StorybookUiSkin.PillSprite;
            img.type = Image.Type.Sliced;
            img.color = isPrimaryGold ? new Color(1.0f, 0.96f, 0.86f, 0.98f) : new Color(0.86f, 0.84f, 0.80f, 0.92f);
            if (ovMat != null) img.material = ovMat;

            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(rt, false);
            var lRt = lblGo.AddComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero; lRt.anchorMax = Vector2.one;
            lRt.offsetMin = new Vector2(10f, 0f); lRt.offsetMax = new Vector2(-10f, 0f);
            var txt = lblGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = 21;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 15;
            txt.resizeTextMaxSize = 21;
            txt.color = new Color(1.0f, 0.97f, 0.89f, 1f);
            txt.text = label;
            if (ovTextMat != null) txt.material = ovTextMat;

            return new SplashBtn { id = id, page = page, rect = rt, bg = img, label = txt, isPrimaryGold = isPrimaryGold };
        }

        private static void CreateHintLabel(
            Transform parent, string text, float anchoredX, float anchoredY, float width, float height,
            Font font, Material ovTextMat)
        {
            var go = new GameObject("HintLabel");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f); rt.anchorMax = new Vector2(0.5f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(anchoredX, anchoredY);
            rt.sizeDelta = new Vector2(width, height);
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.88f, 0.83f, 0.72f, 0.92f);
            txt.text = text;
            if (ovTextMat != null) txt.material = ovTextMat;
        }

        private void Update()
        {
            if (_stage == IntroStage.Done)
            {
                IsSplashActive = false;
                IsHoveringSplash = false;
                return;
            }

            if (_canvasGo == null) EnsureBuilt();
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0005f, 0.05f);
            _stageElapsed += dt;
            if (_inputCooldown > 0f) _inputCooldown -= dt;

            UpdateCanvasWorldPlacement(dt);

            if (_stage == IntroStage.FadingOut)
            {
                _fade01 = Mathf.MoveTowards(_fade01, 0f, dt / 0.40f);
                if (_canvasGroup != null) _canvasGroup.alpha = _fade01;
                if (_fade01 <= 0.005f)
                {
                    DismissImmediate();
                }
                return;
            }

            // Smooth fade-in on boot & crossfade between Poster (0) <-> Controls (1)
            _fade01 = Mathf.MoveTowards(_fade01, 1f, dt / 0.35f);
            float targetCross = _stage == IntroStage.Controls ? 1f : 0f;
            _pageCrossfade01 = Mathf.MoveTowards(_pageCrossfade01, targetCross, dt / 0.28f);
            ApplyStageVisuals(immediate: false);

            UpdatePointerAndButtonInput();
        }

        private void UpdateCanvasWorldPlacement(float dt)
        {
            Camera cam = Camera.main;
            if (cam == null || _canvasGo == null) return;

            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            float dist = XRSettings.isDeviceActive ? 0.84f : 0.78f;
            float yBias = XRSettings.isDeviceActive ? -0.02f : 0.0f;
            Vector3 desiredPos = cam.transform.position + fwd * dist + Vector3.up * yBias;
            Quaternion desiredRot = Quaternion.LookRotation((desiredPos - cam.transform.position).normalized, Vector3.up);

            // Re-lock cleanly during the first 0.65s while Quest 3 / PICO OpenXR tracking & 0.25s auto height calibration settle
            if (!_poseAnchored || _settleElapsed < 0.65f)
            {
                _anchorPos = desiredPos;
                _anchorRot = desiredRot;
                _canvasGo.transform.position = _anchorPos;
                _canvasGo.transform.rotation = _anchorRot;
                _poseAnchored = true;
                _settleElapsed += dt;
                return;
            }

            // Soft recenter if player turns >32° away, shifts height >0.18m, or distance drifts >0.22m so panel stays crisp & close
            Vector3 toCard = _anchorPos - cam.transform.position;
            float angle = Vector3.Angle(fwd, Vector3.ProjectOnPlane(toCard, Vector3.up));
            float heightDiff = Mathf.Abs(desiredPos.y - _anchorPos.y);
            if (angle > 32f || Mathf.Abs(toCard.magnitude - dist) > 0.22f || heightDiff > 0.18f)
            {
                _anchorPos = Vector3.Lerp(_anchorPos, desiredPos, Mathf.Clamp01(dt * 6.0f));
                _anchorRot = Quaternion.Slerp(_anchorRot, desiredRot, Mathf.Clamp01(dt * 6.0f));
                _canvasGo.transform.position = _anchorPos;
                _canvasGo.transform.rotation = _anchorRot;
            }
        }

        private void ApplyStageVisuals(bool immediate)
        {
            if (_canvasGroup != null) _canvasGroup.alpha = _fade01;
            if (_posterImg != null) _posterImg.color = new Color(1f, 1f, 1f, 1f - _pageCrossfade01);
            if (_controlsImg != null) _controlsImg.color = new Color(1f, 1f, 1f, _pageCrossfade01);
            if (_posterBtnGroup != null) _posterBtnGroup.SetActive(_stage == IntroStage.Poster);
            if (_controlsBtnGroup != null) _controlsBtnGroup.SetActive(_stage == IntroStage.Controls);
        }

        private void UpdatePointerAndButtonInput()
        {
            IsHoveringSplash = false;
            _hoveredIdx = -1;

            // 1. VR Aim-Ray / Direct-Touch button hit test
            if (_canvasGo != null && _canvasRect != null && _handRig != null && _buttons != null)
            {
                Plane plane = new Plane(_canvasGo.transform.forward, _canvasGo.transform.position);
                Vector3 hitLocal = Vector3.zero;
                bool hasHit = false;

                if (_handRig.HasActiveAimRay)
                {
                    Ray ray = _handRig.ActiveAimRayWorld;
                    if (plane.Raycast(ray, out float enter) && enter > 0.05f && enter < 4.0f)
                    {
                        hitLocal = _canvasRect.InverseTransformPoint(ray.GetPoint(enter));
                        if (_canvasRect.rect.Contains(new Vector2(hitLocal.x, hitLocal.y))) hasHit = true;
                    }
                }
                if (!hasHit)
                {
                    float d = Mathf.Abs(plane.GetDistanceToPoint(_handRig.ActiveHandWorldPos));
                    if (d < 0.09f)
                    {
                        hitLocal = _canvasRect.InverseTransformPoint(_handRig.ActiveHandWorldPos);
                        if (_canvasRect.rect.Contains(new Vector2(hitLocal.x, hitLocal.y))) hasHit = true;
                    }
                }

                if (hasHit)
                {
                    IsHoveringSplash = true;
                    Vector2 pt = new Vector2(hitLocal.x, hitLocal.y);
                    for (int i = 0; i < _buttons.Length; i++)
                    {
                        var b = _buttons[i];
                        if (b.page != _stage || b.rect == null) continue;
                        float topY = _canvasRect.rect.yMax + b.rect.anchoredPosition.y;
                        float botY = topY - b.rect.sizeDelta.y;
                        float cx = b.rect.anchoredPosition.x;
                        float hw = b.rect.sizeDelta.x * 0.5f;
                        if (pt.x >= cx - hw && pt.x <= cx + hw && pt.y <= topY && pt.y >= botY)
                        {
                            _hoveredIdx = i;
                            break;
                        }
                    }
                }
            }

            // Update button hover feedback
            if (_buttons != null)
            {
                for (int i = 0; i < _buttons.Length; i++)
                {
                    var b = _buttons[i];
                    if (b.bg == null) continue;
                    bool hov = (i == _hoveredIdx);
                    if (b.isPrimaryGold)
                    {
                        b.bg.sprite = StorybookUiSkin.PillGoldSprite;
                        b.bg.color = hov ? Color.white : new Color(0.96f, 0.90f, 0.78f, 0.95f);
                    }
                    else
                    {
                        b.bg.sprite = hov ? StorybookUiSkin.PillGoldSprite : StorybookUiSkin.PillSprite;
                        b.bg.color = hov ? Color.white : new Color(0.84f, 0.82f, 0.78f, 0.90f);
                    }
                }
            }

            // Require a brief grace period after launch/transition so no held boot button skips the poster
            if (_stageElapsed < 0.50f || _inputCooldown > 0f)
            {
                SampleXrButtons(out _, out _, out _);
                return;
            }

            // 2. VR ray / touch click on hovered button
            if (_hoveredIdx >= 0 && _handRig != null && _handRig.JustPinchedThisFrame)
            {
                ExecuteSplashButton(_buttons[_hoveredIdx].id);
                return;
            }

            // 3. VR Controller Physical Button Shortcuts (A/X, B/Y, Trigger)
            SampleXrButtons(out bool primPressed, out bool secPressed, out bool anyPressed);
            if (_stage == IntroStage.Poster)
            {
                if (anyPressed)
                {
                    ExecuteSplashButton("poster_next");
                    return;
                }
            }
            else if (_stage == IntroStage.Controls)
            {
                if (primPressed)
                {
                    ExecuteSplashButton("controls_enter");
                    return;
                }
                if (secPressed)
                {
                    ExecuteSplashButton("controls_back");
                    return;
                }
            }

            // 4. PC Keyboard / Mouse convenience shortcuts (non-XR desktop preview)
            var kb = Keyboard.current;
            if (kb != null)
            {
                bool confirmKey = kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
                bool backKey = kb.backspaceKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame;
                if (_stage == IntroStage.Poster && confirmKey)
                {
                    ExecuteSplashButton("poster_next");
                }
                else if (_stage == IntroStage.Controls)
                {
                    if (confirmKey) ExecuteSplashButton("controls_enter");
                    else if (backKey) ExecuteSplashButton("controls_back");
                }
            }
        }

        private void SampleXrButtons(out bool primEdge, out bool secEdge, out bool anyEdge)
        {
            primEdge = false;
            secEdge = false;
            anyEdge = false;
            if (!XRSettings.isDeviceActive) return;

            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            bool primNow = false;
            bool secNow = false;
            bool trigNow = false;

            if (left.isValid)
            {
                if (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool lp) && lp) primNow = true;
                if (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool ls) && ls) secNow = true;
                if (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float lt) && lt > 0.72f) trigNow = true;
            }
            if (right.isValid)
            {
                if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool rp) && rp) primNow = true;
                if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool rs) && rs) secNow = true;
                if (right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float rt) && rt > 0.72f) trigNow = true;
            }

            bool anyNow = primNow || secNow || trigNow;
            primEdge = primNow && !_prevPrimaryBtn;
            secEdge = secNow && !_prevSecondaryBtn;
            anyEdge = anyNow && !_prevAnyAdvanceBtn;

            _prevPrimaryBtn = primNow;
            _prevSecondaryBtn = secNow;
            _prevAnyAdvanceBtn = anyNow;
        }

        private void ExecuteSplashButton(string id)
        {
            _inputCooldown = 0.45f;
            _handRig?.SendHapticPulse(0.28f, 0.05f);
            if (_audioSynth != null && _canvasGo != null)
            {
                _audioSynth.PlayPluckNote(id == "controls_enter" ? 5 : 3, _canvasGo.transform.position, 0.48f);
            }

            if (id == "poster_next")
            {
                _stage = IntroStage.Controls;
                _stageElapsed = 0f;
                Debug.Log("[VRIntroSplash] Advanced: Entry Poster -> Dual Controller Guide.");
            }
            else if (id == "controls_back")
            {
                _stage = IntroStage.Poster;
                _stageElapsed = 0f;
                Debug.Log("[VRIntroSplash] Returned: Dual Controller Guide -> Entry Poster.");
            }
            else if (id == "controls_enter")
            {
                _stage = IntroStage.FadingOut;
                _stageElapsed = 0f;
                Debug.Log("[VRIntroSplash] Entering WeatherTown theatre scene!");
            }
        }
    }
}
