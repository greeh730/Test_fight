// Assets/Scripts/Focus/FocusUI.cs
using UnityEngine;
using UnityEngine.UI;
using Combat.Settings;

/// <summary>
/// Вертикальный HUD-индикатор шкалы ячеек слева на экране.
/// Отображает 2D-симуляцию жидкости (#C9FF00 при наливании сверху, #FFE478 при полном заполнении ячейки)
/// и динамически перестраивается при изменении количества ячеек во время игры.
/// </summary>
[ExecuteAlways]
public class FocusUI : MonoBehaviour
{
    [Header("Настройки вертикальной шкалы жидкости")]
    [Tooltip("Масштаб пикселей симуляции в UI-пиксели (при 6 ячейках дает ~71x400 px)")]
    [Range(0.75f, 2.0f)]
    [SerializeField] private float displayPixelScale = 1.15f;

    [Header("Оправа Архе")]
    [SerializeField] private Sprite topFrame;
    [SerializeField] private Sprite middleFrame;
    [SerializeField] private Sprite bottomFrame;
    [SerializeField] private Combat.Cutscene.CutsceneTrigger2D revealDuringFocusLesson;

    [Tooltip("Цвет льющейся и частично заполненной жидкости (#C9FF00)")]
    [InspectorName("Частичное заполнение")]
    [SerializeField] private Color pouringLiquidColor = new Color(201f / 255f, 1f, 0f, 1f);

    [Tooltip("Цвет полностью заполненной готовой ячейки (#FFE478)")]
    [InspectorName("Готовая ячейка")]
    [SerializeField] private Color readyCellColor = new Color(1f, 228f / 255f, 120f / 255f, 1f);

    [Tooltip("Цвет рамки и перегородок (#040406)")]
    [InspectorName("Ободок ячейки")]
    [SerializeField] private Color frameColor = new Color(4f / 255f, 4f / 255f, 6f / 255f, 1f);

    [Tooltip("Цвет пустых стеклянных ячеек")]
    [InspectorName("Фон пустой ячейки")]
    [SerializeField] private Color emptyChamberColor = new Color(0.055f, 0.065f, 0.085f, 0.90f);

    private RectTransform _rectTransform;
    private RawImage _liquidRawImage;
    private RectTransform _liquidRawRt;

    private FocusLiquidSimulation _sim;
    private FocusManager _boundManager;
    private Rigidbody2D _playerRb;
    private Vector2 _prevPlayerVel;
    private bool _hasPrevVel;

    private Vector2 _baseAnchoredPos = new Vector2(28f, -140f);
    private float _baseScale = 1.0f;
    private float _punchScale = 1.0f;
    private float _shakeTimer;
    private float _playerSearchCooldown;
    private bool _previewDirty = true;

    private void OnValidate() => _previewDirty = true;

    private void OnEnable()
    {
        if (!Application.IsPlaying(gameObject))
        {
            RenderEditorPreview();
            return;
        }

        EnsureLiquidVisualHierarchy();
        UpdateLessonVisibility();
        ApplyCurrentSettings();
        BindManager();
    }

    private void Start()
    {
        if (!Application.IsPlaying(gameObject)) return;
        ApplyCurrentSettings();
        BindManager();
    }

    private void OnDisable()
    {
        UnbindManager();
        if (!Application.IsPlaying(gameObject))
        {
            if (_liquidRawImage != null) DestroyImmediate(_liquidRawImage.gameObject);
            _sim?.Dispose();
            _sim = null;
        }
    }

    private void OnDestroy()
    {
        UnbindManager();
        if (_sim != null)
        {
            _sim.Dispose();
            _sim = null;
        }
    }

    private void EnsureLiquidVisualHierarchy()
    {
        if (_sim == null)
        {
            var manager = Application.IsPlaying(gameObject) ? FocusManager.Instance : null;
            int initCells = manager != null ? manager.MaxCells : 6;
            float units = manager != null ? manager.UnitsPerCell : 100f;
            _sim = new FocusLiquidSimulation(initCells, units);
        }

        SyncSimulationPalette();

        // Основной RawImage процедурной симуляции воды
        if (_liquidRawImage == null)
        {
            Transform existingRaw = transform.Find("LiquidCellCanvas");
            GameObject rawObj = existingRaw != null
                ? existingRaw.gameObject
                : new GameObject("LiquidCellCanvas", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            if (existingRaw == null)
            {
                if (!Application.IsPlaying(gameObject)) rawObj.hideFlags = HideFlags.DontSave;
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

    private void RenderEditorPreview()
    {
        if (!_previewDirty && _liquidRawImage != null) return;
        bool initialize = _sim == null;
        EnsureLiquidVisualHierarchy();
        if (initialize) _sim.SnapToLogicalUnits(250f, 100f);
        _sim.StepAndRender(0f);
        _previewDirty = false;
    }

    private void SyncSimulationPalette()
    {
        if (_sim == null) return;
        _sim.PouringColor = pouringLiquidColor;
        _sim.ReadyCellColor = readyCellColor;
        _sim.FrameColor = frameColor;
        _sim.EmptyChamberColor = emptyChamberColor;
    }

    private void UpdateContainerSize()
    {
        if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
        if (_rectTransform == null || _sim == null) return;

        float scale = Mathf.Clamp(displayPixelScale, 0.75f, 2.0f);
        bool framed = topFrame && middleFrame && bottomFrame;
        float unit = scale * (_sim.CellPixelSize + _sim.DividerPixelSize) / 54f;
        float header = framed ? topFrame.rect.height * unit : 0f;
        float body = framed ? (_sim.CellCount - 1) * middleFrame.rect.height * unit : 0f;
        Vector2 liquidSize = new Vector2(_sim.Width, _sim.Height) * scale;
        Vector2 containerSize = framed
            ? new Vector2(topFrame.rect.width * unit, header + body + bottomFrame.rect.height * unit)
            : liquidSize;
        if (_rectTransform.sizeDelta != containerSize) _rectTransform.sizeDelta = containerSize;
        if (_liquidRawImage != null)
        {
            _liquidRawImage.texture = _sim.Texture;
            _liquidRawRt.anchorMin = _liquidRawRt.anchorMax = _liquidRawRt.pivot = new Vector2(0.5f, 1f);
            _liquidRawRt.sizeDelta = liquidSize;
            float cellCenter = (_sim.BorderPixelSize + _sim.CellPixelSize * 0.5f) * scale;
            _liquidRawRt.anchoredPosition = framed ? Vector2.up * (cellCenter - header + 27f * unit) : Vector2.zero;

            int pieces = framed ? _sim.CellCount + 1 : 0;
            for (int i = 0; i < Mathf.Max(pieces, _liquidRawRt.childCount); i++)
            {
                if (i >= pieces)
                {
                    _liquidRawRt.GetChild(i).gameObject.SetActive(false);
                    continue;
                }
                Image image;
                if (i < _liquidRawRt.childCount)
                    image = _liquidRawRt.GetChild(i).GetComponent<Image>();
                else
                {
                    var piece = new GameObject("Оправа Архе", typeof(RectTransform), typeof(Image));
                    piece.hideFlags = HideFlags.DontSave;
                    piece.transform.SetParent(_liquidRawRt, false);
                    image = piece.GetComponent<Image>();
                    image.raycastTarget = false;
                }
                image.gameObject.SetActive(true);
                image.sprite = i == 0 ? topFrame : i == pieces - 1 ? bottomFrame : middleFrame;
                RectTransform rt = image.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = image.sprite.rect.size * unit;
                float depth = i == 0 ? 0f : header + (i - 1) * middleFrame.rect.height * unit;
                rt.anchoredPosition = Vector2.down * (depth + _liquidRawRt.anchoredPosition.y);
            }
        }
    }

    private void BindManager()
    {
        FocusManager mgr = FocusManager.Instance;
        if (mgr == null || _boundManager == mgr) return;

        UnbindManager();
        _boundManager = mgr;
        _boundManager.OnFocusChanged += HandleFocusChanged;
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
        _boundManager.OnFocusChanged -= HandleFocusChanged;
        _boundManager.OnLiquidPoured -= HandleLiquidPoured;
        _boundManager.OnCellsConsumed -= HandleCellsConsumed;
        _boundManager.OnMaxCellsChanged -= HandleMaxCellsChanged;
        _boundManager.OnInsufficientCells -= HandleInsufficientCells;
        _boundManager.OnVisualResetSnap -= HandleVisualResetSnap;
        _boundManager = null;
    }

    private void HandleFocusChanged(float totalUnits)
    {
        if (_sim == null || _boundManager == null) return;
        _sim.SyncLogicalTarget(totalUnits, _boundManager.UnitsPerCell, cellsConsumed: false);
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
        if (!Application.IsPlaying(gameObject))
        {
            RenderEditorPreview();
            return;
        }

        if (_boundManager == null && FocusManager.Instance != null)
        {
            BindManager();
        }
        if (_sim == null)
        {
            EnsureLiquidVisualHierarchy();
        }

        UpdateLessonVisibility();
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
            int topReadyIdx = _boundManager.FilledCells - 1;
            _sim.SetAimReservation(aiming, topReadyIdx, _boundManager.FocusAimRemaining01);
        }

        SyncSimulationPalette();
        _sim.StepAndRender(dt);

        if (_liquidRawImage != null && _liquidRawImage.texture != _sim.Texture)
        {
            _liquidRawImage.texture = _sim.Texture;
        }

        UpdatePunchAndShake(dt);
    }

    private void UpdateLessonVisibility()
    {
        if (!revealDuringFocusLesson || !_liquidRawImage) return;
        bool visible = revealDuringFocusLesson.FocusHudUnlocked;
        if (_liquidRawImage.gameObject.activeSelf != visible)
            _liquidRawImage.gameObject.SetActive(visible);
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

    public FocusLiquidSimulation Simulation => _sim;
}
