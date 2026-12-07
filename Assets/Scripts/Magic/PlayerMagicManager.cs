// Assets/Scripts/Magic/PlayerMagicManager.cs
using System;
using System.Collections.Generic;
using UnityEngine;
using Fencing;
using Combat.Common;
using Combat.Dialogue;
using Combat.Player;
using Combat.Tutorial;
using Combat.UI;

namespace Magic
{
    /// <summary>
    /// Менеджер новой системы магии:
    /// - Колёсико мыши (вверх/вниз) переключает 3 категории: Урон, Контроль, Мобильность (как карты Твистед Фейта).
    /// - Клавиши Q / E / R набирают комбинацию выбранной категории.
    /// - ПКМ (RMB) подтверждает и применяет заклинание.
    ///   Урон: Q R (Огненный шар)
    ///   Контроль: E E (Дымовая завеса)
    ///   Мобильность: R R Q (Обмен местами с самым дальним врагом)
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerMagicManager : MonoBehaviour
    {
        [Header("--- Список доступных заклинаний ---")]
        [Tooltip("Список заклинаний, доступных персонажу")]
        [SerializeField] private List<BaseMagicSpell> availableSpells = new List<BaseMagicSpell>();

        [Header("--- Категория и ввод (Колёсико + Q/E/R + ПКМ) ---")]
        [Tooltip("Текущая выбранная категория магии")]
        [SerializeField] private MagicCategory currentCategory = MagicCategory.Damage;

        [Tooltip("Требовать ли переключение в стойку Магии (Ctrl), чтобы применять заклинания на ПКМ")]
        [SerializeField] private bool requireMagicStance = false;

        [Tooltip("Максимальная длина буфера комбинации (Q/E/R)")]
        [Range(1, 6)]
        [SerializeField] private int maxComboLength = 4;

        [Tooltip("Небольшая задержка между успешными кастами в секундах")]
        [SerializeField] private float castCooldown = 0.35f;

        [Tooltip("Задержка между переключениями категории колёсиком мыши (антидребезг)")]
        [SerializeField] private float scrollCooldown = 0.06f;

        [Tooltip("Очищать ли набранную комбинацию при смене категории")]
        [SerializeField] private bool clearBufferOnCategorySwitch = true;

        [Header("--- Общие настройки магии ---")]
        [Tooltip("Время штрафного КД (блокировки магии) при неверной комбинации")]
        [SerializeField] private float lockoutDuration = 3.0f;

        [Tooltip("Устаревший параметр (сохранён для совместимости настроек)")]
        [SerializeField] private float regenerationInterval = 10f;

        [Range(1, 6)]
        [SerializeField] private int sequenceLength = 3;

        [SerializeField] private bool allowDuplicates = true;
        [SerializeField] private bool failOnLMBRelease = false;
        [SerializeField] private float arrowSize = 48f;
        [SerializeField] private float arrowSpacing = 8f;
        [SerializeField] private Color successColor = new Color(0.2f, 1.0f, 0.4f, 1f);
        [SerializeField] private Color failureColor = new Color(1.0f, 0.2f, 0.25f, 1f);
        [SerializeField] private Color dimmedBorderColor = new Color(0.35f, 0.35f, 0.4f, 0.5f);
        [SerializeField] private Color dimmedFillColor = new Color(0.02f, 0.02f, 0.03f, 0.45f);
        [Range(0f, 1f)]
        [SerializeField] private float dimmedAlpha = 0.4f;

        [Header("--- Блокировка ротации (для обучения) ---")]
        [SerializeField] private bool lockSpellRotation = false;
        [SerializeField] private BaseMagicSpell lockedSpell;

        [Header("--- Текущее состояние (Debug) ---")]
        [SerializeField] private BaseMagicSpell currentActiveSpell;
        [SerializeField] private List<MagicRuneKey> currentInputBuffer = new List<MagicRuneKey>();
        [SerializeField] private bool isLockedOut = false;
        [SerializeField] private float lockoutTimeRemaining = 0f;

        [Header("--- Ссылки ---")]
        [SerializeField] private FencingWheelUI wheelUI;
        [SerializeField] private FencingWheel wheel;
        [SerializeField] private MagicCategoryCardVisual cardVisual;

        private PlayerHealth2D _playerHealth;
        private float _scrollCooldownTimer;
        private float _castCooldownTimer;
        private float _blockFocusUntilTime = -1f;

        public static PlayerMagicManager ActiveInstance { get; private set; }

        public event Action<BaseMagicSpell> OnActiveSpellChanged;
        public event Action<MagicCategory> OnCategoryChanged;
        public event Action<IReadOnlyList<MagicRuneKey>> OnInputBufferChanged;
        public event Action<BaseMagicSpell> OnSpellCastSucceeded;
        public event Action<BaseMagicSpell, string> OnSpellCastFailed;

        #region Properties
        public bool RequireMagicStance { get => requireMagicStance; set => requireMagicStance = value; }
        public bool HasPendingComboInput => currentInputBuffer != null && currentInputBuffer.Count > 0;
        public bool ShouldBlockFocusRMB() => HasPendingComboInput || Time.unscaledTime < _blockFocusUntilTime || EtherealSpell.IsPlayerEthereal || SoulLinkSpell.IsSelectingTargets || AnchorRecallSpell.IsPlayerRecalling || ThreadPullSpell.IsPreparingYank;
        public MagicCategory CurrentCategory => currentCategory;
        public IReadOnlyList<MagicRuneKey> CurrentInputBuffer => currentInputBuffer;
        public bool IsLockedOut => isLockedOut;
        public float LockoutTimeRemaining => lockoutTimeRemaining;
        public bool IsRotationLocked => lockSpellRotation;
        public BaseMagicSpell LockedSpell => lockedSpell;
        public IReadOnlyList<BaseMagicSpell> AvailableSpells => availableSpells;
        public BaseMagicSpell CurrentActiveSpell => currentActiveSpell;

        public float RegenerationInterval
        {
            get => regenerationInterval;
            set { regenerationInterval = Mathf.Max(0.5f, value); ApplySharedSettingsToSpells(); }
        }

        public float LockoutDuration
        {
            get => lockoutDuration;
            set { lockoutDuration = Mathf.Max(0.5f, value); ApplySharedSettingsToSpells(); }
        }

        public int SequenceLength
        {
            get => sequenceLength;
            set { sequenceLength = Mathf.Clamp(value, 1, 6); ApplySharedSettingsToSpells(); }
        }

        public bool AllowDuplicates
        {
            get => allowDuplicates;
            set { allowDuplicates = value; ApplySharedSettingsToSpells(); }
        }

        public bool FailOnLMBRelease
        {
            get => failOnLMBRelease;
            set { failOnLMBRelease = value; ApplySharedSettingsToSpells(); }
        }

        public float ArrowSize
        {
            get => arrowSize;
            set { arrowSize = Mathf.Max(8f, value); ApplySharedSettingsToSpells(); }
        }

        public float ArrowSpacing
        {
            get => arrowSpacing;
            set { arrowSpacing = Mathf.Max(0f, value); ApplySharedSettingsToSpells(); }
        }

        public Color SuccessColor
        {
            get => successColor;
            set { successColor = value; ApplySharedSettingsToSpells(); }
        }

        public Color FailureColor
        {
            get => failureColor;
            set { failureColor = value; ApplySharedSettingsToSpells(); }
        }

        public Color DimmedBorderColor
        {
            get => dimmedBorderColor;
            set { dimmedBorderColor = value; ApplySharedSettingsToSpells(); }
        }

        public Color DimmedFillColor
        {
            get => dimmedFillColor;
            set { dimmedFillColor = value; ApplySharedSettingsToSpells(); }
        }

        public float DimmedAlpha
        {
            get => dimmedAlpha;
            set { dimmedAlpha = Mathf.Clamp01(value); ApplySharedSettingsToSpells(); }
        }
        #endregion

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            ActiveInstance = null;
        }

        private void Awake()
        {
            ActiveInstance = this;
            EnsureReferences();
            DiscoverSpellsOnPlayer();
        }

        private void OnEnable()
        {
            ActiveInstance = this;
            Combat.Settings.CombatSettingsManager.OnSettingsChanged -= HandleSettingsChanged;
            Combat.Settings.CombatSettingsManager.OnSettingsChanged += HandleSettingsChanged;

            if (Combat.Settings.CombatSettingsManager.Instance != null &&
                Combat.Settings.CombatSettingsManager.Instance.CurrentSettings != null)
            {
                HandleSettingsChanged(Combat.Settings.CombatSettingsManager.Instance.CurrentSettings);
            }
        }

        private void OnDisable()
        {
            Combat.Settings.CombatSettingsManager.OnSettingsChanged -= HandleSettingsChanged;
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        private void HandleSettingsChanged(Combat.Settings.WheelSettingsData data)
        {
            if (data != null && data.arrowIconSize > 0f)
            {
                ArrowSize = data.arrowIconSize;
            }
        }

        private void Start()
        {
            EnsureReferences();
            DiscoverSpellsOnPlayer();

            if (lockSpellRotation && lockedSpell != null)
            {
                LockToSpell(lockedSpell);
            }
            else
            {
                SelectCategory(currentCategory, forceNotify: true);
            }
        }

        private void Update()
        {
            if (_scrollCooldownTimer > 0f)
            {
                _scrollCooldownTimer = Mathf.Max(0f, _scrollCooldownTimer - Time.deltaTime);
            }
            if (_castCooldownTimer > 0f)
            {
                _castCooldownTimer = Mathf.Max(0f, _castCooldownTimer - Time.deltaTime);
            }

            if (isLockedOut)
            {
                lockoutTimeRemaining -= Time.deltaTime;
                if (lockoutTimeRemaining <= 0f)
                {
                    EndLockout();
                }
                else
                {
                    PushComboDisplayToHUD();
                }
            }

            if (PauseMenuController.IsGamePaused) return;
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive) return;
            if (wheel != null && wheel.IsPanelOpen) return;
            if (_playerHealth != null && _playerHealth.IsDead) return;
            if (FocusManager.Instance != null && FocusManager.Instance.isFocusActive) return;
            if (SoulLinkSpell.IsSelectingTargets) return;
            if (ThreadPullSpell.IsPreparingYank) return;
            if (AnchorRecallSpell.IsPlayerRecalling)
            {
                if (currentInputBuffer.Count > 0) ClearInputBuffer();
                return;
            }

            if (PlayerCapabilityController.Instance != null && !PlayerCapabilityController.Instance.CanCastMagic)
            {
                if (currentInputBuffer.Count > 0) ClearInputBuffer();
                return;
            }

            if (requireMagicStance && wheel != null && wheel.CurrentStance != StanceType.Magic)
            {
                if (currentInputBuffer.Count > 0) ClearInputBuffer();
                return;
            }

            // 1. Выбор категории колёсиком мыши (вверх/вниз)
            float scrollDelta = ReadMouseScrollDelta();
            if (Mathf.Abs(scrollDelta) > 0.01f && _scrollCooldownTimer <= 0f)
            {
                _scrollCooldownTimer = scrollCooldown;
                if (scrollDelta > 0f)
                {
                    SelectPreviousCategory();
                }
                else
                {
                    SelectNextCategory();
                }
            }

            if (isLockedOut) return;

            // 2. Ввод рун Q / E / R
            if (ReadRuneInput(out MagicRuneKey pressedRune))
            {
                AppendRuneToBuffer(pressedRune);
            }

            // Очистка буфера по Backspace или СКМ
            if (ReadClearBufferInput() && currentInputBuffer.Count > 0)
            {
                ClearInputBuffer();
            }

            // 3. Подтверждение заклинания по ПКМ
            if (ReadConfirmRMBDown())
            {
                ConfirmComboOnRMB();
            }
        }

        public void SelectNextCategory()
        {
            if (lockSpellRotation && lockedSpell != null) return;
            SelectCategory(MagicCategoryUtility.Next(currentCategory));
        }

        public void SelectPreviousCategory()
        {
            if (lockSpellRotation && lockedSpell != null) return;
            SelectCategory(MagicCategoryUtility.Previous(currentCategory));
        }

        public void SelectCategory(MagicCategory newCategory, bool forceNotify = false)
        {
            if (lockSpellRotation && lockedSpell != null)
            {
                newCategory = lockedSpell.Category;
            }

            bool changed = (currentCategory != newCategory);
            currentCategory = newCategory;

            if (changed && clearBufferOnCategorySwitch && currentInputBuffer.Count > 0)
            {
                currentInputBuffer.Clear();
                OnInputBufferChanged?.Invoke(currentInputBuffer);
            }

            BaseMagicSpell primary = GetPrimarySpellForCategory(currentCategory);
            if (primary != null)
            {
                ActivateSpell(primary);
            }

            if (changed || forceNotify)
            {
                OnCategoryChanged?.Invoke(currentCategory);
            }

            RefreshAllVisuals();
        }

        private int GetEffectiveMaxComboLength()
        {
            int effective = maxComboLength;
            if (availableSpells != null)
            {
                for (int i = 0; i < availableSpells.Count; i++)
                {
                    var sp = availableSpells[i];
                    if (sp != null && sp.ComboSequence != null && sp.ComboSequence.Count > effective)
                    {
                        effective = sp.ComboSequence.Count;
                    }
                }
            }
            return effective;
        }

        public void AppendRuneToBuffer(MagicRuneKey rune)
        {
            if (isLockedOut) return;

            int effectiveMax = GetEffectiveMaxComboLength();
            if (currentInputBuffer.Count >= effectiveMax)
            {
                currentInputBuffer.Clear();
            }

            currentInputBuffer.Add(rune);
            OnInputBufferChanged?.Invoke(currentInputBuffer);
            RefreshAllVisuals();
        }

        public void ClearInputBuffer()
        {
            if (currentInputBuffer.Count == 0) return;
            currentInputBuffer.Clear();
            OnInputBufferChanged?.Invoke(currentInputBuffer);
            RefreshAllVisuals();
        }

        public BaseMagicSpell GetPrimarySpellForCategory(MagicCategory category)
        {
            if (lockSpellRotation && lockedSpell != null && lockedSpell.Category == category)
            {
                return lockedSpell;
            }

            if (availableSpells == null) return null;
            for (int i = 0; i < availableSpells.Count; i++)
            {
                var sp = availableSpells[i];
                if (sp != null && sp.Category == category)
                {
                    return sp;
                }
            }
            return null;
        }

        public string GetCategoryComboHint(MagicCategory category)
        {
            if (lockSpellRotation && lockedSpell != null && lockedSpell.Category == category)
            {
                return lockedSpell.GetComboDisplayString();
            }

            if (availableSpells == null || availableSpells.Count == 0) return "";

            var hints = new List<string>();
            for (int i = 0; i < availableSpells.Count; i++)
            {
                var sp = availableSpells[i];
                if (sp == null || sp.Category != category) continue;
                string combo = sp.GetComboDisplayString();
                if (!string.IsNullOrEmpty(combo) && !hints.Contains(combo))
                {
                    hints.Add(combo);
                }
            }

            return hints.Count > 0 ? string.Join("  |  ", hints) : "";
        }

        public BaseMagicSpell GetMatchingSpellInCurrentCategory()
        {
            if (currentInputBuffer == null || currentInputBuffer.Count == 0) return null;
            if (availableSpells == null) return null;

            for (int i = 0; i < availableSpells.Count; i++)
            {
                var sp = availableSpells[i];
                if (sp == null || sp.Category != currentCategory) continue;
                if (lockSpellRotation && lockedSpell != null && sp != lockedSpell) continue;
                if (sp.MatchesCombo(currentInputBuffer))
                {
                    return sp;
                }
            }
            return null;
        }

        private void ConfirmComboOnRMB()
        {
            if (AnchorRecallSpell.IsPlayerRecalling)
            {
                ClearInputBuffer();
                return;
            }
            if (_castCooldownTimer > 0f || isLockedOut) return;

            if (currentInputBuffer.Count == 1 &&
                currentInputBuffer[0] == MagicRuneKey.R &&
                ThreadPullSpell.ActiveInstance != null &&
                ThreadPullSpell.ActiveInstance.CanBeginYank())
            {
                _blockFocusUntilTime = Time.unscaledTime + 0.35f;
                currentInputBuffer.Clear();
                OnInputBufferChanged?.Invoke(currentInputBuffer);
                ThreadPullSpell.ActiveInstance.BeginYankHold();
                if (wheelUI != null)
                {
                    wheelUI.FlashComboResult(true);
                }
                RefreshAllVisuals();
                return;
            }

            if (currentInputBuffer.Count == 0)
            {
                if (EtherealSpell.IsPlayerEthereal &&
                    EtherealSpell.ActiveInstance != null &&
                    EtherealSpell.ActiveInstance.TryEarlyExitOnRMB())
                {
                    _blockFocusUntilTime = Time.unscaledTime + 0.25f;
                }
                return;
            }

            _blockFocusUntilTime = Time.unscaledTime + 0.22f;

            BaseMagicSpell matched = GetMatchingSpellInCurrentCategory();
            if (matched != null)
            {
                if (EtherealSpell.IsPlayerEthereal && !(matched is EtherealSpell))
                {
                    Vector3 msgPos = transform.position + Vector3.up * 1.6f;
                    CombatFloatingText.Spawn(msgPos, "Нельзя атаковать в бесплотности!", MagicCategoryUtility.GetCardBorderColor(MagicCategory.Ethereal), 0.95f);
                    ClearInputBuffer();
                    return;
                }

                if (!matched.CanCastNow(out string failReason))
                {
                    Vector3 msgPos = transform.position + Vector3.up * 1.6f;
                    CombatFloatingText.Spawn(msgPos, string.IsNullOrEmpty(failReason) ? "Невозможно применить!" : failReason, MagicCategoryUtility.GetCardBorderColor(currentCategory), 0.95f);
                    ClearInputBuffer();
                    return;
                }

                if (!matched.HasEnoughCellsForCast(out int neededCells, out string cellFailReason))
                {
                    FocusManager.Instance?.NotifyInsufficientCells(neededCells);
                    MagicFeedbackVfx.PlayActionBlocked();
                    ClearInputBuffer();
                    return;
                }

                currentActiveSpell = matched;
                matched.TryExecuteComboSuccess();
                _castCooldownTimer = castCooldown;
                currentInputBuffer.Clear();

                OnInputBufferChanged?.Invoke(currentInputBuffer);
                OnSpellCastSucceeded?.Invoke(matched);

                if (wheelUI != null)
                {
                    wheelUI.FlashComboResult(true);
                }
                RefreshAllVisuals();
            }
            else
            {
                BaseMagicSpell failTarget = GetPrimarySpellForCategory(currentCategory) ?? currentActiveSpell;
                string entered = FormatBuffer(currentInputBuffer);
                string expected = failTarget != null ? failTarget.GetComboDisplayString() : "";
                string reason = string.IsNullOrEmpty(expected)
                    ? $"Неверная комбинация: {entered}"
                    : $"Неверная комбинация ({entered} вместо {expected})";

                currentInputBuffer.Clear();
                OnInputBufferChanged?.Invoke(currentInputBuffer);

                StartLockout();

                if (failTarget != null)
                {
                    failTarget.TriggerComboFailure(reason);
                }

                OnSpellCastFailed?.Invoke(failTarget, reason);

                if (wheelUI != null)
                {
                    wheelUI.FlashComboResult(false);
                }
                RefreshAllVisuals();
            }
        }

        private void StartLockout()
        {
            isLockedOut = true;
            lockoutTimeRemaining = lockoutDuration;
            if (wheel != null)
            {
                wheel.IsMagicLocked = true;
            }
        }

        private void EndLockout()
        {
            isLockedOut = false;
            lockoutTimeRemaining = 0f;
            if (wheel != null)
            {
                wheel.IsMagicLocked = false;
            }
            RefreshAllVisuals();
        }

        public void LockToSpell(BaseMagicSpell spell)
        {
            if (spell == null) return;
            lockSpellRotation = true;
            lockedSpell = spell;
            currentCategory = spell.Category;
            currentInputBuffer.Clear();
            ActivateSpell(spell);
            OnCategoryChanged?.Invoke(currentCategory);
            OnInputBufferChanged?.Invoke(currentInputBuffer);
            RefreshAllVisuals();
        }

        public void UnlockSpellRotation()
        {
            lockSpellRotation = false;
            lockedSpell = null;
            RefreshAllVisuals();
        }

        public void DiscoverSpellsOnPlayer()
        {
            if (availableSpells == null) availableSpells = new List<BaseMagicSpell>();

            var found = GetComponents<BaseMagicSpell>();
            foreach (var sp in found)
            {
                if (sp != null && !availableSpells.Contains(sp))
                {
                    availableSpells.Add(sp);
                }
            }

            if (Application.isPlaying && GetComponent<SwapSpell>() == null)
            {
                var swap = gameObject.AddComponent<SwapSpell>();
                if (swap != null && !availableSpells.Contains(swap))
                {
                    availableSpells.Add(swap);
                }
            }

            if (Application.isPlaying && GetComponent<EtherealSpell>() == null)
            {
                var ethereal = gameObject.AddComponent<EtherealSpell>();
                if (ethereal != null && !availableSpells.Contains(ethereal))
                {
                    availableSpells.Add(ethereal);
                }
            }

            if (Application.isPlaying && GetComponent<SoulLinkSpell>() == null)
            {
                var soulLink = gameObject.AddComponent<SoulLinkSpell>();
                if (soulLink != null && !availableSpells.Contains(soulLink))
                {
                    availableSpells.Add(soulLink);
                }
            }

            if (Application.isPlaying && GetComponent<KunaiSpell>() == null)
            {
                var kunai = gameObject.AddComponent<KunaiSpell>();
                if (kunai != null && !availableSpells.Contains(kunai))
                {
                    availableSpells.Add(kunai);
                }
            }

            if (Application.isPlaying && GetComponent<AnchorRecallSpell>() == null)
            {
                var anchor = gameObject.AddComponent<AnchorRecallSpell>();
                if (anchor != null && !availableSpells.Contains(anchor))
                {
                    availableSpells.Add(anchor);
                }
            }

            if (Application.isPlaying && GetComponent<ThreadPullSpell>() == null)
            {
                var threadPull = gameObject.AddComponent<ThreadPullSpell>();
                if (threadPull != null && !availableSpells.Contains(threadPull))
                {
                    availableSpells.Add(threadPull);
                }
            }

            if (Application.isPlaying && cardVisual == null)
            {
                cardVisual = GetComponent<MagicCategoryCardVisual>() ?? gameObject.AddComponent<MagicCategoryCardVisual>();
            }

            foreach (var sp in availableSpells)
            {
                if (sp != null)
                {
                    sp.MagicManager = this;
                    sp.enabled = true;
                }
            }

            ApplySharedSettingsToSpells();
        }

        public void ApplySharedSettingsToSpells()
        {
            if (availableSpells == null) return;
            foreach (var sp in availableSpells)
            {
                if (sp == null) continue;
                sp.SyncSharedSettings(
                    regenerationInterval,
                    lockoutDuration,
                    sequenceLength,
                    allowDuplicates,
                    failOnLMBRelease,
                    arrowSize,
                    arrowSpacing,
                    successColor,
                    failureColor,
                    dimmedBorderColor,
                    dimmedFillColor,
                    dimmedAlpha
                );
            }
        }

        public void ActivateSpell(BaseMagicSpell spellToActivate)
        {
            if (spellToActivate == null) return;
            EnsureReferences();

            currentActiveSpell = spellToActivate;
            spellToActivate.enabled = true;

            if (wheelUI != null)
            {
                wheelUI.ActiveSpell = spellToActivate;
            }

            OnActiveSpellChanged?.Invoke(spellToActivate);
            RefreshAllVisuals();
        }

        public void OnSpellFinished(BaseMagicSpell spell, bool wasSuccess)
        {
            RefreshAllVisuals();
        }

        public void RefreshAllVisuals()
        {
            PushComboDisplayToHUD();
            if (cardVisual != null)
            {
                cardVisual.RefreshDisplay();
            }
        }

        private void PushComboDisplayToHUD()
        {
            if (wheelUI == null) return;
            BaseMagicSpell primary = GetPrimarySpellForCategory(currentCategory) ?? currentActiveSpell;
            BaseMagicSpell matched = GetMatchingSpellInCurrentCategory();
            wheelUI.UpdateMagicComboDisplay(currentCategory, currentInputBuffer, primary, matched, isLockedOut, lockoutTimeRemaining);
        }

        private static string FormatBuffer(IReadOnlyList<MagicRuneKey> buffer)
        {
            if (buffer == null || buffer.Count == 0) return "";
            var parts = new string[buffer.Count];
            for (int i = 0; i < buffer.Count; i++)
            {
                parts[i] = MagicCategoryUtility.GetRuneLabel(buffer[i]);
            }
            return string.Join(" ", parts);
        }

        private static float ReadMouseScrollDelta()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                return mouse.scroll.ReadValue().y;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.GetAxis("Mouse ScrollWheel");
            }
            catch { }
#endif
            return 0f;
        }

        private static bool ReadRuneInput(out MagicRuneKey rune)
        {
            rune = MagicRuneKey.Q;

#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (kb.qKey.wasPressedThisFrame) { rune = MagicRuneKey.Q; return true; }
                if (kb.eKey.wasPressedThisFrame) { rune = MagicRuneKey.E; return true; }
                bool ctrlHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
                if (!ctrlHeld && kb.rKey.wasPressedThisFrame) { rune = MagicRuneKey.R; return true; }
                return false;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                if (Input.GetKeyDown(KeyCode.Q)) { rune = MagicRuneKey.Q; return true; }
                if (Input.GetKeyDown(KeyCode.E)) { rune = MagicRuneKey.E; return true; }
                bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (!ctrlHeld && Input.GetKeyDown(KeyCode.R)) { rune = MagicRuneKey.R; return true; }
            }
            catch { }
#endif
            return false;
        }

        private static bool ReadConfirmRMBDown()
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                return mouse.rightButton.wasPressedThisFrame;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.GetMouseButtonDown(1);
            }
            catch { }
#endif
            return false;
        }

        private static bool ReadClearBufferInput()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (kb != null && kb.backspaceKey.wasPressedThisFrame) return true;
            if (mouse != null && mouse.middleButton.wasPressedThisFrame) return true;
            if (kb != null || mouse != null) return false;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetMouseButtonDown(2)) return true;
            }
            catch { }
#endif
            return false;
        }

        private void EnsureReferences()
        {
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
            if (cardVisual == null) cardVisual = GetComponent<MagicCategoryCardVisual>();

            if (wheelUI == null)
            {
#if UNITY_6000_0_OR_NEWER
                wheelUI = FindAnyObjectByType<FencingWheelUI>();
#else
                wheelUI = FindObjectOfType<FencingWheelUI>();
#endif
            }

            if (wheel == null)
            {
                wheel = GetComponentInChildren<FencingWheel>();
                if (wheel == null)
                {
#if UNITY_6000_0_OR_NEWER
                    wheel = FindAnyObjectByType<FencingWheel>();
#else
                    wheel = FindObjectOfType<FencingWheel>();
#endif
                }
            }
        }

        private void OnValidate()
        {
            regenerationInterval = Mathf.Max(0.5f, regenerationInterval);
            lockoutDuration = Mathf.Max(0.5f, lockoutDuration);
            sequenceLength = Mathf.Clamp(sequenceLength, 1, 6);
            maxComboLength = Mathf.Clamp(maxComboLength, 1, 6);
            arrowSize = Mathf.Max(8f, arrowSize);
            arrowSpacing = Mathf.Max(0f, arrowSpacing);

            ApplySharedSettingsToSpells();
        }
    }
}
