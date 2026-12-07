// Assets/Scripts/Player/PlayerFocusController.cs
using UnityEngine;

namespace Combat.Player
{
    /// <summary>
    /// Контроллер и параметры режима фокуса (Focus Mode) на объекте игрока.
    /// Позволяет настраивать шкалу фокуса, порог активации, параметры удара,
    /// замедление времени, силу натяжения замаха и боевые эффекты прямо в Инспекторе Unity.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Combat/Player/Player Focus Controller")]
    public class PlayerFocusController : MonoBehaviour
    {
        [Header("--- 1. Ячейки и жидкость (Единый ресурс) ---")]
        [Tooltip("Количество ячеек в вертикальной шкале (адаптивно меняется во время игры)")]
        [Range(1, FocusLiquidSimulation.MaxSupportedCells)]
        [SerializeField] private int maxCells = 6;

        [Tooltip("Объем жидкости для полного заполнения одной ячейки (100 = 1 ячейка)")]
        [Min(10f)]
        [SerializeField] private float unitsPerCell = 100f;

        [Tooltip("Начальное количество полных фиолетовых ячеек при старте игры")]
        [Range(0, FocusLiquidSimulation.MaxSupportedCells)]
        [SerializeField] private int startingFilledCells = 2;

        [Tooltip("Стоимость удара фокуса в полных фиолетовых ячейках")]
        [Min(1)]
        [SerializeField] private int focusStrikeCellCost = 1;

        [Tooltip("Максимальная длительность прицеливания в фокусе (в сек. реального времени)")]
        [Range(0.5f, 10f)]
        [SerializeField] private float maxFocusAimDuration = 3.5f;

        [Header("--- 1b. Награды жидкостью за крутые действия ---")]
        [Min(0f)]
        [SerializeField] private float focusGainOnKill = 60f;

        [Min(0f)]
        [SerializeField] private float focusGainOnParry = 45f;

        [Min(0f)]
        [SerializeField] private float focusGainOnDodge = 35f;

        [Min(0f)]
        [SerializeField] private float focusGainOnStaminaBreak = 30f;

        [Min(0f)]
        [SerializeField] private float focusGainOnHit = 15f;

        [Min(0f)]
        [SerializeField] private float focusGainOnAirJuggleHit = 22f;

        [Min(0f)]
        [SerializeField] private float focusGainOnDummyBreak = 50f;

        [Min(0f)]
        [SerializeField] private float lethalWeakPointBonusLiquid = 25f;

        [Header("--- 1c. Legacy поля (сохранены для совместимости) ---")]
        [Min(10f)]
        [SerializeField] private float maxFocus = 600f;

        [Min(1f)]
        [SerializeField] private float activationThreshold = 100f;

        [Min(0f)]
        [SerializeField] private float focusDrainRate = 0f;

        [Min(0f)]
        [SerializeField] private float startingFocus = 200f;

        [Header("--- 2. Замедление времени и камера (Slow Motion & Camera) ---")]
        [Tooltip("Степень замедления времени в фокусе (0.05 = 20x замедление, 0.2 = 5x, 1.0 = без замедления)")]
        [Range(0.05f, 1.0f)]
        [SerializeField] private float timeScaleInFocus = 0.2f;

        [Tooltip("Множитель приближения камеры (зума) в режиме фокуса (1.0 = без зума, 1.3 = +30%)")]
        [Range(1.0f, 2.5f)]
        [SerializeField] private float cameraZoomMultiplier = 1.3f;

        [Tooltip("Длительность плавного перехода времени и камеры (в секундах)")]
        [Range(0.05f, 1.0f)]
        [SerializeField] private float transitionDuration = 0.2f;

        [Header("--- 3. Сила натяжения при замахе (Tension / Windup) ---")]
        [Tooltip("Дистанция натяжения замаха мышью в мировых координатах (меньше = резче замах, больше = требуется более широкий жест мыши)")]
        [Range(0.5f, 6.0f)]
        [SerializeField] private float maxStretchDistance = 2.5f;

        [Tooltip("Порог натяжения замаха (0.5..1.0), при котором разрешен удар по ЛКМ")]
        [Range(0.5f, 1.0f)]
        [SerializeField] private float maxTensionThreshold = 0.85f;

        [Tooltip("Скорость возврата натяжения к центру при приближении курсора к персонажу")]
        [Range(1f, 30f)]
        [SerializeField] private float tensionReturnSpeed = 8f;

        [Header("--- 4. Размер и свойства удара (Strike Dimensions & Damage) ---")]
        [Tooltip("Дальность (длина) выпада/разреза в мировых координатах")]
        [Range(2.0f, 25.0f)]
        [SerializeField] private float strikeRange = 6.0f;

        [Tooltip("Ширина (толщина) зоны поражения удара")]
        [Range(0.2f, 4.0f)]
        [SerializeField] private float strikeWidth = 1.2f;

        [Tooltip("Длительность анимации пролета разреза (в секундах реального времени)")]
        [Range(0.05f, 0.6f)]
        [SerializeField] private float strikeDuration = 0.2f;

        [Tooltip("Урон нелетального удара по слабым точкам или телу врага")]
        [Min(0f)]
        [SerializeField] private float normalStrikeDamage = 35f;

        [Tooltip("Штраф к шкале фокуса при промахе")]
        [Min(0f)]
        [SerializeField] private float missPenalty = 25f;

        [Tooltip("Оставаться в режиме фокуса после успешного нелетального удара (если ресурс ещё остался)")]
        [SerializeField] private bool continueFocusAfterHit = false;

        [Header("--- 5. Управление и зона наведения (Input & Detection) ---")]
        [Tooltip("Радиус вокруг игрока для удобного наведения курсора ПКМ")]
        [Range(0.5f, 5.0f)]
        [SerializeField] private float playerHoverRadius = 1.8f;

        #region Public Properties
        public int MaxCells { get => Mathf.Clamp(maxCells, 1, FocusLiquidSimulation.MaxSupportedCells); set => maxCells = Mathf.Clamp(value, 1, FocusLiquidSimulation.MaxSupportedCells); }
        public float UnitsPerCell { get => Mathf.Max(10f, unitsPerCell); set => unitsPerCell = Mathf.Max(10f, value); }
        public int StartingFilledCells { get => Mathf.Clamp(startingFilledCells, 0, MaxCells); set => startingFilledCells = Mathf.Clamp(value, 0, MaxCells); }
        public int FocusStrikeCellCost { get => Mathf.Clamp(focusStrikeCellCost, 1, MaxCells); set => focusStrikeCellCost = Mathf.Clamp(value, 1, MaxCells); }
        public float MaxFocusAimDuration { get => Mathf.Max(0.5f, maxFocusAimDuration); set => maxFocusAimDuration = Mathf.Max(0.5f, value); }
        public float FocusGainOnKill { get => focusGainOnKill; set => focusGainOnKill = Mathf.Max(0f, value); }
        public float FocusGainOnDodge { get => focusGainOnDodge; set => focusGainOnDodge = Mathf.Max(0f, value); }
        public float FocusGainOnStaminaBreak { get => focusGainOnStaminaBreak; set => focusGainOnStaminaBreak = Mathf.Max(0f, value); }
        public float FocusGainOnAirJuggleHit { get => focusGainOnAirJuggleHit; set => focusGainOnAirJuggleHit = Mathf.Max(0f, value); }
        public float FocusGainOnDummyBreak { get => focusGainOnDummyBreak; set => focusGainOnDummyBreak = Mathf.Max(0f, value); }
        public float LethalWeakPointBonusLiquid { get => lethalWeakPointBonusLiquid; set => lethalWeakPointBonusLiquid = Mathf.Max(0f, value); }

        public float MaxFocus { get => MaxCells * UnitsPerCell; set => maxFocus = Mathf.Max(1f, value); }
        public float ActivationThreshold { get => FocusStrikeCellCost * UnitsPerCell; set => activationThreshold = Mathf.Max(0f, value); }
        public float FocusDrainRate { get => focusDrainRate; set => focusDrainRate = Mathf.Max(0f, value); }
        public float StartingFocus { get => StartingFilledCells * UnitsPerCell; set => startingFocus = value; }
        public float FocusGainOnHit { get => focusGainOnHit; set => focusGainOnHit = Mathf.Max(0f, value); }
        public float FocusGainOnParry { get => focusGainOnParry; set => focusGainOnParry = Mathf.Max(0f, value); }
        public float TimeScaleInFocus { get => timeScaleInFocus; set => timeScaleInFocus = Mathf.Clamp(value, 0.01f, 1f); }
        public float CameraZoomMultiplier { get => cameraZoomMultiplier; set => cameraZoomMultiplier = Mathf.Max(0.5f, value); }
        public float TransitionDuration { get => transitionDuration; set => transitionDuration = Mathf.Max(0.01f, value); }
        public float MaxStretchDistance { get => maxStretchDistance; set => maxStretchDistance = Mathf.Max(0.1f, value); }
        public float MaxTensionThreshold { get => maxTensionThreshold; set => maxTensionThreshold = Mathf.Clamp01(value); }
        public float TensionReturnSpeed { get => tensionReturnSpeed; set => tensionReturnSpeed = Mathf.Max(0.1f, value); }
        public float StrikeRange { get => strikeRange; set => strikeRange = Mathf.Max(0.5f, value); }
        public float StrikeWidth { get => strikeWidth; set => strikeWidth = Mathf.Max(0.1f, value); }
        public float StrikeDuration { get => strikeDuration; set => strikeDuration = Mathf.Max(0.01f, value); }
        public float NormalStrikeDamage { get => normalStrikeDamage; set => normalStrikeDamage = Mathf.Max(0f, value); }
        public float MissPenalty { get => missPenalty; set => missPenalty = Mathf.Max(0f, value); }
        public bool ContinueFocusAfterHit { get => continueFocusAfterHit; set => continueFocusAfterHit = value; }
        public float PlayerHoverRadius { get => playerHoverRadius; set => playerHoverRadius = Mathf.Max(0.1f, value); }
        #endregion

        private void Awake()
        {
            ApplyToManager();
        }

        private void Start()
        {
            ApplyToManager();
            if (FocusManager.Instance != null)
            {
                FocusManager.Instance.SetFocus(StartingFilledCells * UnitsPerCell, instantVisual: true);
            }
        }

        private void OnValidate()
        {
            maxCells = Mathf.Clamp(maxCells, 1, FocusLiquidSimulation.MaxSupportedCells);
            unitsPerCell = Mathf.Max(10f, unitsPerCell);
            startingFilledCells = Mathf.Clamp(startingFilledCells, 0, maxCells);
            focusStrikeCellCost = Mathf.Clamp(focusStrikeCellCost, 1, maxCells);
            maxFocus = maxCells * unitsPerCell;
            activationThreshold = focusStrikeCellCost * unitsPerCell;
            startingFocus = startingFilledCells * unitsPerCell;

            if (Application.isPlaying && FocusManager.Instance != null)
            {
                ApplyToManager();
            }
        }

        /// <summary>
        /// Передает актуальные параметры в синглтон FocusManager.
        /// </summary>
        [ContextMenu("Применить настройки в FocusManager")]
        public void ApplyToManager()
        {
            var manager = FocusManager.Instance;
            if (manager != null)
            {
                manager.ApplyPlayerConfig(this);
            }
        }

        [ContextMenu("Заполнить шкалу фокуса (100%)")]
        public void FillFocusContextMenu()
        {
            if (FocusManager.Instance != null)
            {
                FocusManager.Instance.RestoreFocusToFull();
            }
        }

        [ContextMenu("Сбросить шкалу фокуса (0%)")]
        public void EmptyFocusContextMenu()
        {
            if (FocusManager.Instance != null)
            {
                FocusManager.Instance.SetFocus(0f);
            }
        }
    }
}
