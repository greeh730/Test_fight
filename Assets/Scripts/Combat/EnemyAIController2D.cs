using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Combat.Player;
using Combat.Common;
using Combat.Navigation;
using Combat.Props;

namespace Combat
{
    public enum EnemyState
    {
        Idle,
        Patrolling,
        Chasing,
        TelegraphWindup, // Окно для контратаки!
        ActiveStrike,
        Recovery,
        Stunned,         // Оглушен после успешной контратаки игрока
        Dead             // Повержен
    }

    public enum EnemyTacticalRole
    {
        Solo,
        Front,
        Flanker,
        Support
    }

    public enum NavTransitionState
    {
        None,
        Approach,
        Launch,
        Airborne,
        Landed,
        Failed
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(Collider2D))]
    [RequireComponent(typeof(SpriteRenderer))]
    public class EnemyAIController2D : MonoBehaviour, ICombatEntity2D
    {
        [Header("--- Health & Defense ---")]
        [Tooltip("Доля здоровья, ниже которой враг ищет разрушаемую ёмкость с лечебным зельем. 0 отключает поиск.")]
        [SerializeField, Range(0f, 1f)] private float healingSeekHealthThreshold = 0.35f;
        private DestructibleBarrel healingBarrel;
        private HealingPotionPickup healingPotion;
        private float nextHealingSearchTime;
        [SerializeField] protected float maxHealth = 250f;
        [SerializeField] protected float currentHealth = 250f;
        [SerializeField] private float resetHealthDelay = 3.5f;

        [Header("--- Stamina & Poise System ---")]
        [SerializeField] protected float maxStamina = 270f;
        [SerializeField] protected float currentStamina = 270f;
        [Tooltip("Множитель урона по стамине при обычных ударах")]
        [SerializeField] private float staminaDrainMultiplier = 1.0f;
        [Tooltip("Длительность оглушения при полном истощении стамины (сек)")]
        [SerializeField] protected float staminaBreakStunDuration = 1.5f;
        [Tooltip("Задержка без получения урона до начала регенерации стамины (> 10 сек для джаггл-комбо)")]
        [SerializeField] private float staminaRegenIdleDelay = 11.0f;
        [Tooltip("Скорость восстановления стамины в секунду")]
        [SerializeField] private float staminaRegenRate = 30f;

        [Header("--- Poise / Knockback Curve Settings ---")]
        [Tooltip("Множитель отталкивания при полной (100%) стамине (например 0.2 = высокая устойчивость)")]
        [SerializeField] private float knockbackMultAtFullStamina = 0.2f;

        [Tooltip("Множитель отталкивания при пустой (0%) стамине (например 1.0 = нормальное, 1.5+ = усиленное)")]
        [SerializeField] private float knockbackMultAtZeroStamina = 1.0f;

        [Tooltip("Множитель длительности стана при пустой стамине (1.0 = базовый, 1.8 = увеличенный)")]
        [SerializeField] private float stunDurationMultAtZeroStamina = 1.5f;


        [Header("--- Death & Respawn Settings ---")]
        [Tooltip("Если включено (галочка), враг погибает при HP <= 0. Если выключено — враг бессмертен.")]
        [SerializeField] private bool canDie = true;

        [Tooltip("Возрождать врага после гибели?")]
        [SerializeField] private bool respawnOnDeath = true;

        [Tooltip("Задержка перед возрождением врага (сек)")]
        [SerializeField] private float respawnDelay = 4.0f;

        [Tooltip("Цвет поверженного врага")]
        [SerializeField] private Color defeatColor = new Color(0.28f, 0.28f, 0.28f, 0.75f);

        [Tooltip("Взрывать врага при смерти с разлётом чёрной субстанции в разные стороны.")]
        [SerializeField] private bool explodeOnDeath = true;

        [Tooltip("Количество капель чёрной субстанции при взрыве врага.")]
        [SerializeField] private int deathExplosionDroplets = 55;

        [Header("--- Arche Currency Drop ---")]
        [Tooltip("Префаб частицы Архе, выпадающей при смерти врага")]
        [SerializeField] protected GameObject archeParticlePrefab;
        [SerializeField, Min(1)] private int archeDropCount = 5;
        [SerializeField] private Vector2 archeHorizontalSpeedRange = new Vector2(2.0f, 5.2f);
        [SerializeField] private Vector2 archeVerticalSpeedRange = new Vector2(4.6f, 7.6f);

        public GameObject ArcheParticlePrefab => archeParticlePrefab;
        private int ArcheDropCount => archeDropCount > 0 ? archeDropCount : 5;

        public long GetArcheDropValue()
        {
            var prefab = ResolveArcheDropPrefab();
            if (!prefab) return 0;
            var pickup = prefab.GetComponent<ArcheParticlePickup>();
            return (long)ArcheDropCount * (pickup ? pickup.Value : 1);
        }

        private GameObject ResolveArcheDropPrefab() => archeParticlePrefab
            ? archeParticlePrefab
            : Resources.Load<GameObject>("VFX/ArcheParticle");

        [Header("--- Vision & Detection (FOV) ---")]
        [Tooltip("Дистанция обнаружения игрока (радиус обзора)")]
        [SerializeField] protected float detectionRange = 9.0f;
        [Tooltip("Дистанция потери цели")]
        [SerializeField] protected float loseTargetRange = 13.0f;
        [Tooltip("Слои препятствий для проверки прямой видимости")]
        [SerializeField] protected LayerMask visionObstacleLayers = 0;

        [Header("--- Patrol & Fog Reaction ---")]
        [Tooltip("Разрешить врагу патрулировать территорию при потере игрока или в покое")]
        [SerializeField] protected bool enablePatrol = true;

        [Tooltip("Скорость передвижения при патрулировании")]
        [SerializeField] protected float patrolSpeed = 1.9f;

        [Tooltip("Радиус патрулирования вокруг якорной точки (м)")]
        [SerializeField] private float patrolRadius = 4.0f;

        [Tooltip("Время паузы/оглядывания на границе патруля (сек)")]
        [SerializeField] private float patrolWaitDuration = 1.4f;

        private float _patrolAnchorX;
        private float _patrolWaitTimer = 0f;
        private float _patrolDirection = -1f;

        [Header("--- Movement & Jumping ---")]
        [SerializeField] protected float moveSpeed = 3.6f;
        [Tooltip("Сила прыжка врага на платформы и к игроку")]
        [SerializeField] protected float jumpForce = 14.8f;
        [Tooltip("Кулдаун между прыжками врага (сек)")]
        [SerializeField] private float jumpCooldown = 0.85f;
        [Tooltip("Слои земли и платформ для прыжков")]
        [SerializeField] protected LayerMask groundLayer = ~0;

        [Header("--- 2D NavMesh (NavMeshPlus) ---")]
        [Tooltip("Использовать 2D Unity NavMesh (NavMeshPlus) вместо PlatformNavGraph2D")]
        [SerializeField] protected bool useNavMesh = true;

        [Header("--- Navigation & Pathfinding ---")]
        [Tooltip("Использовать умную навигацию по графу платформ (A*)")]
        [SerializeField] private bool usePlatformPathfinding = true;

        [Tooltip("Отрисовывать проложенный путь прямо в Scene View")]
        [SerializeField] private bool showPathGizmos = true;

        [Tooltip("Цвет линии пути в Scene View")]
        [SerializeField] private Color pathGizmoColor = new Color(0f, 1f, 0.85f, 0.95f);

        [Header("--- Tactical & Flanking Coordination ---")]
        [Tooltip("Включить тактическое окружение игрока (один спереди, другой заходит сзади/с фланга)")]
        [SerializeField] protected bool enableFlanking = true;

        [Tooltip("Множитель скорости при обходе с фланга")]
        [SerializeField] private float flankSpeedMultiplier = 1.18f;

        [Tooltip("Минимальный интервал между боевыми прыжками сближения (сек)")]
        [SerializeField] private float combatLeapIntervalMin = 2.4f;

        [Tooltip("Максимальный интервал между боевыми прыжками сближения (сек)")]
        [SerializeField] private float combatLeapIntervalMax = 4.2f;

        [Tooltip("Дистанция разделения между врагами для предотвращения наложения спрайтов")]
        [SerializeField] private float separationDistance = 1.15f;

        [Header("--- Attack Parameters (Straight Mid Strike) ---")]
        [Tooltip("Синхронизировать тайминги замаха, удара и восстановления напрямую с кадрами анимации (враг бьёт строго в такт анимации)")]
        [SerializeField] private bool syncAttackTimingWithAnimation = true;

        [Tooltip("Множитель скорости анимации и фаз атаки при включенной синхронизации (1.0 = оригинальная скорость кадров, без верхнего ограничения)")]
        [Min(0.01f)]
        [SerializeField] private float attackAnimationSpeed = 1.0f;

        [Tooltip("Дистанция до игрока для начала замаха")]
        [SerializeField] protected float attackRange = 2.05f;

        [Tooltip("Длительность фазы замаха (телеграфа) при выключенной синхронизации")]
        [SerializeField] protected float telegraphDuration = 0.70f;

        [Tooltip("Длительность активной фазы удара при выключенной синхронизации")]
        [SerializeField] protected float activeStrikeDuration = 0.15f;

        [Tooltip("Длительность задержки восстановления после удара при выключенной синхронизации")]
        [SerializeField] protected float recoveryDuration = 0.55f;

        [Tooltip("Урон прямого удара врага")]
        [SerializeField] protected float attackDamage = 28f;

        [Tooltip("Импульс отталкивания игрока при попадании врага")]
        [SerializeField] protected Vector2 knockbackToPlayer = new Vector2(7f, 3.5f);

        [Tooltip("Импульс выпада врага вперед при ударе")]
        [SerializeField] private float strikeLungeForce = 2.2f;

        [Tooltip("Смещение хитбокса прямого среднего удара (соответствует игроку)")]
        [SerializeField] private Vector2 hitboxOffset = new Vector2(1.20f, -0.53f);

        [Tooltip("Размер хитбокса прямого среднего удара (1.50 x 0.38 как у игрока)")]
        [SerializeField] private Vector2 hitboxSize = new Vector2(1.50f, 0.38f);

        [Header("--- Parry Settings ---")]
        [Tooltip("Разрешить парирование не только в красной активной фазе, но и во время телеграфа удара")]
        [SerializeField] private bool allowParryDuringTelegraph = true;

        [Tooltip("С какой доли замаха открыто окно парирования (0 = весь замах, 0.72 = последняя четверть замаха перед ударом)")]
        [SerializeField] [Range(0f, 1f)] private float telegraphParryStartFraction = 0.72f;

        [Tooltip("Длительность оглушения врага при успешном парировании (сек)")]
        [SerializeField] private float parryStunDuration = 2.5f;

        [Tooltip("Смещение хитбокса верхнего рубящего удара (High)")]
        [SerializeField] private Vector2 upHitboxOffset = new Vector2(1.20f, 0.07f);

        [Tooltip("Размер хитбокса верхнего рубящего удара (1.50 x 0.38 как у игрока)")]
        [SerializeField] private Vector2 upHitboxSize = new Vector2(1.50f, 0.38f);

        [Tooltip("Смещение хитбокса нижней подсечки по ногам (Low Sweep)")]
        [SerializeField] private Vector2 lowHitboxOffset = new Vector2(1.20f, -1.13f);

        [Tooltip("Размер хитбокса нижней подсечки по ногам (1.50 x 0.38 как у игрока)")]
        [SerializeField] private Vector2 lowHitboxSize = new Vector2(1.50f, 0.38f);

        [Header("--- Visuals & Face ---")]
        [SerializeField] protected Color normalColor = Color.white; // Чистый белый для детального спрайта
        [SerializeField] private Color stunColor = new Color(1f, 0.88f, 0.25f, 1f);     // Желто-золотой при стане
        [SerializeField] private Color flashColor = new Color(1f, 0.22f, 0.22f, 1f);
        [SerializeField] private Transform faceTransform;

        [Header("--- Components & Visualizer ---")]
        [SerializeField] protected EnemyTelegraphVisualizer2D telegraphVisualizer;
        [SerializeField] protected EnemyAnimationController2D animationController;
        [SerializeField] private Fencing.SwordSlashVFX slashVfx;

        // State
        public EnemyState CurrentState { get; protected set; } = EnemyState.Idle;
        public EnemyAnimationController2D AnimationController => animationController;
        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;
        public float FacingDirection { get; private set; } = -1f;
        public virtual bool IsRetreating => false;
        public bool CanDie { get => canDie; set => canDie = value; }
        public bool RespawnOnDeath { get => respawnOnDeath; set => respawnOnDeath = value; }
        public bool IsDead => CurrentState == EnemyState.Dead;
        public bool IsStunned => CurrentState == EnemyState.Stunned;

        [Header("--- Procedural Personality Profile ---")]
        [SerializeField] protected Combat.ProceduralGeneration.EnemyPersonalityProfile personalityProfile;
        public Combat.ProceduralGeneration.EnemyPersonalityProfile PersonalityProfile => personalityProfile;
        private bool _isDroppingOffLedge = false;
        private float _trapperPlaceTimer = 3.5f;
        private readonly List<Combat.ProceduralGeneration.CombatTrap2D> _placedTraps = new List<Combat.ProceduralGeneration.CombatTrap2D>();

        /// <summary>
        /// Восстанавливает здоровье врагу (например, если подобрал зелье).
        /// </summary>
        /// <summary>
        /// Мгновенно и полностью восстанавливает выносливость врага до максимума (100%).
        /// </summary>
        public void RestoreFullStamina()
        {
            currentStamina = maxStamina;
            Debug.Log($"<color=yellow>[STAMINA RESTORED]</color> {gameObject.name}: выносливость полностью восстановлена ({maxStamina}/{maxStamina})!");
        }

        public void Heal(float amount)
        {
            if (CurrentState == EnemyState.Dead || (!canDie && currentHealth <= 0f)) return;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            _lastHitTime = Time.time;
            FlashColor(new Color(0.2f, 1.0f, 0.45f, 1f), 0.35f);
        }

        /// <summary>
        /// Запуск цветовой вспышки спрайта (например, зеленая при лечении, красная при ударе)
        /// </summary>
        public void FlashColor(Color color, float duration = 0.25f)
        {
            if (!gameObject.activeInHierarchy) return;
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(FlashRoutine(normalColor, color, duration));
        }

        // Границы боевого сектора арены
        protected float _minSectorX = float.MinValue;
        protected float _maxSectorX = float.MaxValue;
        private bool _hasRoomBounds;
        private Bounds _roomDetectionBounds;

        public void SetSectorBounds(float minX, float maxX)
        {
            _minSectorX = minX;
            _maxSectorX = maxX;
        }

        public void SetRoomBounds(Bounds detectionBounds, float moveMinX, float moveMaxX)
        {
            _hasRoomBounds = true;
            _roomDetectionBounds = detectionBounds;
            SetSectorBounds(moveMinX, moveMaxX);
        }

        public void ClearRoomBounds()
        {
            _hasRoomBounds = false;
        }

        protected bool IsPlayerInAllowedZone()
        {
            if (_playerTransform == null || Tutorial.TutorialTriggerZone.BlocksEnemyDetection(gameObject.scene)) return false;
            if (_hasRoomBounds)
            {
                Vector3 p = _playerTransform.position;
                return _roomDetectionBounds.Contains(new Vector3(p.x, p.y, _roomDetectionBounds.center.z));
            }
            if (_minSectorX > float.MinValue * 0.5f && _playerTransform.position.x < _minSectorX - 0.5f)
            {
                return false;
            }
            return true;
        }
        public float MaxStamina => maxStamina;
        public float CurrentStamina => currentStamina;
        public float StaminaBreakStunDuration
        {
            get => staminaBreakStunDuration;
            set => staminaBreakStunDuration = value;
        }
        public Rigidbody2D Rigidbody => _rb;
        public EnemyTacticalRole TacticalRole { get; private set; } = EnemyTacticalRole.Solo;
        public AirJuggleReceiver2D AirJuggle => _airJuggle;

        private AirJuggleReceiver2D _airJuggle;

        public static event Action<EnemyAIController2D> OnAnyEnemyDied;

        // Events for tutorial and external scripts
        public event System.Action OnTelegraphStarted;
        public event System.Action OnActiveStrike;

        protected void NotifyTelegraphStarted() => OnTelegraphStarted?.Invoke();
        protected void NotifyActiveStrike() => OnActiveStrike?.Invoke();
        protected virtual void OnAttackInterrupted() { }

        public void ForceTelegraphAttack()
        {
            if (RefreshAIPause()) return;
            StartTelegraphAttack();
        }

        [SerializeField, HideInInspector] private bool keepStanding;
        public bool KeepStanding
        {
            get => keepStanding;
            set
            {
                keepStanding = value;
                if (Application.isPlaying && gameObject.activeInHierarchy) RefreshAIPause();
            }
        }

        public bool IsAIStopped { get; private set; }
        private RigidbodyConstraints2D _constraintsBeforePause;
        private bool _navStoppedForPause;

        internal bool RefreshAIPause()
        {
            bool pause = CurrentState != EnemyState.Dead &&
                (keepStanding || Cutscene.CutsceneTrigger2D.PausesEnemiesIn(gameObject.scene) ||
                 Cutscene.CutsceneTrigger2D.IsEnemyWaiting(this));
            if (pause == IsAIStopped) return pause;
            IsAIStopped = pause;

            if (!pause)
            {
                if (_rb) _rb.constraints = _constraintsBeforePause;
                if (_navStoppedForPause && !_cutsceneStun && CurrentState != EnemyState.Dead && _navAgent && _navAgent.isOnNavMesh)
                    _navAgent.isStopped = false;
                _navStoppedForPause = false;
                return false;
            }

            if (CurrentState != EnemyState.Stunned)
            {
                if (_stateRoutine != null) StopCoroutine(_stateRoutine);
                _stateRoutine = null;
                CurrentState = EnemyState.Idle;
            }
            OnAttackInterrupted();
            _hasActiveAttackHitbox = false;
            _telegraphProgress = 0f;
            if (telegraphVisualizer) telegraphVisualizer.HideHitbox();
            if (animationController) animationController.PlayIdle();
            _desiredVelocityX = 0f;
            _hasJumpCommand = false;
            _activeJumpForwardSpeed = 0f;
            if (_rb)
            {
                _constraintsBeforePause = _rb.constraints;
                if (_rb.bodyType != RigidbodyType2D.Static)
                {
                    _rb.linearVelocity = Vector2.zero;
                    _rb.angularVelocity = 0f;
                }
                _rb.constraints = RigidbodyConstraints2D.FreezeAll;
            }
            if (_navAgent && _navAgent.isOnNavMesh)
            {
                _navStoppedForPause = !_navAgent.isStopped || CurrentState != EnemyState.Stunned;
                _navAgent.isStopped = true;
            }
            return true;
        }

        private static readonly List<EnemyAIController2D> _activeEnemies = new List<EnemyAIController2D>();
        public static IReadOnlyList<EnemyAIController2D> ActiveEnemies => _activeEnemies;

        protected virtual void OnEnable()
        {
            CombatTargetResolver.Register(this);
            if (!_activeEnemies.Contains(this)) _activeEnemies.Add(this);
        }

        protected virtual void OnDisable()
        {
            Time.timeScale = 1.0f;
            CombatTargetResolver.Unregister(this);
            _activeEnemies.Remove(this);
        }

        protected Transform _playerTransform;
        protected PlayerHealth2D _playerHealth;
        protected Rigidbody2D _rb;
        protected Collider2D _col;
        protected SpriteRenderer _sr;
        protected Coroutine _stateRoutine;
        private Coroutine _flashRoutine;
        private Coroutine _hitstopRoutine;
        private Coroutine _respawnRoutine;

        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _faceBaseLocalPos = new Vector3(0.16f, 0.14f, 0f);
        private Vector3 _faceBaseLocalScale = new Vector3(0.45f, 0.26f, 1f);
        private float _lastHitTime;
        protected float _hitstunTimer;
        private float _externalKnockbackTimer;
        protected float _jumpCooldownTimer;
        private float _combatLeapTimer;
        public bool IsGrounded { get; private set; }
        private float _stunRemaining;
        private bool _cutsceneStun;
        private readonly List<Collider2D> _overlapResults = new List<Collider2D>(8);
        private ContactFilter2D _playerFilter;
        private ContactFilter2D _groundFilter;
        private readonly RaycastHit2D[] _groundCastHits = new RaycastHit2D[8];

        // Navigation & Pathfinding
        private readonly List<NavPathStep> _currentNavPath = new List<NavPathStep>();
        private int _currentPathIndex = 0;
        private float _pathRecalculateTimer = 0f;
        private Vector2 _lastPathGoal = Vector2.zero;
        protected NavTransitionState _navTransition = NavTransitionState.None;
        public NavTransitionState NavTransition => _navTransition;
        private float _jumpAirborneGraceTimer = 0f;
        private float _dropAirborneGraceTimer = 0f;
        private float _jumpFlightElapsedTimer = 0f;
        private float _jumpMaxDurationTimer = 0f;
        private float _activeJumpForwardSpeed = 0f;
        private float _activeJumpTargetY = 0f;

        // Parry / Active Attack Hitbox tracking
        private bool _hasActiveAttackHitbox = false;
        private Vector2 _currentAttackHitboxOffset = Vector2.zero;
        private Vector2 _currentAttackHitboxSize = Vector2.zero;
        private float _telegraphProgress = 0f;
        public IReadOnlyList<NavPathStep> CurrentNavPath => _currentNavPath;
        public int CurrentPathIndex => _currentPathIndex;

        // Anti-Stuck & Anti-Stall
        private Vector2 _lastStuckCheckPos;
        private float _stuckTimer = 0f;
        private float _unstickTimer = 0f;
        private float _unstickDir = 0f;

        // 2D NavMesh Agent Reference
        protected UnityEngine.AI.NavMeshAgent _navAgent;
        private float _navMeshRepathTimer = 0f;

        // Physics Execution in FixedUpdate
        protected float _desiredVelocityX = 0f;
        private bool _hasJumpCommand = false;
        private float _jumpCommandForce = 0f;
        private float? _jumpCommandForwardSpeed = null;

        // Status Effects
        private float _vulnerabilityMultiplier = 1.0f;
        private float _vulnerabilityTimer = 0f;
        protected bool _isRooted = false;
        private float _rootTimer = 0f;
        protected bool _isGravitySuspended = false;
        private float _gravitySuspendTimer = 0f;
        private Vector2 _gravityAnchorPos;
        private float _originalGravityScale = 1.0f;
        protected float _disorientTimer = 0f;
        private float _staminaBoostTimer = 0f;

        protected virtual void Awake()
        {
            _rb = GetComponent<Rigidbody2D>();
            _col = GetComponent<Collider2D>();
            _sr = GetComponent<SpriteRenderer>();
            if (flashColor == Color.white) flashColor = new Color(1f, 0.22f, 0.22f, 1f);

            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            // Назначаем физический материал без трения, чтобы бот не застревал и не лип к углам платформ
            if (_col != null && _col.sharedMaterial == null)
            {
                _col.sharedMaterial = new PhysicsMaterial2D("EnemyMaterial_ZeroFriction")
                {
                    friction = 0f,
                    bounciness = 0f
                };
            }

            if (_sr != null) _sr.color = normalColor;
            currentHealth = maxHealth;
            currentStamina = maxStamina;

            if (faceTransform == null) faceTransform = transform.Find("Face");
            if (faceTransform != null)
            {
                _faceBaseLocalPos = faceTransform.localPosition;
                _faceBaseLocalScale = faceTransform.localScale;
                faceTransform.gameObject.SetActive(false);
            }

            if (animationController == null)
            {
                animationController = GetComponent<EnemyAnimationController2D>();
                if (animationController == null) animationController = gameObject.AddComponent<EnemyAnimationController2D>();
            }

            if (telegraphVisualizer == null)
            {
                telegraphVisualizer = GetComponent<EnemyTelegraphVisualizer2D>();
                if (telegraphVisualizer == null) telegraphVisualizer = gameObject.AddComponent<EnemyTelegraphVisualizer2D>();
            }

            EnsureSlashVFX();


            if (_airJuggle == null)
            {
                _airJuggle = GetComponent<AirJuggleReceiver2D>();
                if (_airJuggle == null) _airJuggle = gameObject.AddComponent<AirJuggleReceiver2D>();
            }

            _playerFilter = new ContactFilter2D();
            _playerFilter.useTriggers = true;
            _playerFilter.SetLayerMask(~0);

            _groundFilter = new ContactFilter2D();
            _groundFilter.useTriggers = false;
            _groundFilter.SetLayerMask(groundLayer != 0 ? groundLayer : ~0);

            _combatLeapTimer = UnityEngine.Random.Range(combatLeapIntervalMin, combatLeapIntervalMax);

            _navAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (_navAgent != null)
            {
                _navAgent.updatePosition = false;
                _navAgent.updateRotation = false;
                _navAgent.updateUpAxis = false;
            }
        }

        protected virtual void Start()
        {
            FindPlayer();
            _patrolAnchorX = transform.position.x;
            _patrolDirection = -1f;
            bool paused = RefreshAIPause();
            if (!paused)
            {
                SetFacing(-1f);
                if (enablePatrol) StartPatrolling();
            }

            if (!paused && _navAgent != null && useNavMesh)
            {
                _navAgent.updatePosition = false;
                _navAgent.updateRotation = false;
                _navAgent.updateUpAxis = false;
                if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit hit, 2.0f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    _navAgent.Warp(hit.position);
                }
            }
        }

        private void FindPlayer()
        {
            if (_playerTransform != null) return;
            var player = GameObject.FindWithTag("Player") ?? GameObject.Find("Player");
            if (player != null)
            {
                _playerTransform = player.transform;
                _playerHealth = player.GetComponent<PlayerHealth2D>();
            }
        }

        protected virtual void Update()
        {
            if (RefreshAIPause()) return;
            if (CurrentState == EnemyState.Dead) return;

            ApplyFacingVisual();

            if (_playerTransform == null)
            {
                FindPlayer();
                return;
            }

            // Если игрок погиб — прекращаем погоню и возвращаемся в Idle
            if (_playerHealth != null && _playerHealth.IsDead)
            {
                if (CurrentState == EnemyState.Chasing)
                {
                    CurrentState = EnemyState.Idle;
                    _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                }
                return;
            }

            // Регенерация стамины (при Stale Move boost восстанавливается на +75% быстрее)
            if (_staminaBoostTimer > 0f)
            {
                _staminaBoostTimer -= Time.deltaTime;
            }

            float effectiveRegenRate = (_staminaBoostTimer > 0f) ? (staminaRegenRate * 1.75f) : staminaRegenRate;
            float effectiveDelay = (_staminaBoostTimer > 0f) ? 0.35f : staminaRegenIdleDelay;

            if (currentStamina < maxStamina && CurrentState != EnemyState.Stunned && Time.time - _lastHitTime >= effectiveDelay)
            {
                currentStamina = Mathf.MoveTowards(currentStamina, maxStamina, effectiveRegenRate * Time.deltaTime);
            }

            // Обновление статусных эффектов (Root, Gravity, Vulnerability)
            UpdateStatusEffects();

            // Проверка заземления каждый кадр
            CheckGrounded();

            if (CurrentState is EnemyState.Idle or EnemyState.Patrolling or EnemyState.Chasing)
            {
                if (TrySeekHealing()) return;

                // Вне боя враг восстанавливается после простоя, если не занят поиском зелья.
                if (CurrentState != EnemyState.Chasing && currentHealth < maxHealth &&
                    Time.time - _lastHitTime > resetHealthDelay)
                {
                    currentHealth = maxHealth;
                    if (_sr != null) _sr.color = normalColor;
                }
            }

            // Основная машина состояний ИИ
            switch (CurrentState)
            {
                case EnemyState.Idle:
                    UpdateIdle();
                    break;

                case EnemyState.Patrolling:
                    UpdatePatrol();
                    break;

                case EnemyState.Chasing:
                    UpdateChasing();
                    break;
            }
        }

        [Header("--- Void Safety ---")]
        [SerializeField] private float voidKillY = -200f;

        private bool TrySeekHealing()
        {
            if (currentHealth >= maxHealth * healingSeekHealthThreshold)
            {
                healingBarrel = null;
                healingPotion = null;
                return false;
            }
            if (!IsGrounded || _isRooted || _isGravitySuspended || _hitstunTimer > 0f ||
                _externalKnockbackTimer > 0f || Tutorial.TutorialTriggerZone.BlocksEnemyDetection(gameObject.scene))
                return false;

            if (healingPotion && healingPotion.IsAvailable)
            {
                if (MoveToHealingTarget(healingPotion.transform.position, 0.2f)) return true;
                healingPotion = null;
            }

            if (!healingBarrel || !healingBarrel.CanDropHealingPotion ||
                !HasGroundRouteTo(healingBarrel.transform.position))
            {
                healingBarrel = null;
                if (Time.time < nextHealingSearchTime) return false;
                nextHealingSearchTime = Time.time + 0.35f;
                float nearest = float.PositiveInfinity;
                foreach (var barrel in FindObjectsByType<DestructibleBarrel>(FindObjectsSortMode.None))
                {
                    if (!barrel.CanDropHealingPotion || barrel.gameObject.scene != gameObject.scene) continue;
                    float distance = (barrel.transform.position - transform.position).sqrMagnitude;
                    if (distance >= nearest || !HasGroundRouteTo(barrel.transform.position)) continue;
                    nearest = distance;
                    healingBarrel = barrel;
                }
            }
            if (!healingBarrel) return false;

            Vector2 target = healingBarrel.transform.position;
            MoveToHealingTarget(target, 0.95f);
            if (Mathf.Abs(target.x - transform.position.x) <= 0.95f)
            {
                if (_stateRoutine != null) StopCoroutine(_stateRoutine);
                _stateRoutine = StartCoroutine(AttackSequenceRoutine(healingBarrel));
            }
            return true;
        }

        private bool MoveToHealingTarget(Vector2 target, float stoppingDistance)
        {
            if (!HasGroundRouteTo(target)) return false;
            CurrentState = EnemyState.Chasing;
            if (_navAgent && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            float dx = target.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.05f) SetFacing(Mathf.Sign(dx));
            _desiredVelocityX = Mathf.Abs(dx) > stoppingDistance ? Mathf.Sign(dx) * moveSpeed : 0f;
            return true;
        }

        private bool HasGroundRouteTo(Vector2 target)
        {
            if (target.x < _minSectorX || target.x > _maxSectorX ||
                Mathf.Abs(target.y - transform.position.y) > 1.7f) return false;

            var bounds = _col.bounds;
            Vector2 start = new Vector2(bounds.center.x, bounds.min.y + 0.42f);
            Vector2 end = new Vector2(target.x, start.y);
            int wallHits = Physics2D.Linecast(start, end, _groundFilter, _groundCastHits);
            for (int i = 0; i < wallHits; i++)
            {
                var hit = _groundCastHits[i];
                if (hit.collider && hit.distance > 0.02f && IsStaticTerrain(hit.collider)) return false;
            }

            int segments = Mathf.CeilToInt(Mathf.Abs(end.x - start.x) / 0.7f);
            for (int i = 1; i <= segments; i++)
            {
                Vector2 origin = Vector2.Lerp(start, end, (float)i / segments);
                int hits = Physics2D.Raycast(origin, Vector2.down, _groundFilter, _groundCastHits, 1.05f);
                bool supported = false;
                for (int hitIndex = 0; hitIndex < hits; hitIndex++)
                {
                    var hit = _groundCastHits[hitIndex];
                    if (hit.collider && hit.normal.y > 0.35f && IsStaticTerrain(hit.collider))
                    {
                        supported = true;
                        break;
                    }
                }
                if (!supported) return false;
            }
            return true;
        }

        private static bool IsStaticTerrain(Collider2D collider) =>
            !collider.attachedRigidbody || collider.attachedRigidbody.bodyType == RigidbodyType2D.Static;

        protected virtual void FixedUpdate()
        {
            if (RefreshAIPause()) return;
            if (CurrentState == EnemyState.Dead) return;


            // Защита от падения в бездну за пределы уровня
            if (transform.position.y < voidKillY)
            {
                Die(Vector2.zero, false);
                return;
            }

            if (_navAgent != null && _navAgent.isOnNavMesh)
            {
                _navAgent.nextPosition = transform.position;
            }
            else if (_navAgent != null && IsGrounded && useNavMesh)
            {
                if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit hit, 1.8f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    _navAgent.Warp(hit.position);
                }
            }

            ClampToSectorBounds();

            CheckGrounded();

            if (_hasJumpCommand)
            {
                _hasJumpCommand = false;
                ExecuteJumpPhysics(_jumpCommandForce, _jumpCommandForwardSpeed);
                _activeJumpForwardSpeed = _jumpCommandForwardSpeed.HasValue ? _jumpCommandForwardSpeed.Value : _desiredVelocityX;
                IsGrounded = false;
            }

            if (_isGravitySuspended || (_airJuggle != null && _airJuggle.IsFrozen))
            {
                if (_rb != null) _rb.linearVelocity = Vector2.zero;
                return;
            }

            if (_externalKnockbackTimer > 0f)
            {
                _externalKnockbackTimer -= Time.fixedDeltaTime;
                if (_rb != null && IsGrounded)
                {
                    _rb.linearVelocity = new Vector2(Mathf.MoveTowards(_rb.linearVelocity.x, 0f, Time.fixedDeltaTime * 18f), _rb.linearVelocity.y);
                }
                return;
            }

            if (CurrentState == EnemyState.Stunned || _isRooted)
            {
                if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                return;
            }

            if (_navTransition == NavTransitionState.Airborne)
            {
                // В воздухе во время прыжка или спуска: строго удерживаем расчетную горизонтальную скорость полета
                if (_rb != null)
                {
                    _rb.linearVelocity = new Vector2(_activeJumpForwardSpeed, _rb.linearVelocity.y);
                }
                return;
            }

            // Во время замаха, удара или восстановления скорость управляется корутиной атаки
            if (CurrentState == EnemyState.TelegraphWindup || CurrentState == EnemyState.ActiveStrike || CurrentState == EnemyState.Recovery)
            {
                return;
            }

            // На земле при обычном беге / преследовании / разблокировке
            if (_rb != null)
            {
                if (IsGrounded)
                {
                    _activeJumpForwardSpeed = 0f;
                    _rb.linearVelocity = new Vector2(_desiredVelocityX, _rb.linearVelocity.y);
                }
                else
                {
                    if (Mathf.Abs(_activeJumpForwardSpeed) > 0.05f)
                    {
                        // В воздухе во время прыжка строго удерживаем заданную скорость полета
                        _rb.linearVelocity = new Vector2(_activeJumpForwardSpeed, _rb.linearVelocity.y);
                    }
                    else if (_hitstunTimer <= 0f)
                    {
                        // В воздухе без направленного прыжка слегка гасим горизонтальную инерцию (air resistance)
                        _rb.linearVelocity = new Vector2(Mathf.MoveTowards(_rb.linearVelocity.x, 0f, Time.fixedDeltaTime * 4.0f), _rb.linearVelocity.y);
                    }
                }
            }

            ClampToSectorBounds();
        }

        private void ClampToSectorBounds()
        {
            if (_minSectorX > float.MinValue * 0.5f)
            {
                if (transform.position.x < _minSectorX)
                {
                    transform.position = new Vector3(_minSectorX, transform.position.y, transform.position.z);
                    if (_rb != null && _rb.linearVelocity.x < 0f)
                    {
                        _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                    }
                }
                else if (_maxSectorX < float.MaxValue * 0.5f && transform.position.x > _maxSectorX)
                {
                    transform.position = new Vector3(_maxSectorX, transform.position.y, transform.position.z);
                    if (_rb != null && _rb.linearVelocity.x > 0f)
                    {
                        _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
                    }
                }
            }
        }

        private void UpdateStatusEffects()
        {
            // 1. Метка уязвимости
            if (_vulnerabilityTimer > 0f)
            {
                _vulnerabilityTimer -= Time.deltaTime;
                if (_vulnerabilityTimer <= 0f)
                {
                    _vulnerabilityMultiplier = 1.0f;
                    if (_sr != null && CurrentState != EnemyState.Stunned && CurrentState != EnemyState.Dead)
                    {
                        _sr.color = normalColor;
                    }
                }
            }

            // 2. Обездвиживание (Root)
            if (_isRooted)
            {
                _rootTimer -= Time.deltaTime;
                if (_rootTimer <= 0f)
                {
                    _isRooted = false;
                }
            }

            // 3. Гравитационный якорь (зависание в невесомости)
            if (_isGravitySuspended)
            {
                _gravitySuspendTimer -= Time.deltaTime;
                if (_rb != null)
                {
                    _rb.linearVelocity = Vector2.zero;
                    transform.position = Vector3.Lerp(transform.position, _gravityAnchorPos, Time.deltaTime * 6f);
                }

                if (_gravitySuspendTimer <= 0f)
                {
                    _isGravitySuspended = false;
                    if (_rb != null) _rb.gravityScale = _originalGravityScale;
                }
            }

            // 4. Ослепление / дезориентация от дыма
            if (_disorientTimer > 0f)
            {
                _disorientTimer -= Time.deltaTime;
            }
        }

        private void UpdateIdle()
        {
            _desiredVelocityX = 0f;
            if (_disorientTimer > 0f) return; // Ослеплен, не может обнаружить игрока

            if (enablePatrol)
            {
                StartPatrolling();
                return;
            }

            // Защита: не начинать преследование, если игрок ещё находится снаружи комнаты/сектора
            if (_playerTransform != null && !IsPlayerInAllowedZone())
            {
                return;
            }

            if (_playerTransform != null)
            {
                if (IsPlayerEthereal()) return;

                float dist = Vector2.Distance(transform.position, _playerTransform.position);
                if (dist <= detectionRange)
                {
                    CurrentState = EnemyState.Chasing;
                    Debug.Log("[ENEMY AI] Игрок замечен! Враг начинает преследование.");
                }
            }
        }

        private void UpdatePatrol()
        {
            if (_hitstunTimer > 0f || _isGravitySuspended || _isRooted)
            {
                _desiredVelocityX = 0f;
                return;
            }

            // 1. Проверяем обнаружение игрока
            if (_disorientTimer <= 0f && _playerTransform != null && !IsPlayerEthereal())
            {
                if (IsPlayerInAllowedZone())
                {
                    float dist = Vector2.Distance(transform.position, _playerTransform.position);
                    if (dist <= detectionRange)
                    {
                        CurrentState = EnemyState.Chasing;
                        Debug.Log("[ENEMY AI] Игрок замечен из патруля! Враг начинает преследование.");
                        return;
                    }
                }
            }

            // 2A. Умное патрулирование через 2D NavMesh (NavMeshPlus)
            if (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
            {
                if (_patrolWaitTimer > 0f)
                {
                    _patrolWaitTimer -= Time.deltaTime;
                    _desiredVelocityX = 0f;
                    _navAgent.isStopped = true;
                    if (_patrolWaitTimer <= 0f)
                    {
                        _patrolDirection = -_patrolDirection;
                        _navAgent.isStopped = false;
                        SetFacing(_patrolDirection);
                    }
                    return;
                }

                float botFeetYNav = _col != null ? _col.bounds.min.y : (transform.position.y - 1.2f);
                var patrolTrapNav = Combat.ProceduralGeneration.CombatTrap2D.GetHazardTrapAhead(new Vector2(transform.position.x, botFeetYNav), _patrolDirection, 1.4f, 0.65f);
                if (patrolTrapNav != null)
                {
                    _patrolWaitTimer = patrolWaitDuration;
                    _desiredVelocityX = 0f;
                    _navAgent.isStopped = true;
                    return;
                }

                _navAgent.isStopped = false;
                _navAgent.speed = patrolSpeed;
                Vector3 patrolDest = new Vector3(_patrolAnchorX + (_patrolDirection * patrolRadius), transform.position.y, 0f);
                if (Vector3.Distance(_navAgent.destination, patrolDest) > 0.5f)
                {
                    _navAgent.SetDestination(patrolDest);
                }

                float navSpeedX = _navAgent.desiredVelocity.x;
                _desiredVelocityX = navSpeedX;

                if (Mathf.Abs(navSpeedX) > 0.05f)
                {
                    SetFacing(Mathf.Sign(navSpeedX));
                }

                // Достигли границы радиуса патруля или края NavMesh
                if (_navAgent.remainingDistance <= 0.35f || (_navAgent.hasPath && Mathf.Abs(navSpeedX) < 0.05f))
                {
                    _patrolWaitTimer = patrolWaitDuration;
                    _desiredVelocityX = 0f;
                }
                return;
            }

            // 2B. Резервная пауза / оглядывание на границе патрулирования
            if (_patrolWaitTimer > 0f)
            {
                _patrolWaitTimer -= Time.deltaTime;
                _desiredVelocityX = 0f;
                if (_patrolWaitTimer <= 0f)
                {
                    _patrolDirection = -_patrolDirection;
                    SetFacing(_patrolDirection);
                }
                return;
            }

            // 3. Движение в направлении патруля
            _desiredVelocityX = _patrolDirection * patrolSpeed;
            SetFacing(_patrolDirection);

            // 4. Проверка радиуса патрулирования
            float deltaFromAnchor = transform.position.x - _patrolAnchorX;
            if ((_patrolDirection > 0f && deltaFromAnchor >= patrolRadius) ||
                (_patrolDirection < 0f && deltaFromAnchor <= -patrolRadius))
            {
                _patrolWaitTimer = patrolWaitDuration;
                _desiredVelocityX = 0f;
                return;
            }

            // 5. Проверка границ сектора
            if ((_patrolDirection > 0f && transform.position.x >= _maxSectorX - 0.6f) ||
                (_patrolDirection < 0f && transform.position.x <= _minSectorX + 0.6f))
            {
                _patrolWaitTimer = patrolWaitDuration;
                _desiredVelocityX = 0f;
                return;
            }

            // 5B. Проверка капканов на пути патрулирования (не наступаем на капканы)
            float botFeetYPatrol = _col != null ? _col.bounds.min.y : (transform.position.y - 1.2f);
            var patrolTrap = Combat.ProceduralGeneration.CombatTrap2D.GetHazardTrapAhead(new Vector2(transform.position.x, botFeetYPatrol), _patrolDirection, 1.4f, 0.65f);
            if (patrolTrap != null)
            {
                _patrolWaitTimer = patrolWaitDuration;
                _desiredVelocityX = 0f;
                return;
            }

            // 6. Проверка стены впереди
            Vector2 checkOrigin = (Vector2)transform.position + new Vector2(0f, 0.25f);
            var wallHits = Physics2D.RaycastAll(checkOrigin, new Vector2(_patrolDirection, 0f), 0.75f, groundLayer);
            for (int i = 0; i < wallHits.Length; i++)
            {
                var col = wallHits[i].collider;
                if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                {
                    _patrolWaitTimer = patrolWaitDuration;
                    _desiredVelocityX = 0f;
                    return;
                }
            }

            // 7. Проверка обрыва (чтобы не упасть с платформы)
            Vector2 edgeOrigin = (Vector2)transform.position + new Vector2(_patrolDirection * 0.65f, -0.2f);
            var edgeHits = Physics2D.RaycastAll(edgeOrigin, Vector2.down, 1.4f, groundLayer);
            bool groundAhead = false;
            for (int i = 0; i < edgeHits.Length; i++)
            {
                var col = edgeHits[i].collider;
                if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                {
                    groundAhead = true;
                    break;
                }
            }
            if (!groundAhead)
            {
                _patrolWaitTimer = patrolWaitDuration;
                _desiredVelocityX = 0f;
            }
        }

        protected bool IsPlayerEthereal()
        {
            return Magic.EtherealSpell.IsPlayerEthereal;
        }

        public virtual void ForceLoseTargetForEthereal()
        {
            if (CurrentState == EnemyState.Dead || CurrentState == EnemyState.Stunned) return;

            if (_stateRoutine != null)
            {
                StopCoroutine(_stateRoutine);
                _stateRoutine = null;
            }

            _hasActiveAttackHitbox = false;
            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.HideHitbox();
            }
            if (animationController != null)
            {
                animationController.EndAttack();
            }

            _desiredVelocityX = 0f;
            if (CurrentState == EnemyState.Chasing ||
                CurrentState == EnemyState.TelegraphWindup ||
                CurrentState == EnemyState.ActiveStrike ||
                CurrentState == EnemyState.Recovery)
            {
                if (CurrentState != EnemyState.Recovery)
                {
                    Combat.Common.CombatFloatingText.Spawn(transform.position + Vector3.up * 1.5f, "?", new Color(1f, 0.45f, 0.45f, 1f), 0.85f, 0.7f, 0.09f, 44);
                }
                if (enablePatrol) StartPatrolling();
                else CurrentState = EnemyState.Idle;
            }
        }

        public void StartPatrolling()
        {
            _patrolAnchorX = transform.position.x;
            _patrolWaitTimer = UnityEngine.Random.Range(0.4f, 1.0f);
            _desiredVelocityX = 0f;
            CurrentState = EnemyState.Patrolling;
        }

        protected virtual void UpdateChasing()
        {
            if (_hitstunTimer > 0f)
            {
                _hitstunTimer -= Time.deltaTime;
                return;
            }

            if (_isGravitySuspended)
            {
                return;
            }

            if (_isRooted)
            {
                _desiredVelocityX = 0f;
                return;
            }

            if (_disorientTimer > 0f)
            {
                _desiredVelocityX = 0f;
                return;
            }

            if (_jumpCooldownTimer > 0f) _jumpCooldownTimer -= Time.deltaTime;
            if (_combatLeapTimer > 0f) _combatLeapTimer -= Time.deltaTime;

            float distToPlayer = Vector2.Distance(transform.position, _playerTransform.position);
            float dy = _playerTransform.position.y - transform.position.y;
            float dx = _playerTransform.position.x - transform.position.x;
            float absDx = Mathf.Abs(dx);

            bool isNavTransitionActive = _navTransition != NavTransitionState.None;

            // Защита зоны: если игрок снаружи комнаты/сектора — не преследуем!
            if (!IsPlayerInAllowedZone())
            {
                if (enablePatrol) StartPatrolling();
                else { CurrentState = EnemyState.Idle; _desiredVelocityX = 0f; }
                return;
            }

            if (IsPlayerEthereal())
            {
                if (enablePatrol) StartPatrolling();
                else { CurrentState = EnemyState.Idle; _desiredVelocityX = 0f; }
                return;
            }

            // Игрок убежал слишком далеко (не прерываем активный прыжок или спуск в воздухе)
            if (distToPlayer > loseTargetRange && !isNavTransitionActive && IsGrounded)
            {
                if (enablePatrol)
                {
                    StartPatrolling();
                }
                else
                {
                    CurrentState = EnemyState.Idle;
                    _desiredVelocityX = 0f;
                }
                return;
            }

            // -------------------------------------------------------------
            // 0. АНТИ-ЗАСТРЕВАНИЕ И РАЗБЛОКИРОВКА (ANTI-STUCK / UNSTICK)
            // -------------------------------------------------------------
            if (_unstickTimer > 0f)
            {
                _unstickTimer -= Time.deltaTime;
                _desiredVelocityX = _unstickDir * (moveSpeed * 0.75f);
                SetFacing(_unstickDir);
                return;
            }

            if (IsGrounded && !isNavTransitionActive)
            {
                if (Vector2.Distance(transform.position, _lastStuckCheckPos) < 0.15f)
                {
                    _stuckTimer += Time.deltaTime;
                    if (_stuckTimer > 1.35f)
                    {
                        // Обнаружено застревание: отходим назад от препятствия, сбрасываем маршрут
                        _unstickDir = -FacingDirection;
                        _unstickTimer = 0.35f;
                        _stuckTimer = 0f;
                        _currentNavPath.Clear();
                        _pathRecalculateTimer = 0f;
                        _jumpCooldownTimer = 0.25f;
                        _navTransition = NavTransitionState.None;
                        Debug.Log($"<color=yellow>[AI UNSTICK]</color> {name} застрял на месте! Запущен откат назад и перерасчет пути.");
                        return;
                    }
                }
                else
                {
                    _lastStuckCheckPos = transform.position;
                    _stuckTimer = 0f;
                }
            }

            // -------------------------------------------------------------
            // 1. ТАКТИЧЕСКАЯ КООРДИНАЦИЯ И РАСПРЕДЕЛЕНИЕ РОЛЕЙ (FLANKING)
            // -------------------------------------------------------------
            EnemyTacticalRole role = EnemyTacticalRole.Solo;
            float targetX = _playerTransform.position.x;
            if (_minSectorX > float.MinValue * 0.5f)
            {
                targetX = Mathf.Clamp(targetX, _minSectorX + 0.6f, _maxSectorX - 0.6f);
            }
            float currentMoveSpeed = moveSpeed;
            bool isFlankingThrough = false;

            if (enableFlanking && !isNavTransitionActive)
            {
                // Находим всех живых преследователей в зоне видимости игрока
                List<EnemyAIController2D> chasers = new List<EnemyAIController2D>(4);
                for (int i = 0; i < _activeEnemies.Count; i++)
                {
                    var e = _activeEnemies[i];
                    if (e != null && !e.IsDead && e.gameObject.activeInHierarchy && _playerTransform != null)
                    {
                        float d = Vector2.Distance(e.transform.position, _playerTransform.position);
                        if (d <= e.loseTargetRange && (e.CurrentState == EnemyState.Chasing || e.CurrentState == EnemyState.TelegraphWindup || e.CurrentState == EnemyState.ActiveStrike || e.CurrentState == EnemyState.Recovery))
                        {
                            chasers.Add(e);
                        }
                    }
                }

                if (chasers.Count > 1)
                {
                    chasers.Sort((a, b) =>
                    {
                        int aAttacking = (a.CurrentState == EnemyState.TelegraphWindup || a.CurrentState == EnemyState.ActiveStrike) ? 0 : 1;
                        int bAttacking = (b.CurrentState == EnemyState.TelegraphWindup || b.CurrentState == EnemyState.ActiveStrike) ? 0 : 1;
                        if (aAttacking != bAttacking) return aAttacking.CompareTo(bAttacking);

                        float distA = Vector2.Distance(a.transform.position, _playerTransform.position);
                        float distB = Vector2.Distance(b.transform.position, _playerTransform.position);
                        return distA.CompareTo(distB);
                    });

                    var frontBot = chasers[0];
                    float frontSide = Mathf.Sign(frontBot.transform.position.x - _playerTransform.position.x);
                    if (Mathf.Abs(frontBot.transform.position.x - _playerTransform.position.x) < 0.15f)
                    {
                        frontSide = frontBot.FacingDirection != 0f ? -frontBot.FacingDirection : 1f;
                    }

                    if (this == frontBot)
                    {
                        role = EnemyTacticalRole.Front;
                        targetX = _playerTransform.position.x + frontSide * (attackRange * 0.8f);
                    }
                    else if (chasers.Count >= 2 && this == chasers[1])
                    {
                        role = EnemyTacticalRole.Flanker;
                        float desiredFlankSide = -frontSide;
                        targetX = _playerTransform.position.x + desiredFlankSide * (attackRange * 0.85f);
                        currentMoveSpeed = moveSpeed * flankSpeedMultiplier;

                        float mySide = Mathf.Sign(transform.position.x - _playerTransform.position.x);
                        if (Mathf.Sign(mySide) == Mathf.Sign(frontSide))
                        {
                            isFlankingThrough = true;
                        }
                    }
                    else
                    {
                        role = EnemyTacticalRole.Support;
                        targetX = _playerTransform.position.x + frontSide * (attackRange + 2.5f);
                    }
                }
            }
            // -------------------------------------------------------------
            // 1B. ПРИМЕНЕНИЕ СИСТЕМЫ ВЕКТОРОВ И БОЕВЫХ КЛАССОВ (D&D СТИЛЬ)
            // -------------------------------------------------------------
            if (personalityProfile != null)
            {
                switch (personalityProfile.combatClass)
                {
                    case Combat.ProceduralGeneration.CombatClass.Tank:
                        role = EnemyTacticalRole.Front;
                        if (Combat.ProceduralGeneration.ArenaDirector2D.Instance != null)
                        {
                            var allyToProtect = Combat.ProceduralGeneration.ArenaDirector2D.Instance.GetVulnerableAllyToProtect(this);
                            if (allyToProtect != null)
                            {
                                float midX = (allyToProtect.transform.position.x + _playerTransform.position.x) * 0.5f;
                                targetX = midX;
                            }
                            else
                            {
                                float frontSide = Mathf.Sign(transform.position.x - _playerTransform.position.x);
                                if (Mathf.Abs(frontSide) < 0.1f) frontSide = 1f;
                                targetX = _playerTransform.position.x + frontSide * (attackRange * 0.75f);
                            }
                        }
                        break;

                    case Combat.ProceduralGeneration.CombatClass.Striker:
                        role = EnemyTacticalRole.Flanker;
                        float pFacing = Mathf.Sign(_playerTransform.localScale.x);
                        float backSide = -pFacing;
                        targetX = _playerTransform.position.x + backSide * (attackRange * 0.85f);
                        currentMoveSpeed = moveSpeed * 1.25f;
                        break;

                    case Combat.ProceduralGeneration.CombatClass.Leader:
                        role = EnemyTacticalRole.Support;
                        float leaderSide = Mathf.Sign(transform.position.x - _playerTransform.position.x);
                        if (Mathf.Abs(leaderSide) < 0.1f) leaderSide = 1f;
                        targetX = _playerTransform.position.x + leaderSide * 5.2f;
                        currentMoveSpeed = moveSpeed * 0.95f;
                        if (Combat.ProceduralGeneration.ArenaDirector2D.Instance != null)
                        {
                            Combat.ProceduralGeneration.ArenaDirector2D.Instance.TryMedicHealPulse(this, 9.0f);
                        }
                        break;

                    case Combat.ProceduralGeneration.CombatClass.Controller:
                        role = EnemyTacticalRole.Flanker;
                        float ctrlSide = Mathf.Sign(transform.position.x - _playerTransform.position.x);
                        if (Mathf.Abs(ctrlSide) < 0.1f) ctrlSide = 1f;
                        targetX = _playerTransform.position.x + ctrlSide * 3.4f;
                        UpdateTrapperLogic();
                        break;
                }
            }

            TacticalRole = role;

            // -------------------------------------------------------------
            // 2. ДИСТАНЦИЯ АТАКИ И ПРОВЕРКА УДАРА
            // -------------------------------------------------------------
            // Атаку разрешено начинать ТОЛЬКО с устойчивой опоры (не в полете, не в прыжке, не во время спуска!)
            if (!isFlankingThrough && IsGrounded && !isNavTransitionActive && Mathf.Abs(_rb.linearVelocity.y) <= 0.2f)
            {
                if (distToPlayer <= attackRange || (dy > 0.8f && dy < 3.2f && absDx < 1.8f))
                {
                    StartTelegraphAttack();
                    return;
                }
            }

            // -------------------------------------------------------------
            // 3. НАВИГАЦИЯ ПО ПЛАТФОРМАМ (A* PLATFORM PATHFINDING / NAVMESH 2D)
            // -------------------------------------------------------------
            Vector2 goalDestination = new Vector2(targetX, _playerTransform.position.y);

            float dirX = Mathf.Sign(targetX - transform.position.x);
            bool pathHandledMovement = false;

            // 3A. Приоритетная навигация через 2D Unity NavMesh (NavMeshPlus)
            if (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh && !isNavTransitionActive)
            {
                _navAgent.isStopped = false;
                _navAgent.speed = currentMoveSpeed;

                _navMeshRepathTimer -= Time.deltaTime;
                float dyNav = _playerTransform.position.y - transform.position.y;
                float navTargetX = targetX;
                float navDestY = _playerTransform.position.y;

                // Если игрок внизу, а мы прямо над ним на платформе — направляем к ближайшему краю для спуска
                if (dyNav < -0.8f && Mathf.Abs(targetX - transform.position.x) < 0.95f)
                {
                    float ledgeDir = FindNearestLedgeDirection();
                    navTargetX = transform.position.x + ledgeDir * 4.0f;
                }

                Vector3 targetDestination = new Vector3(navTargetX, navDestY, 0f);

                if (_navMeshRepathTimer <= 0f || Vector3.Distance(_navAgent.destination, targetDestination) > 0.45f)
                {
                    _navAgent.SetDestination(targetDestination);
                    _navMeshRepathTimer = UnityEngine.Random.Range(0.2f, 0.35f);
                }

                // Обработка Off-Mesh Link (переход между раздельными секциями сетки)
                if (_navAgent.isOnOffMeshLink)
                {
                    var linkData = _navAgent.currentOffMeshLinkData;
                    if (IsGrounded && _jumpCooldownTimer <= 0f)
                    {
                        float linkDx = linkData.endPos.x - transform.position.x;
                        float linkDy = linkData.endPos.y - transform.position.y;
                        float forwardSpd = Mathf.Sign(linkDx) * Mathf.Max(Mathf.Abs(linkDx) * 1.35f, moveSpeed * 1.1f);
                        if (linkDy > 0.6f)
                        {
                            // Ссылка ведет ВВЕРХ — прыгаем!
                            float reqForce = Mathf.Sqrt(2f * 34.34f * (linkDy + 0.65f));
                            Jump(Mathf.Clamp(reqForce, jumpForce, 19.0f), forwardSpd);
                        }
                        else
                        {
                            // Ссылка ведет ВНИЗ — СПУСКАЕМСЯ без прыжка!
                            _activeJumpForwardSpeed = forwardSpd;
                            _desiredVelocityX = forwardSpd;
                            _jumpCooldownTimer = 0.5f;
                        }
                        _navAgent.CompleteOffMeshLink();
                    }
                    pathHandledMovement = true;
                }
                else
                {
                    // Если перепад высот значительный (> 0.8м) и доступен PlatformNavGraph2D — передаем расчет точного ступенчатого маршрута ему
                    if (Mathf.Abs(dyNav) > 0.8f && usePlatformPathfinding && PlatformNavGraph2D.Instance != null)
                    {
                        pathHandledMovement = false;
                    }
                    else
                    {
                        pathHandledMovement = true;
                    }
                }
            }

            // 3B. Резервный расчет по математическому графу платформ (PlatformNavGraph2D)
            if (!pathHandledMovement && usePlatformPathfinding && PlatformNavGraph2D.Instance != null && !isNavTransitionActive)
            {
                _pathRecalculateTimer -= Time.deltaTime;
                if (_pathRecalculateTimer <= 0f || Vector2.Distance(_lastPathGoal, goalDestination) > 1.35f || _currentNavPath.Count == 0)
                {
                    PlatformNavGraph2D.Instance.FindPath(transform.position, goalDestination, _currentNavPath);
                    _currentPathIndex = 0;
                    _lastPathGoal = goalDestination;
                    _pathRecalculateTimer = UnityEngine.Random.Range(0.35f, 0.55f);
                }
            }

            if (usePlatformPathfinding && _currentNavPath != null && _currentNavPath.Count > 0 && _currentPathIndex < _currentNavPath.Count)
            {
                var step = _currentNavPath[_currentPathIndex];
                float stepDx = step.Position.x - transform.position.x;
                float absStepDx = Mathf.Abs(stepDx);

                if (step.Action == NavActionType.Walk)
                {
                    _navTransition = NavTransitionState.None;
                    dirX = Mathf.Sign(stepDx);
                    if (absStepDx < 0.35f)
                    {
                        _currentPathIndex++;
                    }
                    pathHandledMovement = true;
                }
                else if (step.Action == NavActionType.Jump)
                {
                    pathHandledMovement = true;

                    if (_jumpAirborneGraceTimer > 0f) _jumpAirborneGraceTimer -= Time.deltaTime;
                    if (_jumpMaxDurationTimer > 0f) _jumpMaxDurationTimer -= Time.deltaTime;

                    switch (_navTransition)
                    {
                        case NavTransitionState.None:
                        case NavTransitionState.Approach:
                            _navTransition = NavTransitionState.Approach;
                            if (absStepDx > 0.22f && IsGrounded)
                            {
                                float approachFactor = absStepDx < 0.75f ? Mathf.Clamp(absStepDx / 0.75f, 0.45f, 1.0f) : 1.0f;
                                dirX = Mathf.Sign(stepDx) * approachFactor;
                            }
                            else if (IsGrounded)
                            {
                                // Точно на точке отрыва!
                                dirX = 0f;
                                _desiredVelocityX = 0f;
                                _navTransition = NavTransitionState.Launch;
                            }
                            break;

                        case NavTransitionState.Launch:
                            dirX = 0f;
                            _desiredVelocityX = 0f;
                            if (_jumpCooldownTimer <= 0f && IsGrounded)
                            {
                                _navTransition = NavTransitionState.Airborne;
                                _jumpAirborneGraceTimer = 0.22f; // Первые 220мс игнорируем землю, чтобы дать боту взлететь
                                _jumpFlightElapsedTimer = 0f;    // Засекаем реальное время полета
                                _jumpMaxDurationTimer = step.FlightDuration + 0.85f;
                                _activeJumpForwardSpeed = step.ForwardSpeed;
                                _activeJumpTargetY = step.LandingTarget.y;
                                _jumpCooldownTimer = jumpCooldown * 1.15f;
                                Jump(step.JumpForce, step.ForwardSpeed);
                            }
                            break;

                        case NavTransitionState.Airborne:
                            dirX = 0f;
                            _desiredVelocityX = _activeJumpForwardSpeed;
                            _jumpFlightElapsedTimer += Time.deltaTime;

                            // Проверяем завершение прыжка ТОЛЬКО когда:
                            // 1. Прошло не менее 70% расчетного времени полета (исключает срыв в начале и на подъеме дуги)
                            // 2. Бот опускается вниз или стабилизировался по вертикали (_rb.linearVelocity.y <= 0.35f)
                            // 3. Бот коснулся твердой опоры (IsGrounded)
                            bool flightDurationElapsed = _jumpFlightElapsedTimer >= (step.FlightDuration * 0.70f);
                            bool isDescendingOrSettled = _rb != null && _rb.linearVelocity.y <= 0.35f;

                            if (_jumpAirborneGraceTimer <= 0f && flightDurationElapsed && isDescendingOrSettled && IsGrounded)
                            {
                                bool landedOnTarget = false;
                                if (step.ToSegment != null && PlatformNavGraph2D.Instance != null)
                                {
                                    // Проверяем, что бот действительно приземлился на поверхность целевой платформы (не задел стену сбоку)
                                    landedOnTarget = PlatformNavGraph2D.Instance.IsPositionOnSegment(step.ToSegment, transform.position)
                                                     && transform.position.y >= (step.ToSegment.YTop - 0.35f);
                                }
                                else
                                {
                                    landedOnTarget = Mathf.Abs(transform.position.y - step.LandingTarget.y) < 0.65f &&
                                                     Mathf.Abs(transform.position.x - step.LandingTarget.x) < 2.0f;
                                }

                                if (landedOnTarget)
                                {
                                    // Прыжок ПОЛНОСТЬЮ выполнен, бот приземлился на целевую платформу!
                                    _navTransition = NavTransitionState.Landed;
                                    _currentPathIndex++;
                                    _navTransition = NavTransitionState.None;
                                }
                                else
                                {
                                    // Недолет / срыв / упал обратно — переход провален, пересчитываем путь!
                                    _navTransition = NavTransitionState.Failed;
                                    _currentNavPath.Clear();
                                    _pathRecalculateTimer = 0f;
                                    _navTransition = NavTransitionState.None;
                                }
                            }
                            else if (_jumpMaxDurationTimer <= 0f)
                            {
                                // Таймаут прыжка (застрял или сорвался)
                                _navTransition = NavTransitionState.Failed;
                                _currentNavPath.Clear();
                                _pathRecalculateTimer = 0f;
                                _navTransition = NavTransitionState.None;
                            }
                            break;
                    }
                }
                else if (step.Action == NavActionType.Drop)
                {
                    pathHandledMovement = true;
                    if (_dropAirborneGraceTimer > 0f) _dropAirborneGraceTimer -= Time.deltaTime;

                    switch (_navTransition)
                    {
                        case NavTransitionState.None:
                        case NavTransitionState.Approach:
                            _navTransition = NavTransitionState.Approach;
                            if (absStepDx > 0.22f && IsGrounded)
                            {
                                dirX = Mathf.Sign(stepDx);
                            }
                            else if (IsGrounded)
                            {
                                _navTransition = NavTransitionState.Launch;
                            }
                            break;

                        case NavTransitionState.Launch:
                            _navTransition = NavTransitionState.Airborne;
                            _dropAirborneGraceTimer = 0.22f; // Первые 220мс игнорируем землю исходной платформы
                            _jumpFlightElapsedTimer = 0f;
                            _activeJumpForwardSpeed = step.ForwardSpeed;
                            _desiredVelocityX = step.ForwardSpeed;
                            break;

                        case NavTransitionState.Airborne:
                            dirX = 0f;
                            _desiredVelocityX = _activeJumpForwardSpeed;
                            _jumpFlightElapsedTimer += Time.deltaTime;

                            bool dropTimeElapsed = _jumpFlightElapsedTimer >= (step.FlightDuration * 0.70f);
                            bool dropDescending = _rb != null && _rb.linearVelocity.y <= 0.2f;

                            if (_dropAirborneGraceTimer <= 0f && dropTimeElapsed && dropDescending && IsGrounded)
                            {
                                bool landedOnTarget = false;
                                if (step.ToSegment != null && PlatformNavGraph2D.Instance != null)
                                {
                                    landedOnTarget = PlatformNavGraph2D.Instance.IsPositionOnSegment(step.ToSegment, transform.position)
                                                     && transform.position.y >= (step.ToSegment.YTop - 0.35f);
                                }
                                else
                                {
                                    landedOnTarget = Mathf.Abs(transform.position.y - step.LandingTarget.y) < 0.75f;
                                }

                                if (landedOnTarget)
                                {
                                    _navTransition = NavTransitionState.Landed;
                                    _currentPathIndex++;
                                    _navTransition = NavTransitionState.None;
                                }
                                else
                                {
                                    _navTransition = NavTransitionState.Failed;
                                    _currentNavPath.Clear();
                                    _pathRecalculateTimer = 0f;
                                    _navTransition = NavTransitionState.None;
                                }
                            }
                            break;
                    }
                }
            }

            // -------------------------------------------------------------
            // 3B. ОБНАРУЖЕНИЕ КАПКАНОВ НА ПУТИ (TRAP AVOIDANCE)
            // -------------------------------------------------------------
            bool isBrakingForTrap = false;
            float moveDirForTraps = (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh && Mathf.Abs(_navAgent.desiredVelocity.x) > 0.15f)
                ? Mathf.Sign(_navAgent.desiredVelocity.x)
                : (dirX != 0f ? dirX : FacingDirection);

            float botFeetY = _col != null ? _col.bounds.min.y : (transform.position.y - 1.2f);
            var trapHazard = Combat.ProceduralGeneration.CombatTrap2D.GetHazardTrapAhead(new Vector2(transform.position.x, botFeetY), moveDirForTraps, 2.5f, 0.65f);

            if (trapHazard != null)
            {
                float trapDist = Mathf.Abs(trapHazard.transform.position.x - transform.position.x);
                if (_jumpCooldownTimer <= 0f && IsGrounded && !isNavTransitionActive && trapDist >= 0.75f && trapDist <= 2.3f)
                {
                    // 1. Грациозный прыжок через капкан!
                    Jump(jumpForce * 0.95f, moveDirForTraps * Mathf.Max(currentMoveSpeed * 1.35f, 4.6f));
                    _jumpCooldownTimer = jumpCooldown * 1.25f;
                    Debug.Log($"[ENEMY AI] {name} замечает капкан и перепрыгивает его! (dist: {trapDist:F2})");
                }
                else if (trapDist < 0.75f || _jumpCooldownTimer > 0f)
                {
                    // 2. Если прыжок на перезарядке или бот слишком близко — тормозим и держим дистанцию
                    isBrakingForTrap = true;
                    dirX = 0f;
                    if (trapDist < 0.65f)
                    {
                        dirX = -moveDirForTraps * 0.5f; // Осторожно отступаем от зубьев
                    }
                }
            }

            // -------------------------------------------------------------
            // 4. РЕАКТИВНЫЙ ПРЫЖКОВЫЙ ИНТЕЛЛЕКТ (ПРЕОДОЛЕНИЕ ПРЕПЯТСТВИЙ, БОЧЕК И ПЛАТФОРМ)
            // -------------------------------------------------------------
            if (IsGrounded && _jumpCooldownTimer <= 0f && !isNavTransitionActive && !isBrakingForTrap)
            {
                bool hasCeilingAbove = false;
                var ceilingHits = Physics2D.RaycastAll(transform.position, Vector2.up, 1.9f, groundLayer);
                for (int c = 0; c < ceilingHits.Length; c++)
                {
                    var col = ceilingHits[c].collider;
                    if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                    {
                        hasCeilingAbove = true;
                        break;
                    }
                }

                if (!hasCeilingAbove)
                {
                    bool shouldJump = false;
                    float customJumpForce = jumpForce;
                    float customForwardVel = 0f;
                    float dyToPlayer = _playerTransform.position.y - transform.position.y;

                    float moveDir = (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh && Mathf.Abs(_navAgent.desiredVelocity.x) > 0.15f)
                        ? Mathf.Sign(_navAgent.desiredVelocity.x)
                        : (dirX != 0f ? dirX : FacingDirection);

                    // А. Препятствие, бочка или низкая ступень перед врагом (на уровне коленей/голени)
                    Vector2 obstacleCheckOrigin = (Vector2)transform.position + new Vector2(0f, -0.85f);
                    float obstacleCheckDist = 1.35f;
                    var obstacleHits = Physics2D.RaycastAll(obstacleCheckOrigin, new Vector2(moveDir, 0f), obstacleCheckDist, ~0);
                    bool obstacleAhead = false;

                    for (int i = 0; i < obstacleHits.Length; i++)
                    {
                        var col = obstacleHits[i].collider;
                        if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                        {
                            if (col.CompareTag("Player") || col.GetComponent<PlayerHealth2D>() != null) continue;
                            if (col.GetComponent<EnemyAIController2D>() != null) continue; // не прыгаем от других врагов
                            obstacleAhead = true;
                            break;
                        }
                    }

                    // Проверка обрыва перед ногами (для спуска вниз с платформы)
                    Vector2 lookAheadEdge = (Vector2)transform.position + new Vector2(moveDir * 0.7f, -1.0f);
                    bool groundAhead = false;
                    var groundHits = Physics2D.RaycastAll(lookAheadEdge, Vector2.down, 1.4f, groundLayer != 0 ? groundLayer : ~0);
                    for (int g = 0; g < groundHits.Length; g++)
                    {
                        var col = groundHits[g].collider;
                        if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                        {
                            groundAhead = true;
                            break;
                        }
                    }

                    bool isDescendingToPlayer = dyToPlayer < -0.8f;
                    if (obstacleAhead && absDx > 0.4f && !isDescendingToPlayer)
                    {
                        shouldJump = true;
                        customJumpForce = jumpForce * 1.05f;
                        customForwardVel = moveDir * (moveSpeed * 1.35f);
                        _jumpCooldownTimer = 0.55f;
                    }
                    // Б. Игрок находится на платформе ВЫШЕ врага — рассчитываем точный прыжок вверх
                    else if (dyToPlayer > 0.85f && dyToPlayer < 5.5f && absDx < 3.8f)
                    {
                        shouldJump = true;
                        // Формула высоты прыжка: v_y = sqrt(2 * g * (dy + clearance))
                        float requiredForce = Mathf.Sqrt(2f * 34.34f * (dyToPlayer + 0.65f));
                        customJumpForce = Mathf.Clamp(requiredForce, jumpForce, 19.0f);
                        float jumpDir = absDx > 0.35f ? Mathf.Sign(targetX - transform.position.x) : FacingDirection;
                        customForwardVel = jumpDir * (moveSpeed * 1.15f);
                        _jumpCooldownTimer = jumpCooldown * 1.2f;
                    }
                    // В. Игрок находится на платформе НИЖЕ врага — СПУСК (Drop Down) БЕЗ ПРЫЖКА!
                    else if (isDescendingToPlayer)
                    {
                        // При спуске прыжки строго запрещены — просто шагаем с края платформы
                        shouldJump = false;

                        // Если дошли до края платформы — делаем уверенный шаг вперед в пустоту и падаем под действием гравитации
                        if (!groundAhead)
                        {
                            _activeJumpForwardSpeed = moveDir * (currentMoveSpeed * 1.05f);
                            _desiredVelocityX = _activeJumpForwardSpeed;
                            _isDroppingOffLedge = true;
                            _dropAirborneGraceTimer = 0.25f;
                            _jumpCooldownTimer = 0.5f;
                        }
                    }
                    // Г. Фланговый прыжок через игрока (когда бот обходит вплотную на том же уровне)
                    else if (isFlankingThrough && absDx < 2.0f && Mathf.Abs(dyToPlayer) < 1.1f && dyToPlayer >= -0.5f && !isDescendingToPlayer)
                    {
                        shouldJump = true;
                        customJumpForce = jumpForce * 1.05f;
                        float flankDir = Mathf.Sign(targetX - transform.position.x);
                        customForwardVel = flankDir * (moveSpeed * 1.35f);
                        _jumpCooldownTimer = jumpCooldown * 1.3f;
                    }
                    // Д. Боевой прыжок сближения (Combat Leap / Pounce) ТОЛЬКО при нахождении на одной высоте!
                    else if (_combatLeapTimer <= 0f && distToPlayer >= 2.6f && distToPlayer <= 6.0f && Mathf.Abs(dyToPlayer) < 1.1f && dyToPlayer >= -0.5f && !isDescendingToPlayer)
                    {
                        shouldJump = true;
                        customJumpForce = jumpForce * 0.95f;
                        float leapDir = Mathf.Sign(targetX - transform.position.x);
                        customForwardVel = leapDir * (moveSpeed * 1.35f);
                        _combatLeapTimer = UnityEngine.Random.Range(combatLeapIntervalMin, combatLeapIntervalMax);
                    }
                    // Д. Проверка обрыва/пропасти перед врагом
                    else if (!useNavMesh && !usePlatformPathfinding && !isDescendingToPlayer)
                    {
                        Vector2 edgeOrigin = (Vector2)transform.position + new Vector2(FacingDirection * 0.65f, -1.0f);
                        var edgeHits = Physics2D.RaycastAll(edgeOrigin, Vector2.down, 1.6f, groundLayer != 0 ? groundLayer : ~0);
                        bool edgeGroundAhead = false;
                        for (int i = 0; i < edgeHits.Length; i++)
                        {
                            var col = edgeHits[i].collider;
                            if (col != null && !col.isTrigger && col != _col && col.gameObject != gameObject && !col.transform.IsChildOf(transform))
                            {
                                edgeGroundAhead = true;
                                break;
                            }
                        }
                        if (!edgeGroundAhead)
                        {
                            shouldJump = true;
                            customForwardVel = FacingDirection * (moveSpeed * 1.1f);
                        }
                    }

                    if (shouldJump)
                    {
                        Jump(customJumpForce, customForwardVel);
                    }
                }
            }

            // -------------------------------------------------------------
            // 5. ДВИЖЕНИЕ И РАЗДЕЛЕНИЕ ВРАГОВ (ANTI-STACKING)
            // -------------------------------------------------------------
            if (Mathf.Abs(targetX - transform.position.x) < 0.2f && !pathHandledMovement)
            {
                dirX = 0f;
            }

            // Поворот: в полете смотрим в сторону полета, при обходе — по направлению бега, иначе на игрока
            if (_navTransition == NavTransitionState.Airborne && Mathf.Abs(_activeJumpForwardSpeed) > 0.1f)
            {
                SetFacing(_activeJumpForwardSpeed);
            }
            else if (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh && Mathf.Abs(_navAgent.desiredVelocity.x) > 0.15f)
            {
                SetFacing(_navAgent.desiredVelocity.x);
            }
            else if (isFlankingThrough)
            {
                SetFacing(dirX != 0f ? dirX : FacingDirection);
            }
            else
            {
                SetFacing(Mathf.Sign(_playerTransform.position.x - transform.position.x));
            }

            // На земле при обычном беге применяем расталкивание между врагами
            // Во время активных переходов по платформам расталкивание полностью отключено
            if (!isNavTransitionActive && IsGrounded)
            {
                float separationVelocityX = 0f;
                for (int i = 0; i < _activeEnemies.Count; i++)
                {
                    var other = _activeEnemies[i];
                    if (other != null && other != this && !other.IsDead && other.gameObject.activeInHierarchy)
                    {
                        float diffX = transform.position.x - other.transform.position.x;
                        float diffY = Mathf.Abs(transform.position.y - other.transform.position.y);
                        if (Mathf.Abs(diffX) < separationDistance && diffY < 1.1f)
                        {
                            float pushSign = diffX > 0.001f ? 1f : (diffX < -0.001f ? -1f : (string.CompareOrdinal(name, other.name) >= 0 ? 1f : -1f));
                            float overlap = separationDistance - Mathf.Abs(diffX);
                            separationVelocityX += pushSign * (overlap / separationDistance) * 2.4f;
                        }
                    }
                }

                if (isBrakingForTrap)
                {
                    _desiredVelocityX = dirX * currentMoveSpeed;
                    if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
                }
                else if (_isDroppingOffLedge)
                {
                    _desiredVelocityX = _activeJumpForwardSpeed;
                    if (_dropAirborneGraceTimer > 0f) _dropAirborneGraceTimer -= Time.deltaTime;
                    if (IsGrounded && _dropAirborneGraceTimer <= 0f)
                    {
                        _isDroppingOffLedge = false;
                    }
                }
                else if (usePlatformPathfinding && _currentNavPath != null && _currentNavPath.Count > 0 && _currentPathIndex < _currentNavPath.Count)
                {
                    // Приоритетное движение по ступеням и платформам (PlatformNavGraph2D)
                    _desiredVelocityX = (dirX * currentMoveSpeed) + separationVelocityX;
                }
                else if (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
                {
                    // Если NavMesh выдает околонулевую скорость по X из-за перепада высот — направляем напрямую к цели
                    float navX = _navAgent.desiredVelocity.x;
                    if (Mathf.Abs(navX) < 0.2f && Mathf.Abs(targetX - transform.position.x) > 0.4f)
                    {
                        navX = Mathf.Sign(targetX - transform.position.x) * currentMoveSpeed;
                    }
                    _desiredVelocityX = navX + separationVelocityX;
                }
                else
                {
                    _desiredVelocityX = (dirX * currentMoveSpeed) + separationVelocityX;
                }
            }
            else if (_navTransition == NavTransitionState.Approach)
            {
                _desiredVelocityX = dirX * currentMoveSpeed;
            }
            else if (_navTransition == NavTransitionState.Launch)
            {
                _desiredVelocityX = 0f;
            }
            else if (_navTransition == NavTransitionState.Airborne)
            {
                _desiredVelocityX = _activeJumpForwardSpeed;
            }
        }

        /// <summary>
        /// Находит направление к ближайшему краю текущей платформы для спуска (Drop Down)
        /// </summary>
        private float FindNearestLedgeDirection()
        {
            float step = 0.5f;
            float maxCheck = 18.0f;
            float rightLedgeDist = float.MaxValue;
            float leftLedgeDist = float.MaxValue;

            for (float d = 0.5f; d < maxCheck; d += step)
            {
                Vector2 checkPos = (Vector2)transform.position + new Vector2(d, -1.0f);
                var hit = Physics2D.Raycast(checkPos, Vector2.down, 1.4f, groundLayer != 0 ? groundLayer : ~0);
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    rightLedgeDist = d;
                    break;
                }
            }

            for (float d = 0.5f; d < maxCheck; d += step)
            {
                Vector2 checkPos = (Vector2)transform.position + new Vector2(-d, -1.0f);
                var hit = Physics2D.Raycast(checkPos, Vector2.down, 1.4f, groundLayer != 0 ? groundLayer : ~0);
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    leftLedgeDist = d;
                    break;
                }
            }

            if (rightLedgeDist < leftLedgeDist) return 1f;
            if (leftLedgeDist < rightLedgeDist) return -1f;
            return FacingDirection;
        }

        public void CheckGrounded()
        {
            if (_col == null) _col = GetComponent<Collider2D>();
            if (_col == null) return;

            _groundFilter = new ContactFilter2D();
            _groundFilter.useTriggers = false;
            _groundFilter.SetLayerMask(groundLayer != 0 ? groundLayer : ~0);

            // 1. Прямой Collider2D.Cast вниз (игнорирует собственный коллайдер и триггеры)
            int count = _col.Cast(Vector2.down, _groundFilter, _groundCastHits, 0.15f);
            bool grounded = false;
            for (int i = 0; i < count; i++)
            {
                var h = _groundCastHits[i];
                if (h.collider != null && h.collider != _col && !h.collider.isTrigger && !h.collider.transform.IsChildOf(transform))
                {
                    if (h.normal.y > 0.35f)
                    {
                        grounded = true;
                        break;
                    }
                }
            }

            // 2. Fallback: RaycastAll по краям нижней границы коллайдера
            if (!grounded)
            {
                Bounds b = _col.bounds;
                Vector2 leftPoint = new Vector2(b.min.x + 0.08f, b.min.y + 0.02f);
                Vector2 centerPoint = new Vector2(b.center.x, b.min.y + 0.02f);
                Vector2 rightPoint = new Vector2(b.max.x - 0.08f, b.min.y + 0.02f);

                if (CheckRayDown(leftPoint) || CheckRayDown(centerPoint) || CheckRayDown(rightPoint))
                {
                    grounded = true;
                }
            }

            IsGrounded = grounded;
        }

        private bool CheckRayDown(Vector2 origin)
        {
            var hits = Physics2D.RaycastAll(origin, Vector2.down, 0.22f, groundLayer != 0 ? groundLayer : ~0);
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i].collider;
                if (col != null && col != _col && !col.isTrigger && !col.transform.IsChildOf(transform))
                {
                    if (hits[i].normal.y > 0.35f) return true;
                }
            }
            return false;
        }

        public void Jump(float customForce = -1f, float? customForwardSpeed = null)
        {
            if (!IsGrounded && _navTransition != NavTransitionState.Launch && _navTransition != NavTransitionState.Airborne) return;
            _jumpCooldownTimer = jumpCooldown;
            _hasJumpCommand = true;
            _jumpCommandForce = customForce > 0f ? customForce : jumpForce;
            _jumpCommandForwardSpeed = customForwardSpeed;
        }

        private void ExecuteJumpPhysics(float forceY, float? customForwardSpeed)
        {
            if (_rb == null) return;
            float velX = customForwardSpeed.HasValue ? customForwardSpeed.Value : _rb.linearVelocity.x;
            _rb.linearVelocity = new Vector2(velX, forceY);
            Debug.Log($"[ENEMY AI] {name} совершает прыжок! (ForceY: {forceY:F1}, VelX: {velX:F1})");
        }

        public void SetFacing(float dir)
        {
            if (Mathf.Abs(dir) < 0.01f) return;
            FacingDirection = Mathf.Sign(dir);

            ApplyFacingVisual();

            if (faceTransform == null) faceTransform = transform.Find("Face");
            if (faceTransform != null)
            {
                float absX = Mathf.Abs(_faceBaseLocalPos.x > 0.001f ? _faceBaseLocalPos.x : 0.16f);
                float absScaleX = Mathf.Abs(_faceBaseLocalScale.x > 0.001f ? _faceBaseLocalScale.x : 0.45f);

                faceTransform.localPosition = new Vector3(absX * FacingDirection, _faceBaseLocalPos.y, _faceBaseLocalPos.z);
                faceTransform.localScale = new Vector3(absScaleX * FacingDirection, _faceBaseLocalScale.y, _faceBaseLocalScale.z);
            }
        }

        /// <summary>
        /// Единая точка применения визуального поворота врага.
        /// Зеркалирование выполняется ТОЛЬКО через SpriteRenderer.flipX; накопленный отрицательный
        /// localScale.x (например, оставленный кат-сценой при развороте через localScale)
        /// нормализуется обратно в положительный. Иначе два зеркалирования складываются,
        /// и враг идёт/бьёт спиной к игроку.
        /// </summary>
        private void ApplyFacingVisual()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr != null) _sr.flipX = FacingDirection < 0f;

            Vector3 scale = transform.localScale;
            if (scale.x < 0f)
            {
                scale.x = -scale.x;
                transform.localScale = scale;
            }
        }

        public void EnsureSlashVFX()
        {
            if (slashVfx == null)
            {
                slashVfx = GetComponentInChildren<Fencing.SwordSlashVFX>(true);
                if (slashVfx == null)
                {
                    GameObject vfxObj = new GameObject("SwordSlashVFX");
                    vfxObj.transform.SetParent(transform, false);
                    slashVfx = vfxObj.AddComponent<Fencing.SwordSlashVFX>();
                }
            }
            slashVfx.EnsureInitialized();
        }

        private static Fencing.AttackDirection ToAttackDirection(CombatZone zone, float facingDir)
        {
            bool isLeft = facingDir < 0f;
            switch (zone)
            {
                case CombatZone.High: return isLeft ? Fencing.AttackDirection.UpLeft : Fencing.AttackDirection.UpRight;
                case CombatZone.Low:  return isLeft ? Fencing.AttackDirection.DownLeft : Fencing.AttackDirection.DownRight;
                case CombatZone.Mid:
                default:              return isLeft ? Fencing.AttackDirection.Left : Fencing.AttackDirection.Right;
            }
        }

        public Vector2 GetHitboxCenter()
        {
            return GetHitboxCenter(hitboxOffset);
        }

        public Vector2 GetHitboxCenter(Vector2 offset)
        {
            Vector2 pos = transform.position;
            return new Vector2(pos.x + offset.x * FacingDirection, pos.y + offset.y);
        }

        protected virtual void StartTelegraphAttack()
        {
            if (_stateRoutine != null) StopCoroutine(_stateRoutine);
            _stateRoutine = StartCoroutine(AttackSequenceRoutine());
        }

        private IEnumerator AttackSequenceRoutine(DestructibleBarrel barrelTarget = null)
        {
            bool isBarrelAttack = barrelTarget != null;
            // Останавливаем бег
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);

            // Поворачиваемся к игроку, только если не дезориентированы в дыму
            if (isBarrelAttack)
            {
                SetFacing(Mathf.Sign(barrelTarget.transform.position.x - transform.position.x));
            }
            else if (_playerTransform != null && _disorientTimer <= 0f)
            {
                SetFacing(Mathf.Sign(_playerTransform.position.x - transform.position.x));
            }

            CombatZone chosenZone = UnityEngine.Random.Range(0, 3) switch
            {
                0 => CombatZone.High,
                1 => CombatZone.Low,
                _ => CombatZone.Mid
            };
            if (isBarrelAttack) chosenZone = CombatZone.Low;
            Vector2 chosenOffset = hitboxOffset;
            Vector2 chosenSize = hitboxSize;
            string attackName = "Прямой средний удар врага";
            Vector2 strikeLunge = new Vector2(FacingDirection * strikeLungeForce, 0f);

            switch (chosenZone)
            {
                case CombatZone.High:
                    chosenOffset = upHitboxOffset;
                    chosenSize = upHitboxSize;
                    attackName = "Верхний рубящий удар врага";
                    strikeLunge = _disorientTimer > 0f
                        ? new Vector2(0f, 1.8f)
                        : new Vector2(FacingDirection * (strikeLungeForce * 0.7f), 0f);
                    break;

                case CombatZone.Low:
                    chosenOffset = lowHitboxOffset;
                    chosenSize = lowHitboxSize;
                    attackName = "Нижняя подсечка врага по ногам";
                    strikeLunge = new Vector2(FacingDirection * (strikeLungeForce * 1.15f), 0f);
                    break;
            }

            float usedTelegraph = telegraphDuration;
            float usedActiveStrike = activeStrikeDuration;
            float usedRecovery = recoveryDuration;
            bool useUniformAnimSpeed = false;

            if (syncAttackTimingWithAnimation && animationController != null)
            {
                animationController.GetAttackPhaseDurations(
                    CombatZone.Mid,
                    attackAnimationSpeed,
                    out usedTelegraph,
                    out usedActiveStrike,
                    out usedRecovery
                );
                useUniformAnimSpeed = chosenZone == CombatZone.Mid;
            }

            if (chosenZone == CombatZone.Low)
            {
                usedTelegraph /= 1.5f;
                usedActiveStrike /= 1.5f;
                usedRecovery /= 1.5f;
            }

            // Фиксируем активный хитбокс атаки для возможности парирования
            _hasActiveAttackHitbox = true;
            _currentAttackHitboxOffset = chosenOffset;
            _currentAttackHitboxSize = chosenSize;
            _telegraphProgress = 0f;

            // 1. ФАЗА ТЕЛЕГРАФА (WINDUP)
            CurrentState = EnemyState.TelegraphWindup;
            OnTelegraphStarted?.Invoke();
            if (animationController != null)
            {
                animationController.StartAttackAnimation(chosenZone, usedTelegraph, usedActiveStrike, usedRecovery, useUniformAnimSpeed);
            }
            float timer = 0f;

            while (timer < usedTelegraph)
            {
                if (!isBarrelAttack && IsPlayerEthereal())
                {
                    _hasActiveAttackHitbox = false;
                    if (telegraphVisualizer != null) telegraphVisualizer.HideHitbox();
                    if (animationController != null) animationController.EndAttack();
                    if (enablePatrol) StartPatrolling();
                    else CurrentState = EnemyState.Idle;
                    _stateRoutine = null;
                    yield break;
                }

                timer += Time.deltaTime;
                _telegraphProgress = Mathf.Clamp01(timer / Mathf.Max(0.01f, usedTelegraph));

                // Пульсация и показ полупрозрачного предупреждающего хитбокса
                float pulse = 0.5f + 0.5f * Mathf.Sin(timer * 18f);
                Vector2 center = GetHitboxCenter(chosenOffset);
                telegraphVisualizer.ShowTelegraph(center, chosenSize, pulse, chosenZone);

                yield return null;
            }

            _telegraphProgress = 1f;

            // 2. АКТИВНАЯ ФАЗА УДАРА (ACTIVE STRIKE)
            CurrentState = EnemyState.ActiveStrike;
            OnActiveStrike?.Invoke();
            if (animationController != null)
            {
                animationController.TriggerActiveStrike(chosenZone, usedActiveStrike, usedRecovery);
            }
            Vector2 strikeCenter = GetHitboxCenter(chosenOffset);
            telegraphVisualizer.ShowActiveStrike(strikeCenter, chosenSize);

            if (slashVfx == null) EnsureSlashVFX();
            if (slashVfx != null)
            {
                Fencing.AttackDirection vfxDir = ToAttackDirection(chosenZone, FacingDirection);
                slashVfx.PlaySlash(strikeCenter, vfxDir, 0f, FacingDirection < 0f);
            }

            // Микро-рывок вперед или подскок при ударе
            if (_rb != null && !isBarrelAttack)
            {
                _rb.linearVelocity = new Vector2(strikeLunge.x, _rb.linearVelocity.y + strikeLunge.y);
            }

            // Даем игроку окно активной красной зоны: если за это время игрок парирует,
            // корутина будет остановлена в Stun(), и CheckHitPlayer не нанесет урон.
            yield return new WaitForSeconds(usedActiveStrike);

            // Если атака не была сбита парированием — проверяем попадание по игроку
            if (CurrentState == EnemyState.ActiveStrike && isBarrelAttack)
            {
                if (barrelTarget && barrelTarget.CanDropHealingPotion &&
                    Mathf.Abs(barrelTarget.transform.position.x - transform.position.x) <= 1.15f &&
                    HasGroundRouteTo(barrelTarget.transform.position))
                {
                    barrelTarget.TakeDamage(attackDamage);
                    healingPotion = barrelTarget.DroppedPotion;
                }
            }
            else if (CurrentState == EnemyState.ActiveStrike && !IsPlayerEthereal())
            {
                strikeCenter = GetHitboxCenter(chosenOffset);
                CheckHitPlayer(strikeCenter, chosenSize, chosenZone, chosenOffset, attackName, usedTelegraph, usedActiveStrike, usedRecovery);
            }

            // 3. ФАЗА ВОССТАНОВЛЕНИЯ (RECOVERY)
            _hasActiveAttackHitbox = false;
            CurrentState = EnemyState.Recovery;
            telegraphVisualizer.HideHitbox();
            if (_rb != null)
            {
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            }

            yield return new WaitForSeconds(usedRecovery);

            if (animationController != null)
            {
                animationController.EndAttack();
            }

            if (IsPlayerEthereal())
            {
                if (enablePatrol) StartPatrolling();
                else CurrentState = EnemyState.Idle;
            }
            else if (_disorientTimer > 0f)
            {
                CurrentState = EnemyState.Idle;
            }
            else
            {
                CurrentState = EnemyState.Chasing;
                if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = false;
            }
            _stateRoutine = null;
        }

        private void CheckHitPlayer(Vector2 center, Vector2 size, CombatZone zone, Vector2 offset, string attackName, float usedTelegraph, float usedActiveStrike, float usedRecovery)
        {
            _overlapResults.Clear();
            int count = Physics2D.OverlapBox(center, size, 0f, _playerFilter, _overlapResults);

            for (int i = 0; i < count; i++)
            {
                var col = _overlapResults[i];
                if (col == null || col.gameObject == gameObject || col.transform.IsChildOf(transform)) continue;
                if (_playerTransform != null && col.gameObject != _playerTransform.gameObject && !col.transform.IsChildOf(_playerTransform)) continue;

                var hurtbox = col.GetComponent<IHurtboxTarget2D>() ?? col.GetComponentInParent<IHurtboxTarget2D>();
                if (hurtbox != null)
                {
                    Vector2 kbToPlayer = knockbackToPlayer;
                    if (zone == CombatZone.High)
                    {
                        kbToPlayer = new Vector2(knockbackToPlayer.x * 0.5f, 7.0f);
                    }
                    else if (zone == CombatZone.Low)
                    {
                        kbToPlayer = new Vector2(knockbackToPlayer.x * 1.3f, 2.0f);
                    }

                    var enemyAttack = new AttackConfig(
                        attackName,
                        zone,
                        offset,
                        size,
                        usedTelegraph,
                        usedActiveStrike,
                        usedRecovery,
                        zone == CombatZone.Low ? 10f : 15f,
                        kbToPlayer,
                        new Color(1f, 0.2f, 0.2f, 1f)
                    );

                    Vector2 knockbackDir = new Vector2(FacingDirection, zone == CombatZone.High ? 0.9f : 0.4f).normalized;
                    enemyAttack.attacker = gameObject;
                    hurtbox.TakeHit(enemyAttack, zone, center, knockbackDir);
                    break;
                }
            }
        }

        public void ApplySoulLinkKnockback(Vector2 velocity, float slideDuration = 0.24f)
        {
            if (CurrentState == EnemyState.Dead) return;

            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            if (_rb == null) return;
            _externalKnockbackTimer = Mathf.Max(_externalKnockbackTimer, slideDuration);
            _rb.linearVelocity = velocity;
        }

        /// <summary>
        /// Реализация получения урона от атак игрока.
        /// Контратака отключена: враг получает честный урон, а его текущий замах прерывается.
        /// </summary>
        private const float LegZoneEnd = 0.30f;
        private const float HeadZoneStart = 0.75f;

        // Зоны попадания используют форму основного коллайдера врага.
        public bool TryGetSwordHitZone(Collider2D collider, Vector2 hitPoint, out CombatZone zone)
        {
            zone = CombatZone.None;
            if (IsDead || collider != _col) return false;

            Bounds bounds = collider.bounds;
            float height = Mathf.InverseLerp(bounds.min.y, bounds.max.y, hitPoint.y);
            zone = height < LegZoneEnd ? CombatZone.Low
                : height >= HeadZoneStart ? CombatZone.High : CombatZone.Mid;
            return true;
        }

        public void TakeHit(AttackConfig attack, CombatZone hitZone, Vector2 hitPoint, Vector2 knockbackDirection)
        {
            if (CurrentState == EnemyState.Dead) return;


            _lastHitTime = Time.time;

            // Разлёт белых частиц в точке соприкосновения удара
            Vector2 sparkPos = (hitPoint != Vector2.zero) ? hitPoint : (Vector2)transform.position + new Vector2(0f, 0.6f);
            Combat.Common.CombatHitSparks.SpawnWhiteSparks(sparkPos, knockbackDirection, 12);

            float substanceDmg = attack != null ? attack.damage : 20f;
            SpawnBlackSubstanceFromHit(sparkPos, substanceDmg, knockbackDirection);

            Vector2 preVel = _rb != null ? _rb.linearVelocity : Vector2.zero;
            bool wasAirborne = _airJuggle != null && _airJuggle.IsAirborne;

            // Обычное получение урона (не прерывает атаки врага при наличии стамины)
            TakeNormalHit(attack, knockbackDirection);

            Vector2 postVel = _rb != null ? _rb.linearVelocity : Vector2.zero;
            bool nowLaunched = !wasAirborne && _airJuggle != null && _airJuggle.IsAirborne;
            Magic.SoulLinkTether.PropagateHit(this, attack, hitZone, knockbackDirection, preVel, postVel, nowLaunched);
        }

        /// <summary>
        /// Прямое получение урона (например, от прямого попадания фаербола или периодического горения).
        /// </summary>
        public void TakeDirectDamage(float damage, Vector2 knockbackDirection = default)
        {
            if (CurrentState == EnemyState.Dead) return;


            _lastHitTime = Time.time;

            float dmg = damage * _vulnerabilityMultiplier;

            if (!canDie)
            {
                currentHealth = Mathf.Max(1f, currentHealth - dmg);
            }
            else
            {
                currentHealth = Mathf.Max(0f, currentHealth - dmg);
            }

            if (!_cutsceneStun && knockbackDirection != default && _rb != null)
            {
                _externalKnockbackTimer = Mathf.Max(_externalKnockbackTimer, 0.22f);
                _rb.linearVelocity = knockbackDirection;
            }

            Combat.Common.CombatHitSparks.SpawnWhiteSparks((Vector2)transform.position + new Vector2(0f, 0.6f), knockbackDirection, 10);
            SpawnBlackSubstanceFromHit((Vector2)transform.position, dmg, knockbackDirection);

            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(FlashRoutine(normalColor, flashColor, 0.12f));

            if (Combat.Audio.SoundManager.Instance != null && currentHealth > 0f)
            {
                Combat.Audio.SoundManager.Instance.PlayEnemyHit();
            }

            Debug.Log($"[ENEMY HIT] Получен урон: {dmg:F1} HP | HP: {currentHealth:F0}/{maxHealth:F0}");

            Magic.SoulLinkTether.PropagateDirectDamage(this, damage, knockbackDirection);

            if (canDie && currentHealth <= 0f)
            {
                Die(knockbackDirection, false);
            }
        }

        private void SpawnBlackSubstanceFromHit(Vector2 hitPos, float damage, Vector2 knockbackDirection)
        {
            float dirX;
            if (Mathf.Abs(knockbackDirection.x) > 0.05f)
            {
                dirX = Mathf.Sign(knockbackDirection.x);
            }
            else if (_playerTransform != null && Mathf.Abs(transform.position.x - _playerTransform.position.x) > 0.05f)
            {
                dirX = Mathf.Sign(transform.position.x - _playerTransform.position.x);
            }
            else if (Mathf.Abs(transform.position.x - hitPos.x) > 0.02f)
            {
                dirX = Mathf.Sign(transform.position.x - hitPos.x);
            }
            else
            {
                dirX = -Mathf.Sign(FacingDirection == 0f ? 1f : FacingDirection);
            }

            Vector2 center = _col != null
                ? new Vector2(_col.bounds.center.x + dirX * 0.08f, _col.bounds.center.y)
                : new Vector2(transform.position.x + dirX * 0.08f, transform.position.y);

            Combat.Common.EnemyBlackSubstanceVfx2D.SpawnFromEnemyHit(center, damage, dirX);
        }

        public Vector2 CalculateEffectiveKnockback(Vector2 baseKnockback)
        {
            float ratio = Mathf.Clamp01(currentStamina / maxStamina);
            // При ratio = 1 (100% стамины) -> mult = knockbackMultAtFullStamina (по умолчанию 0.2)
            // При ratio = 0 (0% стамины) -> mult = knockbackMultAtZeroStamina (по умолчанию 1.0)
            float mult = Mathf.Lerp(knockbackMultAtZeroStamina, knockbackMultAtFullStamina, ratio);
            return baseKnockback * mult;
        }

        public float CalculateEffectiveStunDuration(float baseDuration)
        {
            float ratio = Mathf.Clamp01(currentStamina / maxStamina);
            float mult = Mathf.Lerp(stunDurationMultAtZeroStamina, 1.0f, ratio);
            return baseDuration * mult;
        }

        public void DrainStamina(float amount)
        {
            currentStamina = Mathf.Max(0f, currentStamina - amount);
        }

        private void TakeNormalHit(AttackConfig attack, Vector2 knockbackDirection)
        {
            // В стане длительность оглушения фиксирована и не накапливается от новых ударов

            float baseDmg = attack != null ? attack.damage : 20f;
            float dmg = baseDmg * _vulnerabilityMultiplier;

            if (!canDie)
            {
                currentHealth = Mathf.Max(1f, currentHealth - dmg);
            }
            else
            {
                currentHealth = Mathf.Max(0f, currentHealth - dmg);
            }

            if (_cutsceneStun) return;

            float awayDir;
            if (_playerTransform != null && Mathf.Abs(transform.position.x - _playerTransform.position.x) > 0.05f)
            {
                awayDir = Mathf.Sign(transform.position.x - _playerTransform.position.x);
            }
            else if (Mathf.Abs(knockbackDirection.x) > 0.01f)
            {
                awayDir = Mathf.Sign(knockbackDirection.x);
            }
            else
            {
                awayDir = -FacingDirection;
            }

            if (_playerTransform != null)
            {
                SetFacing(Mathf.Sign(_playerTransform.position.x - transform.position.x));
            }

            if (_rb == null) _rb = GetComponent<Rigidbody2D>();

            bool isStale = attack != null && attack.isStale;
            bool isLauncher = attack != null && attack.isLauncher;

            if (isStale)
            {
                _staminaBoostTimer = 3.5f;
                Combat.Common.CombatFloatingText.ShowAdaptation(transform.position);
            }

            // Списание стамины от удара (при Stale Move на 60% меньше урона по стойкости)
            float staggerDamage = (attack?.staggerDamage ?? baseDmg) * _vulnerabilityMultiplier;
            float staminaDrain = staggerDamage * staminaDrainMultiplier * (isStale ? 0.4f : 1f);
            DrainStamina(staminaDrain);

            // Визуальная и звуковая вспышка получения урона
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(FlashRoutine(normalColor, flashColor, 0.12f));

            if (Combat.Audio.SoundManager.Instance != null && currentHealth > 0f)
            {
                Combat.Audio.SoundManager.Instance.PlayEnemyHit();
            }

            Debug.Log($"[ENEMY HIT] Получен удар: {dmg:F1} HP | Stale: {isStale} | HP: {currentHealth:F0}/{maxHealth:F0} | Стамина: {currentStamina:F0}/{maxStamina:F0}");

            // Проверка гибели от удара
            if (canDie && currentHealth <= 0f)
            {
                Die(new Vector2(awayDir, 0f), false);
                return;
            }

            // ТОЛЬКО ЕСЛИ СТАМИНА ОПУСТИЛАСЬ ДО 0 — ТОГДА НАСТУПАЕТ СТАН (Stamina Break)!
            if (currentStamina <= 0f && CurrentState != EnemyState.Stunned && CurrentState != EnemyState.Dead)
            {
                TriggerStaminaBreak();
                return;
            }

            // ЕСЛИ ВРАГ УЖЕ ОГЛУШЕН (Stunned) — применяем лаунчер, джаггл и отталкивание
            if (CurrentState == EnemyState.Stunned)
            {
                if (_airJuggle != null && (_airJuggle.IsFrozen || _airJuggle.IsAirborne))
                {
                    _airJuggle.OnAirHit(attack, false);
                    _hitstunTimer = 0.65f;
                }
                else if (isLauncher)
                {
                    Vector2 launchVel = new Vector2(awayDir * 2.8f, 13.5f);
                    if (_airJuggle != null) _airJuggle.Launch(launchVel);
                    else if (_rb != null) _rb.linearVelocity = launchVel;

                    _hitstunTimer = 0.8f;
                }
                else if (attack != null && _rb != null)
                {
                    Vector2 rawKb = new Vector2(awayDir * attack.knockbackForce.x, attack.knockbackForce.y);
                    Vector2 effectiveKb = CalculateEffectiveKnockback(rawKb);
                    _rb.linearVelocity = effectiveKb;
                    _hitstunTimer = 0.25f;
                }
                return;
            }

            // ЕСЛИ У ВРАГА ЕСТЬ СТАМИНА (> 0):
            // МИНИ-СТАНОВ НЕТ! Враг НЕ прерывает свои замахи/атаки, НЕ замирает в хитстане.
            // Если стоял в Idle или патрулировал — переходит в преследование игрока.
            if ((CurrentState == EnemyState.Idle || CurrentState == EnemyState.Patrolling)
                && !Tutorial.TutorialTriggerZone.BlocksEnemyDetection(gameObject.scene))
            {
                CurrentState = EnemyState.Chasing;
            }
        }

        public void TriggerStaminaBreak()
        {
            if (CurrentState == EnemyState.Dead || _cutsceneStun) return;


            _hasActiveAttackHitbox = false;
            if (slashVfx != null) slashVfx.StopSlash();
            if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
            OnAttackInterrupted();
            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.HideHitbox();
                telegraphVisualizer.ShowNoStaminaPopup(transform.position);
            }

            // Сохраняем физический импульс удара (включая подбрасывание вверх от верхней атаки).
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            CurrentState = EnemyState.Stunned;
            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayEnemyStun();
            }
            Debug.Log($"<color=orange><b>[НЕТ СТАМИНЫ!]</b></color> Враг истощен и оглушен на {staminaBreakStunDuration:F1}с!");
            _stateRoutine = StartCoroutine(StunRoutine(staminaBreakStunDuration, replenishStaminaAfter: true));
            Magic.SoulLinkTether.PropagateStun(this, staminaBreakStunDuration);
        }

        /// <summary>
        /// Возвращает true, если враг находится в опасной фазе замаха или активного удара (для засчитывания уклонения игрока).
        /// </summary>
        public bool IsAttackDangerActiveForDodge()
        {
            if (CurrentState == EnemyState.Dead || CurrentState == EnemyState.Stunned) return false;
            if (!_hasActiveAttackHitbox) return false;
            if (CurrentState == EnemyState.ActiveStrike) return true;
            return CurrentState == EnemyState.TelegraphWindup && _telegraphProgress >= 0.42f;
        }

        /// <summary>
        /// Возвращает мировой центр и размер активного (парируемого) хитбокса атаки врага.
        /// Работает в активной красной фазе удара (ActiveStrike) и при allowParryDuringTelegraph во время замаха.
        /// </summary>
        public bool TryGetParryableAttackHitbox(out Vector2 center, out Vector2 size)
        {
            center = Vector2.zero;
            size = Vector2.zero;

            if (!_hasActiveAttackHitbox || CurrentState == EnemyState.Dead || CurrentState == EnemyState.Stunned)
            {
                return false;
            }

            bool isActivePhase = (CurrentState == EnemyState.ActiveStrike);
            bool isTelegraphPhase = (allowParryDuringTelegraph && CurrentState == EnemyState.TelegraphWindup && _telegraphProgress >= telegraphParryStartFraction);

            if (!isActivePhase && !isTelegraphPhase)
            {
                return false;
            }

            center = GetHitboxCenter(_currentAttackHitboxOffset);
            size = _currentAttackHitboxSize;
            return true;
        }

        /// <summary>
        /// Мгновенно оглушает врага при попадании игрока в зону его атаки (без UI-всплывашек).
        /// </summary>
        public void ParryStun()
        {
            Stun(parryStunDuration, showPopup: false);
        }

        /// <summary>
        /// Отменяет текущую атаку врага, гасит визуализаторы замаха и переводит в Idle.
        /// </summary>
        public void CancelAttack()
        {
            _hasActiveAttackHitbox = false;
            if (slashVfx != null) slashVfx.StopSlash();
            if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            OnAttackInterrupted();
            if (telegraphVisualizer != null) telegraphVisualizer.HideHitbox();
            if (animationController != null) animationController.CancelAttack();

            if (CurrentState == EnemyState.TelegraphWindup || CurrentState == EnemyState.ActiveStrike || CurrentState == EnemyState.Recovery)
            {
                CurrentState = EnemyState.Idle;
            }
        }

        /// <summary>
        /// Принудительно оглушает врага (вызывается при успешном парировании игрока).
        /// Срывает любые замахи и действия, останавливает врага и открывает его для комбо.
        /// </summary>
        public void Stun(float duration, bool showPopup = true)
        {
            if (CurrentState == EnemyState.Dead || _cutsceneStun) return;
            float effectiveStun = CalculateEffectiveStunDuration(duration);
            ApplyStun(effectiveStun, showPopup);
            Magic.SoulLinkTether.PropagateStun(this, effectiveStun);
        }

        internal void ReceiveLinkedStun(float duration)
        {
            if (IsDead || _cutsceneStun || (IsStunned && _stunRemaining >= duration)) return;
            ApplyStun(duration, showPopup: true);
        }

        private void ApplyStun(float effectiveStun, bool showPopup)
        {
            BeginStun();
            _stateRoutine = StartCoroutine(StunRoutine(effectiveStun, replenishStaminaAfter: false));

            if (showPopup && telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.3f, $"[ОГЛУШЕН! {effectiveStun:F1}с]", new Color(1f, 0.85f, 0.2f));
            }
            Debug.Log($"<color=gold><b>[PARRY STUN!]</b></color> Враг парирован и оглушен на {effectiveStun:F1}с!");
        }

        public void ApplyCutsceneLightningStun()
        {
            if (IsDead || _cutsceneStun) return;
            _cutsceneStun = true;
            canDie = false;
            BeginStun();
            _airJuggle?.EndJuggle();
            _externalKnockbackTimer = 0f;
            if (_rb && _rb.bodyType != RigidbodyType2D.Static) _rb.linearVelocity = Vector2.zero;
            _stateRoutine = StartCoroutine(StunRoutine(float.PositiveInfinity, playImpact: true));
        }

        public bool TryFinishCutsceneStun(Vector2 direction)
        {
            if (!_cutsceneStun || IsDead) return false;
            Die(direction);
            return IsDead;
        }

        private void BeginStun()
        {
            _hasActiveAttackHitbox = false;
            if (slashVfx != null) slashVfx.StopSlash();
            if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            OnAttackInterrupted();
            if (telegraphVisualizer != null) telegraphVisualizer.HideHitbox();
            if (animationController != null) animationController.CancelAttack();

            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;

            CurrentState = EnemyState.Stunned;
            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayEnemyStun();
            }
        }

        // ==========================================
        // STATUS EFFECT API
        // ==========================================

        public void ApplyVulnerabilityMark(float duration, float bonusMultiplier = 1.35f)
        {
            if (CurrentState == EnemyState.Dead) return;

            _vulnerabilityMultiplier = bonusMultiplier;
            _vulnerabilityTimer = duration;

            if (_sr != null && CurrentState != EnemyState.Stunned)
            {
                _sr.color = new Color(0.9f, 0.35f, 1f, 1f); // Фиолетово-рунический оттенок уязвимости
            }

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.3f, "[УЯЗВИМОСТЬ +35%]", new Color(0.85f, 0.4f, 1f));
            }
            Debug.Log($"<color=#D866FF>[VULNERABILITY MARK]</color> На врага наложена метка уязвимости на {duration:F1}с (+35% урона)!");
        }

        public bool IsRooted => _isRooted;

        public void ApplyRoot(float duration)
        {
            if (CurrentState == EnemyState.Dead) return;

            _isRooted = true;
            _rootTimer = Mathf.Max(_rootTimer, duration);
            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.0f, $"[ОБЕЗДВИЖЕН {duration:F1}с]", new Color(0f, 0.9f, 1f));
            }
            Debug.Log($"<color=#00E5FF>[ROOT EFFECT]</color> Враг обездвижен на {duration:F1}с!");
        }

        public void ApplyGravitySuspension(float duration, Vector2 anchorPos)
        {
            if (CurrentState == EnemyState.Dead) return;

            _isGravitySuspended = true;
            _gravitySuspendTimer = duration;
            _gravityAnchorPos = anchorPos;

            if (_rb != null)
            {
                _originalGravityScale = _rb.gravityScale > 0.01f ? _rb.gravityScale : 1.0f;
                _rb.gravityScale = 0f;
                _rb.linearVelocity = Vector2.zero;
            }

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.2f, $"[ГРАВИТАЦИОННЫЙ ЗАХВАТ {duration:F1}с]", new Color(0.65f, 0.35f, 1f));
            }
            Debug.Log($"<color=#9955FF>[GRAVITY ANCHOR]</color> Враг захвачен гравитационной аномалией на {duration:F1}с!");
        }
        public void Disorient(float duration) => DisorientFromSmoke(duration);

        public void DisorientFromSmoke(float duration)
        {
            if (CurrentState == EnemyState.Dead) return;

            _disorientTimer = duration;

            if (CurrentState == EnemyState.TelegraphWindup || CurrentState == EnemyState.ActiveStrike)
            {
                if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
                OnAttackInterrupted();
                if (telegraphVisualizer != null) telegraphVisualizer.HideHitbox();
                if (animationController != null) animationController.CancelAttack();
                CurrentState = EnemyState.Idle;
            }

            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.1f, "[ОСЛЕПЛЕН / ПОТЕРЯ ЦЕЛИ]", new Color(0.8f, 0.85f, 0.9f));
            }
            Debug.Log($"<color=#CCCCCC>[SMOKE BLIND]</color> Враг ослеплен дымовой завесой на {duration:F1}с, атака сорвана!");
        }

        public void PullTowards(Vector2 targetPos, float pullSpeed)
        {
            if (CurrentState == EnemyState.Dead) return;

            Vector2 dir = (targetPos - (Vector2)transform.position).normalized;
            if (_rb != null)
            {
                _rb.linearVelocity = new Vector2(dir.x * pullSpeed, 4.0f);
                _hitstunTimer = 0.35f;
            }

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.SpawnCustomPopup(transform.position + Vector3.up * 1.1f, "[ПРИТЯГИВАНИЕ!]", new Color(0.9f, 0.2f, 0.9f));
            }
            Debug.Log($"<color=#E033FF>[HARPOON PULL]</color> Враг притянут к игроку!");
        }

        /// <summary>
        /// Применяет процедурное масштабирование сложности и баффов за уровень (от кругов кристалла).
        /// Увеличивает максимальное здоровье, выносливость, урон, скорость перемещения и ускоряет фазу замаха (телеграфа).
        /// </summary>
        public void ApplyDifficultyScaling(float healthMultiplier, float staminaMultiplier, float telegraphSpeedMultiplier, float damageMultiplier = 1.0f, float moveSpeedMultiplier = 1.0f)
        {
            if (healthMultiplier > 0.01f)
            {
                maxHealth = Mathf.Round(maxHealth * healthMultiplier);
                currentHealth = maxHealth;
            }

            if (staminaMultiplier > 0.01f)
            {
                maxStamina = Mathf.Round(maxStamina * staminaMultiplier);
                currentStamina = maxStamina;
            }

            if (telegraphSpeedMultiplier > 0.01f)
            {
                // Замах ускоряется (длительность делится на множитель скорости, но не меньше 0.35с)
                telegraphDuration = Mathf.Max(0.35f, telegraphDuration / telegraphSpeedMultiplier);
                attackAnimationSpeed = Mathf.Max(0.01f, attackAnimationSpeed * telegraphSpeedMultiplier);
            }

            if (damageMultiplier > 0.01f)
            {
                attackDamage = Mathf.Round(attackDamage * damageMultiplier);
            }

            if (moveSpeedMultiplier > 0.01f)
            {
                moveSpeed = moveSpeed * moveSpeedMultiplier;
            }
        }

        public void ApplyDifficultyScaling(float staminaMultiplier, float telegraphSpeedMultiplier)
        {
            ApplyDifficultyScaling(1.0f, staminaMultiplier, telegraphSpeedMultiplier, 1.0f, 1.0f);
        }

        private void UpdateTrapperLogic()
        {
            if (_playerTransform == null || IsDead) return;

            _placedTraps.RemoveAll(t => t == null || t.IsDestroyed);

            if (_trapperPlaceTimer > 0f)
            {
                _trapperPlaceTimer -= Time.deltaTime;
                return;
            }

            if (IsGrounded && _placedTraps.Count < 2)
            {
                float distToPlayer = Vector2.Distance(transform.position, _playerTransform.position);
                if (distToPlayer >= 1.6f && distToPlayer <= 9.5f)
                {
                    PlaceTrap();
                    _trapperPlaceTimer = UnityEngine.Random.Range(7.5f, 10.0f);
                }
            }
        }

        private void PlaceTrap()
        {
            float offsetDir = FacingDirection;
            if (_playerTransform != null)
            {
                offsetDir = Mathf.Sign(_playerTransform.position.x - transform.position.x);
            }
            Vector3 trapPos = transform.position + new Vector3(offsetDir * 0.95f, -0.4f, 0f);

            var trap = Combat.ProceduralGeneration.CombatTrap2D.SpawnTrap(trapPos, this);
            if (trap != null)
            {
                _placedTraps.Add(trap);
            }

            FlashColor(new Color(0.85f, 0.45f, 1.0f, 1f), 0.35f);

            var sil = GetComponent<Combat.ProceduralGeneration.EnemyVisualSilhouette>();
            if (sil != null) sil.TriggerHealPulseAnimation();

            Combat.Common.CombatFloatingText.Spawn(
                transform.position + Vector3.up * 1.75f,
                "🕸️ КАПКАН!",
                new Color(0.9f, 0.45f, 1.0f, 1f),
                1.0f, 0.85f, 0.082f, 40, 85
            );

            Debug.Log($"<color=#B85CFF><b>[Trapper]</b></color> Траппер {name} установил капкан на платформе!");
        }

        /// <summary>
        /// Применение процедурного профиля личности (4 вектора: Мир, Игрок, Свои, Я).
        /// Назначает боевой класс, модификаторы характеристик и поведение.
        /// </summary>
        public void ApplyPersonalityProfile(Combat.ProceduralGeneration.EnemyPersonalityProfile profile)
        {
            if (profile == null) return;
            personalityProfile = profile;

            if (profile.healthMultiplier > 0.01f)
            {
                maxHealth = Mathf.Round(maxHealth * profile.healthMultiplier);
                currentHealth = maxHealth;
            }

            moveSpeed *= profile.speedMultiplier;
            attackDamage = Mathf.Round(attackDamage * profile.damageMultiplier);
            telegraphDuration *= profile.attackIntervalMultiplier;
            recoveryDuration *= profile.attackIntervalMultiplier;
            if (profile.attackIntervalMultiplier > 0.01f)
            {
                attackAnimationSpeed = Mathf.Max(0.01f, attackAnimationSpeed / profile.attackIntervalMultiplier);
            }

            if (profile.scaleMultiplier > 0.1f)
            {
                transform.localScale = new Vector3(profile.scaleMultiplier, profile.scaleMultiplier, 1f);
            }

        }

        public void Die(Vector2 knockbackDirection, bool wasCounter = false)
        {
            FinishDeath(knockbackDirection, wasCounter, false);
        }

        public void DieFromRobertLightning()
        {
            FinishDeath(Vector2.zero, false, true);
        }

        private void FinishDeath(Vector2 knockbackDirection, bool wasCounter, bool lightningDeath)
        {
            if (CurrentState == EnemyState.Dead) return;

            bool willRespawn = !lightningDeath && respawnOnDeath && !Cutscene.CutsceneTrigger2D.IsEnemyWaiting(this);
            CurrentState = EnemyState.Dead;
            RefreshAIPause();
            _hasActiveAttackHitbox = false;
            if (slashVfx != null) slashVfx.StopSlash();

            if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            OnAttackInterrupted();

            if (animationController != null) animationController.PlayDeath();
            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayEnemyDeath();
            }

            if (telegraphVisualizer != null)
            {
                telegraphVisualizer.HideHitbox();
                telegraphVisualizer.ShowDefeatPopup(transform.position);
            }


            Vector2 impactCenter = _col && _col.enabled ? (Vector2)_col.bounds.center : (Vector2)transform.position + Vector2.up * 0.35f;
            if (_col != null) _col.enabled = false;
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;

            if (explodeOnDeath || lightningDeath)
            {
                if (_rb != null)
                {
                    _rb.linearVelocity = Vector2.zero;
                }
                SetBodyVisualsVisible(false);

                Combat.Common.EnemyBlackSubstanceVfx2D.SpawnDeathExplosion(impactCenter, deathExplosionDroplets);
            }
            else
            {
                // Физический отброс и падение
                if (_rb != null)
                {
                    float kbX = knockbackDirection.x != 0f ? knockbackDirection.x : -FacingDirection;
                    _rb.linearVelocity = new Vector2(kbX * 4f, 2.5f);
                }

                transform.rotation = Quaternion.Euler(0f, 0f, -90f * FacingDirection);

                if (_sr != null) _sr.color = defeatColor;
            }

            SpawnArcheCurrencyDrops();

            Debug.Log($"<color=red><b>[ENEMY DEFEATED]</b></color> Враг повержен! {(wasCounter ? "(Контратакой!) " : "")}Возрождение через {respawnDelay:F1}с");

            OnAnyEnemyDied?.Invoke(this);

            if (willRespawn)
            {
                if (_respawnRoutine != null) StopCoroutine(_respawnRoutine);
                _respawnRoutine = StartCoroutine(RespawnRoutine(respawnDelay));
            }
        }

        private void SpawnArcheCurrencyDrops()
        {
            if (transform.position.y < voidKillY) return;

            GameObject dropPrefab = ResolveArcheDropPrefab();
            if (dropPrefab == null) return;

            ArcheParticlePickup.SpawnBurst(
                dropPrefab,
                transform.position + Vector3.up * 0.55f,
                ArcheDropCount,
                archeHorizontalSpeedRange.x,
                archeHorizontalSpeedRange.y,
                archeVerticalSpeedRange.x,
                archeVerticalSpeedRange.y,
                focusRewardPerParticle: 5f
            );
        }

        public void Respawn()
        {
            if (CurrentState != EnemyState.Dead) return;

            transform.position = _spawnPosition;
            transform.rotation = _spawnRotation;

            if (_rb != null) _rb.linearVelocity = Vector2.zero;

            currentHealth = maxHealth;
            currentStamina = maxStamina;

            if (_sr != null) _sr.color = normalColor;
            SetBodyVisualsVisible(true);
            if (_col != null) _col.enabled = true;

            if (_navAgent != null)
            {
                _navAgent.updatePosition = false;
                _navAgent.updateRotation = false;
                _navAgent.updateUpAxis = false;
                if (UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit hit, 2.0f, UnityEngine.AI.NavMesh.AllAreas))
                {
                    _navAgent.Warp(hit.position);
                }
                _navAgent.isStopped = false;
            }

            SetFacing(-1f);
            CurrentState = EnemyState.Idle;
            if (animationController != null) animationController.PlayIdle();

            Debug.Log("<color=green><b>[ENEMY RESPAWNED]</b></color> Враг возродился на исходной позиции со 100% HP и стамины!");
        }

        public void RestoreState(Vector2 position, float health, float stamina, float facing, bool isDeadState)
        {
            bool restoreCutsceneStun = _cutsceneStun && !isDeadState;
            _cutsceneStun = false;
            if (_stateRoutine != null) { StopCoroutine(_stateRoutine); _stateRoutine = null; }
            if (_flashRoutine != null) { StopCoroutine(_flashRoutine); _flashRoutine = null; }
            OnAttackInterrupted();
            if (_respawnRoutine != null) { StopCoroutine(_respawnRoutine); _respawnRoutine = null; }
            if (_hitstopRoutine != null) { StopCoroutine(_hitstopRoutine); _hitstopRoutine = null; }

            _isRooted = false;
            _rootTimer = 0f;
            _vulnerabilityMultiplier = 1.0f;
            _vulnerabilityTimer = 0f;
            _isGravitySuspended = false;
            _gravitySuspendTimer = 0f;
            _disorientTimer = 0f;

            transform.position = new Vector3(position.x, position.y, transform.position.z);
            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
                _rb.gravityScale = _originalGravityScale;
            }

            if (isDeadState)
            {
                currentHealth = 0f;
                currentStamina = 0f;
                Die(Vector2.zero, false);
            }
            else
            {
                CurrentState = EnemyState.Idle;
                transform.rotation = _spawnRotation;

                if (_col != null) _col.enabled = true;
                if (_sr != null)
                {
                    _sr.color = normalColor;
                }
                SetBodyVisualsVisible(true);

                currentHealth = Mathf.Clamp(health, 1f, maxHealth);
                currentStamina = Mathf.Clamp(stamina, 0f, maxStamina);


                if (telegraphVisualizer != null)
                {
                    telegraphVisualizer.HideHitbox();
                }

                if (animationController != null) animationController.PlayIdle();

                SetFacing(facing != 0f ? Mathf.Sign(facing) : -1f);
                if (restoreCutsceneStun) ApplyCutsceneLightningStun();
            }
        }

        private void SetBodyVisualsVisible(bool visible)
        {
            if (_sr != null) _sr.enabled = visible;
            if (faceTransform == null) faceTransform = transform.Find("Face");
            if (faceTransform != null)
            {
                var faceSr = faceTransform.GetComponent<SpriteRenderer>();
                if (faceSr != null) faceSr.enabled = visible;
            }
        }

        private IEnumerator RespawnRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);
            Respawn();
            _respawnRoutine = null;
        }

        private IEnumerator StunRoutine(float duration, bool replenishStaminaAfter = false, bool playImpact = false)
        {
            if (playImpact && animationController)
            {
                animationController.PlayHit();
                yield return new WaitForSeconds(0.25f);
            }
            if (animationController != null) animationController.PlayStun();
            if (_sr != null) _sr.color = stunColor;

            _stunRemaining = duration;
            while (_stunRemaining > 0f)
            {
                if (IsAIStopped)
                {
                    yield return null;
                    continue;
                }
                _stunRemaining -= Time.deltaTime;
                // Мерцание оглушения
                if (_sr != null)
                {
                    float flash = Mathf.PingPong(Time.time * 8f, 1f);
                    _sr.color = Color.Lerp(stunColor, Color.white, flash);
                }
                yield return null;
            }

            if (_sr != null) _sr.color = normalColor;

            // По окончанию состояния оглушения сразу полностью восстанавливаем всю выносливость врага
            if (_airJuggle != null)
            {
                _airJuggle.EndJuggle();
            }

            {
                currentStamina = maxStamina;
                Debug.Log("<color=yellow>[STAMINA RESTORED]</color> Стамина врага полностью восстановилась после стана!");
            }

            if (_disorientTimer > 0f || Tutorial.TutorialTriggerZone.BlocksEnemyDetection(gameObject.scene))
            {
                CurrentState = EnemyState.Idle;
            }
            else
            {
                CurrentState = EnemyState.Chasing;
            }
            _stateRoutine = null;
        }


        private IEnumerator FlashRoutine(Color defaultCol, Color flashCol, float duration)
        {
            var renderers = GetComponentsInChildren<SpriteRenderer>();
            if (renderers == null || renderers.Length == 0) yield break;

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].color = flashCol;
            }

            yield return new WaitForSeconds(duration);

            if (CurrentState != EnemyState.Stunned && CurrentState != EnemyState.Dead)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null) renderers[i].color = defaultCol;
                }
            }
            else if (CurrentState == EnemyState.Stunned)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null) renderers[i].color = stunColor;
                }
            }
            _flashRoutine = null;
        }

        private void OnDrawGizmos()
        {
            if (!showPathGizmos) return;

            // Отрисовка активного маршрута навигации прямо в окне Scene!
            if (_currentNavPath != null && _currentNavPath.Count > 0)
            {
                Vector2 prevPos = transform.position;

                for (int i = Mathf.Clamp(_currentPathIndex - 1, 0, _currentNavPath.Count - 1); i < _currentNavPath.Count; i++)
                {
                    var step = _currentNavPath[i];

                    if (step.Action == NavActionType.Jump)
                    {
                        // Траектория прыжка (параболическая дуга)
                        Gizmos.color = new Color(1.0f, 0.72f, 0.1f, 0.95f);
                        PlatformNavGraph2D.DrawJumpArcGizmo(step.Position, step.LandingTarget, step.JumpForce, step.ForwardSpeed, step.FlightDuration);
                        Gizmos.DrawSphere(step.Position, 0.14f);
                        Gizmos.DrawSphere(step.LandingTarget, 0.18f);
                        prevPos = step.LandingTarget;
                    }
                    else if (step.Action == NavActionType.Drop)
                    {
                        // Траектория спуска
                        Gizmos.color = new Color(0.2f, 0.8f, 1.0f, 0.85f);
                        Gizmos.DrawLine(prevPos, step.Position);
                        Gizmos.DrawLine(step.Position, step.LandingTarget);
                        Gizmos.DrawSphere(step.LandingTarget, 0.15f);
                        prevPos = step.LandingTarget;
                    }
                    else
                    {
                        // Обычный бег по платформе
                        Gizmos.color = pathGizmoColor;
                        Gizmos.DrawLine(prevPos, step.Position);
                        Gizmos.DrawSphere(step.Position, 0.13f);
                        prevPos = step.Position;
                    }
                }

                // Маркер целевой точки
                Gizmos.color = new Color(1.0f, 0.2f, 0.2f, 0.85f);
                if (_playerTransform != null)
                {
                    Gizmos.DrawWireSphere(_lastPathGoal, 0.35f);
                }
            }

#if UNITY_EDITOR
            if (showPathGizmos && CurrentState == EnemyState.Chasing && _currentNavPath != null && _currentNavPath.Count > 0 && _currentPathIndex < _currentNavPath.Count)
            {
                var currStep = _currentNavPath[_currentPathIndex];
                string label = $"[NAV] {currStep.Action} ({_currentPathIndex + 1}/{_currentNavPath.Count})\n{currStep.Description}";
                GUIStyle style = new GUIStyle();
                style.normal.textColor = pathGizmoColor;
                style.fontStyle = FontStyle.Bold;
                style.fontSize = 11;
                style.alignment = TextAnchor.MiddleCenter;
                UnityEditor.Handles.Label(transform.position + new Vector3(0f, 1.35f, 0f), label, style);
            }
#endif
        }

        private static void DrawSwordHitZone(Bounds bounds, float from, float to, CombatZone zone)
        {
            Vector3 center = bounds.center;
            center.y = Mathf.Lerp(bounds.min.y, bounds.max.y, (from + to) * 0.5f);
            Gizmos.color = zone.GetZoneColor(0.85f);
            Gizmos.DrawWireCube(center, new Vector3(bounds.size.x, bounds.size.y * (to - from), 0f));
        }

        private void OnDrawGizmosSelected()
        {
            if (TryGetComponent(out Collider2D bodyCollider) && bodyCollider.enabled)
            {
                Bounds bounds = bodyCollider.bounds;
                DrawSwordHitZone(bounds, 0f, LegZoneEnd, CombatZone.Low);
                DrawSwordHitZone(bounds, LegZoneEnd, HeadZoneStart, CombatZone.Mid);
                DrawSwordHitZone(bounds, HeadZoneStart, 1f, CombatZone.High);
            }

            // Предпросмотр пути в окне Scene даже в режиме редактирования (Edit Mode)
            if (!Application.isPlaying && showPathGizmos && PlatformNavGraph2D.Instance != null)
            {
                var target = _playerTransform != null ? _playerTransform : (GameObject.FindWithTag("Player")?.transform);
                if (target != null)
                {
                    var previewPath = new List<NavPathStep>();
                    if (PlatformNavGraph2D.Instance.FindPath(transform.position, target.position, previewPath))
                    {
                        Vector2 prevPos = transform.position;
                        for (int i = 0; i < previewPath.Count; i++)
                        {
                            var step = previewPath[i];
                            if (step.Action == NavActionType.Jump)
                            {
                                Gizmos.color = new Color(1.0f, 0.72f, 0.1f, 0.95f);
                                PlatformNavGraph2D.DrawJumpArcGizmo(step.Position, step.LandingTarget, step.JumpForce, step.ForwardSpeed, step.FlightDuration);
                                Gizmos.DrawSphere(step.Position, 0.14f);
                                Gizmos.DrawSphere(step.LandingTarget, 0.18f);
                                prevPos = step.LandingTarget;
                            }
                            else if (step.Action == NavActionType.Drop)
                            {
                                Gizmos.color = new Color(0.2f, 0.8f, 1.0f, 0.85f);
                                Gizmos.DrawLine(prevPos, step.Position);
                                Gizmos.DrawLine(step.Position, step.LandingTarget);
                                Gizmos.DrawSphere(step.LandingTarget, 0.15f);
                                prevPos = step.LandingTarget;
                            }
                            else
                            {
                                Gizmos.color = pathGizmoColor;
                                Gizmos.DrawLine(prevPos, step.Position);
                                Gizmos.DrawSphere(step.Position, 0.13f);
                                prevPos = step.Position;
                            }
                        }

#if UNITY_EDITOR
                        string label = $"[NAV PREVIEW] {previewPath.Count} steps to Player";
                        GUIStyle style = new GUIStyle();
                        style.normal.textColor = pathGizmoColor;
                        style.fontStyle = FontStyle.Bold;
                        style.fontSize = 11;
                        style.alignment = TextAnchor.MiddleCenter;
                        UnityEditor.Handles.Label(transform.position + new Vector3(0f, 1.35f, 0f), label, style);
#endif
                    }
                }
            }

            // Зеленый круг зоны обнаружения
            Gizmos.color = new Color(0.2f, 0.9f, 0.3f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, detectionRange);

            // Красный круг дистанции атаки
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, attackRange);

            // Хитбокс прямого удара
            Gizmos.color = new Color(1f, 0.7f, 0.1f, 0.8f);
            Gizmos.DrawWireCube(GetHitboxCenter(), hitboxSize);
        }
    }
}
