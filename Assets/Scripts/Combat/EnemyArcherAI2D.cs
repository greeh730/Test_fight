// Assets/Scripts/Combat/EnemyArcherAI2D.cs
using System.Collections;
using UnityEngine;
using Combat.Audio;
using Combat.ProceduralGeneration;

namespace Combat
{
    /// <summary>
    /// Враг-лучник (без архетипов и новых анимаций — использует базовые спрайты/анимации врага):
    /// - Передвижение и удержание дистанции (отступает при сближении игрока, подходит при удалении).
    /// - Полноценные ХП, стамина и стан (Stamina Break / Parry / Air Juggle) из EnemyAIController2D.
    /// - Дальняя атака с телеграфом баллистической дуги прицеливания, упреждением и запуском стрел с трейлом.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyArcherAI2D : EnemyAIController2D
    {
        [Header("--- Archer Ranged Attack ---")]
        [Tooltip("Префаб стрелы (ArcherArrow.prefab). Если не задан, создаётся динамически.")]
        [SerializeField] private GameObject arrowPrefab;

        [Tooltip("Смещение точки вылета стрелы (X зеркалится по направлению взгляда)")]
        [SerializeField] private Vector2 arrowSpawnOffset = new Vector2(0.55f, 0.18f);

        [Tooltip("Начальная скорость полёта стрелы")]
        [SerializeField] private float arrowSpeed = 16.5f;

        [Tooltip("Гравитация стрелы для лёгкой баллистической дуги")]
        [SerializeField] private float arrowGravity = 7.5f;

        [Tooltip("Урон стрелы при попадании")]
        [SerializeField] private float arrowDamage = 18f;

        [Tooltip("Отталкивание игрока при попадании стрелы")]
        [SerializeField] private Vector2 arrowKnockback = new Vector2(5.5f, 2.2f);

        [Header("--- Archer Positioning & Cooldowns ---")]
        [Tooltip("Минимальная комфортная дистанция: ближе неё лучник отступает")]
        [SerializeField] private float preferredMinDistance = 5.5f;

        [Tooltip("Максимальная дистанция стрельбы: дальше неё лучник подходит ближе")]
        [SerializeField] private float preferredMaxDistance = 10.5f;

        [Tooltip("Множитель скорости при отступлении назад")]
        [SerializeField] private float retreatSpeedMultiplier = 0.95f;

        [Tooltip("Пауза между выстрелами (сек)")]
        [SerializeField] private float shootCooldown = 1.6f;

        [Tooltip("Длительность прицеливания перед выстрелом (телеграф)")]
        [SerializeField] private float aimTelegraphDuration = 0.75f;

        [Tooltip("За сколько секунд до выстрела фиксируется прицел (окно для уклонения)")]
        [SerializeField] private float aimLockLeadTime = 0.22f;

        [Header("--- Aim Prediction (Упреждение) ---")]
        [Tooltip("Насколько сильно лучник предугадывает траекторию бегущего игрока (0 = стреляет в текущую позицию, 1 = полное упреждение)")]
        [Range(0f, 1.5f)]
        [SerializeField] private float trajectoryPredictionFactor = 0.65f;

        [Tooltip("Максимальное смещение точки прицеливания по упреждению (в метрах)")]
        [SerializeField] private float maxPredictionLeadDistance = 4.5f;

        [Header("--- Aim Trajectory Visual ---")]
        [SerializeField] private int trajectoryPreviewPoints = 14;
        [SerializeField] private float trajectoryPreviewDuration = 0.45f;
        [SerializeField] private Color aimLineStartColor = new Color(1f, 0.85f, 0.25f, 0.50f);
        [SerializeField] private Color aimLineLockColor = new Color(1f, 0.22f, 0.18f, 0.92f);

        private LineRenderer _aimLine;
        private Rigidbody2D _playerRb;
        private float _shootCooldownTimer;
        private Vector2 _lockedLaunchVelocity;
        private bool _isRetreating;

        public override bool IsRetreating => _isRetreating;

        public float TrajectoryPredictionFactor
        {
            get => trajectoryPredictionFactor;
            set => trajectoryPredictionFactor = Mathf.Clamp(value, 0f, 1.5f);
        }

        private void Reset()
        {
            ApplyArcherDefaults();
        }

        protected override void Awake()
        {
            enableFlanking = false;
            personalityProfile = null;
            base.Awake();
            EnsureAimLine();
        }

        protected override void Start()
        {
            base.Start();
            if (_sr != null)
            {
                _sr.color = normalColor;
            }
        }

        protected override void OnDisable()
        {
            HideAimLine();
            base.OnDisable();
        }

        protected override void OnAttackInterrupted()
        {
            HideAimLine();
        }

        private void ApplyArcherDefaults()
        {
            maxHealth = 130f;
            currentHealth = 130f;
            maxStamina = 75f;
            currentStamina = 75f;
            staminaBreakStunDuration = 2.0f;
            detectionRange = 14.0f;
            loseTargetRange = 18.0f;
            moveSpeed = 3.8f;
            patrolSpeed = 2.0f;
            enableFlanking = false;
            personalityProfile = null;
            attackRange = 10.5f;
            telegraphDuration = 0.75f;
            activeStrikeDuration = 0.15f;
            recoveryDuration = 0.50f;
            attackDamage = 18f;
            normalColor = Color.white;
        }

        private void EnsureAimLine()
        {
            if (_aimLine != null) return;

            var obj = new GameObject("Archer_AimTrajectory");
            obj.transform.SetParent(transform, false);
            _aimLine = obj.AddComponent<LineRenderer>();
            _aimLine.useWorldSpace = true;
            _aimLine.sortingOrder = 47;
            _aimLine.startWidth = 0.055f;
            _aimLine.endWidth = 0.015f;
            _aimLine.positionCount = 0;

            Shader s = Shader.Find("Sprites/Default");
            if (s != null) _aimLine.material = new Material(s);

            _aimLine.enabled = false;
        }

        public override void ForceLoseTargetForEthereal()
        {
            HideAimLine();
            base.ForceLoseTargetForEthereal();
        }

        private void HideAimLine()
        {
            if (_aimLine != null)
            {
                _aimLine.enabled = false;
                _aimLine.positionCount = 0;
            }
        }

        protected override void UpdateChasing()
        {
            _isRetreating = false;
            if (_hitstunTimer > 0f)
            {
                _hitstunTimer -= Time.deltaTime;
                return;
            }

            if (_isGravitySuspended) return;

            if (_isRooted || _disorientTimer > 0f)
            {
                _desiredVelocityX = 0f;
                return;
            }

            if (_jumpCooldownTimer > 0f) _jumpCooldownTimer -= Time.deltaTime;
            if (_shootCooldownTimer > 0f) _shootCooldownTimer -= Time.deltaTime;

            if (_playerTransform == null)
            {
                _desiredVelocityX = 0f;
                return;
            }

            if ((LevelGeneration.CombatSectorLock2D.Instance != null && !LevelGeneration.CombatSectorLock2D.Instance.IsLocked) ||
                (_minSectorX > float.MinValue * 0.5f && _playerTransform.position.x < _minSectorX - 0.5f))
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

            bool enemyInSmoke = Magic.FogCloud.IsInsideAnyCloud(transform.position);
            if (!enemyInSmoke && Magic.FogCloud.IsPlayerObscured(transform.position, _playerTransform.position))
            {
                if (enablePatrol) StartPatrolling();
                else { CurrentState = EnemyState.Idle; _desiredVelocityX = 0f; }
                return;
            }

            float distToPlayer = Vector2.Distance(transform.position, _playerTransform.position);
            bool isNavTransitionActive = _navTransition != NavTransitionState.None;

            if (distToPlayer > loseTargetRange && !isNavTransitionActive && IsGrounded)
            {
                if (enablePatrol) StartPatrolling();
                else { CurrentState = EnemyState.Idle; _desiredVelocityX = 0f; }
                return;
            }

            float dx = _playerTransform.position.x - transform.position.x;
            float absDx = Mathf.Abs(dx);
            float towardPlayerDir = Mathf.Abs(dx) > 0.05f ? Mathf.Sign(dx) : FacingDirection;
            bool hasLOS = HasLineOfSightToPlayer();

            if (distToPlayer < preferredMinDistance)
            {
                float retreatDir = -towardPlayerDir;
                if (CanMoveInDirection(retreatDir))
                {
                    if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
                    _isRetreating = true;
                    _desiredVelocityX = retreatDir * (moveSpeed * retreatSpeedMultiplier);
                    SetFacing(retreatDir);
                    return;
                }
                else
                {
                    _desiredVelocityX = 0f;
                    SetFacing(towardPlayerDir);
                    if (IsGrounded && hasLOS && _shootCooldownTimer <= 0f && Mathf.Abs(_rb.linearVelocity.y) <= 0.25f)
                    {
                        if (distToPlayer <= 2.2f)
                        {
                            StartMeleeBashAttack();
                        }
                        else
                        {
                            StartTelegraphAttack();
                        }
                    }
                    return;
                }
            }

            if (distToPlayer > preferredMaxDistance || !hasLOS)
            {
                MoveTowardPlayer(towardPlayerDir, absDx);
                return;
            }

            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            _desiredVelocityX = 0f;
            SetFacing(towardPlayerDir);

            if (IsGrounded && !isNavTransitionActive && Mathf.Abs(_rb.linearVelocity.y) <= 0.25f && _shootCooldownTimer <= 0f)
            {
                StartTelegraphAttack();
            }
        }

        private void MoveTowardPlayer(float dirX, float absDx)
        {
            if (useNavMesh && _navAgent != null && _navAgent.isOnNavMesh)
            {
                _navAgent.isStopped = false;
                _navAgent.speed = moveSpeed;
                float clampedX = _playerTransform.position.x;
                if (_minSectorX > float.MinValue * 0.5f)
                {
                    clampedX = Mathf.Clamp(clampedX, _minSectorX + 0.6f, _maxSectorX - 0.6f);
                }
                Vector3 dest = new Vector3(clampedX, _playerTransform.position.y, 0f);
                if (Vector3.Distance(_navAgent.destination, dest) > 0.6f)
                {
                    _navAgent.SetDestination(dest);
                }

                float navVelX = _navAgent.desiredVelocity.x;
                if (Mathf.Abs(navVelX) > 0.05f)
                {
                    _desiredVelocityX = navVelX;
                    SetFacing(Mathf.Sign(navVelX));
                    return;
                }
            }

            if (absDx > 0.2f && CanMoveInDirection(dirX))
            {
                _desiredVelocityX = dirX * moveSpeed;
                SetFacing(dirX);
            }
            else
            {
                _desiredVelocityX = 0f;
                SetFacing(dirX);
            }
        }

        private bool CanMoveInDirection(float dirX)
        {
            if (Mathf.Abs(dirX) < 0.1f) return false;

            if ((dirX > 0f && transform.position.x >= _maxSectorX - 0.7f) ||
                (dirX < 0f && transform.position.x <= _minSectorX + 0.7f))
            {
                return false;
            }

            Vector2 bodyOrigin = _col != null ? (Vector2)_col.bounds.center : (Vector2)transform.position + new Vector2(0f, 0.35f);
            RaycastHit2D[] wallHits = Physics2D.RaycastAll(bodyOrigin, new Vector2(dirX, 0f), 0.9f, groundLayer);
            for (int i = 0; i < wallHits.Length; i++)
            {
                var c = wallHits[i].collider;
                if (c != null && !c.isTrigger && c != _col && c.gameObject != gameObject && !c.transform.IsChildOf(transform))
                {
                    return false;
                }
            }

            if (IsGrounded)
            {
                float feetY = _col != null ? _col.bounds.min.y : (transform.position.y - 1.1f);
                Vector2 ledgeCheckOrigin = new Vector2(transform.position.x + dirX * 0.95f, feetY + 0.35f);
                RaycastHit2D[] groundHits = Physics2D.RaycastAll(ledgeCheckOrigin, Vector2.down, 2.2f, groundLayer);
                bool hasGroundAhead = false;
                for (int i = 0; i < groundHits.Length; i++)
                {
                    var c = groundHits[i].collider;
                    if (c != null && !c.isTrigger && c != _col && c.gameObject != gameObject)
                    {
                        hasGroundAhead = true;
                        break;
                    }
                }
                if (!hasGroundAhead) return false;

                if (CombatTrap2D.GetHazardTrapAhead(new Vector2(transform.position.x, feetY), dirX, 1.3f, 0.65f) != null)
                {
                    return false;
                }
            }

            return true;
        }

        private bool HasLineOfSightToPlayer()
        {
            if (_playerTransform == null) return false;
            if (IsPlayerEthereal()) return false;
            if (!Magic.FogCloud.IsInsideAnyCloud(transform.position) &&
                Magic.FogCloud.IsPlayerObscured(transform.position, _playerTransform.position))
            {
                return false;
            }

            Vector2 origin = GetArrowSpawnWorldPos();
            Vector2 target = GetPlayerAimCenter();
            Vector2 delta = target - origin;
            float dist = delta.magnitude;
            if (dist < 0.05f) return true;

            LayerMask mask = visionObstacleLayers != 0 ? visionObstacleLayers : groundLayer;
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, delta / dist, dist, mask);
            for (int i = 0; i < hits.Length; i++)
            {
                var c = hits[i].collider;
                if (c == null || c.isTrigger) continue;
                if (c == _col || c.gameObject == gameObject || c.transform.IsChildOf(transform)) continue;
                if (c.gameObject == _playerTransform.gameObject || c.transform.IsChildOf(_playerTransform)) continue;
                if (c.GetComponentInParent<EnemyAIController2D>() != null) continue;
                return false;
            }
            return true;
        }

        protected override void StartTelegraphAttack()
        {
            _isRetreating = false;
            if (_stateRoutine != null) StopCoroutine(_stateRoutine);
            _stateRoutine = StartCoroutine(ArcherShootRoutine());
        }

        private void StartMeleeBashAttack()
        {
            _isRetreating = false;
            if (_stateRoutine != null) StopCoroutine(_stateRoutine);
            _stateRoutine = StartCoroutine(ArcherMeleeBashRoutine());
        }

        private IEnumerator ArcherMeleeBashRoutine()
        {
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            _desiredVelocityX = 0f;

            if (_playerTransform != null && _disorientTimer <= 0f)
            {
                SetFacing(Mathf.Sign(_playerTransform.position.x - transform.position.x));
            }

            CurrentState = EnemyState.TelegraphWindup;
            NotifyTelegraphStarted();

            if (animationController != null)
            {
                animationController.StartAttackAnimation(CombatZone.High, 0.35f, 0.15f, 0.35f, uniformSpeed: true);
            }

            yield return new WaitForSeconds(0.35f);

            if (CurrentState == EnemyState.Dead || CurrentState == EnemyState.Stunned)
            {
                _stateRoutine = null;
                yield break;
            }

            CurrentState = EnemyState.ActiveStrike;
            NotifyActiveStrike();

            if (_playerTransform != null && Vector2.Distance(transform.position, _playerTransform.position) <= 2.4f)
            {
                var hurtbox = _playerTransform.GetComponent<IHurtboxTarget2D>();
                if (hurtbox != null)
                {
                    var bashAttack = new AttackConfig(
                        "Удар луком",
                        CombatZone.Mid,
                        Vector2.zero,
                        new Vector2(1.8f, 1.2f),
                        0.35f, 0.15f, 0.35f,
                        attackDamage * 0.75f,
                        new Vector2(FacingDirection * 8.5f, 3.2f),
                        new Color(1f, 0.45f, 0.2f, 1f)
                    );
                    bashAttack.attacker = gameObject;
                    hurtbox.TakeHit(bashAttack, CombatZone.Mid, _playerTransform.position, new Vector2(FacingDirection, 0.35f).normalized);
                }
            }

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayPlayerAttack();
            }

            yield return new WaitForSeconds(0.15f);
            CurrentState = EnemyState.Recovery;
            yield return new WaitForSeconds(0.35f);

            if (animationController != null) animationController.EndAttack();
            _shootCooldownTimer = shootCooldown * 0.7f;
            CurrentState = EnemyState.Chasing;
            _stateRoutine = null;
        }

        private IEnumerator ArcherShootRoutine()
        {
            if (_navAgent != null && _navAgent.isOnNavMesh) _navAgent.isStopped = true;
            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            _desiredVelocityX = 0f;

            if (_playerTransform != null && _disorientTimer <= 0f)
            {
                SetFacing(Mathf.Sign(_playerTransform.position.x - transform.position.x));
            }

            CurrentState = EnemyState.TelegraphWindup;
            NotifyTelegraphStarted();

            if (animationController != null)
            {
                animationController.StartAttackAnimation(CombatZone.Mid, aimTelegraphDuration, activeStrikeDuration, recoveryDuration);
            }

            EnsureAimLine();
            float timer = 0f;
            float lockTime = Mathf.Max(0.05f, aimTelegraphDuration - aimLockLeadTime);
            bool aimLocked = false;
            _lockedLaunchVelocity = new Vector2(FacingDirection * arrowSpeed, 1.5f);

            while (timer < aimTelegraphDuration)
            {
                if (IsPlayerEthereal())
                {
                    HideAimLine();
                    if (animationController != null) animationController.EndAttack();
                    if (enablePatrol) StartPatrolling();
                    else CurrentState = EnemyState.Idle;
                    _stateRoutine = null;
                    yield break;
                }

                timer += Time.deltaTime;

                Vector2 spawnPos = GetArrowSpawnWorldPos();
                if (!aimLocked && _playerTransform != null && _disorientTimer <= 0f)
                {
                    float dx = _playerTransform.position.x - transform.position.x;
                    if (Mathf.Abs(dx) > 0.05f) SetFacing(Mathf.Sign(dx));

                    spawnPos = GetArrowSpawnWorldPos();
                    float timeUntilRelease = Mathf.Max(0f, aimTelegraphDuration - timer);
                    Vector2 targetCenter = GetPredictedPlayerAimTarget(spawnPos, timeUntilRelease);
                    _lockedLaunchVelocity = ComputeBallisticVelocity(spawnPos, targetCenter, arrowSpeed, arrowGravity);

                    if (timer >= lockTime)
                    {
                        aimLocked = true;
                    }
                }

                float progress = Mathf.Clamp01(timer / Mathf.Max(0.05f, aimTelegraphDuration));
                UpdateAimLineVisual(spawnPos, _lockedLaunchVelocity, aimLocked, progress);

                yield return null;
            }

            if (IsPlayerEthereal())
            {
                HideAimLine();
                if (animationController != null) animationController.EndAttack();
                if (enablePatrol) StartPatrolling();
                else CurrentState = EnemyState.Idle;
                _stateRoutine = null;
                yield break;
            }

            CurrentState = EnemyState.ActiveStrike;
            HideAimLine();
            NotifyActiveStrike();

            if (animationController != null)
            {
                animationController.TriggerActiveStrike(CombatZone.Mid, activeStrikeDuration, recoveryDuration);
            }

            SpawnArrowProjectile(GetArrowSpawnWorldPos(), _lockedLaunchVelocity);

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayPlayerAttack();
            }

            yield return new WaitForSeconds(activeStrikeDuration);

            CurrentState = EnemyState.Recovery;
            if (_rb != null) _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);

            yield return new WaitForSeconds(recoveryDuration);

            if (animationController != null)
            {
                animationController.EndAttack();
            }

            _shootCooldownTimer = shootCooldown;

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

        private void SpawnArrowProjectile(Vector2 origin, Vector2 initialVelocity)
        {
            GameObject arrowObj = null;
            if (arrowPrefab != null)
            {
                arrowObj = Instantiate(arrowPrefab, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
            }
            else
            {
#if UNITY_EDITOR
                var loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Combat/ArcherArrow.prefab");
                if (loaded != null)
                {
                    arrowObj = Instantiate(loaded, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
                }
#endif
                if (arrowObj == null)
                {
                    arrowObj = new GameObject("ArcherArrow_Runtime");
                    arrowObj.transform.position = new Vector3(origin.x, origin.y, 0f);
                }
            }

            var proj = arrowObj.GetComponent<ArcherArrowProjectile>() ?? arrowObj.AddComponent<ArcherArrowProjectile>();
            proj.Initialize(transform, initialVelocity, arrowDamage, arrowGravity, arrowKnockback);
        }

        private void UpdateAimLineVisual(Vector2 origin, Vector2 launchVel, bool isLocked, float progress)
        {
            if (_aimLine == null) return;

            int ptsCount = Mathf.Clamp(trajectoryPreviewPoints, 4, 30);
            _aimLine.enabled = true;
            _aimLine.positionCount = ptsCount;

            Color c = isLocked
                ? aimLineLockColor
                : Color.Lerp(aimLineStartColor, aimLineLockColor, progress * 0.75f);
            _aimLine.startColor = c;
            _aimLine.endColor = new Color(c.r, c.g, c.b, c.a * 0.25f);

            float dtStep = trajectoryPreviewDuration / Mathf.Max(1, ptsCount - 1);
            for (int i = 0; i < ptsCount; i++)
            {
                float t = i * dtStep;
                Vector2 p = origin + launchVel * t + new Vector2(0f, -0.5f * arrowGravity * t * t);
                _aimLine.SetPosition(i, new Vector3(p.x, p.y, 0f));
            }
        }

        private Vector2 GetArrowSpawnWorldPos()
        {
            Vector2 center = _col != null ? (Vector2)_col.bounds.center : (Vector2)transform.position;
            return new Vector2(center.x + arrowSpawnOffset.x * FacingDirection, center.y + arrowSpawnOffset.y);
        }

        private Vector2 GetPlayerAimCenter()
        {
            if (_playerTransform == null) return GetArrowSpawnWorldPos() + new Vector2(FacingDirection * 6f, 0f);
            var pCol = _playerTransform.GetComponent<Collider2D>();
            return pCol != null ? (Vector2)pCol.bounds.center : (Vector2)_playerTransform.position + Vector2.up * 0.45f;
        }

        private Vector2 GetPredictedPlayerAimTarget(Vector2 spawnPos, float timeUntilRelease)
        {
            Vector2 baseTarget = GetPlayerAimCenter();
            if (trajectoryPredictionFactor <= 0.001f || _playerTransform == null)
            {
                return baseTarget;
            }

            if (_playerRb == null)
            {
                _playerRb = _playerTransform.GetComponent<Rigidbody2D>();
            }
            if (_playerRb == null)
            {
                return baseTarget;
            }

            Vector2 playerVel = _playerRb.linearVelocity;
            if (playerVel.sqrMagnitude < 0.04f)
            {
                return baseTarget;
            }

            float safeSpeed = Mathf.Max(1f, arrowSpeed);
            float estFlightTime = Vector2.Distance(spawnPos, baseTarget) / safeSpeed;
            Vector2 weightedVel = new Vector2(playerVel.x, playerVel.y * 0.55f);

            Vector2 leadOffset = weightedVel * ((estFlightTime + timeUntilRelease) * trajectoryPredictionFactor);
            leadOffset = Vector2.ClampMagnitude(leadOffset, maxPredictionLeadDistance);

            float refinedFlightTime = Vector2.Distance(spawnPos, baseTarget + leadOffset) / safeSpeed;
            leadOffset = weightedVel * ((refinedFlightTime + timeUntilRelease) * trajectoryPredictionFactor);
            leadOffset = Vector2.ClampMagnitude(leadOffset, maxPredictionLeadDistance);

            return baseTarget + leadOffset;
        }

        private static Vector2 ComputeBallisticVelocity(Vector2 origin, Vector2 target, float speed, float gravity)
        {
            Vector2 delta = target - origin;
            float dist = delta.magnitude;
            if (dist < 0.05f) return Vector2.right * speed;

            if (gravity <= 0.01f || Mathf.Abs(delta.x) < 0.4f)
            {
                return (delta / dist) * speed;
            }

            float x = Mathf.Abs(delta.x);
            float y = delta.y;
            float v2 = speed * speed;
            float v4 = v2 * v2;
            float disc = v4 - gravity * (gravity * x * x + 2f * y * v2);

            if (disc >= 0f)
            {
                float sqrtDisc = Mathf.Sqrt(disc);
                float angle = Mathf.Atan((v2 - sqrtDisc) / (gravity * x));
                angle = Mathf.Clamp(angle, -45f * Mathf.Deg2Rad, 55f * Mathf.Deg2Rad);
                float dirSign = Mathf.Sign(delta.x);
                return new Vector2(dirSign * Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
            }

            Vector2 fallbackDir = (delta + Vector2.up * (dist * 0.14f)).normalized;
            return fallbackDir * speed;
        }
    }
}
