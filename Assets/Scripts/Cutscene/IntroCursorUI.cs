using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет кастомным UI-курсором для вступительной катсцены:
    /// в обычном состоянии отображает базовый курсор, при наведении на точку — мини-глаз.
    /// </summary>
    [DisallowMultipleComponent]
    public class IntroCursorUI : MonoBehaviour
    {
        [Header("--- UI References ---")]
        [SerializeField] private RectTransform cursorRect;
        [SerializeField] private Image cursorImage;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("--- Sprites ---")]
        [SerializeField] private Sprite defaultSprite;
        [SerializeField] private Sprite eyeHoverSprite;

        [Header("--- Visual Feedback ---")]
        [SerializeField] private Vector2 defaultSize = new Vector2(32f, 32f);
        [SerializeField] private Vector2 hoverSize = new Vector2(48f, 48f);
        [SerializeField] private Color defaultColor = new Color(1f, 1f, 1f, 0.85f);
        [SerializeField] private Color hoverColor = Color.white;
        [SerializeField] private float stateLerpSpeed = 14f;
        [SerializeField] private float positionSmoothSpeed = 40f;
        [SerializeField] private float fadeOutDuration = 0.25f;

        private Canvas _parentCanvas;
        private Camera _uiCamera;
        private bool _isActive = true;
        private bool _isHovering;
        private bool _isFadingOut;
        private float _fadeTimer;
        private Vector2 _currentScreenPos;
        private bool _hasInitializedPos;

        public bool IsActive => _isActive;
        public Vector2 CurrentScreenPosition => _hasInitializedPos ? _currentScreenPos : GetPointerScreenPosition();

        private void Awake()
        {
            if (cursorRect == null) cursorRect = transform as RectTransform;
            if (cursorImage == null) cursorImage = GetComponent<Image>();
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();

            _parentCanvas = GetComponentInParent<Canvas>();
            if (_parentCanvas != null && _parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                _uiCamera = _parentCanvas.worldCamera;
            }

            if (cursorImage != null)
            {
                cursorImage.raycastTarget = false;
                if (defaultSprite != null) cursorImage.sprite = defaultSprite;
                cursorImage.color = defaultColor;
            }

            if (cursorRect != null)
            {
                cursorRect.sizeDelta = defaultSize;
            }
        }

        private void OnEnable()
        {
            if (_isActive)
            {
                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.None;
            }
        }

        private void OnDisable()
        {
            Cursor.visible = true;
        }

        private void OnDestroy()
        {
            Cursor.visible = true;
        }

        private void Update()
        {
            if (_isFadingOut)
            {
                _fadeTimer += Time.unscaledDeltaTime;
                float t = fadeOutDuration > 0f ? Mathf.Clamp01(_fadeTimer / fadeOutDuration) : 1f;
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 1f - t;
                }

                if (t >= 1f)
                {
                    _isFadingOut = false;
                    _isActive = false;
                    gameObject.SetActive(false);
                }
                return;
            }

            if (!_isActive) return;

            if (Cursor.visible)
            {
                Cursor.visible = false;
            }

            UpdatePosition();
            UpdateVisuals();
        }

        public void SetHover(bool hovering)
        {
            if (_isHovering == hovering || !_isActive || _isFadingOut) return;
            _isHovering = hovering;

            if (cursorImage != null)
            {
                Sprite targetSprite = hovering && eyeHoverSprite != null ? eyeHoverSprite : defaultSprite;
                if (targetSprite != null)
                {
                    cursorImage.sprite = targetSprite;
                }
            }
        }

        public void ShowCursor()
        {
            _isActive = true;
            _isFadingOut = false;
            _isHovering = false;
            gameObject.SetActive(true);

            if (canvasGroup != null) canvasGroup.alpha = 1f;
            if (cursorImage != null && defaultSprite != null) cursorImage.sprite = defaultSprite;

            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.None;
        }

        public void HideCursor()
        {
            if (!_isActive || _isFadingOut) return;
            _isFadingOut = true;
            _fadeTimer = 0f;
        }

        public static Vector2 GetPointerScreenPosition()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                return Mouse.current.position.ReadValue();
            }
            return Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }

        private void UpdatePosition()
        {
            if (cursorRect == null) return;

            Vector2 targetScreen = GetPointerScreenPosition();
            if (!_hasInitializedPos)
            {
                _currentScreenPos = targetScreen;
                _hasInitializedPos = true;
            }
            else
            {
                float lerpT = 1f - Mathf.Exp(-positionSmoothSpeed * Time.unscaledDeltaTime);
                _currentScreenPos = Vector2.Lerp(_currentScreenPos, targetScreen, lerpT);
            }

            if (_parentCanvas != null && _parentCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                cursorRect.position = _currentScreenPos;
            }
            else if (_parentCanvas != null)
            {
                RectTransform canvasRect = _parentCanvas.transform as RectTransform;
                if (canvasRect != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        canvasRect, _currentScreenPos, _uiCamera, out Vector2 localPoint))
                {
                    cursorRect.localPosition = localPoint;
                }
            }
        }

        private void UpdateVisuals()
        {
            float lerpT = 1f - Mathf.Exp(-stateLerpSpeed * Time.unscaledDeltaTime);

            if (cursorRect != null)
            {
                Vector2 targetSize = _isHovering ? hoverSize : defaultSize;
                cursorRect.sizeDelta = Vector2.Lerp(cursorRect.sizeDelta, targetSize, lerpT);
            }

            if (cursorImage != null)
            {
                Color targetColor = _isHovering ? hoverColor : defaultColor;
                cursorImage.color = Color.Lerp(cursorImage.color, targetColor, lerpT);
            }
        }
    }
}
