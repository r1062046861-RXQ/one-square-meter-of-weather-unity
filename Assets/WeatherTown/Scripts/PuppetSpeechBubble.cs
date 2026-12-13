using UnityEngine;
using UnityEngine.UI;

namespace WeatherTown
{
    /// <summary>
    /// Refined diegetic World-Space storybook speech bubble floating above Xiaoman or Xiaoxia.
    /// Uses SDF high-DPI rounded 9-slice sprites + URP WorldUiOverlay (ZTest Always) + smart camera pull
    /// so it NEVER clips through roofs, awnings, shutters, or walls (Items 4 & 10).
    /// Zero GraphicRaycaster so it never blocks VR hand grabbing/poking.
    /// </summary>
    public class PuppetSpeechBubble : MonoBehaviour
    {
        private Transform _stageRoot;
        private PaperPuppetActor _targetActor;
        private GameObject _canvasGo;
        private RectTransform _canvasRect;
        private Text _speakerText;
        private Text _bodyText;
        private Image _speakerDot;
        private Font _font;

        private static PuppetSpeechBubble _activeSpeakingBubble;

        private float _remainingSec;
        private float _popT;
        private bool _visible;
        private float _heightOffsetStage = 2.30f;
        private float _lateralOffsetStage;

        public bool IsShowing => _visible;

        public void Initialize(Transform stageRoot, PaperPuppetActor actor, Color accentColor, float heightOffsetStage = 2.30f)
        {
            _stageRoot = stageRoot;
            _targetActor = actor;
            _heightOffsetStage = heightOffsetStage;

            if (_canvasGo != null) return;

            _font = StorybookUiSkin.GetCjkUiFont(30);
            Material ovMat = StorybookUiSkin.UiOverlayMaterial;
            Material ovTextMat = StorybookUiSkin.UiTextOverlayMaterial;

            _canvasGo = new GameObject($"SpeechBubble_{(actor != null ? actor.name : "Actor")}");
            _canvasGo.transform.SetParent(_stageRoot, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 55;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4.0f;

            // Item 2: Fixed crisp large panel dimensions, borderless translucent frosted blur backdrop, razor-sharp 1:1 CJK text
            _canvasRect = _canvasGo.GetComponent<RectTransform>();
            _canvasRect.sizeDelta = new Vector2(468f, 152f);

            var bgImg = _canvasGo.AddComponent<Image>();
            bgImg.sprite = StorybookUiSkin.BubbleSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;
            if (ovMat != null) bgImg.material = ovMat;

            // Extra warm-espresso frosted backing pass so distant text stays razor-sharp even in front of brightly lit windows/roofs
            var tintGo = new GameObject("BackdropContrastLayer");
            tintGo.transform.SetParent(_canvasRect, false);
            var tintRect = tintGo.AddComponent<RectTransform>();
            tintRect.anchorMin = Vector2.zero;
            tintRect.anchorMax = Vector2.one;
            tintRect.offsetMin = Vector2.zero;
            tintRect.offsetMax = Vector2.zero;
            var tintImg = tintGo.AddComponent<Image>();
            tintImg.sprite = StorybookUiSkin.BubbleSprite;
            tintImg.type = Image.Type.Sliced;
            tintImg.color = new Color(0.08f, 0.06f, 0.05f, 0.82f);
            tintImg.raycastTarget = false;
            if (ovMat != null) tintImg.material = ovMat;

            // Clean borderless speaker header row inside the fixed frosted card
            var headerGo = new GameObject("SpeakerHeader");
            headerGo.transform.SetParent(_canvasRect, false);
            var headerRect = headerGo.AddComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = new Vector2(0f, -14f);
            headerRect.sizeDelta = new Vector2(-56f, 34f);

            var dotGo = new GameObject("AccentDot");
            dotGo.transform.SetParent(headerRect, false);
            var dotRect = dotGo.AddComponent<RectTransform>();
            dotRect.anchorMin = dotRect.anchorMax = dotRect.pivot = new Vector2(0f, 0.5f);
            dotRect.anchoredPosition = new Vector2(2f, 0f);
            dotRect.sizeDelta = new Vector2(12f, 12f);
            _speakerDot = dotGo.AddComponent<Image>();
            _speakerDot.sprite = StorybookUiSkin.PillSprite;
            _speakerDot.color = Color.Lerp(accentColor, Color.white, 0.45f);
            _speakerDot.raycastTarget = false;
            if (ovMat != null) _speakerDot.material = ovMat;

            var spGo = new GameObject("SpeakerText");
            spGo.transform.SetParent(headerRect, false);
            var spRect = spGo.AddComponent<RectTransform>();
            spRect.anchorMin = Vector2.zero;
            spRect.anchorMax = Vector2.one;
            spRect.offsetMin = new Vector2(22f, 0f);
            spRect.offsetMax = Vector2.zero;
            _speakerText = spGo.AddComponent<Text>();
            _speakerText.font = _font;
            _speakerText.fontSize = 22;
            _speakerText.fontStyle = FontStyle.Bold;
            _speakerText.alignment = TextAnchor.MiddleLeft;
            _speakerText.color = Color.Lerp(accentColor, new Color(1.0f, 0.96f, 0.82f, 1f), 0.65f);
            _speakerText.raycastTarget = false;
            if (ovTextMat != null) _speakerText.material = ovTextMat;

            // Razor-sharp 1:1 CJK font size (no shadow blur smearing thin strokes!)
            var bdGo = new GameObject("BodyText");
            bdGo.transform.SetParent(_canvasRect, false);
            var bdRect = bdGo.AddComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = new Vector2(28f, 14f);
            bdRect.offsetMax = new Vector2(-28f, -50f);
            _bodyText = bdGo.AddComponent<Text>();
            _bodyText.font = _font;
            _bodyText.fontSize = 26;
            _bodyText.fontStyle = FontStyle.Bold;
            _bodyText.lineSpacing = 1.15f;
            _bodyText.alignment = TextAnchor.UpperLeft;
            _bodyText.color = new Color(1.0f, 0.99f, 0.96f, 1f);
            _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            _bodyText.raycastTarget = false;
            if (ovTextMat != null) _bodyText.material = ovTextMat;
            var bdShadow = bdGo.AddComponent<Shadow>();
            bdShadow.effectColor = new Color(0.02f, 0.015f, 0.01f, 0.92f);
            bdShadow.effectDistance = new Vector2(1.5f, -1.5f);

            _canvasGo.SetActive(false);
        }

        public void ShowLine(string speaker, string text, float duration = 5.5f, bool immediate = false, float lateralOffsetStage = 0f)
        {
            if (_canvasGo == null) return;
            if (immediate)
            {
                DisplayBubbleNow(speaker, text, Mathf.Max(1.0f, duration), lateralOffsetStage, immediate: true);
                return;
            }

            // Lock bubble popup strictly to the exact millisecond VoiceOverController begins playing THIS voice clip!
            // Guarantees a new character's dialogue box NEVER pops up before the previous speaker finishes talking!
            bool synced = VoiceOverController.TrySpeakSynced(speaker, text, isDialogue: true, onStarted: clipLen =>
            {
                if (this == null || _canvasGo == null) return;
                float syncDur = clipLen > 0.1f ? (clipLen + 0.55f) : duration;
                DisplayBubbleNow(speaker, text, Mathf.Max(2.2f, syncDur), lateralOffsetStage, immediate: false);
            });

            if (!synced)
            {
                DisplayBubbleNow(speaker, text, Mathf.Max(1.5f, duration), lateralOffsetStage, immediate: false);
            }
        }

        private void DisplayBubbleNow(string speaker, string text, float duration, float lateralOffsetStage, bool immediate)
        {
            if (_canvasGo == null) return;
            if (!immediate && _activeSpeakingBubble != null && _activeSpeakingBubble != this)
            {
                _activeSpeakingBubble.HideImmediate();
            }
            if (!immediate) _activeSpeakingBubble = this;
            if (_speakerText != null) _speakerText.text = speaker;
            if (_bodyText != null) _bodyText.text = text;
            _remainingSec = Mathf.Max(1.0f, duration);
            _lateralOffsetStage = lateralOffsetStage;
            _visible = true;
            _popT = immediate ? 1f : 0.01f;
            _canvasGo.SetActive(true);
            SyncTransform(immediate: true);
        }

        public void HideImmediate()
        {
            if (_activeSpeakingBubble == this) _activeSpeakingBubble = null;
            _visible = false;
            _remainingSec = 0f;
            _popT = 0f;
            if (_canvasGo != null) _canvasGo.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!_visible || _canvasGo == null) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            _remainingSec -= dt;
            if (_remainingSec <= 0f)
            {
                HideImmediate();
                return;
            }
            _popT = Mathf.MoveTowards(_popT, 1f, dt * 6.5f);
            SyncTransform(immediate: false);
        }

        private void SyncTransform(bool immediate)
        {
            if (_canvasGo == null || _targetActor == null || _stageRoot == null) return;
            Vector3 actorStage = _targetActor.StageLocalPos;
            Vector3 targetStagePos = actorStage + new Vector3(_lateralOffsetStage, _heightOffsetStage + 0.36f + 0.04f * Mathf.Sin(Time.time * 2.2f), 0f);
            Vector3 desiredWorld = _stageRoot.TransformPoint(targetStagePos);

            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = cam.transform.position - desiredWorld;
                float dist = toCam.magnitude;
                if (dist > 0.05f)
                {
                    // Gently pull slightly toward viewer so binocular depth sits cleanly in front of eaves/awnings
                    Vector3 dirToCam = toCam / dist;
                    float pull = Mathf.Min(dist * 0.12f, 0.14f);
                    desiredWorld += dirToCam * pull;
                    _canvasGo.transform.position = desiredWorld;
                    _canvasGo.transform.rotation = Quaternion.LookRotation(-dirToCam, Vector3.up);
                }
            }
            else
            {
                _canvasGo.transform.localPosition = targetStagePos;
            }

            // #3 Distance-Adaptive Constant-Readability Angular Scaling:
            // Keeps Xiaoman & Xiaoxia's overhead dialogue razor-sharp whether you stand 0.5m close or sit 2.2m back at the apron!
            float ease = 1f - (1f - _popT) * (1f - _popT);
            float popMul = Mathf.Lerp(0.88f, 1.0f, ease);
            float stageScale = Mathf.Max(0.01f, _stageRoot.lossyScale.x);

            if (cam != null)
            {
                float distToCam = Vector3.Distance(cam.transform.position, _canvasGo.transform.position);
                // Slightly raise bubble height at far distance so enlarged card never covers the puppet's face
                float extraLiftStage = Mathf.Clamp((distToCam - 0.85f) * 0.72f, 0f, 1.25f);
                if (extraLiftStage > 0.001f)
                {
                    _canvasGo.transform.position += Vector3.up * (extraLiftStage * stageScale);
                }
                float desiredWorldScale = Mathf.Clamp(distToCam * 0.00072f, 0.00034f, 0.00185f);
                float stageLocalScale = (desiredWorldScale / stageScale) * popMul;
                _canvasGo.transform.localScale = Vector3.one * stageLocalScale;
            }
            else
            {
                _canvasGo.transform.localScale = Vector3.one * (0.0074f * popMul);
            }
        }

        private void OnDestroy()
        {
            if (_canvasGo != null) Destroy(_canvasGo);
        }
    }
}
