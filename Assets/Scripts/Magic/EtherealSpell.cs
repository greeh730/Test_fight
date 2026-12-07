// Assets/Scripts/Magic/EtherealSpell.cs
using System;
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Player;
using Fencing;

namespace Magic
{
    /// <summary>
    /// Заклинание "Бесплотность" (комбинация из 4 символов: Q E R Q).
    /// - Переводит игрока в бесплотное состояние: враги теряют игрока и не атакуют,
    ///   физика столкновений с врагами игнорируется, но игрок также не может атаковать.
    /// - Активно расходует шкалу фокуса (FocusManager); при обнулении или повторном нажатии ПКМ режим завершается.
    /// - Запускает визуальный переход входа/выхода и упрощает сцену до геометрических примитивов.
    /// </summary>
    [DisallowMultipleComponent]
    public class EtherealSpell : BaseMagicSpell
    {
        private struct IgnoredColliderPair
        {
            public Collider2D playerCollider;
            public Collider2D otherCollider;
        }

        [Header("--- Настройки заклинания Бесплотность ---")]
        [Tooltip("Длительность действия бесплотности в секундах (за 2 полные ячейки)")]
        [Min(0.5f)]
        [SerializeField] private float etherealDuration = 6.0f;

        [Tooltip("Устаревший параметр (не используется в дискретной системе ячеек)")]
        [Min(1f)]
        [SerializeField] private float minFocusToActivate = 15f;

        [Tooltip("Устаревший параметр (не используется в дискретной системе ячеек)")]
        [Min(1f)]
        [SerializeField] private float focusDrainPerSecond = 18f;

        [Tooltip("Разрешить досрочный выход из бесплотности нажатием ПКМ (при пустом буфере)")]
        [SerializeField] private bool allowRmbEarlyExit = true;

        [Tooltip("Защита от мгновенного выхода на том же клике ПКМ, которым заклинание было активировано")]
        [SerializeField] private float earlyExitGracePeriod = 0.35f;

        [Tooltip("Проходить сквозь коллайдеры врагов и манекенов в бесплотности")]
        [SerializeField] private bool ignoreEnemyCollisions = true;

        [Tooltip("Устаревший параметр штрафа фокуса (отключён)")]
        [Min(0f)]
        [SerializeField] private float failFocusPenalty = 0f;

        [Header("--- Текущее состояние (Debug) ---")]
        [SerializeField] private bool isEtherealActive = false;

        public static bool IsPlayerEthereal { get; private set; }
        public static EtherealSpell ActiveInstance { get; private set; }
        public static event Action<bool> OnEtherealStateChanged;

        public bool IsEtherealActive => isEtherealActive;
        public float EtherealDuration => Mathf.Max(0.5f, etherealDuration);
        public float RemainingDurationRatio01 => isEtherealActive && etherealDuration > 0.01f
            ? Mathf.Clamp01(_remainingEtherealTime / etherealDuration)
            : 0f;

        public EtherealSpell()
        {
            cellCost = 2;
        }

        private static Sprite _cachedEtherealIcon;
        private readonly List<IgnoredColliderPair> _ignoredPairs = new List<IgnoredColliderPair>();
        private PlayerHealth2D _playerHealth;
        private Rigidbody2D _rb;
        private float _enteredUnscaledTime = -10f;
        private float _remainingEtherealTime;
        private float _collisionRefreshTimer;
        private float _lowFocusTickTimer;
        private float _flightSparkleTimer;
        private static float _lastBlockedNotifyTime = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsPlayerEthereal = false;
            ActiveInstance = null;
            OnEtherealStateChanged = null;
            _lastBlockedNotifyTime = -10f;
        }

        private void Reset()
        {
            cellCost = 2;
            ApplyEtherealDefaults();
        }

        protected virtual void Awake()
        {
            ApplyEtherealDefaults();
            _playerHealth = GetComponent<PlayerHealth2D>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
        }

        protected override void OnDisable()
        {
            if (isEtherealActive)
            {
                ExitEthereal(immediate: true);
            }
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
            base.OnDisable();
        }

        private void OnDestroy()
        {
            if (isEtherealActive)
            {
                ExitEthereal(immediate: true);
            }
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        private void ApplyEtherealDefaults()
        {
            spellName = "Бесплотность";
            category = MagicCategory.Ethereal;
            comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.E, MagicRuneKey.R, MagicRuneKey.Q };
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Ethereal);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Ethereal);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Ethereal);
            EnsureEtherealIcon();
        }

        private void EnsureEtherealIcon()
        {
            if (spellIcon != null) return;
            if (_cachedEtherealIcon == null)
            {
                _cachedEtherealIcon = CreateEtherealIconSprite();
            }
            spellIcon = _cachedEtherealIcon;
        }

        public override int GetEffectiveCellCost() => isEtherealActive ? 0 : Mathf.Max(0, cellCost);

        public override bool CanCastNow(out string failReason)
        {
            failReason = null;
            return true;
        }

        protected override void OnCastSuccess()
        {
            if (isEtherealActive)
            {
                ExitEthereal(immediate: false);
            }
            else
            {
                EnterEthereal();
            }
        }

        protected override void OnCastFailure(string reason)
        {
            Vector3 pos = transform.position + Vector3.up * 1.35f;
            CombatFloatingText.Spawn(pos, "Сбой бесплотности!", new Color(0.85f, 0.35f, 1f, 1f), 0.95f);
        }

        public bool TryEarlyExitOnRMB()
        {
            if (!isEtherealActive || !allowRmbEarlyExit) return false;
            if (Time.unscaledTime - _enteredUnscaledTime < earlyExitGracePeriod) return false;

            ExitEthereal(immediate: false);
            return true;
        }

        [ContextMenu("Активировать Бесплотность (Enter Ethereal)")]
        public void EnterEthereal()
        {
            if (isEtherealActive) return;

            isEtherealActive = true;
            IsPlayerEthereal = true;
            ActiveInstance = this;
            _enteredUnscaledTime = Time.unscaledTime;
            _remainingEtherealTime = Mathf.Max(0.5f, etherealDuration);
            _collisionRefreshTimer = 0.25f;
            _lowFocusTickTimer = 0.25f;
            _flightSparkleTimer = 0f;
            if (_rb == null) _rb = GetComponent<Rigidbody2D>();

            if (FocusManager.Instance != null && FocusManager.Instance.isFocusActive)
            {
                FocusManager.Instance.ExitFocus();
            }

            var fencingPlayer = GetComponent<FencingPlayer>();
            if (fencingPlayer != null)
            {
                fencingPlayer.CancelPendingAttack();
            }

#if UNITY_6000_0_OR_NEWER
            var enemies = FindObjectsByType<EnemyAIController2D>();
#else
            var enemies = FindObjectsOfType<EnemyAIController2D>();
#endif
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null)
                {
                    enemies[i].ForceLoseTargetForEthereal();
                }
            }

            if (ignoreEnemyCollisions)
            {
                ApplyEnemyCollisionIgnore();
            }

            EtherealRealmVisualController.GetOrCreate().EnterEtherealRealm(transform);

            MagicFeedbackVfx.PlayEtherealEnter();
            MagicFeedbackVfx.ShakeCamera(0.04f, 0.08f);

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlaySmoke(0.85f);
            }

            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.6f, "БЕСПЛОТНОСТЬ", new Color(1f, 0.92f, 0.35f, 1f), 1.05f);
            OnEtherealStateChanged?.Invoke(true);
        }

        [ContextMenu("Выйти из Бесплотности (Exit Ethereal)")]
        public void ExitEthereal(bool immediate = false)
        {
            if (!isEtherealActive) return;

            isEtherealActive = false;
            IsPlayerEthereal = false;
            RestoreIgnoredCollisions();

            if (EtherealRealmVisualController.ActiveInstance != null)
            {
                if (immediate)
                {
                    EtherealRealmVisualController.ActiveInstance.ForceImmediateRestore();
                }
                else
                {
                    EtherealRealmVisualController.ActiveInstance.ExitEtherealRealm(transform);
                }
            }

            if (!immediate)
            {
                MagicFeedbackVfx.PlayEtherealExit();
                MagicFeedbackVfx.ShakeCamera(0.04f, 0.08f);

                if (SoundManager.Instance != null)
                {
                    SoundManager.Instance.PlaySmoke(0.65f);
                }
                CombatFloatingText.Spawn(transform.position + Vector3.up * 1.6f, "МАТЕРИАЛИЗАЦИЯ", new Color(0.76f, 0.45f, 1f, 1f), 1.0f);
            }

            OnEtherealStateChanged?.Invoke(false);
        }

        protected override void Update()
        {
            base.Update();

            if (!isEtherealActive) return;

            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
            if (_playerHealth != null && _playerHealth.IsDead)
            {
                ExitEthereal(immediate: false);
                return;
            }

            if (ignoreEnemyCollisions)
            {
                _collisionRefreshTimer -= Time.deltaTime;
                if (_collisionRefreshTimer <= 0f)
                {
                    _collisionRefreshTimer = 0.25f;
                    ApplyEnemyCollisionIgnore();
                }
            }

            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            if (_rb != null && _rb.linearVelocity.sqrMagnitude > 1.5f)
            {
                _flightSparkleTimer -= Time.deltaTime;
                if (_flightSparkleTimer <= 0f)
                {
                    _flightSparkleTimer = 0.065f;
                    MagicFeedbackVfx.SpawnBurstParticles(GetPlayerCenter(), new Color(1f, 0.95f, 0.58f, 0.85f), 1, 0.4f, 1.4f, 0.38f, 0.11f, 117);
                }
            }

            _remainingEtherealTime -= Time.deltaTime;
            float focusRatio = RemainingDurationRatio01;
            if (focusRatio < 0.28f && _remainingEtherealTime > 0.01f)
            {
                float urgency = Mathf.Clamp01(1f - focusRatio / 0.28f);
                _lowFocusTickTimer -= Time.deltaTime;
                if (_lowFocusTickTimer <= 0f)
                {
                    _lowFocusTickTimer = Mathf.Lerp(0.55f, 0.22f, urgency);
                    MagicFeedbackVfx.PlayEtherealLowFocusTick(urgency);
                }
            }

            if (_remainingEtherealTime <= 0.01f)
            {
                ExitEthereal(immediate: false);
            }
        }

        public static void NotifyBlockedAttack(Vector3 playerPos)
        {
            if (Time.unscaledTime - _lastBlockedNotifyTime < 0.65f) return;
            _lastBlockedNotifyTime = Time.unscaledTime;

            MagicFeedbackVfx.PlayActionBlocked();
            MagicFeedbackVfx.SpawnPulseRing(playerPos + Vector3.up * 0.5f, new Color(1f, 0.88f, 0.42f, 0.78f), 0.4f, 1.8f, 0.24f, 125);
            CombatFloatingText.Spawn(playerPos + Vector3.up * 1.45f, "Бесплотен — атака недоступна", new Color(1f, 0.88f, 0.45f, 1f), 0.7f, 0.6f, 0.065f, 34);
        }

        private Vector3 GetPlayerCenter()
        {
            var col = GetComponent<Collider2D>();
            return col != null ? col.bounds.center : transform.position;
        }

        private void ApplyEnemyCollisionIgnore()
        {
            Collider2D[] playerCols = GetComponentsInChildren<Collider2D>();
            if (playerCols == null || playerCols.Length == 0) return;

#if UNITY_6000_0_OR_NEWER
            var enemies = FindObjectsByType<EnemyAIController2D>();
            var dummies = FindObjectsByType<CombatDummy2D>();
#else
            var enemies = FindObjectsOfType<EnemyAIController2D>();
            var dummies = FindObjectsOfType<CombatDummy2D>();
#endif

            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null) IgnoreTargetColliders(playerCols, enemies[i].gameObject);
            }
            for (int i = 0; i < dummies.Length; i++)
            {
                if (dummies[i] != null) IgnoreTargetColliders(playerCols, dummies[i].gameObject);
            }
        }

        private void IgnoreTargetColliders(Collider2D[] playerCols, GameObject targetObj)
        {
            Collider2D[] targetCols = targetObj.GetComponentsInChildren<Collider2D>();
            for (int p = 0; p < playerCols.Length; p++)
            {
                Collider2D pc = playerCols[p];
                if (pc == null) continue;

                for (int t = 0; t < targetCols.Length; t++)
                {
                    Collider2D tc = targetCols[t];
                    if (tc == null || tc.isTrigger) continue;
                    if (Physics2D.GetIgnoreCollision(pc, tc)) continue;

                    Physics2D.IgnoreCollision(pc, tc, true);
                    _ignoredPairs.Add(new IgnoredColliderPair
                    {
                        playerCollider = pc,
                        otherCollider = tc
                    });
                }
            }
        }

        private void RestoreIgnoredCollisions()
        {
            for (int i = 0; i < _ignoredPairs.Count; i++)
            {
                IgnoredColliderPair pair = _ignoredPairs[i];
                if (pair.playerCollider != null && pair.otherCollider != null)
                {
                    Physics2D.IgnoreCollision(pair.playerCollider, pair.otherCollider, false);
                }
            }
            _ignoredPairs.Clear();
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Ethereal;
            if (comboSequence == null || comboSequence.Length != 4)
            {
                comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.E, MagicRuneKey.R, MagicRuneKey.Q };
            }
            EnsureEtherealIcon();
        }

        private static Sprite CreateEtherealIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    Color col = Color.clear;

                    if (d <= 11f)
                    {
                        float edge = Mathf.Clamp01((11f - d) * 0.9f);
                        col = new Color(1f, 0.9f, 0.25f, edge);
                    }
                    else if (Mathf.Abs(d - 18f) <= 2.1f)
                    {
                        float a = Mathf.Clamp01(1f - Mathf.Abs(d - 18f) / 2.1f);
                        col = new Color(0.82f, 0.55f, 1f, a * 0.95f);
                    }
                    else if (Mathf.Abs(d - 25.5f) <= 1.6f)
                    {
                        float a = Mathf.Clamp01(1f - Mathf.Abs(d - 25.5f) / 1.6f);
                        col = new Color(0.68f, 0.42f, 1f, a * 0.65f);
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
