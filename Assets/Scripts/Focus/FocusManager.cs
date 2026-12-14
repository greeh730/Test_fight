// Assets/Scripts/FocusManager.cs
using System;
using System.Collections;
using System.Collections.Generic;
using Fencing;
using UnityEngine;

/// <summary>
/// Менеджер ресурса шкалы фокуса (Focus).
/// Синглтон на сцене. Отвечает за накопление ресурса (при парировании и ударах),
/// расход фокуса, активацию замедления времени (timeScale), зума камеры и виньетки при ПКМ по игроку.
/// </summary>
public class FocusManager : MonoBehaviour
{
    private readonly Combat.Props.BreakableTerrainTile.Strike terrainStrike = new Combat.Props.BreakableTerrainTile.Strike();
    private static FocusManager instance;

    public static FocusManager Instance
    {
        get
        {
            if (instance == null)
            {
#if UNITY_6000_0_OR_NEWER
                instance = FindAnyObjectByType<FocusManager>();
#else
                instance = FindObjectOfType<FocusManager>();
#endif
                if (instance == null)
                {
                    GameObject go = new GameObject("FocusManager");
                    instance = go.AddComponent<FocusManager>();
                }
            }
            return instance;
        }
        private set => instance = value;
    }

    [Header("Параметры ячеек и жидкости (Единый ресурс)")]
    [Tooltip("Количество ячеек в вертикальной шкале (можно менять динамически во время игры)")]
    [Range(1, FocusLiquidSimulation.MaxSupportedCells)]
    public int maxCells = 1;

    [Tooltip("Количество единиц жидкости для заполнения одной ячейки (100 = 1 ячейка)")]
    [Min(10f)]
    public float unitsPerCell = 100f;

    [Tooltip("Начальное количество полных фиолетовых ячеек при старте")]
    [Range(0, FocusLiquidSimulation.MaxSupportedCells)]
    public int startingFilledCells = 1;

    [Tooltip("Сколько полных фиолетовых ячеек тратится на удар в режиме фокуса")]
    [Min(1)]
    public int focusStrikeCellCost = 1;

    [Tooltip("Максимальная длительность прицеливания в фокусе (в сек. реального времени), после чего ячейка тратится")]
    [Min(0.5f)]
    public float maxFocusAimDuration = 3.5f;

    [Header("Параметры ресурса фокуса (внутреннее представление)")]
    [Tooltip("Максимальный объем шкалы фокуса (автоматически = maxCells * unitsPerCell)")]
    public float maxFocus = 600f;

    [Tooltip("Порог шкалы фокуса для активации режима (автоматически = focusStrikeCellCost * unitsPerCell)")]
    public float activationThreshold = 100f;

    [Tooltip("Текущее значение жидкости в шкале (0..maxFocus)")]
    public float focusPercent = 200f;

    [Tooltip("Активен ли режим фокуса в данный момент")]
    public bool isFocusActive = false;
    public bool IsFocusActive => isFocusActive;
    public Combat.EnemyAIController2D LessonTarget { get; set; }

    [Header("Параметры состояния фокуса")]
    [Tooltip("Замедление времени в режиме фокуса (0.1–0.3)")]
    [Range(0.05f, 1f)]
    public float timeScaleInFocus = 0.2f;         // [0.1–0.3]

    [Tooltip("Множитель зума камеры в фокусе (1.3 = +30% приближение)")]
    public float cameraZoomMultiplier = 1.3f;      // +30%

    [Tooltip("Длительность перехода в секундах реального времени")]
    public float transitionDuration = 0.2f;

    [Tooltip("Устаревшая скорость утечки фокуса (не используется в дискретной системе ячеек)")]
    public float focusDrainRate = 0f;

    [Header("Эффект убийства из фокуса")]
    [Tooltip("Длительность скрин-шейка при убийстве врага из фокуса (сек).")]
    [Min(0f)]
    public float focusKillShakeDuration = 1.0f;

    [Tooltip("Сила небольшого скрин-шейка при убийстве из фокуса.")]
    [Min(0f)]
    public float focusKillShakeIntensity = 0.16f;

    [Tooltip("Длительность остановки времени при убийстве врага из фокуса (сек).")]
    [Min(0f)]
    public float focusKillTimeStopDuration = 0.5f;

    private Coroutine _killTimeStopRoutine;
    private bool _isKillTimeStopActive;

    // Состояние постепенного прорубающего свипа хитбокса вдоль линии удара
    private float _strikePrevProgress;
    private bool _strikeHitAny;
    private bool _strikeKilledAny;
    private readonly HashSet<WeakPoint> _strikeHitWeakPoints = new HashSet<WeakPoint>();
    private readonly HashSet<GameObject> _strikeHitTargets = new HashSet<GameObject>();

    [Header("UI Виньетка")]
    [Tooltip("CanvasGroup полноэкранной виньетки")]
    [SerializeField] private CanvasGroup vignetteCanvasGroup;

    [Header("Круг замаха (CircleCharge)")]
    [Tooltip("Префаб круга замаха для спавна при входе в фокус")]
    [SerializeField] private GameObject circleChargePrefab;

    private CircleCharge activeCircleCharge;
    private StrikeTrajectory activeStrikeTrajectory;
    private FocusStrikeVFX activeFocusStrikeVfx;

    [Header("VFX удара фокуса")]
    [Tooltip("Опциональные кадры удара фокуса (по умолчанию из Assets/VFX/Удары/Фокус)")]
    [SerializeField] private Sprite[] focusStrikeVfxFrames;

    [Header("Слабые точки (WeakPointSpawner)")]
    [Tooltip("Спавнер слабых точек на врагах в радиусе")]
    [SerializeField] private WeakPointSpawner weakPointSpawner;

    [Header("Параметры замаха (Tension)")]
    [Tooltip("Дистанция натяжения замаха мышью в world units")]
    public float maxStretchDistance = 2.5f;

    [Tooltip("Скорость возврата натяжения к центру")]
    public float tensionReturnSpeed = 8f;

    [Tooltip("Порог максимального замаха (0..1), при котором разрешен удар по ЛКМ")]
    [Range(0.5f, 1f)]
    public float maxTensionThreshold = 0.85f; // порог максимального замаха

    [Tooltip("Минимальное натяжение для выпуска удара (устарело, см. maxTensionThreshold)")]
    public float minTensionToStrike = 0.85f;  // для обратной совместимости

    [Header("Параметры удара вдоль линии (Strike)")]
    private Vector2 lockedStrikeDir;          // направление, зафиксированное в момент ЛКМ
    private Vector3 lockedStrikeOrigin;       // точка старта удара (край игрока)
    private bool strikeExecuting = false;
    private float strikeTimer = 0f;
    private float activeStrikeDuration;

    [Tooltip("Длительность анимации удара в секундах реального времени")]
    public float strikeDuration = 0.2f;       // длительность анимации удара

    [Tooltip("Дальность удара в world units")]
    public float strikeRange = 6f;            // дальность удара в world units

    [Tooltip("Ширина (толщина) зоны поражения удара")]
    public float strikeWidth = 1.2f;

    [Tooltip("Урон нелетального удара по слабым точкам или телу врага")]
    public float normalStrikeDamage = 35f;

    [Tooltip("Штраф фокуса при промахе")]
    public float missPenalty = 25f;

    [Tooltip("Оставаться в фокусе после нелетального (non-lethal) удара, если шкала не кончилась")]
    public bool continueFocusAfterHit = false;

    [Header("Ссылка на контроллер игрока")]
    [SerializeField] private Combat.Player.PlayerFocusController playerFocusController;


    private Collider2D playerCollider;
    private float focusActiveTimer = 0f;

    public Vector2 LockedStrikeDir => lockedStrikeDir;
    public Vector3 LockedStrikeOrigin => lockedStrikeOrigin;
    public bool IsStrikeExecuting => strikeExecuting;
    public float StrikeTimer => strikeTimer;
    public Collider2D PlayerCollider => playerCollider;
    public CircleCharge ActiveCircleCharge => activeCircleCharge;
    public StrikeTrajectory ActiveStrikeTrajectory => activeStrikeTrajectory;

    /// <summary>
    /// Событие изменения шкалы фокуса для UI и других систем.
    /// Передает актуальный объем жидкости (0..maxFocus).
    /// </summary>
    public event Action<float> OnFocusChanged;
    public event Action<float> OnLiquidPoured;
    public event Action<int> OnCellsConsumed;
    public event Action<int> OnMaxCellsChanged;
    public event Action<int> OnInsufficientCells;
    public event Action OnVisualResetSnap;

    public int MaxCells => Mathf.Clamp(maxCells, 1, FocusLiquidSimulation.MaxSupportedCells);
    public float UnitsPerCell => Mathf.Max(10f, unitsPerCell);
    public int FocusStrikeCellCost => Mathf.Clamp(focusStrikeCellCost, 1, MaxCells);
    public int FilledCells => Mathf.Clamp(Mathf.FloorToInt((focusPercent + 0.001f) / UnitsPerCell), 0, MaxCells);
    public float ActiveCellFill01 => FilledCells >= MaxCells
        ? 1f
        : Mathf.Clamp01((focusPercent - FilledCells * UnitsPerCell) / UnitsPerCell);
    public float FocusAimRemaining01 => maxFocusAimDuration > 0.01f
        ? Mathf.Clamp01(_aimStamina / maxFocusAimDuration)
        : 1f;

    private Coroutine vignetteRoutine;
    private float _aimStamina = 3.5f;
    private float _lastParryRewardTime = -10f;
    private float _lastDodgeRewardTime = -10f;
    private float _lastInsufficientNotifyTime = -10f;

    private void RecalculateBounds()
    {
        maxCells = Mathf.Clamp(maxCells, 1, FocusLiquidSimulation.MaxSupportedCells);
        unitsPerCell = Mathf.Max(10f, unitsPerCell);
        focusStrikeCellCost = Mathf.Clamp(focusStrikeCellCost, 1, maxCells);
        maxFocus = maxCells * unitsPerCell;
        activationThreshold = focusStrikeCellCost * unitsPerCell;
        focusPercent = Mathf.Clamp(focusPercent, 0f, maxFocus);
    }

    public bool HasCells(int requiredCells)
    {
        if (LessonTarget) return true;
        if (requiredCells <= 0) return true;
        return FilledCells >= requiredCells;
    }

    public bool TryConsumeCells(int count)
    {
        if (LessonTarget) return true;
        if (count <= 0) return true;
        RecalculateBounds();

        if (FilledCells < count)
        {
            NotifyInsufficientCells(count);
            return false;
        }

        // Важно: списываем целые ячейки (count * unitsPerCell), сохраняя частичный #C9FF00 остаток сверху!
        float consumeAmount = count * unitsPerCell;
        focusPercent = Mathf.Clamp(focusPercent - consumeAmount, 0f, maxFocus);

        OnCellsConsumed?.Invoke(count);
        OnFocusChanged?.Invoke(focusPercent);
        return true;
    }

    public void NotifyInsufficientCells(int requiredCells)
    {
        int req = Mathf.Max(1, requiredCells);
        if (Time.unscaledTime - _lastInsufficientNotifyTime >= 0.35f)
        {
            _lastInsufficientNotifyTime = Time.unscaledTime;
            OnInsufficientCells?.Invoke(req);

            var p = GetPlayer();
            Vector3 pos = (p != null ? p.position : transform.position) + Vector3.up * 1.55f;
            string msg = req == 1 ? "Нужна 1 ячейка!" : $"Нужно ячеек: {req}!";
            Combat.Common.CombatFloatingText.Spawn(pos, msg, new Color(0.82f, 0.38f, 1f, 1f), 0.95f);
        }
    }

    public void CompleteFocusLesson()
    {
        SetMaxCells(Combat.Props.ArcheCellPickup.UnlockedCapacity);
        RestoreFocusToFull();
    }

    public void SetMaxCells(int newMaxCells, bool preserveLiquid = true)
    {
        int clamped = Mathf.Clamp(newMaxCells, 1, FocusLiquidSimulation.MaxSupportedCells);
        if (clamped == maxCells && Mathf.Approximately(maxFocus, clamped * UnitsPerCell)) return;

        maxCells = clamped;
        maxFocus = maxCells * UnitsPerCell;
        activationThreshold = focusStrikeCellCost * UnitsPerCell;
        focusPercent = preserveLiquid ? Mathf.Clamp(focusPercent, 0f, maxFocus) : Mathf.Clamp(startingFilledCells * UnitsPerCell, 0f, maxFocus);

        OnMaxCellsChanged?.Invoke(maxCells);
        OnFocusChanged?.Invoke(focusPercent);
    }

    public void AddMaxCells(int delta, bool fillAddedCells = false)
    {
        int prev = MaxCells;
        SetMaxCells(prev + delta, preserveLiquid: true);
        int gained = MaxCells - prev;
        if (fillAddedCells && gained > 0)
        {
            AddFocus(gained * UnitsPerCell);
        }
    }

    public void EnsureMinimumCells(int minCells, bool instantVisual = true)
    {
        int clampedMin = Mathf.Clamp(minCells, 0, MaxCells);
        float minUnits = clampedMin * UnitsPerCell;
        if (focusPercent < minUnits)
        {
            if (instantVisual)
            {
                SetFocus(minUnits, instantVisual: true);
            }
            else
            {
                AddFocus(minUnits - focusPercent);
            }
        }
    }

    /// <summary>
    /// Применяет параметры фокуса из инспектора игрока (PlayerFocusController).
    /// </summary>
    public void ApplyPlayerConfig(Combat.Player.PlayerFocusController config)
    {
        if (config == null) return;
        playerFocusController = config;

        int prevMaxCells = maxCells;
        maxCells = LessonTarget != null ? 1 : Combat.Props.ArcheCellPickup.UnlockedCapacity;
        unitsPerCell = Mathf.Max(10f, config.UnitsPerCell);
        startingFilledCells = Mathf.Clamp(config.StartingFilledCells, 0, maxCells);
        focusStrikeCellCost = Mathf.Clamp(config.FocusStrikeCellCost, 1, maxCells);
        maxFocusAimDuration = Mathf.Max(0.5f, config.MaxFocusAimDuration);


        focusDrainRate = config.FocusDrainRate;
        timeScaleInFocus = config.TimeScaleInFocus;
        cameraZoomMultiplier = config.CameraZoomMultiplier;
        transitionDuration = config.TransitionDuration;

        maxStretchDistance = config.MaxStretchDistance;
        maxTensionThreshold = config.MaxTensionThreshold;
        tensionReturnSpeed = config.TensionReturnSpeed;

        strikeRange = config.StrikeRange;
        strikeWidth = config.StrikeWidth;
        strikeDuration = config.StrikeDuration;
        normalStrikeDamage = config.NormalStrikeDamage;
        missPenalty = config.MissPenalty;
        continueFocusAfterHit = config.ContinueFocusAfterHit;

        playerHoverRadius = config.PlayerHoverRadius;

        RecalculateBounds();
        _aimStamina = maxFocusAimDuration;

        if (maxCells != prevMaxCells)
        {
            OnMaxCellsChanged?.Invoke(maxCells);
        }
        OnFocusChanged?.Invoke(focusPercent);
    }

    /// <summary>
    /// Автоматически находит PlayerFocusController на игроке в сцене и синхронизирует настройки.
    /// </summary>
    public void EnsurePlayerConfig()
    {
        if (playerFocusController != null)
        {
            ApplyPlayerConfig(playerFocusController);
            return;
        }

        var playerObj = GameObject.FindWithTag("Player");
        if (playerObj != null)
        {
            var pfc = playerObj.GetComponent<Combat.Player.PlayerFocusController>();
            if (pfc != null)
            {
                ApplyPlayerConfig(pfc);
            }
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        maxCells = Combat.Props.ArcheCellPickup.UnlockedCapacity;
        RecalculateBounds();
        focusPercent = Mathf.Clamp(startingFilledCells * UnitsPerCell, 0f, maxFocus);
        _aimStamina = maxFocusAimDuration;

        EnsurePlayerConfig();
        EnsureVignetteReference();
        EnsurePlayerCollider();
    }

    private void Start()
    {
        EnsurePlayerConfig();
        EnsurePlayerCollider();
    }

    public void NotifyParry()
    {
        if (Time.unscaledTime - _lastParryRewardTime < 0.12f) return;
        _lastParryRewardTime = Time.unscaledTime;
        AddFocus(0.5f * UnitsPerCell);
    }

    public void NotifyDodge(Vector3? worldPos = null)
    {
        if (Time.unscaledTime - _lastDodgeRewardTime < 0.55f) return;
        _lastDodgeRewardTime = Time.unscaledTime;

        Vector3 spawnPos = worldPos ?? (GetPlayer() != null ? GetPlayer().position : transform.position);
        Combat.Common.CombatFloatingText.Spawn(spawnPos + Vector3.up * 1.35f, "УКЛОНЕНИЕ!", new Color(0.79f, 1f, 0f, 1f), 0.78f);
    }

    public void NotifySwordHit() => AddFocus(0.2f * UnitsPerCell);

    private void RewardFocusKill(bool wasStunned) => AddFocus((wasStunned ? 1f : 0.75f) * UnitsPerCell);

    private void OnValidate()
    {
        maxCells = Mathf.Clamp(maxCells, 1, FocusLiquidSimulation.MaxSupportedCells);
        unitsPerCell = Mathf.Max(10f, unitsPerCell);
        startingFilledCells = Mathf.Clamp(startingFilledCells, 0, maxCells);
        focusStrikeCellCost = Mathf.Clamp(focusStrikeCellCost, 1, maxCells);
        maxFocus = maxCells * unitsPerCell;
        activationThreshold = focusStrikeCellCost * unitsPerCell;

        if (Application.isPlaying)
        {
            focusPercent = Mathf.Clamp(focusPercent, 0f, maxFocus);
            OnMaxCellsChanged?.Invoke(maxCells);
            OnFocusChanged?.Invoke(focusPercent);
        }
    }

    private void OnDestroy()
    {
        if (isFocusActive || _isKillTimeStopActive)
        {
            // Восстановление нормального течения времени при уничтожении
            _isKillTimeStopActive = false;
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
        }

        DespawnCircleCharge();

        if (instance == this)
        {
            instance = null;
        }
    }

    private void OnDisable()
    {

        if (isFocusActive)
        {
            ExitFocus();
        }
        DespawnCircleCharge();
    }

    private Coroutine cameraZoomRoutine;
    private float defaultCameraSize = 5f;
    private bool defaultCameraSizeCached = false;

    private void SetCameraZoom(float multiplier, float duration)
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic) return;

        if (!defaultCameraSizeCached)
        {
            defaultCameraSize = cam.orthographicSize;
            defaultCameraSizeCached = true;
        }

        var camFollow = cam.GetComponent<Combat.Cameras.CameraFollow2D>();
        float baseSize = camFollow != null ? camFollow.TargetOrthoSize : defaultCameraSize;
        float targetSize = baseSize / Mathf.Max(0.1f, multiplier);

        if (duration <= 0.001f)
        {
            if (cameraZoomRoutine != null) StopCoroutine(cameraZoomRoutine);
            cam.orthographicSize = targetSize;
            return;
        }

        if (cameraZoomRoutine != null) StopCoroutine(cameraZoomRoutine);
        cameraZoomRoutine = StartCoroutine(CameraZoomRoutine(cam, targetSize, duration));
    }

    private IEnumerator CameraZoomRoutine(Camera cam, float targetSize, float duration)
    {
        float startSize = cam.orthographicSize;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            cam.orthographicSize = Mathf.Lerp(startSize, targetSize, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        cam.orthographicSize = targetSize;
        cameraZoomRoutine = null;
    }

    [Header("Зона наведения")]
    [Tooltip("Радиус вокруг центра игрока для удобного наведения курсора")]
    public float playerHoverRadius = 1.8f;

    public static bool? mockRMB = null;
    public static bool? mockRMBDown = null;

    /// <summary>
    /// Универсальное считывание зажатия ПКМ (Input System + Legacy).
    /// </summary>
    public static bool ReadRMB()
    {
        if (mockRMB.HasValue) return mockRMB.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            if (UnityEngine.InputSystem.Mouse.current.rightButton.isPressed) return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            if (Input.GetMouseButton(1)) return true;
        }
        catch {}
#endif
        return false;
    }

    /// <summary>
    /// Универсальное считывание клика ПКМ в текущем кадре (Input System + Legacy).
    /// </summary>
    public static bool ReadRMBDown()
    {
        if (mockRMBDown.HasValue) return mockRMBDown.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            if (UnityEngine.InputSystem.Mouse.current.rightButton.wasPressedThisFrame) return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            if (Input.GetMouseButtonDown(1)) return true;
        }
        catch {}
#endif
        return false;
    }

    public static Vector3? mockMousePosition = null;

    /// <summary>
    /// Универсальное считывание позиции курсора мыши (Input System + Legacy).
    /// </summary>
    public static Vector3 ReadMousePosition()
    {
        if (mockMousePosition.HasValue) return mockMousePosition.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            Vector2 pos = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
            return new Vector3(pos.x, pos.y, 0f);
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            return Input.mousePosition;
        }
        catch {}
#endif
        return Vector3.zero;
    }

    public static bool? mockLMBDown = null;
    public static bool? mockLMB = null;
    public static bool? mockLMBUp = null;
    public static Vector3? mockMouseWorldPosition = null;

    /// <summary>
    /// Универсальное получение позиции курсора в мировых 2D-координатах.
    /// </summary>
    public static Vector2 GetMouseWorldPosition()
    {
        if (mockMouseWorldPosition.HasValue) return (Vector2)mockMouseWorldPosition.Value;

        var cam = Camera.main;
        if (cam == null) return Vector2.zero;

        Vector3 screenPos = ReadMousePosition();
        Vector3 world = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -cam.transform.position.z));
        return new Vector2(world.x, world.y);
    }

    /// <summary>
    /// Универсальное считывание зажатия ЛКМ (Input System + Legacy).
    /// </summary>
    public static bool ReadLMB()
    {
        if (mockLMB.HasValue) return mockLMB.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            if (UnityEngine.InputSystem.Mouse.current.leftButton.isPressed) return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            if (Input.GetMouseButton(0)) return true;
        }
        catch {}
#endif
        return false;
    }

    /// <summary>
    /// Универсальное считывание нажатия ЛКМ в текущем кадре (Input System + Legacy).
    /// </summary>
    public static bool ReadLMBDown()
    {
        if (mockLMBDown.HasValue) return mockLMBDown.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            if (UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame) return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            if (Input.GetMouseButtonDown(0)) return true;
        }
        catch {}
#endif
        return false;
    }

    /// <summary>
    /// Универсальное считывание отпускания ЛКМ в текущем кадре (Input System + Legacy).
    /// </summary>
    public static bool ReadLMBUp()
    {
        if (mockLMBUp.HasValue) return mockLMBUp.Value;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Mouse.current != null)
        {
            if (UnityEngine.InputSystem.Mouse.current.leftButton.wasReleasedThisFrame) return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        try
        {
            if (Input.GetMouseButtonUp(0)) return true;
        }
        catch {}
#endif
        return false;
    }

    private void Update()
    {
        const float secondsPerCell = 20f;
        if (focusPercent < maxFocus && Time.deltaTime > 0f && !Magic.SoulLinkSpell.IsSelectingTargets)
        {
            SetFocus(focusPercent + UnitsPerCell * Time.deltaTime / secondsPerCell, instantVisual: false);
        }

        // Восстанавливаем внутренний буфер времени прицеливания, когда игрок не в фокусе
        if (!isFocusActive)
        {
            _aimStamina = Mathf.Min(maxFocusAimDuration, _aimStamina + Time.unscaledDeltaTime * (maxFocusAimDuration * 0.7f));
        }

        // Если удар в процессе исполнения — обрабатываем вытягивание разреза и проверку попадания
        if (strikeExecuting)
        {
            UpdateStrikeExecution();
            return;
        }


        // Кейс 7: Ввод блокируется, если Time.timeScale был изменён извне (например, другим эффектом)
        if (!isFocusActive)
        {
            if (!Mathf.Approximately(Time.timeScale, 1.0f))
            {
                return;
            }
        }
        else
        {
            if (!Mathf.Approximately(Time.timeScale, timeScaleInFocus))
            {
                return;
            }

            var p = GetPlayer();
            if (p == null)
            {
                ExitFocus();
                return;
            }
        }

        if (isFocusActive)
        {
            focusActiveTimer += Time.unscaledDeltaTime;
        }

        bool rmbHeld = ReadRMB();
        bool rmbDown = ReadRMBDown();
        bool lmbDown = ReadLMBDown();

        // 1. Вход в фокус: если ПКМ нажата или удерживается
        if (!isFocusActive)
        {
            if ((rmbDown || rmbHeld) && CanEnterFocus())
            {
                EnterFocus();
            }
            else if (rmbDown && CanEnterFocusIgnoreResource() && !HasCells(FocusStrikeCellCost))
            {
                NotifyInsufficientCells(FocusStrikeCellCost);
            }
        }
        else
        {
            float tension = (activeCircleCharge != null) ? activeCircleCharge.GetTension01() : 0f;

            // 2. Обязательное условие удара: при максимальном замахе во время удержания ПКМ нажать ЛКМ
            if (rmbHeld && lmbDown)
            {
                if (tension >= maxTensionThreshold)
                {
                    Vector2 strikeDir = (activeStrikeTrajectory != null)
                        ? activeStrikeTrajectory.GetStrikeDirection()
                        : GetFallbackStrikeDirection();

                    ExecuteStrike(strikeDir);
                    return;
                }
                else
                {
                    Debug.Log($"<color=#FFAA00>[FOCUS]</color> Нажата ЛКМ, но замах еще не максимальный ({tension:F2} < {maxTensionThreshold:F2}). Натяните курсор сильнее!");
                    var p = GetPlayer();
                    Vector3 spawnPos = (p != null) ? p.transform.position + Vector3.up * 1.5f : transform.position + Vector3.up * 1.5f;
                    Combat.Common.CombatFloatingText.Spawn(spawnPos, "Натяните курсор сильнее!", new Color(1f, 0.85f, 0.2f, 1f), 0.9f);
                }
            }

            // 3. Отпускание ПКМ без нажатия ЛКМ — мягкая отмена фокуса без траты ячейки
            if (!rmbHeld && focusActiveTimer >= 0.05f)
            {
                Debug.Log("<color=#888888>[FOCUS]</color> ПКМ отпущена без удара по ЛКМ — отмена фокуса без траты ячейки.");
                ExitFocus();
                return;
            }
        }

        // 3. Контроль времени прицеливания и обновление слабых точек в активном фокусе (жидкость не утекает)
        if (isFocusActive)
        {
            if (!strikeExecuting)
            {
                EnsureWeakPointSpawner();
                if (weakPointSpawner != null)
                {
                    var p = GetPlayer();
                    Vector3 origin = (p != null) ? p.transform.position : transform.position;
                    weakPointSpawner.UpdateActiveWeakPoints(origin);
                }
            }

            _aimStamina -= Time.unscaledDeltaTime;
            if (_aimStamina <= 0f)
            {
                TryConsumeCells(FocusStrikeCellCost);
                _aimStamina = maxFocusAimDuration;

                var p = GetPlayer();
                Vector3 spawnPos = (p != null ? p.position : transform.position) + Vector3.up * 1.5f;
                Combat.Common.CombatFloatingText.Spawn(spawnPos, "Фокус иссяк!", new Color(0.82f, 0.38f, 1f, 1f), 0.85f);
                ExitFocus();
            }
        }
    }

    /// <summary>
    /// Проверяет, находится ли курсор мыши над коллайдером игрока или в зоне наведения.
    /// </summary>
    public bool IsCursorOverPlayer()
    {
        var cam = Camera.main;
        if (cam == null) return false;

        Vector3 mouseScreen = ReadMousePosition();
        Vector3 mouseWorld = cam.ScreenToWorldPoint(mouseScreen);
        Vector2 mousePos2D = new Vector2(mouseWorld.x, mouseWorld.y);

        // 1. Прямая проверка коллайдеров
        Collider2D hit = Physics2D.OverlapPoint(mousePos2D);
        if (hit != null && IsPlayerCollider(hit))
        {
            return true;
        }

        var hits = Physics2D.OverlapPointAll(mousePos2D);
        foreach (var h in hits)
        {
            if (h != null && IsPlayerCollider(h))
            {
                return true;
            }
        }

        // 2. Проверка по границам коллайдера и радиусу наведения
        var player = GameObject.FindWithTag("Player");
        if (player != null)
        {
            var col = player.GetComponent<Collider2D>();
            if (col != null)
            {
                Bounds b = col.bounds;
                b.Expand(0.8f);
                if (b.Contains(new Vector3(mousePos2D.x, mousePos2D.y, b.center.z)))
                {
                    return true;
                }
            }

            float dist = Vector2.Distance(mousePos2D, (Vector2)player.transform.position);
            if (dist <= playerHoverRadius)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsPlayerCollider(Collider2D col)
    {
        if (col == null) return false;
        if (col.CompareTag("Player")) return true;
        if (col.GetComponentInParent<FencingPlayer>() != null) return true;
        return false;
    }

    /// <summary>
    /// Получение ссылки на Transform игрока в сцене (по тегу Player или FencingPlayer).
    /// </summary>
    public Transform GetPlayer()
    {
        var pObj = GameObject.FindWithTag("Player");
        if (pObj != null) return pObj.transform;

        var fp = FindAnyObjectByType<FencingPlayer>();
        if (fp != null) return fp.transform;

        return transform;
    }

    /// <summary>
    /// Кэширует Collider2D игрока или ищет в дочерних объектах с fallback-логикой.
    /// </summary>
    public void EnsurePlayerCollider()
    {
        if (playerCollider != null) return;

        var pObj = GameObject.FindWithTag("Player");
        if (pObj != null)
        {
            playerCollider = pObj.GetComponentInChildren<Collider2D>();
            if (playerCollider == null)
            {
                playerCollider = pObj.GetComponent<Collider2D>();
            }
        }

        if (playerCollider == null)
        {
            var fp = FindAnyObjectByType<FencingPlayer>();
            if (fp != null)
            {
                playerCollider = fp.GetComponentInChildren<Collider2D>();
                if (playerCollider == null)
                {
                    playerCollider = fp.GetComponent<Collider2D>();
                }
            }
        }

        if (playerCollider == null)
        {
            Debug.LogWarning("<color=#FFAA00>[FOCUS]</color> playerCollider не найден! Убедитесь, что у объекта игрока есть тег 'Player' и Collider2D.");
        }
    }

    /// <summary>
    /// Проверяет, находится ли точка в мировых координатах внутри коллайдера(ов) игрока (слой Player или fallback).
    /// </summary>
    public bool IsInsidePlayerHitbox(Vector2 mouseWorld)
    {
        int playerLayerMask = LayerMask.GetMask("Player");
        if (playerLayerMask != 0)
        {
            Collider2D hit = Physics2D.OverlapPoint(mouseWorld, playerLayerMask);
            if (hit != null) return true;
        }

        EnsurePlayerCollider();
        if (playerCollider != null)
        {
            return playerCollider.OverlapPoint(mouseWorld);
        }

        var pc = GetPlayer();
        Vector3 playerPos = (pc != null) ? pc.transform.position : Vector3.zero;
        return Vector2.Distance(mouseWorld, (Vector2)playerPos) < 0.5f;
    }

    private bool CanEnterFocusIgnoreResource()
    {
        if (Combat.Dialogue.DialogueManager.Instance != null && Combat.Dialogue.DialogueManager.Instance.IsDialogueActive) return false;
        if (!LessonTarget && Combat.Tutorial.PlayerCapabilityController.Instance != null && !Combat.Tutorial.PlayerCapabilityController.Instance.CanUseFocus) return false;

        if (Magic.EtherealSpell.IsPlayerEthereal) return false;
        if (Magic.SoulLinkSpell.IsSelectingTargets) return false;

        if (!LessonTarget && Magic.PlayerMagicManager.ActiveInstance != null &&
            Magic.PlayerMagicManager.ActiveInstance.ShouldBlockFocusRMB()) return false;

        if (!Mathf.Approximately(Time.timeScale, 1.0f)) return false;
        if (isFocusActive) return false;

        var p = GetPlayer();
        if (p == null) return false;

        return true;
    }

    /// <summary>
    /// Возвращает true, если накоплена минимум 1 полная фиолетовая ячейка (>= focusStrikeCellCost),
    /// и игра не находится во внешней паузе/диалоге.
    /// </summary>
    public bool CanEnterFocus()
    {
        if (!CanEnterFocusIgnoreResource()) return false;
        if (_aimStamina < 0.35f) return false;
        return HasCells(FocusStrikeCellCost);
    }

    [ContextMenu("Заполнить фокус на 100%")]
    public void FillFocus100()
    {
        AddFocus(100f);
    }

    /// <summary>
    /// Активация режима фокуса: замедление времени, зум камеры и появление виньетки.
    /// </summary>
    public void EnterFocus()
    {
        if (isFocusActive) return;

        isFocusActive = true;
        focusActiveTimer = 0f;

        // Замедление времени
        Time.timeScale = timeScaleInFocus;
        Time.fixedDeltaTime = 0.02f * Time.timeScale; // ВАЖНО для плавной физики при timeScale < 1

        // Зум камеры (приближение к игроку)
        SetCameraZoom(cameraZoomMultiplier, transitionDuration);

        // Показать виньетку (alpha 0.5 через CanvasGroup плавно)
        SetVignetteAlpha(0.5f, transitionDuration);

        // Спавн круга замаха над игроком
        SpawnCircleCharge();

        // Спавн слабых точек на врагах в радиусе
        SpawnWeakPoints();

        Debug.Log($"<color=#00FFFF>[FOCUS]</color> Вход в фокус! TimeScale: {timeScaleInFocus}, Zoom: {cameraZoomMultiplier}x");
    }

    /// <summary>
    /// Выход из режима фокуса: восстановление нормального времени, камеры, скрытие виньетки
    /// и полная очистка всех объектов (круг замаха, слабые точки, трейлы) и флагов.
    /// </summary>
    public void ExitFocus()
    {
        if (!isFocusActive) return;

        isFocusActive = false;

        strikeExecuting = false;
        strikeTimer = 0f;

        // Кейс 8: Уничтожение круга замаха и обнуление ссылки
        DespawnCircleCharge();

        // Кейс 8: Уничтожение всех слабых точек и очистка коллекций
        ClearWeakPoints();

        // Восстановление нормального течения времени
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;

        // Возврат камеры к базовому масштабу
        SetCameraZoom(1f, transitionDuration);

        // Скрыть виньетку (alpha -> 0)
        SetVignetteAlpha(0f, transitionDuration);

        Debug.Log("<color=#FFAA00>[FOCUS]</color> Выход из фокуса. Время, камера и объекты полностью очищены.");
    }

    private Vector2 GetFallbackStrikeDirection()
    {
        var player = GetPlayer();
        Vector3 playerPos = player != null ? player.transform.position : transform.position;
        Vector2 mouseWorld = GetMouseWorldPosition();
        Vector2 pullDir = mouseWorld - (Vector2)playerPos;
        if (pullDir.sqrMagnitude > 0.0001f)
        {
            return -pullDir.normalized;
        }
        return Vector2.right;
    }

    /// <summary>
    /// Вычисляет стартовую точку удара на краю хитбокса Иво в направлении удара.
    /// </summary>
    public static Vector3 ComputePlayerHitboxEdgeOrigin(GameObject player, Vector2 dir)
    {
        Vector2 safeDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
        if (player == null) return Vector3.zero;

        Vector2 center = player.transform.position;
        float offset = 0.4f;

        var col = player.GetComponent<Collider2D>();
        if (col != null)
        {
            Bounds b = col.bounds;
            center = b.center;
            Vector2 absDir = new Vector2(Mathf.Abs(safeDir.x), Mathf.Abs(safeDir.y));
            offset = Mathf.Max(0.25f, Vector2.Dot(b.extents, absDir));
        }

        Vector2 origin = center + safeDir * offset;
        return new Vector3(origin.x, origin.y, -1f);
    }

    /// <summary>
    /// Запуск выполнения удара вдоль белой линии траектории.
    /// </summary>
    private void ExecuteStrike(Vector2 dir)
    {
        TryConsumeCells(FocusStrikeCellCost);
        _aimStamina = maxFocusAimDuration;

        strikeExecuting = true;
        strikeTimer = 0f;
        _strikePrevProgress = 0f;
        _strikeHitAny = false;
        _strikeKilledAny = false;
        _strikeHitWeakPoints.Clear();
        _strikeHitTargets.Clear();

        lockedStrikeDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;

        var player = GetPlayer();
        var upgrades = player ? player.GetComponent<Combat.Player.PlayerHealth2D>() : null;
        activeStrikeDuration = Mathf.Max(0.01f, strikeDuration / (upgrades ? upgrades.ShopAttackSpeedMultiplier : 1f));
        lockedStrikeOrigin = player != null
            ? ComputePlayerHitboxEdgeOrigin(player.gameObject, lockedStrikeDir)
            : new Vector3(transform.position.x + lockedStrikeDir.x * 0.4f, transform.position.y + lockedStrikeDir.y * 0.4f, -1f);

        // Скрываем круг замаха на время исполнения удара
        if (activeCircleCharge != null)
        {
            activeCircleCharge.SetVisible(false);
        }

        // Фиксируем траекторию для воспроизведения анимации разреза
        if (activeStrikeTrajectory != null)
        {
            activeStrikeTrajectory.LockStrike(lockedStrikeOrigin, lockedStrikeDir, strikeRange);
        }

        activeFocusStrikeVfx = FocusStrikeVFX.Spawn(
            lockedStrikeOrigin,
            lockedStrikeDir,
            strikeRange,
            strikeWidth,
            activeStrikeDuration,
            focusStrikeVfxFrames
        );

        Debug.Log($"<color=#FFFFFF>[STRIKE]</color> Удар выпущен! Направление: {lockedStrikeDir}, Длина: {strikeRange}");
    }

    /// <summary>
    /// Покадровое обновление анимации разреза и постепенного появления хитбокса от Иво вдоль линии удара.
    /// </summary>
    private void UpdateStrikeExecution()
    {
        strikeTimer += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(strikeTimer / activeStrikeDuration);

        if (activeStrikeTrajectory != null)
        {
            activeStrikeTrajectory.UpdateStrikeProgress(lockedStrikeOrigin, lockedStrikeDir, strikeRange, progress);
        }

        SweepStrikeSegment(_strikePrevProgress, progress);
        _strikePrevProgress = progress;

        if (strikeTimer >= activeStrikeDuration)
        {
            FinishStrikeExecution();
        }
    }

    /// <summary>
    /// Постепенно проверяет участок линии удара от prevProgress до currProgress,
    /// прорубая все слабые точки и врагов по мере продвижения удара.
    /// </summary>
    private void SweepStrikeSegment(float prevProgress, float currProgress)
    {
        float startP = Mathf.Max(0f, prevProgress - 0.02f);
        float endP = Mathf.Clamp01(currProgress);

        Vector2 segStart = (Vector2)lockedStrikeOrigin + lockedStrikeDir * (strikeRange * startP);
        Vector2 segEnd = (Vector2)lockedStrikeOrigin + lockedStrikeDir * (strikeRange * endP);

        // 1. Слабые точки на текущем участке разреза
        for (int i = 0; i < WeakPoint.ActiveWeakPoints.Count; i++)
        {
            var wp = WeakPoint.ActiveWeakPoints[i];
            if (wp == null || !wp.gameObject.activeInHierarchy || _strikeHitWeakPoints.Contains(wp)) continue;

            float r = wp.HitRadiusWorld;
            float dist = DistancePointToSegment(wp.transform.position, segStart, segEnd);
            if (dist <= r + (strikeWidth * 0.5f))
            {
                _strikeHitWeakPoints.Add(wp);
                _strikeHitAny = true;

                GameObject ownerObj = ResolveWeakPointOwner(wp);
                if (ownerObj != null)
                {
                    _strikeHitTargets.Add(ownerObj);
                }

                ApplyWeakPointImpact(wp, wp.isLethal, ownerObj, out bool killedThisTarget);
                if (killedThisTarget)
                {
                    _strikeKilledAny = true;
                }
            }
        }

        // 2. Враги и разрушаемые объекты на текущем участке разреза
        Vector2 delta = segEnd - segStart;
        float distSeg = delta.magnitude;
        Vector2 castDir = distSeg > 0.0001f ? delta / distSeg : lockedStrikeDir;

        RaycastHit2D[] hits = Physics2D.CircleCastAll(segStart, strikeWidth * 0.5f, castDir, distSeg);
        var strikePlayer = GetPlayer();
        if (strikePlayer != null)
            _strikeHitAny |= terrainStrike.Apply(strikePlayer.gameObject.scene, segStart, segEnd, Vector2.one * (strikeWidth * 0.5f));
        for (int i = 0; i < hits.Length; i++)
        {
            TryHitColliderFromSweep(hits[i].collider, hits[i].point);
        }

        Collider2D[] endOverlaps = Physics2D.OverlapCircleAll(segEnd, strikeWidth * 0.5f);
        for (int i = 0; i < endOverlaps.Length; i++)
        {
            TryHitColliderFromSweep(endOverlaps[i], segEnd);
        }
    }

    private void TryHitColliderFromSweep(Collider2D hitCol, Vector2 hitPoint)
    {
        if (hitCol == null) return;

        var barrel = hitCol.GetComponentInParent<Combat.Props.DestructibleBarrel>();
        if (barrel)
        {
            if (_strikeHitTargets.Add(barrel.gameObject))
            {
                var playerHealth = GetPlayer()?.GetComponent<Combat.Player.PlayerHealth2D>();
                float strikeDamage = normalStrikeDamage * (playerHealth ? playerHealth.ShopFocusDamageMultiplier : 1f);
                var cut = new Combat.AttackConfig { damage = strikeDamage };
                barrel.TakeHit(cut, Combat.CombatZone.Mid, hitPoint, lockedStrikeDir);
                _strikeHitAny = true;
            }
            return;
        }

        if (!IsValidStrikeEnemyCollider(hitCol)) return;

        GameObject owner = ResolveEnemyRoot(hitCol);
        if (owner == null || _strikeHitTargets.Contains(owner)) return;

        _strikeHitTargets.Add(owner);
        _strikeHitAny = true;

        if (LessonTarget && owner.GetComponentInParent<Combat.EnemyAIController2D>() == LessonTarget &&
            LessonTarget.TryFinishCutsceneStun(lockedStrikeDir))
        {
            _strikeKilledAny = true;
            return;
        }

        var vovaTarget = owner.GetComponent<Combat.Tutorial.TutorialVovaController>() ?? owner.GetComponentInParent<Combat.Tutorial.TutorialVovaController>();
        if (vovaTarget != null)
        {
            if (activeFocusStrikeVfx != null)
            {
                activeFocusStrikeVfx.SetImpactTint(new Color(1f, 0.28f, 0.25f, 1f));
            }
            bool wasDefeated = vovaTarget.IsDefeated;
            bool stunnedBeforeFinisher = vovaTarget.IsStunned;
            vovaTarget.ExecuteFocusFinisher();
            if (!wasDefeated && vovaTarget.IsDefeated) RewardFocusKill(stunnedBeforeFinisher);
            _strikeKilledAny = true;
            return;
        }

        if (activeFocusStrikeVfx != null)
        {
            activeFocusStrikeVfx.SetImpactTint(new Color(0.75f, 0.96f, 1f, 1f));
        }

        var entity = owner.GetComponent<Combat.Common.ICombatEntity2D>() ?? owner.GetComponentInParent<Combat.Common.ICombatEntity2D>();
        bool wasAlive = entity != null && !entity.IsDead;
        var enemy = ((Component)entity)?.GetComponentInParent<Combat.EnemyAIController2D>();
        bool wasStunned = enemy != null && enemy.IsStunned;

        var upgrades = GetPlayer().GetComponent<Combat.Player.PlayerHealth2D>();
        float damage = normalStrikeDamage * (upgrades ? upgrades.ShopFocusDamageMultiplier : 1f);
        owner.SendMessage("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);
        var target = owner.GetComponent<Combat.IHurtboxTarget2D>() ?? owner.GetComponentInParent<Combat.IHurtboxTarget2D>();
        if (target != null)
        {
            Combat.AttackConfig bodyAttack = new Combat.AttackConfig
            {
                attackName = "Фокусный выпад",
                damage = damage,
                staggerDamage = normalStrikeDamage * (upgrades ? upgrades.ShopStaggerMultiplier : 1f),
                targetedZones = Combat.CombatZone.Mid,
                knockbackForce = new Vector2(5f, 1.5f),
                attacker = gameObject
            };
            Vector2 impactPos = hitPoint != Vector2.zero ? hitPoint : (Vector2)owner.transform.position;
            target.TakeHit(bodyAttack, Combat.CombatZone.Mid, impactPos, lockedStrikeDir);
        }

        if (wasAlive && entity != null && entity.IsDead)
        {
            if (enemy != null) RewardFocusKill(wasStunned);
            _strikeKilledAny = true;
        }
    }

    private void FinishStrikeExecution()
    {
        strikeExecuting = false;

        if (activeStrikeTrajectory != null)
        {
            activeStrikeTrajectory.PlayResolutionFlash(0.12f, destroyAfter: true);
        }

        if (!_strikeHitAny)
        {
            ResolveMiss();
            return;
        }

        if (_strikeKilledAny)
        {
            ApplyKillBuffs();
            ExitFocus();
            TriggerFocusKillImpact();
        }
        else if (!continueFocusAfterHit)
        {
            ExitFocus();
        }
    }

    private static bool IsValidStrikeEnemyCollider(Collider2D col)
    {
        if (col == null) return false;
        return col.CompareTag("Enemy") ||
               col.gameObject.layer == LayerMask.NameToLayer("Enemy") ||
               col.GetComponentInParent<Combat.EnemyAIController2D>() != null ||
               col.GetComponentInParent<Combat.CombatDummy2D>() != null ||
               col.GetComponentInParent<Combat.Tutorial.TutorialVovaController>() != null;
    }

    private static GameObject ResolveEnemyRoot(Collider2D col)
    {
        if (col == null) return null;
        var entity = col.GetComponentInParent<Combat.Common.ICombatEntity2D>();
        if (entity != null) return entity.gameObject;
        var vova = col.GetComponentInParent<Combat.Tutorial.TutorialVovaController>();
        if (vova != null) return vova.gameObject;
        return col.gameObject;
    }

    private static GameObject ResolveWeakPointOwner(WeakPoint point)
    {
        if (point == null) return null;
        if (point.ownerEnemy != null) return point.ownerEnemy;
        Collider2D col = Physics2D.OverlapCircle(point.transform.position, 1.5f);
        return col != null ? ResolveEnemyRoot(col) : null;
    }

    /// <summary>
    /// Расчет расстояния от точки p до отрезка [a, b].
    /// </summary>
    public static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f) return Vector2.Distance(p, a);

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        Vector2 projection = a + t * ab;
        return Vector2.Distance(p, projection);
    }

    /// <summary>
    /// Полное разрешение попадания по слабой точке:
    /// - Если lethal:
    ///   - Нанесение летального урона объекту-владельцу
    ///   - FocusManager.Instance.RestoreFocusToFull() — шкала 100%
    ///   - ApplyKillBuffs() — бафф ярости (+50% скорости бега)
    ///   - ExitFocus()
    /// - Если non-lethal:
    ///   - Нанесение 20 урона
    ///   - ExitFocus()
    /// </summary>
    public void ResolveHit(WeakPoint point, bool isLethal)
    {
        if (point == null) return;

        GameObject enemyObj = ResolveWeakPointOwner(point);
        ApplyWeakPointImpact(point, isLethal, enemyObj, out bool killedEnemy);

        if (killedEnemy)
        {
            ApplyKillBuffs();
            ExitFocus();
            TriggerFocusKillImpact();
        }
        else if (!continueFocusAfterHit || isLethal)
        {
            ExitFocus();
        }
    }

    private void ApplyWeakPointImpact(WeakPoint point, bool isLethal, GameObject enemyObj, out bool killedEnemy)
    {
        killedEnemy = false;

        var tutorialVova = enemyObj != null
            ? (enemyObj.GetComponent<Combat.Tutorial.TutorialVovaController>() ?? enemyObj.GetComponentInParent<Combat.Tutorial.TutorialVovaController>())
            : null;
        if (tutorialVova != null)
        {
            bool wasDefeated = tutorialVova.IsDefeated;
            bool stunnedBeforeFinisher = tutorialVova.IsStunned;
            tutorialVova.ExecuteFocusFinisher();
            if (!wasDefeated && tutorialVova.IsDefeated) RewardFocusKill(stunnedBeforeFinisher);
            killedEnemy = true;
            return;
        }

        var entity = enemyObj != null
            ? (enemyObj.GetComponent<Combat.Common.ICombatEntity2D>() ?? enemyObj.GetComponentInParent<Combat.Common.ICombatEntity2D>())
            : null;
        bool wasAlive = entity != null && !entity.IsDead;
        var enemy = ((Component)entity)?.GetComponentInParent<Combat.EnemyAIController2D>();
        bool wasStunned = enemy != null && enemy.IsStunned;

        if (isLethal)
        {
            if (enemy != null && enemy.TryFinishCutsceneStun(lockedStrikeDir))
            {
                if (activeFocusStrikeVfx != null)
                    activeFocusStrikeVfx.SetImpactTint(new Color(1f, 0.28f, 0.25f, 1f));
                RewardFocusKill(wasStunned);
                killedEnemy = true;
                return;
            }

            if (activeFocusStrikeVfx != null)
            {
                activeFocusStrikeVfx.SetImpactTint(new Color(1f, 0.28f, 0.25f, 1f));
            }
            Debug.Log($"<color=#FF2222>[STRIKE HIT]</color> Летальный удар по {(enemyObj != null ? enemyObj.name : "точке")}!");

            if (enemyObj != null)
            {
                var target = enemyObj.GetComponent<Combat.IHurtboxTarget2D>() ?? enemyObj.GetComponentInParent<Combat.IHurtboxTarget2D>();
                if (target != null)
                {
                    Combat.AttackConfig lethalAttack = new Combat.AttackConfig
                    {
                        attackName = "Фокусный смертельный выпад",
                        damage = 9999f,
                        targetedZones = Combat.CombatZone.High | Combat.CombatZone.Mid | Combat.CombatZone.Low,
                        knockbackForce = new Vector2(8f, 2.5f),
                        attacker = gameObject
                    };
                    target.TakeHit(lethalAttack, Combat.CombatZone.Mid, point.transform.position, lockedStrikeDir.sqrMagnitude > 0.001f ? lockedStrikeDir : Vector2.right);
                }

                enemyObj.SendMessage("TakeDamage", 9999f, SendMessageOptions.DontRequireReceiver);
            }

            killedEnemy = entity == null || (wasAlive && entity.IsDead);
        }
        else
        {
            if (activeFocusStrikeVfx != null)
            {
                activeFocusStrikeVfx.SetImpactTint(new Color(0.75f, 0.96f, 1f, 1f));
            }
            Debug.Log($"<color=#FFFFFF>[STRIKE HIT]</color> Нелетальный удар по {(enemyObj != null ? enemyObj.name : "точке")}!");

            if (enemyObj != null)
            {
                var upgrades = GetPlayer().GetComponent<Combat.Player.PlayerHealth2D>();
                float damage = normalStrikeDamage * (upgrades ? upgrades.ShopFocusDamageMultiplier : 1f);
                var target = enemyObj.GetComponent<Combat.IHurtboxTarget2D>() ?? enemyObj.GetComponentInParent<Combat.IHurtboxTarget2D>();
                if (target != null)
                {
                    Combat.AttackConfig normalAttack = new Combat.AttackConfig
                    {
                        attackName = "Фокусный выпад",
                        damage = damage,
                        staggerDamage = normalStrikeDamage * (upgrades ? upgrades.ShopStaggerMultiplier : 1f),
                        targetedZones = Combat.CombatZone.Mid,
                        knockbackForce = new Vector2(5f, 1.5f),
                        attacker = gameObject
                    };
                    target.TakeHit(normalAttack, Combat.CombatZone.Mid, point.transform.position, lockedStrikeDir.sqrMagnitude > 0.001f ? lockedStrikeDir : Vector2.right);
                }

                enemyObj.SendMessage("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);
            }

            killedEnemy = wasAlive && entity != null && entity.IsDead;
        }
        if (wasAlive && entity.IsDead && enemy != null) RewardFocusKill(wasStunned);
    }

    /// <summary>
    /// Разрешение промаха (1 ячейка уже списана при выпуске удара):
    /// - ExitFocus()
    /// </summary>
    public void ResolveMiss()
    {
        if (!isFocusActive) return;

        if (activeFocusStrikeVfx != null)
        {
            activeFocusStrikeVfx.SetImpactTint(new Color(0.65f, 0.70f, 0.78f, 0.8f));
        }

        Debug.Log("<color=#888888>[FOCUS]</color> Промах фокус-удара! Ячейка израсходована.");

        ExitFocus();
    }

    /// <summary>
    /// Мгновенно восстанавливает все ячейки шкалы до максимума.
    /// </summary>
    public void RestoreFocusToFull()
    {
        RecalculateBounds();
        focusPercent = maxFocus;
        OnVisualResetSnap?.Invoke();
        OnFocusChanged?.Invoke(focusPercent);
        Debug.Log($"<color=#00FFAA>[FOCUS]</color> Шкала ячеек мгновенно заполнена на 100% ({MaxCells}/{MaxCells})!");
    }

    /// <summary>
    /// Устанавливает точное значение жидкости в шкале.
    /// </summary>
    public void SetFocus(float value, bool instantVisual = true)
    {
        RecalculateBounds();
        float previous = focusPercent;
        focusPercent = Mathf.Clamp(value, 0f, maxFocus);
        if (instantVisual)
        {
            OnVisualResetSnap?.Invoke();
        }
        if (!Mathf.Approximately(previous, focusPercent) || instantVisual)
        {
            OnFocusChanged?.Invoke(focusPercent);
        }
    }

    /// <summary>
    /// Событие летального убийства в фокусе (для подключения систем наград/баффов).
    /// </summary>
    public static event Action OnLethalKill;

    /// <summary>
    /// Активирует событие убийства при летальном попадании.
    /// </summary>
    public void ApplyKillBuffs()
    {
        OnLethalKill?.Invoke();
    }

    private void TriggerFocusKillImpact()
    {
        var cam = Camera.main;
        if (cam != null)
        {
            var camFollow = cam.GetComponent<Combat.Cameras.CameraFollow2D>();
            if (camFollow != null && focusKillShakeDuration > 0f && focusKillShakeIntensity > 0f)
            {
                camFollow.Shake(focusKillShakeDuration, focusKillShakeIntensity);
            }
        }

        if (focusKillTimeStopDuration > 0f && gameObject.activeInHierarchy)
        {
            if (_killTimeStopRoutine != null)
            {
                StopCoroutine(_killTimeStopRoutine);
            }
            _killTimeStopRoutine = StartCoroutine(KillTimeStopRoutine(focusKillTimeStopDuration));
        }
    }

    private IEnumerator KillTimeStopRoutine(float duration)
    {
        _isKillTimeStopActive = true;
        Time.timeScale = 0f;
        Time.fixedDeltaTime = 0.02f;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (!Combat.UI.PauseMenuController.IsGamePaused)
            {
                elapsed += Time.unscaledDeltaTime;
                Time.timeScale = 0f;
            }
            yield return null;
        }

        _isKillTimeStopActive = false;
        _killTimeStopRoutine = null;

        if (!Combat.UI.PauseMenuController.IsGamePaused)
        {
            Time.timeScale = isFocusActive ? timeScaleInFocus : 1f;
            Time.fixedDeltaTime = isFocusActive ? 0.02f * Time.timeScale : 0.02f;
        }
    }



    private void EnsureWeakPointSpawner()
    {
        if (weakPointSpawner == null)
        {
            weakPointSpawner = GetComponent<WeakPointSpawner>();
            if (weakPointSpawner == null)
            {
#if UNITY_6000_0_OR_NEWER
                weakPointSpawner = FindAnyObjectByType<WeakPointSpawner>();
#else
                weakPointSpawner = FindObjectOfType<WeakPointSpawner>();
#endif
            }
            if (weakPointSpawner == null)
            {
                weakPointSpawner = gameObject.AddComponent<WeakPointSpawner>();
            }
        }
    }

    private void SpawnWeakPoints()
    {
        EnsureWeakPointSpawner();

        Vector3 origin = transform.position;
        var player = GameObject.FindWithTag("Player");
        if (player != null) origin = player.transform.position;

        if (weakPointSpawner != null)
        {
            weakPointSpawner.SpawnWeakPoints(origin);
        }
    }

    private void ClearWeakPoints()
    {
        WeakPoint.ClearAll();
    }

    private void SpawnCircleCharge()
    {
        DespawnCircleCharge();

        Vector3 spawnPos = Vector3.zero;
        var player = GameObject.FindWithTag("Player");
        if (player != null)
        {
            spawnPos = player.transform.position;
        }
        spawnPos.z = -1f; // МЕЖДУ камерой (Z=-10) и игроком (Z=0) — но перед фоном

        GameObject chargeObj = null;
        if (circleChargePrefab != null)
        {
            chargeObj = Instantiate(circleChargePrefab, spawnPos, Quaternion.identity);
        }
        else
        {
#if UNITY_EDITOR
            var prefabAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Focus/CircleCharge.prefab");
            if (prefabAsset != null)
            {
                chargeObj = Instantiate(prefabAsset, spawnPos, Quaternion.identity);
            }
#endif
            if (chargeObj == null)
            {
                chargeObj = new GameObject("CircleCharge");
                chargeObj.transform.position = spawnPos;
                chargeObj.AddComponent<CircleCharge>();
            }
        }

        if (chargeObj != null)
        {
            activeCircleCharge = chargeObj.GetComponent<CircleCharge>();
            if (activeCircleCharge != null)
            {
                if (player != null)
                {
                    activeCircleCharge.playerAnchor = player.transform;
                }
                activeCircleCharge.maxStretchDistance = maxStretchDistance;
                activeCircleCharge.returnSpeed = tensionReturnSpeed;
            }
        }

        // Спавн предпросмотра траектории будущего разреза (StrikeTrajectory)
        GameObject trajectoryObj = new GameObject("StrikeTrajectory");
        trajectoryObj.transform.position = spawnPos;
        activeStrikeTrajectory = trajectoryObj.AddComponent<StrikeTrajectory>();
        if (player != null)
        {
            activeStrikeTrajectory.playerAnchor = player.transform;
        }
        activeStrikeTrajectory.lineLength = strikeRange;
        if (activeStrikeTrajectory.LineRend != null)
        {
            activeStrikeTrajectory.LineRend.startWidth = Mathf.Max(0.04f, strikeWidth * 0.08f);
            activeStrikeTrajectory.LineRend.endWidth = Mathf.Max(0.12f, strikeWidth * 0.2f);
        }
        activeStrikeTrajectory.SetCircle(activeCircleCharge);
    }

    private void DespawnCircleCharge()
    {
        if (activeCircleCharge != null)
        {
            if (Application.isPlaying)
            {
                Destroy(activeCircleCharge.gameObject);
            }
            else
            {
                DestroyImmediate(activeCircleCharge.gameObject);
            }
            activeCircleCharge = null;
        }

        if (activeStrikeTrajectory != null)
        {
            if (activeStrikeTrajectory.IsFlashing)
            {
                // Не уничтожаем сразу, если проигрывается вспышка разрешения удара
                activeStrikeTrajectory = null;
            }
            else
            {
                if (activeStrikeTrajectory.LineRend != null)
                {
                    activeStrikeTrajectory.LineRend.enabled = false;
                }
                activeStrikeTrajectory.gameObject.SetActive(false);
                if (Application.isPlaying)
                {
                    Destroy(activeStrikeTrajectory.gameObject);
                }
                else
                {
                    DestroyImmediate(activeStrikeTrajectory.gameObject);
                }
                activeStrikeTrajectory = null;
            }
        }

#if UNITY_6000_0_OR_NEWER
        var extraCharges = FindObjectsByType<CircleCharge>(FindObjectsInactive.Include);
        var extraTrajectories = FindObjectsByType<StrikeTrajectory>(FindObjectsInactive.Include);
#else
        var extraCharges = FindObjectsOfType<CircleCharge>();
        var extraTrajectories = FindObjectsOfType<StrikeTrajectory>();
#endif
        foreach (var c in extraCharges)
        {
            if (c != null)
            {
                c.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(c.gameObject);
                else DestroyImmediate(c.gameObject);
            }
        }
        foreach (var t in extraTrajectories)
        {
            if (t != null)
            {
                if (t.IsFlashing) continue; // Позволяем корутине вспышки завершиться и уничтожить объект
                if (t.LineRend != null) t.LineRend.enabled = false;
                t.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(t.gameObject);
                else DestroyImmediate(t.gameObject);
            }
        }
    }

    /// <summary>
    /// Прибавляет количество жидкости (наливается сверху шкалы), клампит до maxFocus и вызывает OnLiquidPoured/OnFocusChanged.
    /// </summary>
    public void AddFocus(float amount)
    {
        if (amount <= 0f) return;
        RecalculateBounds();

        float previous = focusPercent;
        focusPercent = Mathf.Clamp(focusPercent + amount, 0f, maxFocus);
        float delta = focusPercent - previous;

        if (delta > 0.0001f)
        {
            OnLiquidPoured?.Invoke(delta);
            OnFocusChanged?.Invoke(focusPercent);
        }
    }

    /// <summary>
    /// Вычитает количество жидкости, клампит от 0 до maxFocus и вызывает OnFocusChanged.
    /// </summary>
    public void ConsumeFocus(float amount)
    {
        if (LessonTarget) return;
        if (amount <= 0f) return;
        RecalculateBounds();

        float previous = focusPercent;
        focusPercent = Mathf.Clamp(focusPercent - amount, 0f, maxFocus);

        if (!Mathf.Approximately(previous, focusPercent))
        {
            OnCellsConsumed?.Invoke(0);
            OnFocusChanged?.Invoke(focusPercent);
        }
    }

    private void EnsureVignetteReference()
    {
        if (vignetteCanvasGroup == null)
        {
            var vigObj = GameObject.Find("FocusVignette");
            if (vigObj != null)
            {
                vignetteCanvasGroup = vigObj.GetComponent<CanvasGroup>();
            }
        }
    }

    private void SetVignetteAlpha(float targetAlpha, float duration)
    {
        EnsureVignetteReference();
        if (vignetteCanvasGroup == null) return;

        if (duration <= 0f)
        {
            if (vignetteRoutine != null) StopCoroutine(vignetteRoutine);
            vignetteRoutine = null;
            vignetteCanvasGroup.alpha = targetAlpha;
            return;
        }

        if (vignetteRoutine != null)
        {
            StopCoroutine(vignetteRoutine);
        }
        vignetteRoutine = StartCoroutine(VignetteFadeRoutine(targetAlpha, duration));
    }

    private IEnumerator VignetteFadeRoutine(float targetAlpha, float duration)
    {
        float startAlpha = vignetteCanvasGroup.alpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            vignetteCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        vignetteCanvasGroup.alpha = targetAlpha;
        vignetteRoutine = null;
    }
}
