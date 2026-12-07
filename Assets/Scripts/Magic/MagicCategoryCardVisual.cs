// Assets/Scripts/Magic/MagicCategoryCardVisual.cs
using System.Collections.Generic;
using UnityEngine;
using Fencing;

namespace Magic
{
    /// <summary>
    /// Карточки категорий магии над головой персонажа (в стиле Твистед Фейта из LoL):
    /// отображают 3 карты веером (активная по центру + две соседние по бокам),
    /// название категории и текущую введённую комбинацию (Q/E/R + ПКМ).
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicCategoryCardVisual : MonoBehaviour
    {
        [Header("--- Расположение и размер ---")]
        [Tooltip("Смещение веера карточек относительно игрока (выше полоски выносливости)")]
        [SerializeField] private Vector3 cardOffset = new Vector3(0f, 2.25f, 0f);

        [Tooltip("Размер активной центральной карты в мировых единицах")]
        [SerializeField] private Vector2 activeCardSize = new Vector2(0.56f, 0.78f);

        [Tooltip("Масштаб боковых карт относительно центральной")]
        [SerializeField] private float sideCardScale = 0.68f;

        [Tooltip("Горизонтальное смещение боковых карт")]
        [SerializeField] private float sideCardSpreadX = 0.36f;

        [Tooltip("Угол наклона боковых карт в градусах")]
        [SerializeField] private float sideCardTiltDeg = 16f;

        [Header("--- Анимация ---")]
        [SerializeField] private float bobAmplitude = 0.055f;
        [SerializeField] private float bobSpeed = 3.2f;
        [SerializeField] private bool showOnlyInMagicStance = false;

        private PlayerMagicManager _magicManager;
        private FencingWheel _wheel;

        private GameObject _rootObj;
        private GameObject _centerCardObj;
        private GameObject _leftCardObj;
        private GameObject _rightCardObj;

        private SpriteRenderer _centerGlowSr;
        private SpriteRenderer _centerBorderSr;
        private SpriteRenderer _centerFillSr;
        private SpriteRenderer _centerIconSr;
        private SpriteRenderer _centerPipTopSr;
        private SpriteRenderer _centerPipBottomSr;

        private SpriteRenderer _leftBorderSr;
        private SpriteRenderer _leftFillSr;
        private SpriteRenderer _leftIconSr;

        private SpriteRenderer _rightBorderSr;
        private SpriteRenderer _rightFillSr;
        private SpriteRenderer _rightIconSr;

        private TextMesh _categoryLabelText;
        private TextMesh _comboText;

        private float _switchPunchTimer;
        private float _feedbackFlashTimer;
        private Color _feedbackFlashColor = Color.white;
        private float _shakeTimer;
        private bool _isBuilt;

        private static Sprite _cardBorderSprite;
        private static Sprite _cardFillSprite;
        private static Sprite _cardGlowSprite;
        private static Sprite _pipSprite;

        private void Awake()
        {
            EnsureReferences();
            BuildCardVisuals();
        }

        private void OnEnable()
        {
            EnsureReferences();
            SubscribeEvents();
            RefreshDisplay();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void Start()
        {
            EnsureReferences();
            SubscribeEvents();
            RefreshDisplay();
        }

        private void SubscribeEvents()
        {
            if (_magicManager != null)
            {
                _magicManager.OnCategoryChanged -= HandleCategoryChanged;
                _magicManager.OnCategoryChanged += HandleCategoryChanged;
                _magicManager.OnInputBufferChanged -= HandleInputBufferChanged;
                _magicManager.OnInputBufferChanged += HandleInputBufferChanged;
                _magicManager.OnSpellCastSucceeded -= HandleSpellSucceeded;
                _magicManager.OnSpellCastSucceeded += HandleSpellSucceeded;
                _magicManager.OnSpellCastFailed -= HandleSpellFailed;
                _magicManager.OnSpellCastFailed += HandleSpellFailed;
            }

            if (_wheel != null)
            {
                _wheel.OnStanceChanged -= HandleStanceChanged;
                _wheel.OnStanceChanged += HandleStanceChanged;
            }
        }

        private void UnsubscribeEvents()
        {
            if (_magicManager != null)
            {
                _magicManager.OnCategoryChanged -= HandleCategoryChanged;
                _magicManager.OnInputBufferChanged -= HandleInputBufferChanged;
                _magicManager.OnSpellCastSucceeded -= HandleSpellSucceeded;
                _magicManager.OnSpellCastFailed -= HandleSpellFailed;
            }

            if (_wheel != null)
            {
                _wheel.OnStanceChanged -= HandleStanceChanged;
            }
        }

        private void EnsureReferences()
        {
            if (_magicManager == null)
            {
                _magicManager = GetComponent<PlayerMagicManager>() ?? GetComponentInParent<PlayerMagicManager>();
            }
            if (_wheel == null)
            {
                _wheel = GetComponentInChildren<FencingWheel>();
                if (_wheel == null)
                {
#if UNITY_6000_0_OR_NEWER
                    _wheel = FindAnyObjectByType<FencingWheel>();
#else
                    _wheel = FindObjectOfType<FencingWheel>();
#endif
                }
            }
        }

        private void BuildCardVisuals()
        {
            if (_isBuilt && _rootObj != null) return;

            EnsureCardSprites();

            _rootObj = new GameObject("Player_MagicCards_Visual");
            _rootObj.transform.SetParent(transform, false);
            _rootObj.transform.localPosition = cardOffset;

            CreateSideCard("LeftPreviewCard", new Vector3(-sideCardSpreadX, -0.05f, 0f), sideCardTiltDeg, 56,
                out _leftCardObj, out _leftBorderSr, out _leftFillSr, out _leftIconSr);

            CreateSideCard("RightPreviewCard", new Vector3(sideCardSpreadX, -0.05f, 0f), -sideCardTiltDeg, 56,
                out _rightCardObj, out _rightBorderSr, out _rightFillSr, out _rightIconSr);

            _centerCardObj = new GameObject("CenterActiveCard");
            _centerCardObj.transform.SetParent(_rootObj.transform, false);

            var glowObj = new GameObject("Glow");
            glowObj.transform.SetParent(_centerCardObj.transform, false);
            glowObj.transform.localScale = new Vector3(activeCardSize.x * 1.45f, activeCardSize.y * 1.38f, 1f);
            _centerGlowSr = glowObj.AddComponent<SpriteRenderer>();
            _centerGlowSr.sprite = _cardGlowSprite;
            _centerGlowSr.sortingOrder = 59;

            var borderObj = new GameObject("Border");
            borderObj.transform.SetParent(_centerCardObj.transform, false);
            borderObj.transform.localScale = new Vector3(activeCardSize.x, activeCardSize.y, 1f);
            _centerBorderSr = borderObj.AddComponent<SpriteRenderer>();
            _centerBorderSr.sprite = _cardBorderSprite;
            _centerBorderSr.sortingOrder = 60;

            var fillObj = new GameObject("Fill");
            fillObj.transform.SetParent(_centerCardObj.transform, false);
            fillObj.transform.localScale = new Vector3(activeCardSize.x * 0.87f, activeCardSize.y * 0.89f, 1f);
            _centerFillSr = fillObj.AddComponent<SpriteRenderer>();
            _centerFillSr.sprite = _cardFillSprite;
            _centerFillSr.sortingOrder = 61;

            var iconObj = new GameObject("Icon");
            iconObj.transform.SetParent(_centerCardObj.transform, false);
            iconObj.transform.localScale = Vector3.one * 0.56f;
            _centerIconSr = iconObj.AddComponent<SpriteRenderer>();
            _centerIconSr.sortingOrder = 62;

            var pipTopObj = new GameObject("PipTop");
            pipTopObj.transform.SetParent(_centerCardObj.transform, false);
            pipTopObj.transform.localPosition = new Vector3(-activeCardSize.x * 0.29f, activeCardSize.y * 0.32f, 0f);
            pipTopObj.transform.localScale = Vector3.one * 0.085f;
            _centerPipTopSr = pipTopObj.AddComponent<SpriteRenderer>();
            _centerPipTopSr.sprite = _pipSprite;
            _centerPipTopSr.sortingOrder = 63;

            var pipBotObj = new GameObject("PipBottom");
            pipBotObj.transform.SetParent(_centerCardObj.transform, false);
            pipBotObj.transform.localPosition = new Vector3(activeCardSize.x * 0.29f, -activeCardSize.y * 0.32f, 0f);
            pipBotObj.transform.localScale = Vector3.one * 0.085f;
            _centerPipBottomSr = pipBotObj.AddComponent<SpriteRenderer>();
            _centerPipBottomSr.sprite = _pipSprite;
            _centerPipBottomSr.sortingOrder = 63;

            var labelObj = new GameObject("CategoryLabel");
            labelObj.transform.SetParent(_rootObj.transform, false);
            labelObj.transform.localPosition = new Vector3(0f, activeCardSize.y * 0.5f + 0.16f, 0f);
            _categoryLabelText = labelObj.AddComponent<TextMesh>();
            _categoryLabelText.fontSize = 26;
            _categoryLabelText.characterSize = 0.042f;
            _categoryLabelText.alignment = TextAlignment.Center;
            _categoryLabelText.anchor = TextAnchor.MiddleCenter;
            _categoryLabelText.fontStyle = FontStyle.Bold;
            var labelMr = labelObj.GetComponent<MeshRenderer>();
            if (labelMr != null) labelMr.sortingOrder = 66;

            var comboObj = new GameObject("ComboText");
            comboObj.transform.SetParent(_rootObj.transform, false);
            comboObj.transform.localPosition = new Vector3(0f, -(activeCardSize.y * 0.5f + 0.15f), 0f);
            _comboText = comboObj.AddComponent<TextMesh>();
            _comboText.fontSize = 24;
            _comboText.characterSize = 0.038f;
            _comboText.alignment = TextAlignment.Center;
            _comboText.anchor = TextAnchor.MiddleCenter;
            _comboText.fontStyle = FontStyle.Bold;
            var comboMr = comboObj.GetComponent<MeshRenderer>();
            if (comboMr != null) comboMr.sortingOrder = 66;

            _isBuilt = true;
        }

        private void CreateSideCard(
            string objName,
            Vector3 localPos,
            float tiltZ,
            int baseSortingOrder,
            out GameObject cardObj,
            out SpriteRenderer borderSr,
            out SpriteRenderer fillSr,
            out SpriteRenderer iconSr)
        {
            cardObj = new GameObject(objName);
            cardObj.transform.SetParent(_rootObj.transform, false);
            cardObj.transform.localPosition = localPos;
            cardObj.transform.localRotation = Quaternion.Euler(0f, 0f, tiltZ);
            cardObj.transform.localScale = Vector3.one * sideCardScale;

            var borderObj = new GameObject("Border");
            borderObj.transform.SetParent(cardObj.transform, false);
            borderObj.transform.localScale = new Vector3(activeCardSize.x, activeCardSize.y, 1f);
            borderSr = borderObj.AddComponent<SpriteRenderer>();
            borderSr.sprite = _cardBorderSprite;
            borderSr.sortingOrder = baseSortingOrder;

            var fillObj = new GameObject("Fill");
            fillObj.transform.SetParent(cardObj.transform, false);
            fillObj.transform.localScale = new Vector3(activeCardSize.x * 0.87f, activeCardSize.y * 0.89f, 1f);
            fillSr = fillObj.AddComponent<SpriteRenderer>();
            fillSr.sprite = _cardFillSprite;
            fillSr.sortingOrder = baseSortingOrder + 1;

            var iconObj = new GameObject("Icon");
            iconObj.transform.SetParent(cardObj.transform, false);
            iconObj.transform.localScale = Vector3.one * 0.45f;
            iconSr = iconObj.AddComponent<SpriteRenderer>();
            iconSr.sortingOrder = baseSortingOrder + 2;
        }

        private void HandleCategoryChanged(MagicCategory newCat)
        {
            _switchPunchTimer = 1f;
            RefreshDisplay();
        }

        private void HandleInputBufferChanged(IReadOnlyList<MagicRuneKey> buffer)
        {
            RefreshDisplay();
        }

        private void HandleSpellSucceeded(BaseMagicSpell spell)
        {
            _feedbackFlashColor = new Color(0.25f, 1.0f, 0.45f, 1f);
            _feedbackFlashTimer = 1f;
            _switchPunchTimer = 0.85f;
            RefreshDisplay();
        }

        private void HandleSpellFailed(BaseMagicSpell spell, string reason)
        {
            _feedbackFlashColor = new Color(1.0f, 0.22f, 0.25f, 1f);
            _feedbackFlashTimer = 1f;
            _shakeTimer = 0.35f;
            RefreshDisplay();
        }

        private void HandleStanceChanged(StanceType stance)
        {
            RefreshDisplay();
        }

        public void RefreshDisplay()
        {
            if (!_isBuilt || _rootObj == null) return;
            EnsureReferences();

            if (_magicManager == null) return;

            MagicCategory activeCat = _magicManager.CurrentCategory;
            MagicCategory prevCat = MagicCategoryUtility.Previous(activeCat);
            MagicCategory nextCat = MagicCategoryUtility.Next(activeCat);

            bool isLocked = _magicManager.IsLockedOut;
            bool isSingleSpellLocked = _magicManager.IsRotationLocked;

            if (_leftCardObj != null) _leftCardObj.SetActive(!isSingleSpellLocked);
            if (_rightCardObj != null) _rightCardObj.SetActive(!isSingleSpellLocked);

            ApplyCardVisuals(activeCat, prevCat, nextCat, isLocked);
            UpdateTextDisplay(activeCat, isLocked);
        }

        private void ApplyCardVisuals(MagicCategory activeCat, MagicCategory prevCat, MagicCategory nextCat, bool isLocked)
        {
            Color activeBorder = MagicCategoryUtility.GetCardBorderColor(activeCat);
            Color activeAccent = MagicCategoryUtility.GetCardAccentColor(activeCat);
            Color activeFill = MagicCategoryUtility.GetCardFillColor(activeCat);

            if (isLocked)
            {
                activeBorder = new Color(0.45f, 0.45f, 0.5f, 0.65f);
                activeAccent = new Color(0.6f, 0.6f, 0.65f, 0.7f);
                activeFill = new Color(0.08f, 0.08f, 0.1f, 0.85f);
            }
            else if (_feedbackFlashTimer > 0.01f)
            {
                activeBorder = Color.Lerp(activeBorder, _feedbackFlashColor, _feedbackFlashTimer);
                activeAccent = Color.Lerp(activeAccent, _feedbackFlashColor, _feedbackFlashTimer * 0.7f);
            }

            if (_centerBorderSr != null) _centerBorderSr.color = activeBorder;
            if (_centerFillSr != null) _centerFillSr.color = activeFill;
            if (_centerPipTopSr != null) _centerPipTopSr.color = activeAccent;
            if (_centerPipBottomSr != null) _centerPipBottomSr.color = activeAccent;

            if (_centerGlowSr != null)
            {
                Color glow = activeBorder;
                bool comboReady = _magicManager != null && _magicManager.GetMatchingSpellInCurrentCategory() != null;
                glow.a = isLocked ? 0.12f : (comboReady ? 0.68f : 0.34f);
                _centerGlowSr.color = glow;
            }

            var activeSpell = _magicManager != null ? _magicManager.GetPrimarySpellForCategory(activeCat) : null;
            var matchedForIcon = _magicManager != null ? _magicManager.GetMatchingSpellInCurrentCategory() : null;
            var displaySpell = matchedForIcon ?? activeSpell;
            if (_centerIconSr != null)
            {
                _centerIconSr.sprite = displaySpell != null ? displaySpell.SpellIcon : null;
                _centerIconSr.color = isLocked ? new Color(0.55f, 0.55f, 0.6f, 0.7f) : Color.white;
                FitIconScale(_centerIconSr, 0.38f);
            }

            ApplySideCard(_leftBorderSr, _leftFillSr, _leftIconSr, prevCat, isLocked);
            ApplySideCard(_rightBorderSr, _rightFillSr, _rightIconSr, nextCat, isLocked);
        }

        private void ApplySideCard(SpriteRenderer borderSr, SpriteRenderer fillSr, SpriteRenderer iconSr, MagicCategory cat, bool isLocked)
        {
            Color border = MagicCategoryUtility.GetCardBorderColor(cat);
            Color fill = MagicCategoryUtility.GetCardFillColor(cat);
            float dim = isLocked ? 0.35f : 0.62f;

            if (borderSr != null) borderSr.color = new Color(border.r * dim, border.g * dim, border.b * dim, 0.75f);
            if (fillSr != null) fillSr.color = new Color(fill.r, fill.g, fill.b, 0.78f);

            if (iconSr != null)
            {
                var sp = _magicManager != null ? _magicManager.GetPrimarySpellForCategory(cat) : null;
                iconSr.sprite = sp != null ? sp.SpellIcon : null;
                iconSr.color = new Color(0.85f, 0.85f, 0.85f, isLocked ? 0.35f : 0.72f);
                FitIconScale(iconSr, 0.34f);
            }
        }

        private static void FitIconScale(SpriteRenderer sr, float targetWorldWidth)
        {
            if (sr == null || sr.sprite == null) return;
            float spriteW = sr.sprite.bounds.size.x;
            float spriteH = sr.sprite.bounds.size.y;
            float maxDim = Mathf.Max(0.001f, Mathf.Max(spriteW, spriteH));
            float s = targetWorldWidth / maxDim;
            sr.transform.localScale = new Vector3(s, s, 1f);
        }

        private void UpdateTextDisplay(MagicCategory activeCat, bool isLocked)
        {
            if (_magicManager == null) return;

            if (_categoryLabelText != null)
            {
                _categoryLabelText.text = MagicCategoryUtility.GetDisplayName(activeCat);
                Color labelCol = isLocked
                    ? new Color(0.65f, 0.65f, 0.7f, 0.85f)
                    : MagicCategoryUtility.GetCardAccentColor(activeCat);
                _categoryLabelText.color = labelCol;
            }

            if (_comboText == null) return;

            if (isLocked)
            {
                _comboText.text = $"КД {_magicManager.LockoutTimeRemaining:F1}с";
                _comboText.color = new Color(1f, 0.38f, 0.38f, 0.95f);
                return;
            }

            var buffer = _magicManager.CurrentInputBuffer;
            var primarySpell = _magicManager.GetPrimarySpellForCategory(activeCat);
            var matchedSpell = _magicManager.GetMatchingSpellInCurrentCategory();

            if (buffer == null || buffer.Count == 0)
            {
                string hint = _magicManager != null ? _magicManager.GetCategoryComboHint(activeCat) : "";
                if (string.IsNullOrEmpty(hint) && primarySpell != null) hint = primarySpell.GetComboDisplayString();
                _comboText.text = hint;
                Color hintCol = MagicCategoryUtility.GetCardAccentColor(activeCat);
                hintCol.a = 0.75f;
                _comboText.color = hintCol;
            }
            else
            {
                var parts = new string[buffer.Count];
                for (int i = 0; i < buffer.Count; i++)
                {
                    parts[i] = MagicCategoryUtility.GetRuneLabel(buffer[i]);
                }

                string joined = string.Join(" ", parts);
                if (matchedSpell != null)
                {
                    _comboText.text = $"{joined}  [ПКМ]";
                    _comboText.color = new Color(0.35f, 1.0f, 0.55f, 1f);
                }
                else
                {
                    _comboText.text = joined;
                    _comboText.color = Color.white;
                }
            }
        }

        private void Update()
        {
            if (!_isBuilt || _rootObj == null) return;
            EnsureReferences();

            bool shouldShow = ShouldShowCards();
            if (_rootObj.activeSelf != shouldShow)
            {
                _rootObj.SetActive(shouldShow);
            }
            if (!shouldShow) return;

            if (_switchPunchTimer > 0f)
            {
                _switchPunchTimer = Mathf.Max(0f, _switchPunchTimer - Time.deltaTime * 5.5f);
            }
            if (_feedbackFlashTimer > 0f)
            {
                _feedbackFlashTimer = Mathf.Max(0f, _feedbackFlashTimer - Time.deltaTime * 3.2f);
                ApplyCardVisuals(
                    _magicManager.CurrentCategory,
                    MagicCategoryUtility.Previous(_magicManager.CurrentCategory),
                    MagicCategoryUtility.Next(_magicManager.CurrentCategory),
                    _magicManager.IsLockedOut
                );
            }
            if (_shakeTimer > 0f)
            {
                _shakeTimer = Mathf.Max(0f, _shakeTimer - Time.deltaTime);
            }

            if (_magicManager != null && _magicManager.IsLockedOut)
            {
                UpdateTextDisplay(_magicManager.CurrentCategory, true);
            }

            float bobY = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            float shakeX = (_shakeTimer > 0f) ? Mathf.Sin(Time.time * 55f) * 0.08f * (_shakeTimer / 0.35f) : 0f;

            if (_centerCardObj != null)
            {
                float punch = 1f + Mathf.Sin(_switchPunchTimer * Mathf.PI) * 0.22f;
                bool comboReady = _magicManager != null && _magicManager.GetMatchingSpellInCurrentCategory() != null;
                float readyPulse = comboReady ? (1f + 0.06f * Mathf.Sin(Time.time * 9f)) : 1f;
                float scale = punch * readyPulse;

                _centerCardObj.transform.localPosition = new Vector3(shakeX, bobY, 0f);
                _centerCardObj.transform.localScale = new Vector3(scale, scale, 1f);
            }

            if (_leftCardObj != null)
            {
                _leftCardObj.transform.localPosition = new Vector3(-sideCardSpreadX + shakeX * 0.5f, -0.05f + bobY * 0.65f, 0f);
            }
            if (_rightCardObj != null)
            {
                _rightCardObj.transform.localPosition = new Vector3(sideCardSpreadX + shakeX * 0.5f, -0.05f + bobY * 0.65f, 0f);
            }
        }

        private void LateUpdate()
        {
            if (!_isBuilt || _rootObj == null) return;

            Vector3 lossy = transform.lossyScale;
            float signX = Mathf.Sign(lossy.x != 0f ? lossy.x : 1f);
            float signY = Mathf.Sign(lossy.y != 0f ? lossy.y : 1f);

            _rootObj.transform.localScale = new Vector3(signX, signY, 1f);
            _rootObj.transform.localPosition = cardOffset;
        }

        private bool ShouldShowCards()
        {
            if (Combat.Dialogue.DialogueManager.Instance != null && Combat.Dialogue.DialogueManager.Instance.IsDialogueActive)
            {
                return false;
            }
            if (Combat.Tutorial.PlayerCapabilityController.Instance != null && !Combat.Tutorial.PlayerCapabilityController.Instance.CanCastMagic)
            {
                return false;
            }
            if (FocusManager.Instance != null && FocusManager.Instance.isFocusActive)
            {
                return false;
            }
            bool requireMagicStance = (_magicManager == null || _magicManager.RequireMagicStance);
            if (showOnlyInMagicStance && requireMagicStance && _wheel != null && _wheel.CurrentStance != StanceType.Magic)
            {
                return false;
            }
            return true;
        }

        private static void EnsureCardSprites()
        {
            if (_cardBorderSprite == null)
            {
                _cardBorderSprite = CreateRoundedRectSprite(64, 88, 10f, 1f, 0f);
            }
            if (_cardFillSprite == null)
            {
                _cardFillSprite = CreateRoundedRectSprite(64, 88, 8f, 1f, 0f);
            }
            if (_cardGlowSprite == null)
            {
                _cardGlowSprite = CreateRoundedRectSprite(64, 88, 16f, 0.4f, 12f);
            }
            if (_pipSprite == null)
            {
                _pipSprite = CreateDiamondSprite(24);
            }
        }

        private static Sprite CreateRoundedRectSprite(int w, int h, float cornerRadius, float coreAlpha, float softEdge)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Vector2 halfSize = new Vector2(w * 0.5f - softEdge, h * 0.5f - softEdge);
            Vector2 center = new Vector2(w * 0.5f, h * 0.5f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                    Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - (halfSize - Vector2.one * cornerRadius);
                    float dist = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - cornerRadius;

                    float a;
                    if (softEdge > 0.5f)
                    {
                        a = Mathf.Clamp01(1f - Mathf.Max(0f, dist) / softEdge) * coreAlpha;
                    }
                    else
                    {
                        a = Mathf.Clamp01(0.8f - dist) * coreAlpha;
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), Mathf.Max(w, h));
        }

        private static Sprite CreateDiamondSprite(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) - half);
                    float dy = Mathf.Abs((y + 0.5f) - half);
                    float d = (dx + dy) / (half * 0.85f);
                    float a = Mathf.Clamp01((1f - d) * 4f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private void OnDestroy()
        {
            if (_rootObj != null)
            {
                Destroy(_rootObj);
            }
        }
    }
}
