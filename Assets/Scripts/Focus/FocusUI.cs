// Assets/Scripts/Focus/FocusUI.cs
using UnityEngine;
using UnityEngine.UI;
using Combat.Settings;

/// <summary>
/// Вертикальный HUD-индикатор шкалы ячеек слева на экране.
/// Отображает 2D-симуляцию жидкости (#C9FF00 при наливании сверху, #9400FF при полном заполнении ячейки)
/// и динамически перестраивается при изменении количества ячеек во время игры.
/// </summary>
public class FocusUI : MonoBehaviour
{
    [Header("Настройки вертикальной шкалы жидкости")]
    [Tooltip("Масштаб пикселей симуляции в UI-пиксели (при 6 ячейках дает ~71x400 px)")]
    [Range(0.75f, 2.0f)]
    [SerializeField] private float displayPixelScale = 1.15f;

    [Tooltip("Цвет льющейся и частично заполненной жидкости (#C9FF00)")]
    [SerializeField] private Color pouringLiquidColor = new Color(201f / 255f, 1f, 0f, 1f);

    [Tooltip("Цвет полностью заполненной готовой ячейки (#9400FF)")]
    [SerializeField] private Color filledPurpleColor = new Color(148f / 255f, 0f, 1f, 1f);

    [Tooltip("Цвет рамки и перегородок (#040406)")]
    [SerializeField] private Color frameColor = new Color(4f / 255f, 4f / 255f, 6f / 255f, 1f);

    [Tooltip("Цвет пустых стеклянных ячеек")]
    [SerializeField] private Color emptyChamberColor = new Color(0.055f, 0.065f, 0.085f, 0.90f);

    [Header("Legacy UI Ссылки (скрываются автоматически)")]
    public Image image;
    public Image backgroundImage;
    public Image glowAuraImage;
    public Text percentText;
    public Color normalColor = new Color(0.79f, 1.0f, 0.0f, 1.0f);
    public Color normalBgColor = new Color(0.02f, 0.02f, 0.03f, 0.92f);
    public Color fullColor = new Color(0.58f, 0.0f, 1.0f, 1.0f);
    public Color fullGlowColor = new Color(0.58f, 0.0f, 1.0f, 0.55f);
    public Color fullBgColor = new Color(0.04f, 0.02f, 0.06f, 0.95f);

    private RectTransform _rectTransform;
    private RawImage _liquidRawImage;
    private RectTransform _liquidRawRt;
    private RawImage _glowBackdrop;
    private RectTransform _glowBackdropRt;
    private Texture2D _glowTex;

    private FocusLiquidSimulation _sim;
    private FocusManager _boundManager;
    private Rigidbody2D _playerRb;
    private Vector2 _prevPlayerVel;
    private bool _hasPrevVel;

    private Vector2 _baseAnchoredPos = new Vector2(28f, -140f);
    private float _baseScale = 1.0f;
    private float _punchScale = 1.0f;
    private float _shakeTimer;
    private float _warningGlowTimer;
    private float _playerSearchCooldown;

    private void Awake()
    {
        _rectTransform = GetComponent<RectTransform>();
        DisableLegacyHorizontalVisuals();
        EnsureLiquidVisualHierarchy();
        ApplyCurrentSettings();
    }

    private void OnEnable()
    {
        DisableLegacyHorizontalVisuals();
        EnsureLiquidVisualHierarchy();
        ApplyCurrentSettings();
        BindManager();
    }

    private void Start()
    {
        DisableLegacyHorizontalVisuals();
        ApplyCurrentSettings();
        BindManager();
    }

    private void OnDisable()
    {
        UnbindManager();
    }

    private void OnDestroy()
    {
        UnbindManager();
        if (_sim != null)
        {
            _sim.Dispose();
            _sim = null;
        }
        if (_glowTex != null)
        {
            if (Application.isPlaying) Destroy(_glowTex);
            else DestroyImmediate(_glowTex);
            _glowTex = null;
        }
    }

    private void DisableLegacyHorizontalVisuals()
    {
        if (backgroundImage == null) backgroundImage = GetComponent<Image>();
        if (backgroundImage != null) backgroundImage.enabled = false;

        var rootOutline = GetComponent<Outline>();
        if (rootOutline != null) rootOutline.enabled = false;

        var mask = GetComponent<Mask>();
        if (mask != null) mask.enabled = false;

        var rectMask = GetComponent<RectMask2D>();
        if (rectMask != null) rectMask.enabled = false;

        if (image != null && image.gameObject != gameObject)
        {
            image.gameObject.SetActive(false);
        }
        if (glowAuraImage != null && glowAuraImage.gameObject != gameObject)
        {
            glowAuraImage.gameObject.SetActive(false);
        }
        if (percentText != null && percentText.gameObject != gameObject)
        {
            percentText.gameObject.SetActive(false);
        }

        string[] legacyNames = { "Fill", "FillImage", "Bar", "Label", "GlowAura" };
        for (int i = 0; i < legacyNames.Length; i++)
        {
            Transform legacy = transform.Find(legacyNames[i]);
            if (legacy != null)
            {
                legacy.gameObject.SetActive(false);
            }
        }
    }

    private void EnsureLiquidVisualHierarchy()
    {
        if (_sim == null)
        {
            int initCells = FocusManager.Instance != null ? FocusManager.Instance.MaxCells : 6;
            float units = FocusManager.Instance != null ? FocusManager.Instance.UnitsPerCell : 100f;
            _sim = new FocusLiquidSimulation(initCells, units);
        }

        SyncSimulationPalette();

        // Мягкий задний ореол свечения (под шкалой)
        if (_glowBackdrop == null)
        {
            Transform existingGlow = transform.Find("LiquidGlowBackdrop");
            GameObject glowObj = existingGlow != null
                ? existingGlow.gameObject
                : new GameObject("LiquidGlowBackdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            if (existingGlow == null)
            {
                glowObj.transform.SetParent(transform, false);
            }
            glowObj.transform.SetAsFirstSibling();

            _glowBackdropRt = glowObj.GetComponent<RectTransform>();
            _glowBackdropRt.anchorMin = Vector2.zero;
            _glowBackdropRt.anchorMax = Vector2.one;
            _glowBackdropRt.offsetMin = new Vector2(-14f, -14f);
            _glowBackdropRt.offsetMax = new Vector2(14f, 14f);

            _glowBackdrop = glowObj.GetComponent<RawImage>();
            _glowBackdrop.texture = GetOrCreateGlowTexture();
            _glowBackdrop.raycastTarget = false;
            _glowBackdrop.color = new Color(filledPurpleColor.r, filledPurpleColor.g, filledPurpleColor.b, 0f);
        }

        // Основной RawImage процедурной симуляции воды
        if (_liquidRawImage == null)
        {
            Transform existingRaw = transform.Find("LiquidCellCanvas");
            GameObject rawObj = existingRaw != null
                ? existingRaw.gameObject
                : new GameObject("LiquidCellCanvas", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            if (existingRaw == null)
            {
                rawObj.transform.SetParent(transform, false);
            }

            _liquidRawRt = rawObj.GetComponent<RectTransform>();
            _liquidRawRt.anchorMin = Vector2.zero;
            _liquidRawRt.anchorMax = Vector2.one;
            _liquidRawRt.offsetMin = Vector2.zero;
            _liquidRawRt.offsetMax = Vector2.zero;

            _liquidRawImage = rawObj.GetComponent<RawImage>();
            _liquidRawImage.raycastTarget = false;
            _liquidRawImage.color = Color.white;
        }

        _liquidRawImage.texture = _sim.Texture;
        UpdateContainerSize();
    }

    private void SyncSimulationPalette()
    {
        if (_sim == null) return;
        _sim.PouringColor = pouringLiquidColor;
        _sim.FilledPurpleColor = filledPurpleColor;
        _sim.FrameColor = frameColor;
        _sim.EmptyChamberColor = emptyChamberColor;
    }

    private void UpdateContainerSize()
    {
        if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
        if (_rectTransform == null || _sim == null) return;

        float scale = Mathf.Clamp(displayPixelScale, 0.75f, 2.0f);
        _rectTransform.sizeDelta = new Vector2(_sim.Width * scale, _sim.Height * scale);
        if (_liquidRawImage != null)
        {
            _liquidRawImage.texture = _sim.Texture;
        }
    }

    private void BindManager()
    {
        FocusManager mgr = FocusManager.Instance;
        if (mgr == null || _boundManager == mgr) return;

        UnbindManager();
        _boundManager = mgr;
        _boundManager.OnLiquidPoured += HandleLiquidPoured;
        _boundManager.OnCellsConsumed += HandleCellsConsumed;
        _boundManager.OnMaxCellsChanged += HandleMaxCellsChanged;
        _boundManager.OnInsufficientCells += HandleInsufficientCells;
        _boundManager.OnVisualResetSnap += HandleVisualResetSnap;

        if (_sim != null)
        {
            _sim.SetCellCount(_boundManager.MaxCells);
            _sim.SnapToLogicalUnits(_boundManager.focusPercent, _boundManager.UnitsPerCell);
            UpdateContainerSize();
        }
    }

    private void UnbindManager()
    {
        if (_boundManager == null) return;
        _boundManager.OnLiquidPoured -= HandleLiquidPoured;
        _boundManager.OnCellsConsumed -= HandleCellsConsumed;
        _boundManager.OnMaxCellsChanged -= HandleMaxCellsChanged;
        _boundManager.OnInsufficientCells -= HandleInsufficientCells;
        _boundManager.OnVisualResetSnap -= HandleVisualResetSnap;
        _boundManager = null;
    }

    private void HandleLiquidPoured(float amount)
    {
        if (_sim == null || _boundManager == null) return;
        _sim.EnqueueTopPour(amount, _boundManager.focusPercent, _boundManager.UnitsPerCell);
    }

    private void HandleCellsConsumed(int count)
    {
        if (_sim == null || _boundManager == null) return;
        _sim.SyncLogicalTarget(_boundManager.focusPercent, _boundManager.UnitsPerCell, cellsConsumed: true);
        _punchScale = 1.07f;
    }

    private void HandleMaxCellsChanged(int newMaxCells)
    {
        if (_sim == null || _boundManager == null) return;
        _sim.SetCellCount(newMaxCells);
        _sim.SyncLogicalTarget(_boundManager.focusPercent, _boundManager.UnitsPerCell, cellsConsumed: false);
        UpdateContainerSize();
        _punchScale = 1.09f;
    }

    private void HandleInsufficientCells(int requiredCells)
    {
        _sim?.TriggerInsufficientCellsFlash(requiredCells);
        _shakeTimer = 0.28f;
        _warningGlowTimer = 0.35f;
    }

    private void HandleVisualResetSnap()
    {
        if (_sim == null || _boundManager == null) return;
        _sim.SetCellCount(_boundManager.MaxCells);
        _sim.SnapToLogicalUnits(_boundManager.focusPercent, _boundManager.UnitsPerCell);
        UpdateContainerSize();
    }

    /// <summary>
    /// Применяет масштаб и положение вертикальной шкалы (Pivot и Anchors = Top-Left).
    /// </summary>
    public void ApplySettings(float scale, float posX, float posY)
    {
        _baseScale = Mathf.Clamp(scale, 0.5f, 2.5f);
        _baseAnchoredPos = new Vector2(posX, -posY);

        if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
        if (_rectTransform != null)
        {
            _rectTransform.anchorMin = new Vector2(0f, 1f);
            _rectTransform.anchorMax = new Vector2(0f, 1f);
            _rectTransform.pivot = new Vector2(0f, 1f);
            _rectTransform.anchoredPosition = _baseAnchoredPos;
            _rectTransform.localScale = new Vector3(_baseScale, _baseScale, 1f);
        }
    }

    public void ApplyCurrentSettings()
    {
        if (CombatSettingsManager.Instance != null && CombatSettingsManager.Instance.CurrentSettings != null)
        {
            var s = CombatSettingsManager.Instance.CurrentSettings;
            ApplySettings(s.focusBarScale, s.focusBarPosX, s.focusBarPosY);
        }
        else
        {
            ApplySettings(1.0f, 28f, 140f);
        }
    }

    private void Update()
    {
        if (_boundManager == null && FocusManager.Instance != null)
        {
            BindManager();
        }
        if (_sim == null)
        {
            EnsureLiquidVisualHierarchy();
        }

        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0005f, 0.033f);

        // Отслеживаем инерцию движения персонажа для реалистичного плеска воды
        SamplePlayerInertia(dt);

        if (_boundManager != null)
        {
            if (_sim.CellCount != _boundManager.MaxCells)
            {
                HandleMaxCellsChanged(_boundManager.MaxCells);
            }

            bool aiming = _boundManager.isFocusActive;
            int topPurpleIdx = _boundManager.FilledCells - 1;
            _sim.SetAimReservation(aiming, topPurpleIdx, _boundManager.FocusAimRemaining01);
        }

        SyncSimulationPalette();
        _sim.StepAndRender(dt);

        if (_liquidRawImage != null && _liquidRawImage.texture != _sim.Texture)
        {
            _liquidRawImage.texture = _sim.Texture;
        }

        UpdatePunchAndShake(dt);
        UpdateBackdropGlow(dt);
    }

    private void SamplePlayerInertia(float dt)
    {
        if (_playerRb == null)
        {
            _playerSearchCooldown -= dt;
            if (_playerSearchCooldown <= 0f)
            {
                _playerSearchCooldown = 0.4f;
                var pObj = GameObject.FindWithTag("Player");
                if (pObj != null) _playerRb = pObj.GetComponent<Rigidbody2D>();
                if (_playerRb == null && _boundManager != null)
                {
                    var pTransform = _boundManager.GetPlayer();
                    if (pTransform != null) _playerRb = pTransform.GetComponent<Rigidbody2D>();
                }
            }
            return;
        }

        Vector2 vel = _playerRb.linearVelocity;
        if (_hasPrevVel)
        {
            Vector2 dv = (vel - _prevPlayerVel) / Mathf.Max(0.008f, dt);
            _sim.AddInertialSlosh(dv.x * 0.14f + vel.x * 0.18f, dv.y * 0.09f);
        }
        _prevPlayerVel = vel;
        _hasPrevVel = true;
    }

    private void UpdatePunchAndShake(float dt)
    {
        if (_rectTransform == null) return;

        if (_punchScale > 1.001f)
        {
            _punchScale = Mathf.Lerp(_punchScale, 1.0f, dt * 11f);
            float effective = _baseScale * _punchScale;
            _rectTransform.localScale = new Vector3(effective, effective, 1f);
        }
        else if (Mathf.Abs(_rectTransform.localScale.x - _baseScale) > 0.001f)
        {
            _rectTransform.localScale = new Vector3(_baseScale, _baseScale, 1f);
        }

        if (_shakeTimer > 0f)
        {
            _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
            float amp = 6.5f * (_shakeTimer / 0.28f);
            float offsetX = Mathf.Sin(Time.unscaledTime * 68f) * amp;
            _rectTransform.anchoredPosition = _baseAnchoredPos + new Vector2(offsetX, 0f);
        }
        else if ((_rectTransform.anchoredPosition - _baseAnchoredPos).sqrMagnitude > 0.01f)
        {
            _rectTransform.anchoredPosition = _baseAnchoredPos;
        }
    }

    private void UpdateBackdropGlow(float dt)
    {
        if (_glowBackdrop == null) return;

        if (_warningGlowTimer > 0f)
        {
            _warningGlowTimer = Mathf.Max(0f, _warningGlowTimer - dt);
            float w = _warningGlowTimer / 0.35f;
            _glowBackdrop.color = new Color(1f, 0.2f, 0.32f, 0.52f * w);
            return;
        }

        int filled = _boundManager != null ? _boundManager.FilledCells : 0;
        int maxC = _boundManager != null ? Mathf.Max(1, _boundManager.MaxCells) : 6;
        float ratio = filled / (float)maxC;
        float pulse = filled > 0 ? (0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 2.6f)) : 0f;
        float targetAlpha = filled > 0 ? Mathf.Lerp(0.14f, 0.42f, ratio) * pulse : 0f;

        Color targetCol = _boundManager != null && _boundManager.isFocusActive
            ? Color.Lerp(filledPurpleColor, Color.white, 0.25f)
            : filledPurpleColor;
        targetCol.a = targetAlpha;

        _glowBackdrop.color = Color.Lerp(_glowBackdrop.color, targetCol, dt * 8f);
    }

    private Texture2D GetOrCreateGlowTexture()
    {
        if (_glowTex != null) return _glowTex;

        const int gw = 32;
        const int gh = 64;
        _glowTex = new Texture2D(gw, gh, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < gh; y++)
        {
            float ny = Mathf.Abs((y / (float)(gh - 1)) * 2f - 1f);
            for (int x = 0; x < gw; x++)
            {
                float nx = Mathf.Abs((x / (float)(gw - 1)) * 2f - 1f);
                float boxDist = Mathf.Max(0f, Mathf.Sqrt(nx * nx * 0.72f + ny * ny * 0.28f));
                float a = Mathf.Clamp01(1f - boxDist);
                _glowTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        _glowTex.Apply();
        return _glowTex;
    }

    /// <summary>
    /// Удобный доступ к текущей текстуре для верификации и отладки.
    /// </summary>
    public FocusLiquidSimulation Simulation => _sim;
}
