using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Combat;
using Combat.Settings;
using Combat.UI;
using static Combat.Props.ShopUpgrade2D;

namespace Combat.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(SpriteRenderer))]
    public class PlayerHealth2D : MonoBehaviour, IHurtboxTarget2D
    {
        [Header("--- Health Settings ---")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float currentHealth = 100f;
        [SerializeField] private float invulnerabilityDuration = 0.4f;
        [Tooltip("Длительность оглушения игрока при получении любого удара (стан)")]
        [SerializeField] private float hitstunDuration = 0.28f;

        [Header("--- Death & Respawn Settings ---")]
        [Tooltip("Если включено (галочка), игрок погибает при HP <= 0. Если выключено — игрок бессмертен (HP не падает ниже 1).")]
        [SerializeField] private bool canDie = true;

        [Tooltip("Клавиша для быстрого перезапуска сцены")]
        [SerializeField] private KeyCode respawnKey = KeyCode.R;

        [Tooltip("Цвет спрайта игрока при гибели")]
        [SerializeField] private Color deathColor = new Color(0.35f, 0.35f, 0.35f, 0.85f);

        [Header("--- Feedback ---")]
        [Tooltip("Подкрашивать ли спрайт игрока при получении урона.")]
        [SerializeField] private bool flashOnHit = false;
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
        [SerializeField] private float flashDuration = 0.12f;

        [Header("--- Events ---")]
        public UnityEvent<float, float> onHealthChanged;
        public UnityEvent onDamaged;
        public UnityEvent onHealed;
        public UnityEvent onDeath;
        public UnityEvent onRespawn;

        public static event Action OnAnyPlayerDeath;
        public static event Action OnAnyPlayerRespawn;

        /// <summary>
        /// Вызывается при получении урона: (damage, worldHitPoint, splatterDirection).
        /// </summary>
        public event Action<float, Vector2, Vector2> OnBloodImpact;

        public static void TriggerDeathEvent() => OnAnyPlayerDeath?.Invoke();
        public static void TriggerRespawnEvent() => OnAnyPlayerRespawn?.Invoke();

        private Rigidbody2D _rb;
        private SpriteRenderer _sr;
        private PlayerController2D _movement;

        private Color _originalColor = Color.white;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Coroutine _flashRoutine;
        private Coroutine _iFrameRoutine;
        private bool _isInvulnerable;

        private static int healthUpgrades;
        private static int damageUpgrades;
        private static int speedUpgrades;
        private static BonusValues healthBonuses;
        private static BonusValues damageBonuses;
        private static BonusValues speedBonuses;
        private float appliedBonusHealth;

        public float MaxHealth => maxHealth;
        public int HealthUpgradeCount => healthUpgrades;
        public int DamageUpgradeCount => damageUpgrades;
        public int SpeedUpgradeCount => speedUpgrades;
        public float ShopDamageMultiplier => 1f + damageBonuses.first / 100f;
        public float ShopFocusDamageMultiplier => 1f + damageBonuses.second / 100f;
        public float ShopStaggerMultiplier => 1f + damageBonuses.third / 100f;
        public float ShopMovementMultiplier => 1f + speedBonuses.first / 100f;
        public float ShopAttackSpeedMultiplier => 1f + speedBonuses.second / 100f;
        public float ShopJumpHeightMultiplier => 1f + speedBonuses.third / 100f;
        private float IncomingDamageMultiplier => 1f - Mathf.Min(0.5f, healthBonuses.third / 100f);
        public float CurrentHealth => currentHealth;
        public bool IsInvulnerable => _isInvulnerable;
        private bool IsVisualTestScene => gameObject.scene.path == "Assets/Scenes/VisualTestScene.unity";
        public bool CanDie
        {
            get => !IsImmortalityActive();
            set => canDie = !IsVisualTestScene || value;
        }
        public bool IsDead { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetShopProgress()
        {
            healthUpgrades = 0;
            damageUpgrades = 0;
            speedUpgrades = 0;
            healthBonuses = damageBonuses = speedBonuses = default;
        }

        private bool IsImmortalityActive()
        {
            if (!IsVisualTestScene) return false;
            if (!canDie) return true;
            return CombatSettingsManager.Instance != null &&
                   CombatSettingsManager.Instance.CurrentSettings != null &&
                   CombatSettingsManager.Instance.CurrentSettings.immortalOneHp;
        }

        public void SetInvulnerable(bool invulnerable)
        {
            _isInvulnerable = invulnerable;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _sr = GetComponent<SpriteRenderer>();
            _movement = GetComponent<PlayerController2D>();

            if (_sr != null)
            {
                _sr.enabled = true;
                _originalColor = _sr.color;
            }
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            UpdateShopHealthCapacity();
            currentHealth = maxHealth;

            if (BloodVignetteUI.Instance == null)
            {
                BloodVignetteUI.EnsureExists();
            }
        }

        private void Start()
        {
            if (BloodVignetteUI.Instance == null)
            {
                BloodVignetteUI.EnsureExists();
            }
        }

        private void OnEnable()
        {
            if (_sr != null) _sr.enabled = true;
        }

        private void Update()
        {
            if (IsDead)
            {
                CheckRespawnInput();
            }
        }

        private void CheckRespawnInput()
        {
            bool keyPressed = false;

#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && (kb.rKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            {
                keyPressed = true;
            }
#endif
            try
            {
                if (!keyPressed && (Input.GetKeyDown(respawnKey) || Input.GetKeyDown(KeyCode.Space)))
                {
                    keyPressed = true;
                }
            }
            catch { }

            if (keyPressed)
            {
                RestartGame();
            }
        }

        public void TakeHit(AttackConfig attack, CombatZone hitZone, Vector2 hitPoint, Vector2 knockbackDirection)
        {
            if (_isInvulnerable || IsDead || Magic.EtherealSpell.IsPlayerEthereal) return;

            float damage = (attack != null ? attack.damage : 15f) * IncomingDamageMultiplier;
            Vector2 effectiveKnockbackDir = knockbackDirection;
            bool immortal = IsImmortalityActive();

            if (immortal)
            {
                // Режим бессмертия: HP не опускается ниже 1
                currentHealth = Mathf.Max(1f, currentHealth - damage);
            }
            else
            {
                currentHealth = Mathf.Max(0f, currentHealth - damage);
            }

            // Физический импульс отталкивания
            if (_rb != null && attack != null)
            {
                Vector2 kb = new Vector2(effectiveKnockbackDir.x * attack.knockbackForce.x, attack.knockbackForce.y);
                _rb.linearVelocity = kb;
            }

            // Оглушение (стан) игрока от любого удара
            if (_movement == null) _movement = GetComponent<PlayerController2D>();
            if (_movement != null) _movement.ApplyHitstun(hitstunDuration);

            onHealthChanged?.Invoke(currentHealth, maxHealth);
            onDamaged?.Invoke();

            Vector2 bloodOrigin = hitPoint != Vector2.zero ? hitPoint : (Vector2)transform.position;
            Vector2 splatterDir = Mathf.Abs(knockbackDirection.x) > 0.05f
                ? new Vector2(Mathf.Sign(knockbackDirection.x), 0.35f).normalized
                : new Vector2(Mathf.Sign(transform.position.x - bloodOrigin.x), 0.35f).normalized;
            OnBloodImpact?.Invoke(damage, bloodOrigin, splatterDir);

            if (flashOnHit && flashDuration > 0f)
            {
                if (_flashRoutine != null) StopCoroutine(_flashRoutine);
                _flashRoutine = StartCoroutine(FlashRoutine());
            }

            if (_iFrameRoutine != null) StopCoroutine(_iFrameRoutine);
            _iFrameRoutine = StartCoroutine(IFrameRoutine());

            Debug.Log($"[PLAYER HIT!] Получен урон: {damage:F0} HP. Текущее HP: {currentHealth:F0}/{maxHealth:F0}");

            if (!immortal && currentHealth <= 0f && !IsDead)
            {
                Die();
            }
        }

        /// <summary>
        /// Прямое получение урона (например, от периодического горения DoT).
        /// </summary>
        public void TakeDirectDamage(float damage)
        {
            TakeDirectDamage(damage, Vector2.zero);
        }

        /// <summary>
        /// Прямое получение урона с указанием направления вылета частиц крови.
        /// </summary>
        public void TakeDirectDamage(float damage, Vector2 splatterDirection)
        {
            if (_isInvulnerable || IsDead || Magic.EtherealSpell.IsPlayerEthereal) return;

            damage *= IncomingDamageMultiplier;
            bool immortal = IsImmortalityActive();
            if (immortal)
            {
                currentHealth = Mathf.Max(1f, currentHealth - damage);
            }
            else
            {
                currentHealth = Mathf.Max(0f, currentHealth - damage);
            }

            onHealthChanged?.Invoke(currentHealth, maxHealth);
            onDamaged?.Invoke();

            Vector2 bloodDir = splatterDirection.sqrMagnitude > 0.001f
                ? splatterDirection.normalized
                : new Vector2(transform.localScale.x >= 0f ? -1f : 1f, 0.25f).normalized;
            OnBloodImpact?.Invoke(damage, (Vector2)transform.position, bloodDir);

            if (flashOnHit && flashDuration > 0f)
            {
                if (_flashRoutine != null) StopCoroutine(_flashRoutine);
                _flashRoutine = StartCoroutine(FlashRoutine());
            }

            Debug.Log($"[PLAYER HIT!] Получен урон: {damage:F0} HP. Текущее HP: {currentHealth:F0}/{maxHealth:F0}");

            if (!immortal && currentHealth <= 0f && !IsDead)
            {
                Die();
            }
        }

        public void Die()
        {
            if (IsDead) return;
            IsDead = true;
            if (currentHealth > 0f)
            {
                currentHealth = 0f;
                onHealthChanged?.Invoke(currentHealth, maxHealth);
            }

            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            if (_iFrameRoutine != null) { StopCoroutine(_iFrameRoutine); _iFrameRoutine = null; }

            // Отключаем управление и боевые действия
            if (_movement != null) _movement.enabled = false;
            var wheel = GetComponentInChildren<Fencing.FencingWheel>();
            if (wheel != null) wheel.enabled = false;
            var orb = GetComponentInChildren<Fencing.AttackOrb>();
            if (orb != null) orb.enabled = false;

            // Физика: падение на бок
            if (_rb != null)
            {
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            }
            transform.rotation = Quaternion.Euler(0f, 0f, 90f);

            if (_sr != null)
            {
                _sr.enabled = true;
                _sr.color = deathColor;
            }

            PlayerDeathScreenUI.ShowDeathScreen();
            onDeath?.Invoke();
            OnAnyPlayerDeath?.Invoke();

            Debug.Log("<color=red><b>[PLAYER DIED]</b></color> Игрок погиб! Нажмите [R] для перезагрузки сцены.");
        }

        /// <summary>
        /// Перезагружает активную сцену для начала заново
        /// </summary>
        public void RestartGame()
        {
            PlayerDeathScreenUI.RestartGame();
        }

        public void Respawn()
        {
            RestartGame();
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount * (1f + healthBonuses.second / 100f));
            onHealthChanged?.Invoke(currentHealth, maxHealth);
            onHealed?.Invoke();
        }

        public int GetShopUpgradeCount(UpgradeKind kind) => kind switch
        {
            UpgradeKind.Damage => DamageUpgradeCount,
            UpgradeKind.Speed => SpeedUpgradeCount,
            _ => HealthUpgradeCount
        };

        public BonusValues GetShopBonuses(UpgradeKind kind) => kind switch
        {
            UpgradeKind.Damage => damageBonuses,
            UpgradeKind.Speed => speedBonuses,
            _ => healthBonuses
        };

        public void AddShopUpgrade(UpgradeKind kind, BonusValues bonus)
        {
            float first = Mathf.Max(0f, bonus.first);
            float second = Mathf.Max(0f, bonus.second);
            float third = Mathf.Max(0f, bonus.third);
            switch (kind)
            {
                case UpgradeKind.Damage:
                    damageUpgrades++;
                    damageBonuses = new BonusValues(damageBonuses.first + first, damageBonuses.second + second, damageBonuses.third + third);
                    break;
                case UpgradeKind.Speed:
                    speedUpgrades++;
                    speedBonuses = new BonusValues(speedBonuses.first + first, speedBonuses.second + second, speedBonuses.third + third);
                    break;
                case UpgradeKind.Health:
                    healthUpgrades++;
                    healthBonuses = new BonusValues(healthBonuses.first + first, healthBonuses.second + second, healthBonuses.third + third);
                    appliedBonusHealth = healthBonuses.first;
                    if (first > 0f) ModifyMaxHealth(first);
                    break;
            }
        }

        public void RestoreShopUpgrades(int health, int damage, int speed, BonusValues healthTotal, BonusValues damageTotal, BonusValues speedTotal)
        {
            healthUpgrades = Mathf.Max(0, health);
            damageUpgrades = Mathf.Max(0, damage);
            speedUpgrades = Mathf.Max(0, speed);
            healthBonuses = healthTotal;
            damageBonuses = damageTotal;
            speedBonuses = speedTotal;
            UpdateShopHealthCapacity();
            currentHealth = Mathf.Min(currentHealth, maxHealth);
        }

        private void UpdateShopHealthCapacity()
        {
            maxHealth += healthBonuses.first - appliedBonusHealth;
            appliedBonusHealth = healthBonuses.first;
        }

        public void ModifyMaxHealth(float deltaAmount, bool healCurrent = true)
        {
            maxHealth = Mathf.Max(10f, maxHealth + deltaAmount);
            if (healCurrent && deltaAmount > 0f)
            {
                currentHealth = Mathf.Min(maxHealth, currentHealth + deltaAmount);
                onHealthChanged?.Invoke(currentHealth, maxHealth);
                onHealed?.Invoke();
            }
            else
            {
                currentHealth = Mathf.Clamp(currentHealth, 1f, maxHealth);
                onHealthChanged?.Invoke(currentHealth, maxHealth);
            }
        }

        public void ResetHealth()
        {
            currentHealth = maxHealth;
            _isInvulnerable = false;
            if (_sr != null)
            {
                _sr.enabled = true;
                _sr.color = _originalColor;
            }
            onHealthChanged?.Invoke(currentHealth, maxHealth);
            onHealed?.Invoke();
        }

        public void RestoreState(Vector2 position, float health, bool isDeadState)
        {
            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            if (_iFrameRoutine != null) { StopCoroutine(_iFrameRoutine); _iFrameRoutine = null; }

            transform.position = new Vector3(position.x, position.y, transform.position.z);
            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
            }

            if (isDeadState)
            {
                currentHealth = 0f;
                onHealthChanged?.Invoke(currentHealth, maxHealth);
                Die();
            }
            else
            {
                IsDead = false;
                transform.rotation = _spawnRotation;

                if (_movement != null) _movement.enabled = true;

                currentHealth = Mathf.Clamp(health, 1f, maxHealth);
                _isInvulnerable = false;
                if (_sr != null)
                {
                    _sr.enabled = true;
                    _sr.color = _originalColor;
                }
                onHealthChanged?.Invoke(currentHealth, maxHealth);
            }
        }

        private IEnumerator FlashRoutine()
        {
            if (_sr == null) yield break;
            _sr.color = hitFlashColor;
            yield return new WaitForSeconds(flashDuration);
            if (!IsDead) _sr.color = _originalColor;
            _flashRoutine = null;
        }

        private IEnumerator IFrameRoutine(float customDuration = -1f)
        {
            _isInvulnerable = true;
            float duration = customDuration > 0f ? customDuration : invulnerabilityDuration;
            float elapsed = 0f;
            float flickerInterval = 0.06f;

            while (elapsed < duration)
            {
                if (_sr != null) _sr.enabled = !_sr.enabled;
                yield return new WaitForSeconds(flickerInterval);
                elapsed += flickerInterval;
            }

            if (_sr != null) _sr.enabled = true;
            _isInvulnerable = false;
            _iFrameRoutine = null;
        }
    }
}
