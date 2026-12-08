using System;
using UnityEngine;
using Combat;
using Fencing;

namespace Combat.Player
{
    using AttackDirection = Fencing.AttackDirection;
    /// <summary>
    /// Контроллер спрайтовой анимации героя (Evo) для Abyss of Emotions.
    /// Управляет состояниями героя:
    /// - Idle (покой на земле)
    /// - Walk (ходьба по земле)
    /// - Run (быстрый бег с зажатым Shift)
    /// - Jump (прыжок и полет в воздухе)
    /// - Damage (получение урона / оглушение)
    /// - Attack_High (удар вверх / Launcher)
    /// - Attack_Mid (выпад и пронзающий удар вперед)
    /// - Attack_Low (подсечка по ногам вниз)
    /// - Attack_Combo1 (базовая серия ударов)
    /// Поддерживает прямое управление от новой фехтовальной системы (FencingPlayer).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public class PlayerAnimationController2D : MonoBehaviour
    {
        [Header("--- Animator Settings ---")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController animatorControllerAsset;

        [Header("--- Reaction & Attack Durations ---")]
        [Tooltip("Длительность проигрывания анимации удара в секундах. В течение этого времени игрок не может управлять персонажем и не может отменить анимацию.")]
        [Min(0.01f)]
        [SerializeField] private float attackDuration = 1.0f;

        [Tooltip("Длительность проигрывания анимации урона при получении удара")]
        [Min(0.01f)]
        [SerializeField] private float damageDuration = 0.35f;

        [Header("--- Animation Playback Speeds ---")]
        [Tooltip("Общий множитель скорости воспроизведения всех анимаций персонажа (без верхнего ограничения)")]
        [Min(0.01f)]
        [SerializeField] private float globalAnimationSpeed = 1.0f;

        [Tooltip("Скорость воспроизведения анимации покоя (Idle)")]
        [Min(0.01f)]
        [SerializeField] private float idleAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости анимации ходьбы (Walk)")]
        [Min(0.01f)]
        [SerializeField] private float walkAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости анимации бега (Run)")]
        [Min(0.01f)]
        [SerializeField] private float runAnimationSpeed = 1.0f;

        [Tooltip("Скорость воспроизведения анимации прыжка (Jump)")]
        [Min(0.01f)]
        [SerializeField] private float jumpAnimationSpeed = 1.0f;

        [Tooltip("Скорость воспроизведения анимации получения урона (Damage)")]
        [Min(0.01f)]
        [SerializeField] private float damageAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости средней атаки (Mid / Combo, 1.0 = точно за attackDuration)")]
        [UnityEngine.Serialization.FormerlySerializedAs("attackAnimationSpeed")]
        [Min(0.01f)]
        [SerializeField] private float midAttackAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости верхней атаки (High, 1.0 = точно за attackDuration)")]
        [Min(0.01f)]
        [SerializeField] private float highAttackAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости нижней атаки (Low, 1.0 = точно за attackDuration)")]
        [Min(0.01f)]
        [SerializeField] private float lowAttackAnimationSpeed = 1.0f;

        [Header("--- References ---")]
        [SerializeField] private PlayerController2D playerController;
        [SerializeField] private PlayerHealth2D playerHealth;

        [Header("--- Visual Elements ---")]
        [Tooltip("Маркер лица")]
        [SerializeField] private Transform faceTransform;

        // Внутреннее состояние аниматора
        private SpriteRenderer _sr;
        private string _currentState = "";
        private string _currentAttackState = "Attack_Mid";
        private float _damageTimer = 0f;
        private float _attackTimer = 0f;
        private bool _strikeFiredForCurrentAttack = true;
        private float _currentAttackSpeedOverride = 1.0f;

        /// <summary>Вызывается в момент прохождения клинка через зону удара (Animation Event).</summary>
        public event Action OnAttackStrike;

        /// <summary>Вызывается при прерывании замаха уроном/смертью до момента удара.</summary>
        public event Action OnAttackCancelled;

        /// <summary>Вызывается при полном окончании текущей анимации удара.</summary>
        public event Action OnAttackFinished;

        public string CurrentState => _currentState;
        public string CurrentAttackState => _currentAttackState;
        public bool IsAttacking => _attackTimer > 0f;
        public float AttackDuration
        {
            get => attackDuration;
            set => attackDuration = Mathf.Max(0.05f, value);
        }

        public float EffectiveAttackDuration => attackDuration / (GetAttackSpeedMultiplier(_currentAttackState) * Mathf.Max(0.01f, _currentAttackSpeedOverride));

        public float GlobalAnimationSpeed
        {
            get => globalAnimationSpeed;
            set => globalAnimationSpeed = Mathf.Max(0.01f, value);
        }

        public static string DirectionToAnimState(AttackDirection direction)
        {
            switch (direction)
            {
                case AttackDirection.Up:
                case AttackDirection.UpRight:
                case AttackDirection.UpLeft:
                    return "Attack_High";

                case AttackDirection.Down:
                case AttackDirection.DownRight:
                case AttackDirection.DownLeft:
                    return "Attack_Low";

                case AttackDirection.Right:
                case AttackDirection.Left:
                case AttackDirection.Center:
                default:
                    return "Attack_Mid";
            }
        }

        public float GetAttackSpeedMultiplier(string animState)
        {
            float dirMult;
            switch (animState)
            {
                case "Attack_High":
                    dirMult = highAttackAnimationSpeed;
                    break;
                case "Attack_Low":
                    dirMult = lowAttackAnimationSpeed;
                    break;
                case "Attack_Mid":
                case "Attack_Combo1":
                default:
                    dirMult = midAttackAnimationSpeed;
                    break;
            }
            return Mathf.Max(0.01f, dirMult * globalAnimationSpeed);
        }

        public float GetEffectiveAttackDuration(AttackDirection direction)
        {
            string animState = DirectionToAnimState(direction);
            return attackDuration / GetAttackSpeedMultiplier(animState);
        }

        private Animator EnsureAnimator()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
                if (animator == null) animator = gameObject.AddComponent<Animator>();
            }
            return animator;
        }

        private void OnValidate()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (playerController == null) playerController = GetComponent<PlayerController2D>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth2D>();
        }

        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();

            EnsureAnimator();

            if (animatorControllerAsset == null)
            {
#if UNITY_EDITOR
                animatorControllerAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Sprites/Evo/Evo_AnimatorController.controller");
                if (animatorControllerAsset == null)
                {
                    animatorControllerAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Sprites/Other/Player_AnimatorController.controller");
                }
#endif
            }

            if (animatorControllerAsset != null && (animator.runtimeAnimatorController == null || animator.runtimeAnimatorController != animatorControllerAsset))
            {
                animator.runtimeAnimatorController = animatorControllerAsset;
            }

            if (playerController == null) playerController = GetComponent<PlayerController2D>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth2D>();
        }

        private void OnEnable()
        {
            if (playerHealth != null)
            {
                playerHealth.onDamaged.AddListener(HandleDamageTaken);
                playerHealth.onDeath.AddListener(HandleDeath);
                playerHealth.onRespawn.AddListener(HandleRespawn);
            }
        }

        private void OnDisable()
        {
            if (playerHealth != null)
            {
                playerHealth.onDamaged.RemoveListener(HandleDamageTaken);
                playerHealth.onDeath.RemoveListener(HandleDeath);
                playerHealth.onRespawn.RemoveListener(HandleRespawn);
            }
        }

        private float GetAttackClipLength(string stateName)
        {
            var anim = EnsureAnimator();
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                foreach (var clip in anim.runtimeAnimatorController.animationClips)
                {
                    if (clip.name == stateName || clip.name == "Evo_" + stateName)
                    {
                        return clip.length;
                    }
                }
            }
            return 0.785f;
        }

        private void Start()
        {
            PlayState("Idle");
        }

        private void Update()
        {
            UpdateAnimationState();
        }

        private void UpdateAnimationState()
        {
            // 0. СМЕРТЬ ИГРОКА
            if (playerHealth != null && playerHealth.IsDead)
            {
                PlayState("Damage");
                if (animator != null) animator.speed = 0f;
                return;
            }

            // 1. ПОЛУЧЕНИЕ УРОНА (HURT / HITSTUN)
            if (_damageTimer > 0f)
            {
                _damageTimer -= Time.deltaTime;
                _attackTimer = 0f;
                PlayState("Damage", damageAnimationSpeed * globalAnimationSpeed);
                return;
            }

            // 2. ВЫПОЛНЕНИЕ АТАКИ (ФЕХТОВАЛЬНЫЙ ВЫПАД)
            if (_attackTimer > 0f)
            {
                _attackTimer -= Time.deltaTime;
                if (_currentState != _currentAttackState)
                {
                    PlayState(_currentAttackState);
                }
                if (animator != null)
                {
                    float clipLen = GetAttackClipLength(_currentAttackState);
                    float effDur = EffectiveAttackDuration;
                    animator.speed = (clipLen > 0.01f && effDur > 0.01f)
                        ? (clipLen / effDur)
                        : (GetAttackSpeedMultiplier(_currentAttackState) * Mathf.Max(0.01f, _currentAttackSpeedOverride));
                }
                if (_attackTimer <= 0f)
                {
                    if (!_strikeFiredForCurrentAttack)
                    {
                        _strikeFiredForCurrentAttack = true;
                        OnAttackStrike?.Invoke();
                    }
                    _currentAttackSpeedOverride = 1.0f;
                    OnAttackFinished?.Invoke();
                }
                return;
            }

            // 3. ПРОВЕРКА ВОЗДУХА / ПРЫЖКА
            if (playerController != null && !playerController.IsGrounded)
            {
                PlayState("Jump", jumpAnimationSpeed * globalAnimationSpeed);
                return;
            }

            // 4. ДВИЖЕНИЕ ИЛИ ПОКОЙ НА ЗЕМЛЕ (RUN / WALK / IDLE)
            if (playerController != null && !playerController.enabled)
            {
                var rb = GetComponent<Rigidbody2D>();
                float vx = rb != null ? Mathf.Abs(rb.linearVelocity.x) : 0f;
                if (vx > 4.8f)
                {
                    PlayState("Run", Mathf.Clamp(vx / 7.5f, 0.8f, 1.8f) * runAnimationSpeed * globalAnimationSpeed);
                }
                else if (vx > 0.2f)
                {
                    PlayState("Walk", Mathf.Clamp(vx / 4.8f, 0.8f, 1.6f) * walkAnimationSpeed * globalAnimationSpeed);
                }
                else
                {
                    PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed);
                }
                return;
            }

            bool isMoving = playerController != null && (playerController.HasMoveInput || Mathf.Abs(playerController.Velocity.x) > 0.2f);
            if (isMoving)
            {
                if (playerController != null && playerController.IsSprinting)
                {
                    float speedX = Mathf.Abs(playerController.Velocity.x);
                    float runSpd = Mathf.Clamp(speedX / 7.5f, 0.8f, 1.8f) * runAnimationSpeed * globalAnimationSpeed;
                    PlayState("Run", runSpd);
                }
                else
                {
                    float speedX = playerController != null ? Mathf.Abs(playerController.Velocity.x) : 5f;
                    float walkSpd = Mathf.Clamp(speedX / 4.8f, 0.8f, 1.6f) * walkAnimationSpeed * globalAnimationSpeed;
                    PlayState("Walk", walkSpd);
                }
            }
            else
            {
                PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed);
            }
        }

        /// <summary>
        /// Воспроизводит анимацию удара согласно фехтовальному направлению.
        /// </summary>
        public void PlayAttackAnimation(AttackDirection direction, float speedMultiplier = 1.0f)
        {
            string animState = DirectionToAnimState(direction);

            _currentAttackState = animState;
            _currentAttackSpeedOverride = Mathf.Max(0.1f, speedMultiplier);
            float clipLen = GetAttackClipLength(animState);
            float effDur = EffectiveAttackDuration;
            _attackTimer = effDur;
            _strikeFiredForCurrentAttack = false;

            // Масштабируем скорость анимации под эффективную длительность атаки
            float targetSpeed = (clipLen > 0.01f && effDur > 0.01f)
                ? (clipLen / effDur)
                : (GetAttackSpeedMultiplier(animState) * _currentAttackSpeedOverride);

            EnsureAnimator();
            PlayState(animState, targetSpeed);
            if (animator != null)
            {
                animator.speed = targetSpeed;
                animator.Play(animState, 0, 0f);
            }
        }

        /// <summary>
        /// Вызывается из Animation Event на активном кадре прохождения клинка.
        /// </summary>
        public void OnAttackHitFrame()
        {
            if (!IsAttacking || _strikeFiredForCurrentAttack) return;
            _strikeFiredForCurrentAttack = true;
            OnAttackStrike?.Invoke();
        }

        private void CancelPendingAttack()
        {
            if (!_strikeFiredForCurrentAttack)
            {
                _strikeFiredForCurrentAttack = true;
                OnAttackCancelled?.Invoke();
            }
        }

        private void HandleDamageTaken()
        {
            _damageTimer = damageDuration;
            _attackTimer = 0f;
            _currentAttackSpeedOverride = 1.0f;
            CancelPendingAttack();
            PlayState("Damage", damageAnimationSpeed * globalAnimationSpeed);
        }

        private void HandleDeath()
        {
            _attackTimer = 0f;
            _currentAttackSpeedOverride = 1.0f;
            CancelPendingAttack();
            PlayState("Damage", 0f);
            if (animator != null) animator.speed = 0f;
        }

        private void HandleRespawn()
        {
            _damageTimer = 0f;
            _attackTimer = 0f;
            _currentAttackSpeedOverride = 1.0f;
            CancelPendingAttack();
            PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed);
        }

        private void PlayState(string newState, float speed = -1f)
        {
            float targetSpeed = speed >= 0f ? speed : globalAnimationSpeed;

            if (_currentState == newState)
            {
                if (animator != null) animator.speed = targetSpeed;
                return;
            }

            _currentState = newState;
            if (animator != null)
            {
                animator.speed = targetSpeed;
                animator.Play(newState, 0, 0f);
            }
        }
    }
}
