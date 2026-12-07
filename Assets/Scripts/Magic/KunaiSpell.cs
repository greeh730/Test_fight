// Assets/Scripts/Magic/KunaiSpell.cs
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Navigation;
using Combat.Player;
using Fencing;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Magic
{
    /// <summary>
    /// Заклинание категории Мобильность: "Кунай" (комбинация R Q + ПКМ).
    /// 1-е применение: бросает кунай в сторону курсора; снаряд втыкается во врага или стену.
    /// 2-е применение (пока кунай воткнут): игрок устремляется к врагу или стене
    /// со скоростью ~90% от скорости бега и забирает кунай по прибытии.
    /// </summary>
    [DisallowMultipleComponent]
    public class KunaiSpell : BaseMagicSpell
    {
        [Header("--- Настройки броска куная ---")]
        [SerializeField] private float kunaiSpeed = 24f;
        [SerializeField] private float kunaiHitDamage = 12f;
        [SerializeField] private float maxFlightDistance = 28f;
        [SerializeField] private float stuckLifetime = 10f;
        [SerializeField] private LayerMask solidObstacleLayers = ~0;

        [Header("--- Стоимость рывка ---")]
        [Tooltip("Тратить ли дополнительную ячейку на 2-й этап (рывок к уже воткнутому кунаю)")]
        [SerializeField] private bool chargeCellOnRush = false;

        [Header("--- Настройки рывка к кунаю ---")]
        [Tooltip("Скорость бега к кунаю в долях от скорости бега игрока (0.9 = 90%)")]
        [Range(0.4f, 1.5f)]
        [SerializeField] private float rushSpeedMultiplier = 0.90f;

        [SerializeField] private float arrivalDistance = 1.35f;
        [SerializeField] private float maxRushDuration = 5.0f;
        [SerializeField] private float kunaiArrivalDamage = 18f;
        [Range(0.4f, 1.3f)]
        [SerializeField] private float wallClimbSpeedMultiplier = 0.88f;

        private struct IgnoredColliderPair
        {
            public Collider2D playerCol;
            public Collider2D enemyCol;
        }

        private static Sprite _cachedIcon;

        private KunaiProjectile _activeKunai;
        private PlayerController2D _playerController;
        private PlayerHealth2D _playerHealth;
        private FencingPlayer _fencingPlayer;
        private SpriteRenderer _sr;
        private Rigidbody2D _rb;
        private Collider2D _col;

        private bool _isRushing;
        private float _rushElapsed;
        private float _sparkleTimer;
        private float _afterimageTimer;
        private float _tetherSparkTimer;
        private float _slipPopupCooldown;
        private float _collisionRefreshTimer;
        private float _slipAudioCooldown;
        private float _parkourJumpCooldown;
        private float _climbSparkTimer;
        private bool _wasWallClimbing;
        private float _overhangEscapeDirX;
        private float _overhangEscapeTimer;
        private LineRenderer _guideLine;
        private MaterialPropertyBlock _guideMpb;

        private readonly List<IgnoredColliderPair> _ignoredEnemyPairs = new List<IgnoredColliderPair>();
        private readonly HashSet<GameObject> _slippedEnemies = new HashSet<GameObject>();

        // Навигация по платформам (PlatformNavGraph2D)
        private readonly List<NavPathStep> _navPath = new List<NavPathStep>();
        private int _navPathIndex;
        private float _navRepathTimer;
        private Vector2 _lastNavGoal;
        private bool _navJumpActive;
        private float _navJumpElapsed;
        private float _navJumpDuration;
        private Vector2 _navJumpTarget;
        private PlatformSegment _navJumpToSegment;
        private float _navJumpVx;

        private void Reset()
        {
            ApplyKunaiDefaults();
        }

        protected virtual void Awake()
        {
            ApplyKunaiDefaults();
            CachePlayerRefs();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            CachePlayerRefs();
        }

        protected override void OnDisable()
        {
            StopRush(arrived: false);
            base.OnDisable();
        }

        private void OnDestroy()
        {
            StopRush(arrived: false);
        }

        private void CachePlayerRefs()
        {
            if (_playerController == null) _playerController = GetComponent<PlayerController2D>();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
            if (_fencingPlayer == null) _fencingPlayer = GetComponent<FencingPlayer>();
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            if (_col == null) _col = GetComponent<Collider2D>();
        }

        private void ApplyKunaiDefaults()
        {
            spellName = "Кунай";
            category = MagicCategory.Mobility;
            comboSequence = new MagicRuneKey[] { MagicRuneKey.R, MagicRuneKey.Q };
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Mobility);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Mobility);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Mobility);
            EnsureKunaiIcon();
        }

        private void EnsureKunaiIcon()
        {
            if (spellIcon != null) return;
            if (_cachedIcon == null) _cachedIcon = CreateKunaiIconSprite();
            spellIcon = _cachedIcon;
        }

        public override int GetEffectiveCellCost()
        {
            if (_isRushing || (!chargeCellOnRush && _activeKunai != null && _activeKunai.IsValidForRush()))
            {
                return 0;
            }
            return base.GetEffectiveCellCost();
        }

        protected override void OnCastSuccess()
        {
            if (_isRushing)
            {
                StopRush(arrived: false);
                return;
            }

            if (_activeKunai != null && _activeKunai.IsValidForRush())
            {
                StartRushToKunai();
            }
            else
            {
                ThrowKunai();
            }
        }

        protected override void OnCastFailure(string reason)
        {
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.4f, "Сбой броска!", new Color(1f, 0.35f, 0.35f, 1f), 0.85f);
        }

        private void ThrowKunai()
        {
            CachePlayerRefs();

            if (_activeKunai != null)
            {
                Destroy(_activeKunai.gameObject);
                _activeKunai = null;
            }

            Vector3 origin = _col != null ? _col.bounds.center : transform.position + Vector3.up * 0.4f;
            origin.z = 0f;

            Vector2 dir = ComputeThrowDirection(origin);
            if (_playerController != null && Mathf.Abs(dir.x) > 0.05f)
            {
                _playerController.SetFacing(Mathf.Sign(dir.x));
            }

            var kunaiObj = new GameObject("KunaiProjectile");
            kunaiObj.transform.position = origin + (Vector3)(dir * 0.35f);
            _activeKunai = kunaiObj.AddComponent<KunaiProjectile>();
            _activeKunai.Initialize(transform, dir, kunaiSpeed, kunaiHitDamage, maxFlightDistance, stuckLifetime, solidObstacleLayers);

            MagicFeedbackVfx.PlayKunaiThrow();
            float throwAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            MagicFeedbackVfx.SpawnSlashStreak(origin + (Vector3)(dir * 0.45f), throwAngle, new Color(1f, 0.90f, 0.38f, 0.90f), 1.65f, 0.16f, 0.14f, 132);
            MagicFeedbackVfx.SpawnPulseRing(origin, new Color(1f, 0.88f, 0.35f, 0.85f), 0.2f, 1.25f, 0.18f, 130);
            if (_playerController != null)
            {
                _playerController.TriggerKunaiJuiceScale(1.14f, 0.88f);
            }
            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayPlayerAttack();
            }
        }

        private void StartRushToKunai()
        {
            CachePlayerRefs();
            if (_playerController == null || _activeKunai == null || !_activeKunai.IsValidForRush()) return;

            _isRushing = true;
            _rushElapsed = 0f;
            _sparkleTimer = 0f;
            _afterimageTimer = 0f;
            _tetherSparkTimer = 0f;
            _slipPopupCooldown = 0f;
            _collisionRefreshTimer = 0.25f;
            _slipAudioCooldown = 0f;
            _parkourJumpCooldown = 0f;
            _climbSparkTimer = 0f;
            _wasWallClimbing = false;
            _overhangEscapeDirX = 0f;
            _overhangEscapeTimer = 0f;
            _slippedEnemies.Clear();
            if (_fencingPlayer != null) _fencingPlayer.ClearKunaiBufferedAttacks();

            ResetNavState();
            ApplyEnemyCollisionIgnore();
            RefreshNavPath(GetPlayerFeetPosition(), _activeKunai.GetTargetWorldPosition());

            Vector3 origin = _col != null ? _col.bounds.center : transform.position;
            MagicFeedbackVfx.PlayKunaiRushStart();
            MagicFeedbackVfx.ShakeCamera(0.08f, 0.10f);
            MagicFeedbackVfx.SpawnScreenFlash(new Color(1f, 0.90f, 0.38f, 0.08f), 0.12f);
            MagicShinobiSealEffect.SpawnBladeCrossBurst(origin, new Color(1f, 0.88f, 0.32f, 1f), new Color(0.28f, 0.96f, 0.88f, 1f), 1.55f, 130);
            MagicFeedbackVfx.SpawnDynamicLightFlash(origin, new Color(0.95f, 0.88f, 0.38f, 1f), 4.4f, 1.6f, 0.22f);
            MagicFeedbackVfx.SpawnPulseRing(origin, new Color(1f, 0.88f, 0.32f, 0.95f), 0.25f, 2.0f, 0.22f, 130);
            MagicFeedbackVfx.SpawnPulseRing(origin, new Color(0.45f, 0.95f, 1f, 0.80f), 0.15f, 1.45f, 0.18f, 129);
            MagicFeedbackVfx.SpawnBurstParticles(origin, new Color(1f, 0.92f, 0.45f, 0.9f), 12, 1.8f, 4.8f, 0.30f, 0.12f, 131);
            if (_sr != null && _sr.sprite != null)
            {
                MagicFeedbackVfx.SpawnAfterimage(_sr.sprite, transform.position, transform.localScale, _sr.flipX, new Color(1f, 0.90f, 0.38f, 0.65f), 0.20f, 108);
            }
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, "РЫВОК!", new Color(1f, 0.88f, 0.32f, 1f), 0.7f, 0.6f, 0.07f, 36);

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlaySmoke(0.6f);
            }

            EnsureGuideLine();
        }

        private void FixedUpdate()
        {
            if (!_isRushing) return;

            CachePlayerRefs();
            if (_playerController == null ||
                _activeKunai == null ||
                !_activeKunai.IsValidForRush() ||
                (_playerHealth != null && _playerHealth.IsDead) ||
                _playerController.IsHitstunned ||
                _playerController.IsRooted ||
                _playerController.IsAttackLocked ||
                _playerController.IsDashing ||
                _playerController.IsBackstepping ||
                EtherealSpell.IsPlayerEthereal ||
                AnchorRecallSpell.IsPlayerRecalling ||
                (_rushElapsed > 0.05f && !_playerController.IsKunaiRushing))
            {
                StopRush(arrived: false);
                return;
            }

            float dt = Time.fixedDeltaTime;
            _rushElapsed += dt;
            if (_rushElapsed >= maxRushDuration)
            {
                StopRush(arrived: false);
                return;
            }

            if (_slipAudioCooldown > 0f) _slipAudioCooldown -= dt;
            if (_slipPopupCooldown > 0f) _slipPopupCooldown -= dt;
            if (_parkourJumpCooldown > 0f) _parkourJumpCooldown -= dt;
            if (_climbSparkTimer > 0f) _climbSparkTimer -= dt;
            if (_overhangEscapeTimer > 0f)
            {
                _overhangEscapeTimer -= dt;
                if (_overhangEscapeTimer <= 0f) _overhangEscapeDirX = 0f;
            }

            _collisionRefreshTimer -= dt;
            if (_collisionRefreshTimer <= 0f)
            {
                _collisionRefreshTimer = 0.25f;
                ApplyEnemyCollisionIgnore();
            }

            Bounds bounds = _col != null ? _col.bounds : new Bounds(transform.position, new Vector3(0.8f, 1.2f, 0f));
            Vector2 playerCenter = bounds.center;
            Vector2 playerFeet = new Vector2(bounds.center.x, bounds.min.y + 0.05f);
            Vector3 targetWorldPos = _activeKunai.GetTargetWorldPosition();
            Vector2 targetPos = new Vector2(targetWorldPos.x, targetWorldPos.y);
            Vector2 delta = targetPos - playerCenter;
            float dist = delta.magnitude;

            if (dist <= arrivalDistance)
            {
                bool wasEnemy = _activeKunai.IsStuckInEnemy;
                _activeKunai.ApplyArrivalStrikeAndRetrieve(transform, kunaiArrivalDamage, delta);
                _activeKunai = null;
                StopRush(arrived: true, arrivedAtEnemy: wasEnemy);
                return;
            }

            DetectAndFeedbackEnemySlip(playerCenter);

            float rushSpeed = _playerController.SprintSpeed * rushSpeedMultiplier;
            float gravity = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.5f, _playerController.BaseGravityScale);
            float jumpForce = Mathf.Max(8f, _playerController.JumpForce);
            float defaultDirX = Mathf.Abs(delta.x) > 0.05f ? Mathf.Sign(delta.x) : _playerController.CurrentFacing;

            // 1. Обновляем A* путь по платформам, если не находимся в середине прыжка по графу
            _navRepathTimer -= dt;
            if (!_navJumpActive && (_navRepathTimer <= 0f || Vector2.Distance(_lastNavGoal, targetPos) > 1.0f))
            {
                RefreshNavPath(playerFeet, targetPos);
            }

            // 2. Если активна дуга прыжка по графу платформ — ведём игрока по ней
            if (_navJumpActive)
            {
                if (_rushElapsed > 0.20f && _playerController.IsPressingJumpOrCancelInput(Mathf.Abs(_navJumpVx) > 0.05f ? Mathf.Sign(_navJumpVx) : defaultDirX))
                {
                    StopRush(arrived: false);
                    return;
                }

                _navJumpElapsed += dt;
                float steerVx = Mathf.Clamp((_navJumpTarget.x - playerCenter.x) * 3.5f, -rushSpeed, rushSpeed);
                float blendedVx = Mathf.Lerp(_navJumpVx, steerVx, 0.35f);
                _playerController.SetKunaiRushState(true, new Vector2(blendedVx, 0f), zeroGravity: false);

                bool landed = _navJumpElapsed >= 0.16f && _playerController.IsGrounded;
                bool onSeg = _navJumpToSegment != null && PlatformNavGraph2D.Instance != null &&
                             PlatformNavGraph2D.Instance.IsPositionOnSegment(_navJumpToSegment, playerFeet);
                if (landed && (onSeg || playerFeet.y >= _navJumpTarget.y - 0.45f))
                {
                    _navJumpActive = false;
                    _navPathIndex++;
                    return;
                }

                if (landed || _navJumpElapsed > _navJumpDuration + 0.45f)
                {
                    _navJumpActive = false;
                    ResetNavState();
                    RefreshNavPath(playerFeet, targetPos);
                }
                return;
            }

            // 3. Определяем желаемое направление и nav-шаги
            float moveDirX = defaultDirX;
            bool navHasMultiStepDetour = _navPath.Count > 1;
            bool wantNavJump = false;
            float navJumpVy = 0f;
            float navJumpVx = 0f;
            Vector2 navJumpLanding = targetPos;
            PlatformSegment navJumpSeg = null;
            float navJumpFlightDur = 0.6f;

            if (_navPath.Count > 0 && _navPathIndex < _navPath.Count)
            {
                NavPathStep step = _navPath[_navPathIndex];
                float stepDx = step.Position.x - playerFeet.x;

                if (step.Action == NavActionType.Walk)
                {
                    if (Mathf.Abs(stepDx) <= 0.45f && Mathf.Abs(step.Position.y - playerFeet.y) <= 1.2f)
                    {
                        _navPathIndex++;
                        if (_navPathIndex < _navPath.Count)
                        {
                            step = _navPath[_navPathIndex];
                            stepDx = step.Position.x - playerFeet.x;
                        }
                    }

                    if (_navPathIndex < _navPath.Count && step.Action == NavActionType.Walk && Mathf.Abs(stepDx) > 0.08f)
                    {
                        moveDirX = Mathf.Sign(stepDx);
                    }
                }

                if (_navPathIndex < _navPath.Count)
                {
                    step = _navPath[_navPathIndex];
                    stepDx = step.Position.x - playerFeet.x;

                    if (step.Action == NavActionType.Jump)
                    {
                        if (Mathf.Abs(stepDx) > 0.55f)
                        {
                            moveDirX = Mathf.Sign(stepDx);
                        }
                        else if (_playerController.IsGrounded && _parkourJumpCooldown <= 0f)
                        {
                            float peakY = Mathf.Max(playerFeet.y, step.LandingTarget.y) + 0.95f;
                            float hUp = Mathf.Max(0.45f, peakY - playerFeet.y);
                            navJumpVy = Mathf.Clamp(Mathf.Sqrt(2f * gravity * hUp), jumpForce * 0.85f, jumpForce * 1.48f);

                            float dyLand = step.LandingTarget.y - playerFeet.y;
                            float disc = Mathf.Max(0f, (navJumpVy * navJumpVy) - 2f * gravity * dyLand);
                            navJumpFlightDur = Mathf.Max(0.28f, (navJumpVy + Mathf.Sqrt(disc)) / gravity);
                            navJumpVx = Mathf.Clamp((step.LandingTarget.x - playerCenter.x) / navJumpFlightDur, -rushSpeed, rushSpeed);

                            moveDirX = Mathf.Abs(navJumpVx) > 0.05f ? Mathf.Sign(navJumpVx) : defaultDirX;
                            wantNavJump = true;
                            navJumpLanding = step.LandingTarget;
                            navJumpSeg = step.ToSegment;
                        }
                    }
                    else if (step.Action == NavActionType.Drop)
                    {
                        float toLandDx = step.LandingTarget.x - playerFeet.x;
                        if (Mathf.Abs(toLandDx) > 0.1f) moveDirX = Mathf.Sign(toLandDx);
                        if (_playerController.IsGrounded && playerFeet.y < step.Position.y - 0.5f)
                        {
                            _navPathIndex++;
                        }
                    }
                }
            }

            if (_rushElapsed > 0.20f && _playerController.IsPressingJumpOrCancelInput(moveDirX))
            {
                StopRush(arrived: false);
                return;
            }

            // 4. Прямой быстрый рывок к возвышенной цели / кунаю в стене на короткой дистанции при чистом LOS
            if (!_wasWallClimbing && Mathf.Abs(delta.x) <= 3.5f && delta.y > 0.65f)
            {
                if (!RaycastSolid(playerCenter, delta.normalized, dist, out _, ignoreOneWayPlatforms: true))
                {
                    _playerController.SetKunaiRushState(true, delta.normalized * rushSpeed, zeroGravity: true);
                    return;
                }
            }

            // 5. Прыжок вверх сквозь одностороннюю платформу (PlatformEffector2D)
            if (_playerController.IsGrounded && delta.y > 0.75f && _parkourJumpCooldown <= 0f)
            {
                if (RaycastOneWayAbove(new Vector2(bounds.center.x, bounds.max.y), 4.5f))
                {
                    float vy = Mathf.Clamp(Mathf.Sqrt(2f * gravity * (delta.y + 0.9f)), jumpForce * 1.0f, jumpForce * 1.45f);
                    float vx = moveDirX * rushSpeed * 0.85f;
                    _parkourJumpCooldown = 0.25f;
                    _wasWallClimbing = false;
                    _playerController.SetKunaiRushState(true, new Vector2(vx, vy), zeroGravity: false, setVerticalVelocity: true);
                    _playerController.TriggerKunaiJuiceScale(0.84f, 1.20f);
                    MagicFeedbackVfx.PlayKunaiParkourStep();
                    MagicFeedbackVfx.SpawnPulseRing(playerFeet, new Color(0.55f, 0.96f, 1f, 0.75f), 0.15f, 1.15f, 0.16f, 125);
                    MagicFeedbackVfx.SpawnBurstParticles(playerFeet, new Color(0.55f, 0.96f, 1f, 0.85f), 4, 0.9f, 2.5f, 0.22f, 0.09f, 126);
                    return;
                }
            }

            // 6. Если над головой сплошной потолок/платформа и цель выше, а NavGraph не ведёт в обход — ищем открытый край
            if (!navHasMultiStepDetour && delta.y > 0.85f && _overhangEscapeTimer <= 0f)
            {
                if (RaycastSolid(new Vector2(bounds.center.x, bounds.max.y - 0.05f), Vector2.up, 1.25f, out _, ignoreOneWayPlatforms: true))
                {
                    float chosenEscape = FindNearestOverhangEscapeDirection(bounds, defaultDirX);
                    if (Mathf.Abs(chosenEscape) > 0.5f)
                    {
                        _overhangEscapeDirX = chosenEscape;
                        _overhangEscapeTimer = 0.40f;
                    }
                }
            }

            if (_overhangEscapeTimer > 0f && Mathf.Abs(_overhangEscapeDirX) > 0.5f)
            {
                moveDirX = _overhangEscapeDirX;
            }

            // 7. Сенсоры препятствий спереди: низкий уступ / высокая стена / зацеп за край (Mantle)
            float frontOffset = bounds.extents.x + 0.04f;
            Vector2 fwd = new Vector2(moveDirX, 0f);
            float probeDist = 0.85f;
            bool lowBlocked = RaycastSolid(new Vector2(bounds.center.x + moveDirX * frontOffset, bounds.min.y + 0.18f), fwd, probeDist, out _, ignoreOneWayPlatforms: true);
            bool midBlocked = RaycastSolid(new Vector2(bounds.center.x + moveDirX * frontOffset, bounds.center.y), fwd, probeDist, out _, ignoreOneWayPlatforms: true);
            bool highBlocked = RaycastSolid(new Vector2(bounds.center.x + moveDirX * frontOffset, bounds.max.y + 0.30f), fwd, probeDist, out _, ignoreOneWayPlatforms: true);

            // A. Высокая стена или борт высокой платформы -> Взбираемся (Wall-Climb) и переваливаемся через верх!
            if ((lowBlocked || midBlocked) && highBlocked)
            {
                bool ceilingVeryClose = RaycastSolid(new Vector2(bounds.center.x, bounds.max.y - 0.02f), Vector2.up, 0.45f, out _, ignoreOneWayPlatforms: true);
                if (!ceilingVeryClose)
                {
                    _wasWallClimbing = true;
                    Vector2 climbVel = new Vector2(moveDirX * 2.2f, rushSpeed * wallClimbSpeedMultiplier);
                    _playerController.SetKunaiRushState(true, climbVel, zeroGravity: true);

                    if (_climbSparkTimer <= 0f)
                    {
                        _climbSparkTimer = 0.10f;
                        Vector2 handPos = new Vector2(bounds.center.x + moveDirX * bounds.extents.x, bounds.center.y);
                        MagicFeedbackVfx.SpawnBurstParticles(handPos, new Color(1f, 0.90f, 0.40f, 0.88f), 2, 0.6f, 2.0f, 0.20f, 0.09f, 126);
                    }
                    return;
                }
                else if (_overhangEscapeTimer <= 0f)
                {
                    float escapeDir = FindNearestOverhangEscapeDirection(bounds, -moveDirX);
                    if (Mathf.Abs(escapeDir) > 0.5f)
                    {
                        _overhangEscapeDirX = escapeDir;
                        _overhangEscapeTimer = 0.45f;
                        moveDirX = escapeDir;
                    }
                }
            }

            // B. Только что выбрались над верхней кромкой стены -> автоматический Ledge Mantle наверх платформы!
            if (_wasWallClimbing && !highBlocked && !midBlocked)
            {
                _wasWallClimbing = false;
                _parkourJumpCooldown = 0.22f;
                Vector2 mantleVel = new Vector2(moveDirX * rushSpeed, jumpForce * 0.65f);
                _playerController.SetKunaiRushState(true, mantleVel, zeroGravity: false, setVerticalVelocity: true);
                _playerController.TriggerKunaiJuiceScale(1.18f, 0.85f);
                MagicFeedbackVfx.PlayKunaiParkourStep();
                MagicFeedbackVfx.SpawnPulseRing(playerFeet, new Color(0.55f, 0.96f, 1f, 0.80f), 0.15f, 1.15f, 0.16f, 126);
                MagicFeedbackVfx.SpawnBurstParticles(playerFeet, new Color(0.55f, 0.96f, 1f, 0.9f), 5, 1.0f, 2.8f, 0.24f, 0.10f, 127);
                return;
            }
            _wasWallClimbing = false;

            // C. Ступенька / невысокий край платформы -> мгновенный перескок (Vault / Ledge Mantle Hop)
            if ((lowBlocked || midBlocked) && !highBlocked)
            {
                if (_playerController.IsGrounded && _parkourJumpCooldown <= 0f)
                {
                    _parkourJumpCooldown = 0.22f;
                    Vector2 vaultVel = new Vector2(moveDirX * rushSpeed, jumpForce * 1.08f);
                    _playerController.SetKunaiRushState(true, vaultVel, zeroGravity: false, setVerticalVelocity: true);
                    _playerController.TriggerKunaiJuiceScale(0.86f, 1.18f);
                    MagicFeedbackVfx.PlayKunaiParkourStep();
                    MagicFeedbackVfx.SpawnPulseRing(playerFeet, new Color(1f, 0.90f, 0.42f, 0.78f), 0.15f, 1.15f, 0.16f, 125);
                    MagicFeedbackVfx.SpawnBurstParticles(playerFeet, new Color(1f, 0.90f, 0.42f, 0.85f), 4, 0.8f, 2.4f, 0.22f, 0.09f, 126);
                    return;
                }
                else if (lowBlocked && !midBlocked && _parkourJumpCooldown <= 0f)
                {
                    _parkourJumpCooldown = 0.18f;
                    float curVy = _rb != null ? _rb.linearVelocity.y : 0f;
                    float mantleVy = Mathf.Max(curVy, jumpForce * 0.62f);
                    _playerController.SetKunaiRushState(true, new Vector2(moveDirX * rushSpeed, mantleVy), zeroGravity: false, setVerticalVelocity: true);
                    _playerController.TriggerKunaiJuiceScale(1.15f, 0.88f);
                    MagicFeedbackVfx.PlayKunaiParkourStep();
                    return;
                }
            }

            // 8. Прыжок по рассчитанной дуге графа платформ (если впереди нет близкой стены)
            if (wantNavJump)
            {
                _navJumpActive = true;
                _navJumpElapsed = 0f;
                _navJumpDuration = navJumpFlightDur;
                _navJumpTarget = navJumpLanding;
                _navJumpToSegment = navJumpSeg;
                _navJumpVx = navJumpVx;
                _parkourJumpCooldown = 0.25f;

                _playerController.SetKunaiRushState(true, new Vector2(navJumpVx, navJumpVy), zeroGravity: false, setVerticalVelocity: true);
                _playerController.TriggerKunaiJuiceScale(0.85f, 1.18f);
                MagicFeedbackVfx.PlayKunaiParkourStep();
                MagicFeedbackVfx.SpawnPulseRing(playerFeet, new Color(0.55f, 0.96f, 1f, 0.78f), 0.16f, 1.2f, 0.18f, 125);
                MagicFeedbackVfx.SpawnBurstParticles(playerFeet, new Color(0.55f, 0.96f, 1f, 0.88f), 5, 1.0f, 3.0f, 0.24f, 0.10f, 126);
                return;
            }

            // 9. Обычный спринт к цели со скоростью ~90% бега
            _playerController.SetKunaiRushState(true, new Vector2(moveDirX * rushSpeed, 0f), zeroGravity: false);
        }

        protected override void Update()
        {
            base.Update();

            bool hasValidKunai = _activeKunai != null && _activeKunai.IsValidForRush();

            if (!_isRushing)
            {
                if (hasValidKunai && !EtherealSpell.IsPlayerEthereal)
                {
                    EnsureGuideLine();
                    UpdateGuideLine(isActiveRush: false);
                }
                else
                {
                    DestroyGuideLine();
                }
                return;
            }

            if (!hasValidKunai)
            {
                StopRush(arrived: false);
                return;
            }

            EnsureGuideLine();
            UpdateGuideLine(isActiveRush: true);

            float dt = Time.deltaTime;
            _sparkleTimer -= dt;
            if (_sparkleTimer <= 0f)
            {
                _sparkleTimer = 0.06f;
                Vector3 origin = _col != null ? _col.bounds.center : transform.position;
                MagicFeedbackVfx.SpawnBurstParticles(origin, new Color(1f, 0.90f, 0.40f, 0.8f), 2, 0.5f, 1.8f, 0.24f, 0.10f, 125);
            }

            _afterimageTimer -= dt;
            if (_afterimageTimer <= 0f)
            {
                _afterimageTimer = 0.055f;
                if (_sr != null && _sr.sprite != null)
                {
                    bool hasBuffer = _fencingPlayer != null && _fencingPlayer.KunaiBufferedAttackCount > 0;
                    Color ghostCol = hasBuffer
                        ? new Color(0.40f, 0.96f, 1f, 0.62f)
                        : new Color(1f, 0.90f, 0.42f, 0.50f);
                    MagicFeedbackVfx.SpawnAfterimage(_sr.sprite, transform.position, transform.localScale, _sr.flipX, ghostCol, 0.20f, 108);
                }
            }

            _tetherSparkTimer -= dt;
            if (_tetherSparkTimer <= 0f)
            {
                _tetherSparkTimer = 0.08f;
                Vector3 start = _col != null ? _col.bounds.center : transform.position;
                Vector3 end = _activeKunai.GetTargetWorldPosition();
                Vector3 mid = Vector3.Lerp(start, end, UnityEngine.Random.Range(0.20f, 0.80f));
                MagicFeedbackVfx.SpawnBurstParticles(mid, new Color(0.55f, 0.96f, 1f, 0.78f), 1, 0.3f, 1.2f, 0.18f, 0.08f, 115);
            }
        }

        private void StopRush(bool arrived, bool arrivedAtEnemy = false)
        {
            RestoreEnemyCollisions();
            ResetNavState();
            _wasWallClimbing = false;
            _overhangEscapeDirX = 0f;
            _overhangEscapeTimer = 0f;
            _slippedEnemies.Clear();

            if (!_isRushing)
            {
                DestroyGuideLine();
                if (!arrived && _fencingPlayer != null) _fencingPlayer.ClearKunaiBufferedAttacks();
                return;
            }

            _isRushing = false;
            if (_playerController != null)
            {
                _playerController.StopKunaiRush();
            }
            DestroyGuideLine();

            if (arrived)
            {
                if (_rb != null)
                {
                    if (arrivedAtEnemy)
                    {
                        _rb.linearVelocity = new Vector2(_rb.linearVelocity.x * 0.25f, Mathf.Min(_rb.linearVelocity.y, 2.0f));
                    }
                    else if (_playerController != null && !_playerController.IsGrounded)
                    {
                        _rb.linearVelocity = new Vector2(
                            Mathf.Clamp(_rb.linearVelocity.x * 0.35f, -4f, 4f),
                            Mathf.Max(_rb.linearVelocity.y, 3.2f)
                        );
                    }
                }

                if (_playerController != null)
                {
                    _playerController.TriggerKunaiJuiceScale(1.22f, 0.82f);
                }

                Vector3 arriveCenter = _col != null ? _col.bounds.center : transform.position;
                MagicShinobiSealEffect.SpawnBladeCrossBurst(
                    arriveCenter,
                    arrivedAtEnemy ? new Color(0.32f, 0.98f, 0.88f, 1f) : new Color(1f, 0.88f, 0.32f, 1f),
                    new Color(1f, 0.96f, 0.75f, 1f),
                    arrivedAtEnemy ? 1.75f : 1.35f,
                    132);
                MagicFeedbackVfx.SpawnDynamicLightFlash(
                    arriveCenter,
                    arrivedAtEnemy ? new Color(0.42f, 0.98f, 0.88f, 1f) : new Color(1f, 0.88f, 0.35f, 1f),
                    4.6f, 1.7f, 0.24f);
                MagicFeedbackVfx.ShakeCamera(arrivedAtEnemy ? 0.14f : 0.10f, arrivedAtEnemy ? 0.18f : 0.14f);
                if (SoundManager.Instance != null)
                {
                    SoundManager.Instance.PlaySmoke(0.55f);
                }
                CombatFloatingText.Spawn(
                    transform.position + Vector3.up * 1.45f,
                    arrivedAtEnemy ? "УДАР КУНАЯ!" : "КУНАЙ!",
                    arrivedAtEnemy ? new Color(0.45f, 0.95f, 1f, 1f) : new Color(1f, 0.90f, 0.35f, 1f),
                    0.7f, 0.65f, 0.068f, 36);

                if (_fencingPlayer != null)
                {
                    _fencingPlayer.ReleaseKunaiBufferedAttacks();
                }
            }
            else
            {
                if (_fencingPlayer != null)
                {
                    _fencingPlayer.ClearKunaiBufferedAttacks();
                }
                Vector3 center = _col != null ? _col.bounds.center : transform.position;
                MagicFeedbackVfx.SpawnBurstParticles(center, new Color(0.55f, 0.90f, 1f, 0.72f), 5, 0.9f, 2.8f, 0.22f, 0.09f, 126);
                MagicFeedbackVfx.PlaySoulLinkCancel();
            }
        }

        private Vector2 GetPlayerFeetPosition()
        {
            if (_col != null)
            {
                Bounds b = _col.bounds;
                return new Vector2(b.center.x, b.min.y + 0.05f);
            }
            return transform.position;
        }

        private void ResetNavState()
        {
            _navPath.Clear();
            _navPathIndex = 0;
            _navRepathTimer = 0f;
            _navJumpActive = false;
            _navJumpElapsed = 0f;
            _navJumpToSegment = null;
        }

        private void RefreshNavPath(Vector2 playerFeet, Vector2 targetPos)
        {
            _navRepathTimer = 0.30f;
            _lastNavGoal = targetPos;
            _navPath.Clear();
            _navPathIndex = 0;

            if (PlatformNavGraph2D.Instance == null) return;
            PlatformNavGraph2D.Instance.FindPath(playerFeet, targetPos, _navPath);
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
                    _ignoredEnemyPairs.Add(new IgnoredColliderPair
                    {
                        playerCol = pc,
                        enemyCol = tc
                    });
                }
            }
        }

        private void RestoreEnemyCollisions()
        {
            if (!EtherealSpell.IsPlayerEthereal)
            {
                for (int i = 0; i < _ignoredEnemyPairs.Count; i++)
                {
                    IgnoredColliderPair pair = _ignoredEnemyPairs[i];
                    if (pair.playerCol != null && pair.enemyCol != null)
                    {
                        Physics2D.IgnoreCollision(pair.playerCol, pair.enemyCol, false);
                    }
                }
            }
            _ignoredEnemyPairs.Clear();
        }

        private void DetectAndFeedbackEnemySlip(Vector2 playerCenter)
        {
            Collider2D[] nearby = Physics2D.OverlapCircleAll(playerCenter, 0.95f);
            ICombatEntity2D markedEntity = _activeKunai != null ? _activeKunai.StuckEntity : null;

            for (int i = 0; i < nearby.Length; i++)
            {
                Collider2D c = nearby[i];
                if (c == null || c == _col || c.transform.IsChildOf(transform)) continue;

                ICombatEntity2D entity = c.GetComponentInParent<ICombatEntity2D>();
                if (entity == null || entity.IsDead || entity == markedEntity) continue;
                if (c.GetComponentInParent<PlayerHealth2D>() != null) continue;

                GameObject enemyGo = entity.gameObject;
                if (enemyGo == null || _slippedEnemies.Contains(enemyGo)) continue;

                _slippedEnemies.Add(enemyGo);
                MagicFeedbackVfx.PlayKunaiEnemySlip();
                MagicFeedbackVfx.SpawnPulseRing(playerCenter, new Color(0.45f, 0.96f, 1f, 0.85f), 0.2f, 1.35f, 0.18f, 128);
                MagicFeedbackVfx.SpawnBurstParticles(playerCenter, new Color(0.50f, 0.95f, 1f, 0.90f), 6, 1.4f, 3.8f, 0.24f, 0.11f, 128);
                if (_sr != null && _sr.sprite != null)
                {
                    MagicFeedbackVfx.SpawnAfterimage(_sr.sprite, transform.position, transform.localScale, _sr.flipX, new Color(0.42f, 0.96f, 1f, 0.70f), 0.18f, 109);
                }
                if (_slipPopupCooldown <= 0f)
                {
                    _slipPopupCooldown = 0.45f;
                    CombatFloatingText.Spawn(transform.position + Vector3.up * 1.25f, "ПРОСКОК!", new Color(0.45f, 0.96f, 1f, 0.95f), 0.45f, 0.45f, 0.055f, 35);
                }
                if (_playerController != null)
                {
                    _playerController.TriggerKunaiJuiceScale(1.26f, 0.78f);
                }
                if (_slipAudioCooldown <= 0f && SoundManager.Instance != null)
                {
                    _slipAudioCooldown = 0.18f;
                    SoundManager.Instance.PlaySmoke(0.28f);
                }
            }
        }

        private bool IsSolidTerrainCollider(Collider2D c, bool ignoreOneWayPlatforms)
        {
            if (c == null || c.isTrigger) return false;
            if (c == _col || c.transform == transform || c.transform.IsChildOf(transform)) return false;
            if (_col != null && Physics2D.GetIgnoreCollision(_col, c)) return false;
            if (c.GetComponentInParent<PlayerHealth2D>() != null) return false;
            if (c.GetComponentInParent<EnemyAIController2D>() != null) return false;
            if (c.GetComponentInParent<CombatDummy2D>() != null) return false;
            if (c.GetComponent<LevelGeneration.EnemyBlockerBarrier2D>() != null) return false;

            if (ignoreOneWayPlatforms && c.usedByEffector)
            {
                var effector = c.GetComponent<PlatformEffector2D>();
                if (effector != null && effector.useOneWay) return false;
            }

            return true;
        }

        private bool RaycastSolid(Vector2 origin, Vector2 dir, float dist, out RaycastHit2D bestHit, bool ignoreOneWayPlatforms)
        {
            bestHit = default;
            int mask = (_playerController != null ? _playerController.GroundLayer.value : solidObstacleLayers.value) & ~(1 << 2);
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, dir, dist, mask);
            float minDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i].collider;
                if (!IsSolidTerrainCollider(c, ignoreOneWayPlatforms)) continue;
                if (hits[i].distance < minDist)
                {
                    minDist = hits[i].distance;
                    bestHit = hits[i];
                }
            }

            return bestHit.collider != null;
        }

        private bool RaycastOneWayAbove(Vector2 origin, float dist)
        {
            int mask = (_playerController != null ? _playerController.GroundLayer.value : solidObstacleLayers.value) & ~(1 << 2);
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.up, dist, mask);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i].collider;
                if (c == null || c.isTrigger || !c.usedByEffector) continue;
                var effector = c.GetComponent<PlatformEffector2D>();
                if (effector != null && effector.useOneWay) return true;
            }
            return false;
        }

        private float FindNearestOverhangEscapeDirection(Bounds bounds, float preferredDirX)
        {
            float[] offsets = { 1.2f, 2.4f, 3.8f, 5.2f };
            float[] dirs = preferredDirX >= 0f ? new[] { 1f, -1f } : new[] { -1f, 1f };

            float bestDir = 0f;
            float bestOffset = float.MaxValue;

            for (int o = 0; o < offsets.Length; o++)
            {
                float off = offsets[o];
                for (int d = 0; d < dirs.Length; d++)
                {
                    float dir = dirs[d];
                    Vector2 sideProbeOrigin = new Vector2(bounds.center.x, bounds.center.y);
                    if (RaycastSolid(sideProbeOrigin, new Vector2(dir, 0f), off, out _, ignoreOneWayPlatforms: true))
                    {
                        continue;
                    }

                    Vector2 upProbeOrigin = new Vector2(bounds.center.x + dir * off, bounds.max.y);
                    bool hasCeiling = RaycastSolid(upProbeOrigin, Vector2.up, 2.6f, out _, ignoreOneWayPlatforms: true);
                    if (!hasCeiling && off < bestOffset)
                    {
                        bestOffset = off;
                        bestDir = dir;
                    }
                }
            }

            return bestDir;
        }

        private void EnsureGuideLine()
        {
            if (_guideLine != null) return;

            var go = new GameObject("KunaiRushGuideLine");
            _guideLine = go.AddComponent<LineRenderer>();
            _guideLine.useWorldSpace = true;
            _guideLine.positionCount = 2;
            _guideLine.startWidth = 0.12f;
            _guideLine.endWidth = 0.06f;
            _guideLine.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            _guideLine.startColor = new Color(1f, 0.90f, 0.35f, 0.88f);
            _guideLine.endColor = new Color(0.45f, 0.92f, 1f, 0.88f);
            _guideLine.sortingOrder = 114;
            _guideLine.numCapVertices = 3;
            _guideLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _guideLine.receiveShadows = false;
            _guideMpb = new MaterialPropertyBlock();
        }

        private void UpdateGuideLine(bool isActiveRush)
        {
            if (_guideLine == null || _activeKunai == null) return;
            Vector3 start = _col != null ? _col.bounds.center : transform.position;
            Vector3 end = _activeKunai.GetTargetWorldPosition();
            start.z = 0f;
            end.z = 0f;
            _guideLine.SetPosition(0, start);
            _guideLine.SetPosition(1, end);

            if (_guideMpb == null) _guideMpb = new MaterialPropertyBlock();
            _guideLine.GetPropertyBlock(_guideMpb);

            if (isActiveRush)
            {
                bool hasBuffer = _fencingPlayer != null && _fencingPlayer.KunaiBufferedAttackCount > 0;
                _guideLine.startWidth = 0.14f;
                _guideLine.endWidth = 0.07f;
                _guideLine.startColor = hasBuffer ? new Color(0.45f, 0.96f, 1f, 0.96f) : new Color(1f, 0.90f, 0.35f, 0.94f);
                _guideLine.endColor = new Color(0.35f, 0.98f, 0.88f, 0.94f);
                _guideMpb.SetColor("_CoreColor", Color.white);
                _guideMpb.SetColor("_EdgeColor", hasBuffer ? new Color(0.45f, 0.96f, 1f, 1f) : new Color(1f, 0.88f, 0.35f, 1f));
                _guideMpb.SetFloat("_Tension", 0.92f);
                _guideMpb.SetFloat("_PulsePos", Mathf.Repeat(Time.time * 2.8f, 1.4f) - 0.2f);
            }
            else
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.5f);
                float alpha = Mathf.Lerp(0.24f, 0.42f, pulse);
                _guideLine.startWidth = 0.055f;
                _guideLine.endWidth = 0.032f;
                Color baseStart = _activeKunai.IsStuckInEnemy
                    ? new Color(1f, 0.86f, 0.30f, alpha)
                    : new Color(0.35f, 0.95f, 0.85f, alpha);
                _guideLine.startColor = baseStart;
                _guideLine.endColor = new Color(0.35f, 0.95f, 0.85f, alpha * 1.15f);
                _guideMpb.SetColor("_CoreColor", new Color(0.85f, 1f, 0.92f, 1f));
                _guideMpb.SetColor("_EdgeColor", baseStart);
                _guideMpb.SetFloat("_Tension", 0.35f);
                _guideMpb.SetFloat("_PulsePos", -1f);
            }
            _guideMpb.SetFloat("_UnscaledTime", Time.time);
            _guideLine.SetPropertyBlock(_guideMpb);
        }

        private void DestroyGuideLine()
        {
            if (_guideLine != null)
            {
                Destroy(_guideLine.gameObject);
                _guideLine = null;
            }
        }

        private Vector2 ComputeThrowDirection(Vector3 origin)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector2 screenPos = Vector2.zero;
                bool hasMouse = false;
#if ENABLE_INPUT_SYSTEM
                if (Mouse.current != null)
                {
                    screenPos = Mouse.current.position.ReadValue();
                    hasMouse = true;
                }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
                if (!hasMouse)
                {
                    try
                    {
                        screenPos = Input.mousePosition;
                        hasMouse = true;
                    }
                    catch { }
                }
#endif
                if (hasMouse)
                {
                    float depth = Mathf.Abs(cam.transform.position.z - origin.z);
                    Vector3 worldMouse = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, depth));
                    Vector2 delta = new Vector2(worldMouse.x - origin.x, worldMouse.y - origin.y);
                    if (delta.sqrMagnitude > 0.04f)
                    {
                        return delta.normalized;
                    }
                }
            }

            float facing = _playerController != null ? _playerController.CurrentFacing : 1f;
            return new Vector2(Mathf.Sign(facing != 0f ? facing : 1f), 0f);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Mobility;
            if (comboSequence == null || comboSequence.Length == 0)
            {
                comboSequence = new MagicRuneKey[] { MagicRuneKey.R, MagicRuneKey.Q };
            }
            EnsureKunaiIcon();
        }

        private static Sprite CreateKunaiIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Проецируем пиксель вдоль диагонали (из левого-нижнего в правый-верхний угол)
                    Vector2 p = new Vector2(x - 32f, y - 32f);
                    float along = (p.x + p.y) * 0.7071f;
                    float perp = Mathf.Abs((-p.x + p.y) * 0.7071f);
                    Color col = Color.clear;

                    // Лезвие (along: -2..24)
                    if (along >= -2f && along <= 24f)
                    {
                        float halfW = along < 5f
                            ? Mathf.Lerp(1.6f, 6.2f, (along + 2f) / 7f)
                            : Mathf.Lerp(6.2f, 0.2f, (along - 5f) / 19f);
                        if (perp <= halfW)
                        {
                            bool edge = perp >= halfW - 1.3f;
                            col = edge
                                ? new Color(1f, 0.88f, 0.28f, 1f)
                                : new Color(0.92f, 0.96f, 1f, 1f);
                        }
                    }
                    // Рукоять (along: -16..-2)
                    else if (along >= -16f && along < -2f && perp <= 1.9f)
                    {
                        col = new Color(1f, 0.82f, 0.22f, 1f);
                    }
                    // Кольцо на конце (along = -20)
                    else
                    {
                        float ringD = Vector2.Distance(new Vector2(along, perp), new Vector2(-20f, 0f));
                        if (ringD >= 2.0f && ringD <= 4.5f)
                        {
                            col = new Color(1f, 0.92f, 0.45f, 1f);
                        }
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
