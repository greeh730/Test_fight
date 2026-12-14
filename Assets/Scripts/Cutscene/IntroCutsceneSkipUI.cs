using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет отображением и логикой пропуска вступительной катсцены по зажатию ESC.
    /// Показывает подсказку при нажатии ESC и скрывает её после паузы.
    /// При удержании ESC переходит к падению.
    /// </summary>
    [DisallowMultipleComponent]
    public class IntroCutsceneSkipUI : MonoBehaviour
    {
        private const float PromptHideDelay = 1.5f;

        [Header("--- References ---")]
        [SerializeField] private IntroCutsceneSequencer sequencer;
        [SerializeField] private IntroVoidCameraAndPoint voidIntro;
        [SerializeField] private Canvas targetCanvas;

        [Header("--- Timing ---")]
        [SerializeField] private float holdDuration = 2.0f;
        [SerializeField] private float fadeInSpeed = 10f;
        [SerializeField] private float fadeOutSpeed = 8f;
        [SerializeField] private float keyStateTransitionSpeed = 14f;
        [SerializeField] private float dotStepSeconds = 0.42f;

        [Header("--- Layout (1920x1080 reference) ---")]
        [SerializeField] private Vector2 bottomRightMargin = new Vector2(44f, 36f);
        [SerializeField] private float keySize = 68f;
        [SerializeField] private float borderThickness = 4f;
        [SerializeField] private float spacingBetweenKeyAndBar = 18f;
        [SerializeField] private float barWidth = 240f;
        [SerializeField] private float barHeight = 26f;
        [SerializeField] private float labelHeight = 36f;
        [SerializeField] private float labelToBarGap = 6f;

        private static readonly string IdleLabel = "Пропуск";

        private static readonly string[] SkipLabels =
        {
            "Пропуск.",
            "Пропуск..",
            "Пропуск..."
        };

        private RectTransform _root;
        private CanvasGroup _canvasGroup;
        private Image _keyBorderImage;
        private Image _keyFillImage;
        private Text _keyLabel;
        private Text _skipLabel;
        private RectTransform _barFillRect;
        private Sprite _whiteSprite;

        private float _holdTimer;
        private float _promptTimeRemaining;
        private float _keyPressBlend;
        private float _dotTimer;
        private int _dotIndex;
        private bool _skipTriggered;

        private void Awake()
        {
            if (sequencer == null) sequencer = GetComponent<IntroCutsceneSequencer>();
            if (voidIntro == null) voidIntro = GetComponent<IntroVoidCameraAndPoint>();
            if (voidIntro == null && sequencer != null) voidIntro = sequencer.VoidIntro;
            if (targetCanvas == null) targetCanvas = FindTargetCanvas();

            BuildUI();
        }

        private void OnEnable()
        {
            if (voidIntro != null)
            {
                voidIntro.onPointClicked.AddListener(HandleCenterPointClicked);
            }
            UpdatePauseSuppression();
        }

        private void OnDisable()
        {
            if (voidIntro != null)
            {
                voidIntro.onPointClicked.RemoveListener(HandleCenterPointClicked);
            }
            Combat.UI.PauseMenuController.SuppressPauseInput = false;
        }

        private void OnDestroy()
        {
            Combat.UI.PauseMenuController.SuppressPauseInput = false;
            if (_whiteSprite != null)
            {
                Destroy(_whiteSprite);
                _whiteSprite = null;
            }
        }

        private void HandleCenterPointClicked()
        {
            _holdTimer = 0f;
            UpdateBarVisual(0f);
        }

        private void Update()
        {
            if (_root == null || _canvasGroup == null) return;

            bool canSkip = CanSkip;
            Combat.UI.PauseMenuController.SuppressPauseInput = canSkip;

            if (!canSkip)
            {
                _holdTimer = 0f;
                _promptTimeRemaining = 0f;
                _keyPressBlend = Mathf.MoveTowards(_keyPressBlend, 0f, Time.unscaledDeltaTime * keyStateTransitionSpeed);
                ApplyKeyVisual(_keyPressBlend);
                UpdateBarVisual(0f);

                _canvasGroup.alpha = Mathf.MoveTowards(_canvasGroup.alpha, 0f, Time.unscaledDeltaTime * fadeOutSpeed);
                if (_canvasGroup.alpha <= 0.001f && _root.gameObject.activeSelf)
                {
                    _root.gameObject.SetActive(false);
                }
                return;
            }

            bool isHoldingEsc = IsEscapeHeld();

            if (isHoldingEsc)
            {
                _promptTimeRemaining = PromptHideDelay;
                _holdTimer += Time.unscaledDeltaTime;
                if (_holdTimer >= Mathf.Max(0.1f, holdDuration))
                {
                    _holdTimer = holdDuration;
                    UpdateBarVisual(1f);
                    _skipTriggered = true;
                    Combat.UI.PauseMenuController.SuppressPauseInput = false;
                    sequencer.SkipToFall();
                    return;
                }
            }
            else
            {
                _holdTimer = 0f;
                _promptTimeRemaining = Mathf.Max(0f, _promptTimeRemaining - Time.unscaledDeltaTime);
            }

            float targetAlpha = _promptTimeRemaining > 0f ? 1f : 0f;
            if (targetAlpha > 0f && !_root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(true);
            }

            float fadeSpeed = targetAlpha > _canvasGroup.alpha ? fadeInSpeed : fadeOutSpeed;
            _canvasGroup.alpha = Mathf.MoveTowards(_canvasGroup.alpha, targetAlpha, Time.unscaledDeltaTime * fadeSpeed);

            if (targetAlpha <= 0f && _canvasGroup.alpha <= 0.001f && _root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(false);
            }

            float targetKeyBlend = isHoldingEsc ? 1f : 0f;
            _keyPressBlend = Mathf.MoveTowards(_keyPressBlend, targetKeyBlend, Time.unscaledDeltaTime * keyStateTransitionSpeed);
            ApplyKeyVisual(_keyPressBlend);

            float progress01 = Mathf.Clamp01(_holdTimer / Mathf.Max(0.1f, holdDuration));
            UpdateBarVisual(progress01);

            if (_root.gameObject.activeSelf)
            {
                UpdateDotsAnimation(isHoldingEsc);
            }
        }

        private bool CanSkip => !_skipTriggered && sequencer != null &&
            sequencer.isActiveAndEnabled && sequencer.CanSkipCutscene;

        private void UpdatePauseSuppression() =>
            Combat.UI.PauseMenuController.SuppressPauseInput = CanSkip;

        private void ApplyKeyVisual(float pressed01)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(pressed01));
            Color bg = Color.Lerp(Color.black, Color.white, t);
            Color fg = Color.Lerp(Color.white, Color.black, t);

            if (_keyFillImage != null) _keyFillImage.color = bg;
            if (_keyBorderImage != null) _keyBorderImage.color = fg;
            if (_keyLabel != null) _keyLabel.color = fg;
        }

        private void UpdateBarVisual(float progress01)
        {
            if (_barFillRect == null) return;
            _barFillRect.anchorMin = Vector2.zero;
            _barFillRect.anchorMax = new Vector2(Mathf.Clamp01(progress01), 1f);
            _barFillRect.offsetMin = Vector2.zero;
            _barFillRect.offsetMax = Vector2.zero;
        }

        private void UpdateDotsAnimation(bool isHoldingEsc)
        {
            if (_skipLabel == null) return;
            if (!isHoldingEsc)
            {
                _dotTimer = 0f;
                _dotIndex = 0;
                if (_skipLabel.text != IdleLabel) _skipLabel.text = IdleLabel;
                return;
            }

            if (_skipLabel.text == IdleLabel)
            {
                _skipLabel.text = SkipLabels[0];
            }

            _dotTimer += Time.unscaledDeltaTime;
            float step = Mathf.Max(0.1f, dotStepSeconds);
            if (_dotTimer >= step)
            {
                _dotTimer -= step;
                _dotIndex = (_dotIndex + 1) % SkipLabels.Length;
                _skipLabel.text = SkipLabels[_dotIndex];
            }
        }

        private static bool IsEscapeHeld()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.isPressed)
            {
                return true;
            }
#endif
            try
            {
                return Input.GetKey(KeyCode.Escape);
            }
            catch
            {
                return false;
            }
        }

        private Canvas FindTargetCanvas()
        {
            GameObject canvasGo = GameObject.Find("IntroCutsceneCanvas");
            if (canvasGo != null)
            {
                Canvas c = canvasGo.GetComponent<Canvas>();
                if (c != null) return c;
            }
            return FindAnyObjectByType<Canvas>();
        }

        private void BuildUI()
        {
            if (targetCanvas == null)
            {
                GameObject canvasGo = new GameObject("IntroSkipCanvas", typeof(Canvas), typeof(CanvasScaler));
                targetCanvas = canvasGo.GetComponent<Canvas>();
                targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                targetCanvas.sortingOrder = 600;
                CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            _whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            float totalWidth = keySize + spacingBetweenKeyAndBar + barWidth;
            float rightColumnHeight = labelHeight + labelToBarGap + barHeight;
            float totalHeight = Mathf.Max(keySize, rightColumnHeight);

            GameObject rootGo = new GameObject("IntroSkipPrompt", typeof(RectTransform), typeof(CanvasGroup));
            rootGo.transform.SetParent(targetCanvas.transform, false);
            _root = rootGo.GetComponent<RectTransform>();
            _root.anchorMin = new Vector2(1f, 0f);
            _root.anchorMax = new Vector2(1f, 0f);
            _root.pivot = new Vector2(1f, 0f);
            _root.anchoredPosition = new Vector2(-bottomRightMargin.x, bottomRightMargin.y);
            _root.sizeDelta = new Vector2(totalWidth, totalHeight);

            _canvasGroup = rootGo.GetComponent<CanvasGroup>();
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.alpha = 0f;
            rootGo.SetActive(false);

            // --- Left: ESC Keycap ---
            GameObject keyGo = new GameObject("EscKey", typeof(RectTransform), typeof(Image));
            keyGo.transform.SetParent(_root, false);
            RectTransform keyRect = keyGo.GetComponent<RectTransform>();
            keyRect.anchorMin = new Vector2(0f, 0f);
            keyRect.anchorMax = new Vector2(0f, 0f);
            keyRect.pivot = new Vector2(0f, 0f);
            keyRect.anchoredPosition = Vector2.zero;
            keyRect.sizeDelta = new Vector2(keySize, keySize);
            _keyBorderImage = keyGo.GetComponent<Image>();
            _keyBorderImage.sprite = _whiteSprite;
            _keyBorderImage.color = Color.white;
            _keyBorderImage.raycastTarget = false;

            GameObject keyFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            keyFillGo.transform.SetParent(keyRect, false);
            RectTransform keyFillRect = keyFillGo.GetComponent<RectTransform>();
            keyFillRect.anchorMin = Vector2.zero;
            keyFillRect.anchorMax = Vector2.one;
            keyFillRect.offsetMin = new Vector2(borderThickness, borderThickness);
            keyFillRect.offsetMax = new Vector2(-borderThickness, -borderThickness);
            _keyFillImage = keyFillGo.GetComponent<Image>();
            _keyFillImage.sprite = _whiteSprite;
            _keyFillImage.color = Color.black;
            _keyFillImage.raycastTarget = false;

            GameObject keyTextGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            keyTextGo.transform.SetParent(keyRect, false);
            RectTransform keyTextRect = keyTextGo.GetComponent<RectTransform>();
            keyTextRect.anchorMin = Vector2.zero;
            keyTextRect.anchorMax = Vector2.one;
            keyTextRect.offsetMin = Vector2.zero;
            keyTextRect.offsetMax = Vector2.zero;
            _keyLabel = keyTextGo.GetComponent<Text>();
            _keyLabel.font = font;
            _keyLabel.text = "ESC";
            _keyLabel.fontSize = 21;
            _keyLabel.fontStyle = FontStyle.Normal;
            _keyLabel.alignment = TextAnchor.MiddleCenter;
            _keyLabel.color = Color.white;
            _keyLabel.raycastTarget = false;

            // --- Right Top: "Пропуск..." ---
            float rightX = keySize + spacingBetweenKeyAndBar;

            GameObject labelGo = new GameObject("SkipText", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(_root, false);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(0f, 0f);
            labelRect.pivot = new Vector2(0f, 0f);
            labelRect.anchoredPosition = new Vector2(rightX, barHeight + labelToBarGap);
            labelRect.sizeDelta = new Vector2(barWidth + 40f, labelHeight);
            _skipLabel = labelGo.GetComponent<Text>();
            _skipLabel.font = font;
            _skipLabel.text = IdleLabel;
            _skipLabel.fontSize = 26;
            _skipLabel.fontStyle = FontStyle.Normal;
            _skipLabel.alignment = TextAnchor.LowerLeft;
            _skipLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            _skipLabel.color = Color.white;
            _skipLabel.raycastTarget = false;

            // --- Right Bottom: Bar (white border + black interior + white progress fill) ---
            GameObject barBorderGo = new GameObject("ProgressBar", typeof(RectTransform), typeof(Image));
            barBorderGo.transform.SetParent(_root, false);
            RectTransform barBorderRect = barBorderGo.GetComponent<RectTransform>();
            barBorderRect.anchorMin = new Vector2(0f, 0f);
            barBorderRect.anchorMax = new Vector2(0f, 0f);
            barBorderRect.pivot = new Vector2(0f, 0f);
            barBorderRect.anchoredPosition = new Vector2(rightX, 0f);
            barBorderRect.sizeDelta = new Vector2(barWidth, barHeight);
            Image barBorderImg = barBorderGo.GetComponent<Image>();
            barBorderImg.sprite = _whiteSprite;
            barBorderImg.color = Color.white;
            barBorderImg.raycastTarget = false;

            GameObject barBgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            barBgGo.transform.SetParent(barBorderRect, false);
            RectTransform barBgRect = barBgGo.GetComponent<RectTransform>();
            barBgRect.anchorMin = Vector2.zero;
            barBgRect.anchorMax = Vector2.one;
            barBgRect.offsetMin = new Vector2(borderThickness, borderThickness);
            barBgRect.offsetMax = new Vector2(-borderThickness, -borderThickness);
            Image barBgImg = barBgGo.GetComponent<Image>();
            barBgImg.sprite = _whiteSprite;
            barBgImg.color = Color.black;
            barBgImg.raycastTarget = false;

            GameObject barFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBgRect, false);
            _barFillRect = barFillGo.GetComponent<RectTransform>();
            _barFillRect.anchorMin = Vector2.zero;
            _barFillRect.anchorMax = new Vector2(0f, 1f);
            _barFillRect.offsetMin = Vector2.zero;
            _barFillRect.offsetMax = Vector2.zero;
            Image barFillImg = barFillGo.GetComponent<Image>();
            barFillImg.sprite = _whiteSprite;
            barFillImg.color = Color.white;
            barFillImg.raycastTarget = false;

            ApplyKeyVisual(0f);
            UpdateBarVisual(0f);
        }
    }
}
