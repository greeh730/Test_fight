// Assets/Scripts/Magic/ThreadPullSpell.cs
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Magic
{
    /// <summary>
    /// Заклинание категории Контроль: "Нить захвата".
    /// 1-е применение (Q E + ПКМ): бросает пронзающую энергетическую нить, которая проходит
    /// сквозь весь ряд врагов и цепляется за каждого из них.
    /// Тактильное притягивание (R + зажать ПКМ + одёрнуть мышь назад):
    /// игрок физически натягивает нити и резким движением мыши обратно притягивает
    /// всех зацепленных врагов примерно на половину дистанции к себе.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThreadPullSpell : BaseMagicSpell
    {
        private sealed class ThreadedTarget
        {
            public ICombatEntity2D entity;
            public Collider2D collider;
            public Rigidbody2D rb;
            public EnemyAIController2D enemyAi;
            public CombatDummy2D dummy;
            public float remainingTime;
            public GameObject lineObj;
            public LineRenderer line;
            public MaterialPropertyBlock threadMpb;
            public MagicMarionetteRig marionetteRig;
        }

        private sealed class PullingTarget
        {
            public ICombatEntity2D entity;
            public Collider2D collider;
            public Rigidbody2D rb;
            public EnemyAIController2D enemyAi;
            public CombatDummy2D dummy;
            public float elapsed;
            public float duration;
            public float pullSpeed;
            public Vector2 pullDir;
            public Vector2 stopPos;
        }

        [Header("--- Настройки броска нити (Q E + ПКМ) ---")]
        [SerializeField] private float threadProjectileSpeed = 26f;
        [SerializeField] private float threadMaxFlightDistance = 18f;
        [SerializeField] private float threadTagDamage = 6f;
        [SerializeField] private float threadLifetime = 8.0f;
        [SerializeField] private int maxThreadedTargets = 6;
        [SerializeField] private float maxThreadBreakRange = 28f;
        [SerializeField] private LayerMask solidObstacleLayers = ~0;

        [Header("--- Настройки одёргивания и притяжения (R + ПКМ назад) ---")]
        [Range(0.25f, 0.85f)]
        [SerializeField] private float pullDistanceFraction = 0.50f;
        [SerializeField] private float minStopDistanceFromPlayer = 1.25f;
        [SerializeField] private float pullDuration = 0.22f;
        [SerializeField] private float yankPullDistancePx = 160f;
        [SerializeField] private float maxYankHoldDuration = 2.5f;

        public static ThreadPullSpell ActiveInstance { get; private set; }
        public static bool IsPreparingYank { get; private set; }
        public static bool HasThreadedTargets => ActiveInstance != null && ActiveInstance.ThreadedCount > 0;

        public int ThreadedCount => _threadedTargets.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveInstance = null;
            IsPreparingYank = false;
        }

        private static Sprite _cachedIcon;
        private static Material _unlitMat;
        private static Sprite _barPixelSprite;

        private readonly List<ThreadedTarget> _threadedTargets = new List<ThreadedTarget>();
        private readonly List<PullingTarget> _pullingTargets = new List<PullingTarget>();

        private PlayerController2D _playerController;
        private PlayerHealth2D _playerHealth;
        private Collider2D _col;

        private bool _isPreparingYank;
        private float _yankHoldElapsed;
        private Vector2 _yankStartMouseScreen;
        private Vector2 _pullBackScreenDir = Vector2.left;
        private float _currentTension;
        private int _tensionStage;
        private float _hintPopupCooldown;

        private GameObject _tensionHudObj;
        private TextMesh _tensionText;
        private Transform _tensionBarFillTransform;
        private SpriteRenderer _tensionBarFillSr;

        private void Reset()
        {
            ApplyThreadDefaults();
        }

        protected virtual void Awake()
        {
            ApplyThreadDefaults();
            CacheRefs();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ActiveInstance = this;
            CacheRefs();
        }

        protected override void OnDisable()
        {
            CancelYankHold(playSlackAudio: false);
            ClearAllThreads(spawnBurst: false);
            _pullingTargets.Clear();
            if (ActiveInstance == this) ActiveInstance = null;
            base.OnDisable();
        }

        private void OnDestroy()
        {
            CancelYankHold(playSlackAudio: false);
            ClearAllThreads(spawnBurst: false);
            _pullingTargets.Clear();
            if (ActiveInstance == this) ActiveInstance = null;
        }

        private void CacheRefs()
        {
            if (_playerController == null) _playerController = GetComponent<PlayerController2D>();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
            if (_col == null) _col = GetComponent<Collider2D>();
        }

        private void ApplyThreadDefaults()
        {
            spellName = "Нить захвата";
            category = MagicCategory.Control;
            comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.E };
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Control);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Control);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Control);
            EnsureThreadIcon();
        }

        private void EnsureThreadIcon()
        {
            if (spellIcon != null) return;
            if (_cachedIcon == null) _cachedIcon = CreateThreadIconSprite();
            spellIcon = _cachedIcon;
        }

        protected override void OnCastSuccess()
        {
            ThrowPiercingThread();
        }

        protected override void OnCastFailure(string reason)
        {
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, "Сбой нити!", new Color(1f, 0.35f, 0.35f, 1f), 0.85f);
        }

        private void ThrowPiercingThread()
        {
            CacheRefs();
            Vector3 origin = GetPlayerCenter();
            origin.z = 0f;

            Vector2 dir = ComputeThrowDirection(origin);
            if (_playerController != null && Mathf.Abs(dir.x) > 0.05f)
            {
                _playerController.SetFacing(Mathf.Sign(dir.x));
            }

            var projObj = new GameObject("ThreadPullProjectile");
            projObj.transform.position = origin + (Vector3)(dir * 0.35f);
            var proj = projObj.AddComponent<ThreadPullProjectile>();
            proj.Initialize(this, transform, dir, threadProjectileSpeed, threadTagDamage, threadMaxFlightDistance, solidObstacleLayers);

            MagicFeedbackVfx.PlayThreadThrow();
            MagicFeedbackVfx.SpawnPulseRing(origin, new Color(0.45f, 0.95f, 1f, 0.85f), 0.2f, 1.3f, 0.18f, 130);
            if (_playerController != null)
            {
                _playerController.TriggerKunaiJuiceScale(1.16f, 0.86f);
            }
        }

        public void AttachThreadToEntity(ICombatEntity2D entity, Collider2D entityCol, Vector2 hitPoint)
        {
            if (entity == null || entity.IsDead || entity.gameObject == null) return;

            for (int i = 0; i < _threadedTargets.Count; i++)
            {
                if (_threadedTargets[i].entity == entity)
                {
                    _threadedTargets[i].remainingTime = threadLifetime;
                    return;
                }
            }

            if (_threadedTargets.Count >= maxThreadedTargets)
            {
                RemoveThreadAt(0, spawnBurst: true);
            }

            EnsureSharedAssets();

            var lineObj = new GameObject("CapturedThreadLine");
            var lr = lineObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 10;
            lr.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            lr.sortingOrder = 111;
            lr.numCapVertices = 3;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;

            var rig = MagicMarionetteRig.CreatePersistent(
                entity,
                entityCol != null ? entityCol : entity.gameObject.GetComponent<Collider2D>(),
                hitPoint,
                sortingOrder: 113);

            var item = new ThreadedTarget
            {
                entity = entity,
                collider = entityCol != null ? entityCol : entity.gameObject.GetComponent<Collider2D>(),
                rb = entity.gameObject.GetComponent<Rigidbody2D>(),
                enemyAi = entity as EnemyAIController2D ?? entity.gameObject.GetComponent<EnemyAIController2D>(),
                dummy = entity as CombatDummy2D ?? entity.gameObject.GetComponent<CombatDummy2D>(),
                remainingTime = threadLifetime,
                lineObj = lineObj,
                line = lr,
                threadMpb = new MaterialPropertyBlock(),
                marionetteRig = rig
            };

            _threadedTargets.Add(item);
            UpdateSingleThreadVisual(item, 0f, 0);

            CombatFloatingText.Spawn(hitPoint + Vector2.up * 0.7f, "НИТЬ!", new Color(0.98f, 0.91f, 0.72f, 1f), 0.7f, 0.58f, 0.062f, 34);
            if (_hintPopupCooldown <= 0f)
            {
                _hintPopupCooldown = 1.2f;
                CombatFloatingText.Spawn(transform.position + Vector3.up * 1.55f, "R + ПКМ → ОДЁРНУТЬ!", new Color(1.00f, 0.94f, 0.68f, 1f), 0.75f, 1.0f, 0.064f, 36);
            }
        }

        public bool CanBeginYank()
        {
            CacheRefs();
            PruneDeadOrExpiredThreads(0f);

            if (_threadedTargets.Count == 0 || _isPreparingYank) return false;
            if (_playerHealth != null && _playerHealth.IsDead) return false;
            if (EtherealSpell.IsPlayerEthereal || AnchorRecallSpell.IsPlayerRecalling || SoulLinkSpell.IsSelectingTargets) return false;
            if (_playerController != null && (_playerController.IsHitstunned || _playerController.IsRooted)) return false;
            return true;
        }

        public void BeginYankHold()
        {
            if (!CanBeginYank()) return;

            _isPreparingYank = true;
            IsPreparingYank = true;
            _yankHoldElapsed = 0f;
            _currentTension = 0f;
            _tensionStage = 0;
            _yankStartMouseScreen = ReadMouseScreenPos();
            _pullBackScreenDir = ComputePullBackScreenDirection();

            MagicFeedbackVfx.PlayThreadGrab();
            for (int i = 0; i < _threadedTargets.Count; i++)
            {
                Vector3 eCenter = SoulLinkTether.GetEntityCenter(_threadedTargets[i].entity, _threadedTargets[i].collider);
                MagicFeedbackVfx.SpawnPulseRing(eCenter, new Color(0.88f, 0.45f, 1f, 0.85f), 0.20f, 1.4f, 0.20f, 130);
            }

            CreateOrUpdateTensionHud(0f);
        }

        private Vector2 ComputePullBackScreenDirection()
        {
            Camera cam = Camera.main;
            Vector3 playerCenter = GetPlayerCenter();

            Vector3 avgEnemyPos = Vector3.zero;
            int count = 0;
            for (int i = 0; i < _threadedTargets.Count; i++)
            {
                var t = _threadedTargets[i];
                if (t.entity == null || t.entity.IsDead) continue;
                avgEnemyPos += SoulLinkTether.GetEntityCenter(t.entity, t.collider);
                count++;
            }

            if (count == 0)
            {
                float f = _playerController != null ? _playerController.CurrentFacing : 1f;
                return new Vector2(-Mathf.Sign(f), 0f);
            }

            avgEnemyPos /= count;

            if (cam != null)
            {
                Vector3 spPlayer = cam.WorldToScreenPoint(playerCenter);
                Vector3 spEnemy = cam.WorldToScreenPoint(avgEnemyPos);
                Vector2 diff = new Vector2(spPlayer.x - spEnemy.x, spPlayer.y - spEnemy.y);
                if (diff.sqrMagnitude > 4f)
                {
                    return diff.normalized;
                }
            }

            Vector2 worldDiff = new Vector2(playerCenter.x - avgEnemyPos.x, playerCenter.y - avgEnemyPos.y);
            return worldDiff.sqrMagnitude > 0.01f ? worldDiff.normalized : Vector2.left;
        }

        private void FixedUpdate()
        {
            if (_pullingTargets.Count == 0) return;

            float dt = Time.fixedDeltaTime;
            for (int i = _pullingTargets.Count - 1; i >= 0; i--)
            {
                PullingTarget p = _pullingTargets[i];
                if (p.entity == null || p.entity.IsDead || p.entity.gameObject == null || !p.entity.gameObject.activeInHierarchy)
                {
                    _pullingTargets.RemoveAt(i);
                    continue;
                }

                p.elapsed += dt;
                Vector2 curCenter = SoulLinkTether.GetEntityCenter(p.entity, p.collider);
                Vector2 toStop = p.stopPos - curCenter;
                float remainingDist = Vector2.Dot(toStop, p.pullDir);

                if (p.elapsed >= p.duration || remainingDist <= 0.12f)
                {
                    DampPulledVelocity(p);
                    _pullingTargets.RemoveAt(i);
                    continue;
                }

                float progress = p.elapsed / Mathf.Max(0.05f, p.duration);
                Vector2 vel = p.pullDir * p.pullSpeed;
                if (progress < 0.35f)
                {
                    vel.y = Mathf.Max(vel.y, 2.8f);
                }

                if (p.enemyAi != null)
                {
                    p.enemyAi.ApplySoulLinkKnockback(vel, 0.10f);
                }
                else if (p.dummy != null)
                {
                    if (p.rb != null && p.rb.bodyType == RigidbodyType2D.Dynamic)
                    {
                        p.rb.linearVelocity = vel;
                    }
                    else
                    {
                        Vector2 stepMove = p.pullDir * Mathf.Min(p.pullSpeed * dt, Mathf.Max(0f, remainingDist));
                        if (!HasSolidWallBetween(curCenter, stepMove))
                        {
                            p.dummy.transform.position += new Vector3(stepMove.x, stepMove.y, 0f);
                        }
                    }
                }
                else if (p.rb != null && p.rb.bodyType == RigidbodyType2D.Dynamic)
                {
                    p.rb.linearVelocity = vel;
                }
            }
        }

        protected override void Update()
        {
            base.Update();

            if (_hintPopupCooldown > 0f)
            {
                _hintPopupCooldown = Mathf.Max(0f, _hintPopupCooldown - Time.deltaTime);
            }

            if ((_playerHealth != null && _playerHealth.IsDead) || EtherealSpell.IsPlayerEthereal)
            {
                CancelYankHold(playSlackAudio: false);
                ClearAllThreads(spawnBurst: false);
                return;
            }

            PruneDeadOrExpiredThreads(Time.deltaTime);

            if (_isPreparingYank)
            {
                UpdateYankHold();
            }

            for (int i = 0; i < _threadedTargets.Count; i++)
            {
                UpdateSingleThreadVisual(_threadedTargets[i], _isPreparingYank ? _currentTension : 0f, i);
            }
        }

        private void UpdateYankHold()
        {
            if (_threadedTargets.Count == 0 || AnchorRecallSpell.IsPlayerRecalling || (_playerController != null && (_playerController.IsHitstunned || _playerController.IsRooted)))
            {
                CancelYankHold(playSlackAudio: true);
                return;
            }

            _yankHoldElapsed += Time.deltaTime;
            if (_yankHoldElapsed >= maxYankHoldDuration)
            {
                CancelYankHold(playSlackAudio: true);
                return;
            }

            Vector2 curMouse = ReadMouseScreenPos();
            Vector2 drag = curMouse - _yankStartMouseScreen;
            float backPull = Vector2.Dot(drag, _pullBackScreenDir);
            _currentTension = Mathf.Clamp01(Mathf.Max(backPull / Mathf.Max(20f, yankPullDistancePx), drag.magnitude / Mathf.Max(30f, yankPullDistancePx * 1.45f)));

            if (_tensionStage == 0 && _currentTension >= 0.35f)
            {
                _tensionStage = 1;
                MagicFeedbackVfx.PlayThreadTensionTick(_currentTension);
            }
            else if (_tensionStage == 1 && _currentTension >= 0.70f)
            {
                _tensionStage = 2;
                MagicFeedbackVfx.PlayThreadTensionTick(_currentTension);
            }

            CreateOrUpdateTensionHud(_currentTension);

            if (_currentTension >= 1.0f)
            {
                ExecuteYankPull();
                return;
            }

            bool rmbHeld = IsRMBHeld();
            if (!rmbHeld && _yankHoldElapsed > 0.04f)
            {
                if (_currentTension >= 0.75f && _yankHoldElapsed <= 0.35f)
                {
                    ExecuteYankPull();
                }
                else
                {
                    CancelYankHold(playSlackAudio: true);
                }
            }
        }

        private void ExecuteYankPull()
        {
            _isPreparingYank = false;
            IsPreparingYank = false;
            DestroyTensionHud();

            Vector3 playerCenter = GetPlayerCenter();
            MagicFeedbackVfx.PlayThreadYankSnap();
            MagicFeedbackVfx.ShakeCamera(0.10f, 0.14f);
            if (_playerController != null)
            {
                _playerController.TriggerKunaiJuiceScale(1.22f, 0.82f);
            }
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.55f, "РЫВОК НИТИ!", new Color(1.00f, 0.92f, 0.58f, 1f), 0.8f, 0.7f, 0.072f, 36);

            _pullingTargets.Clear();
            float dur = Mathf.Max(0.10f, pullDuration);

            for (int i = 0; i < _threadedTargets.Count; i++)
            {
                ThreadedTarget t = _threadedTargets[i];
                if (t.entity == null || t.entity.IsDead || t.entity.gameObject == null) continue;

                Vector2 enemyCenter = SoulLinkTether.GetEntityCenter(t.entity, t.collider);
                Vector2 toPlayer = (Vector2)playerCenter - enemyCenter;
                float dist = toPlayer.magnitude;
                float pullDist = Mathf.Max(0f, Mathf.Min(dist * pullDistanceFraction, dist - minStopDistanceFromPlayer));
                Vector2 pullDir = dist > 0.001f ? (toPlayer / dist) : Vector2.left;

                if (pullDist > 0.15f)
                {
                    Vector2 stopPos = enemyCenter + pullDir * pullDist;
                    float pullSpeed = Mathf.Clamp(pullDist / dur, 4.0f, 28.0f);

                    _pullingTargets.Add(new PullingTarget
                    {
                        entity = t.entity,
                        collider = t.collider,
                        rb = t.rb,
                        enemyAi = t.enemyAi,
                        dummy = t.dummy,
                        elapsed = 0f,
                        duration = dur,
                        pullSpeed = pullSpeed,
                        pullDir = pullDir,
                        stopPos = stopPos
                    });
                }

                float angle = Mathf.Atan2(pullDir.y, pullDir.x) * Mathf.Rad2Deg;
                if (t.marionetteRig != null)
                {
                    t.marionetteRig.DetachAndFade(pullDir);
                    t.marionetteRig = null;
                }
                MagicFeedbackVfx.SpawnDynamicLightFlash(enemyCenter, new Color(0.95f, 0.85f, 0.55f, 1f), 3.0f, 1.0f, 0.16f);
                MagicFeedbackVfx.SpawnSlashStreak(enemyCenter, angle, new Color(1.0f, 0.94f, 0.70f, 0.88f), 1.85f, 0.11f, 0.14f, 134);
            }

            ClearAllThreads(spawnBurst: true);
        }

        private void CancelYankHold(bool playSlackAudio)
        {
            if (!_isPreparingYank && _tensionHudObj == null) return;

            _isPreparingYank = false;
            IsPreparingYank = false;
            _currentTension = 0f;
            _tensionStage = 0;
            DestroyTensionHud();

            if (playSlackAudio)
            {
                MagicFeedbackVfx.PlayThreadSlack();
            }
        }

        private void DampPulledVelocity(PullingTarget p)
        {
            if (p.enemyAi != null)
            {
                p.enemyAi.ApplySoulLinkKnockback(new Vector2(p.pullDir.x * 1.5f, 0f), 0.08f);
            }
            else if (p.rb != null && p.rb.bodyType == RigidbodyType2D.Dynamic)
            {
                p.rb.linearVelocity = new Vector2(p.rb.linearVelocity.x * 0.2f, Mathf.Min(p.rb.linearVelocity.y, 1.0f));
            }
        }

        private bool HasSolidWallBetween(Vector2 origin, Vector2 stepMove)
        {
            float dist = stepMove.magnitude;
            if (dist <= 0.001f) return false;
            int mask = solidObstacleLayers.value & ~(1 << 2);
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, stepMove / dist, dist + 0.35f, mask);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i].collider;
                if (c == null || c.isTrigger) continue;
                if (c.GetComponentInParent<PlayerHealth2D>() != null) continue;
                if (c.GetComponentInParent<ICombatEntity2D>() != null) continue;
                return true;
            }
            return false;
        }

        private void PruneDeadOrExpiredThreads(float dt)
        {
            Vector2 playerCenter = GetPlayerCenter();
            for (int i = _threadedTargets.Count - 1; i >= 0; i--)
            {
                ThreadedTarget t = _threadedTargets[i];
                if (t.entity == null || t.entity.IsDead || t.entity.gameObject == null || !t.entity.gameObject.activeInHierarchy)
                {
                    RemoveThreadAt(i, spawnBurst: false);
                    continue;
                }

                float dist = Vector2.Distance(playerCenter, SoulLinkTether.GetEntityCenter(t.entity, t.collider));
                if (dist > maxThreadBreakRange)
                {
                    RemoveThreadAt(i, spawnBurst: true);
                    continue;
                }

                t.remainingTime -= dt;
                if (t.remainingTime <= 0f)
                {
                    RemoveThreadAt(i, spawnBurst: true);
                }
            }
        }

        private void UpdateSingleThreadVisual(ThreadedTarget t, float tension, int index)
        {
            if (t.line == null || t.entity == null) return;

            Vector3 start = GetPlayerCenter();
            bool nearExpiry = t.remainingTime < 2.0f && tension <= 0.01f;
            if (t.marionetteRig != null)
            {
                t.marionetteRig.UpdateRig(start, tension, nearExpiry);
            }
            Vector3 end = t.marionetteRig != null
                ? t.marionetteRig.ControlBarCenter
                : SoulLinkTether.GetEntityCenter(t.entity, t.collider);
            start.z = 0f;
            end.z = 0f;

            float dist = Vector2.Distance(start, end);
            float sag = Mathf.Max(0f, (1f - tension) * Mathf.Min(0.40f, dist * 0.075f));
            float vibAmp = tension * 0.055f;

            for (int p = 0; p < 10; p++)
            {
                float u = p / 9f;
                Vector3 pt = Vector3.Lerp(start, end, u);
                pt.y -= Mathf.Sin(u * Mathf.PI) * sag;
                if (tension > 0.02f && p > 0 && p < 9)
                {
                    pt.y += Mathf.Sin(Time.time * 48f + p * 1.7f + index) * vibAmp;
                }
                t.line.SetPosition(p, pt);
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f + index);
            float width = Mathf.Lerp(0.032f, 0.062f, tension);
            t.line.startWidth = width;
            t.line.endWidth = width * 0.82f;

            Color cStart = Color.Lerp(new Color(0.94f, 0.90f, 0.82f, 0.78f), new Color(1.00f, 0.95f, 0.70f, 0.98f), tension);
            Color cEnd = Color.Lerp(new Color(0.96f, 0.92f, 0.84f, 0.84f), new Color(1.00f, 0.97f, 0.78f, 0.98f), tension);
            if (nearExpiry)
            {
                float warnAlpha = Mathf.Lerp(0.25f, 0.82f, pulse);
                cStart.a = warnAlpha;
                cEnd.a = warnAlpha;
            }
            t.line.startColor = cStart;
            t.line.endColor = cEnd;

            if (t.threadMpb == null) t.threadMpb = new MaterialPropertyBlock();
            t.line.GetPropertyBlock(t.threadMpb);
            t.threadMpb.SetColor("_CoreColor", Color.Lerp(new Color(1.00f, 0.98f, 0.92f, 1f), new Color(1f, 0.97f, 0.78f, 1f), tension));
            t.threadMpb.SetColor("_EdgeColor", cEnd);
            t.threadMpb.SetFloat("_Tension", tension);
            t.threadMpb.SetFloat("_PulsePos", tension > 0.5f ? Mathf.Repeat(Time.time * 2.4f, 1.4f) - 0.2f : -1f);
            t.threadMpb.SetFloat("_UnscaledTime", Time.time);
            t.line.SetPropertyBlock(t.threadMpb);
        }

        private void RemoveThreadAt(int index, bool spawnBurst)
        {
            if (index < 0 || index >= _threadedTargets.Count) return;
            ThreadedTarget t = _threadedTargets[index];
            _threadedTargets.RemoveAt(index);

            if (t.lineObj != null) Destroy(t.lineObj);
            if (t.marionetteRig != null) Destroy(t.marionetteRig.gameObject);
        }

        private void ClearAllThreads(bool spawnBurst)
        {
            for (int i = _threadedTargets.Count - 1; i >= 0; i--)
            {
                RemoveThreadAt(i, spawnBurst);
            }
        }

        private void CreateOrUpdateTensionHud(float tension)
        {
            EnsureSharedAssets();
            if (_tensionHudObj == null)
            {
                _tensionHudObj = new GameObject("ThreadYankTensionHud");
                _tensionHudObj.transform.SetParent(transform, false);
                _tensionHudObj.transform.localPosition = new Vector3(0f, 1.50f, 0f);

                var textGo = new GameObject("TensionPromptText");
                textGo.transform.SetParent(_tensionHudObj.transform, false);
                textGo.transform.localPosition = new Vector3(0f, 0.20f, 0f);
                _tensionText = textGo.AddComponent<TextMesh>();
                _tensionText.fontSize = 24;
                _tensionText.characterSize = 0.044f;
                _tensionText.alignment = TextAlignment.Center;
                _tensionText.anchor = TextAnchor.MiddleCenter;
                var textMr = textGo.GetComponent<MeshRenderer>();
                if (textMr != null) textMr.sortingOrder = 138;

                var bgGo = new GameObject("TensionBarBg");
                bgGo.transform.SetParent(_tensionHudObj.transform, false);
                bgGo.transform.localScale = new Vector3(1.15f, 0.12f, 1f);
                var bgSr = bgGo.AddComponent<SpriteRenderer>();
                bgSr.sprite = _barPixelSprite;
                bgSr.sharedMaterial = _unlitMat;
                bgSr.color = new Color(0.05f, 0.06f, 0.12f, 0.85f);
                bgSr.sortingOrder = 136;

                var fillGo = new GameObject("TensionBarFill");
                fillGo.transform.SetParent(_tensionHudObj.transform, false);
                fillGo.transform.localScale = new Vector3(0.01f, 0.08f, 1f);
                _tensionBarFillTransform = fillGo.transform;
                _tensionBarFillSr = fillGo.AddComponent<SpriteRenderer>();
                _tensionBarFillSr.sprite = _barPixelSprite;
                _tensionBarFillSr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
                _tensionBarFillSr.sortingOrder = 137;
            }

            Vector3 s = transform.localScale;
            float invX = Mathf.Abs(s.x) > 0.01f ? (1f / Mathf.Abs(s.x)) : 1f;
            float invY = Mathf.Abs(s.y) > 0.01f ? (1f / Mathf.Abs(s.y)) : 1f;
            _tensionHudObj.transform.localScale = new Vector3(Mathf.Sign(s.x) >= 0 ? invX : -invX, invY, 1f);

            string dirArrow = _pullBackScreenDir.x < -0.25f ? "←" : (_pullBackScreenDir.x > 0.25f ? "→" : "↓");
            Color hudCol = Color.Lerp(new Color(0.96f, 0.90f, 0.74f, 1f), new Color(1.00f, 0.88f, 0.35f, 1f), tension);

            if (_tensionText != null)
            {
                _tensionText.text = $"ОДЁРНИ! {dirArrow} {Mathf.RoundToInt(tension * 100f)}%";
                _tensionText.color = hudCol;
            }

            if (_tensionBarFillTransform != null && _tensionBarFillSr != null)
            {
                float maxW = 1.08f;
                float w = Mathf.Max(0.03f, maxW * tension);
                _tensionBarFillTransform.localScale = new Vector3(w, 0.08f, 1f);
                _tensionBarFillTransform.localPosition = new Vector3(-(maxW - w) * 0.5f, 0f, 0f);
                _tensionBarFillSr.color = hudCol;
            }
        }

        private void DestroyTensionHud()
        {
            if (_tensionHudObj != null)
            {
                Destroy(_tensionHudObj);
                _tensionHudObj = null;
                _tensionText = null;
                _tensionBarFillTransform = null;
                _tensionBarFillSr = null;
            }
        }

        private Vector3 GetPlayerCenter()
        {
            if (_col != null) return _col.bounds.center;
            return transform.position + Vector3.up * 0.45f;
        }

        private Vector2 ComputeThrowDirection(Vector3 origin)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector2 screenPos = ReadMouseScreenPos();
                if (screenPos != Vector2.zero)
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

        private static Vector2 ReadMouseScreenPos()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                return Mouse.current.position.ReadValue();
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.mousePosition;
            }
            catch { }
#endif
            return Vector2.zero;
        }

        private static bool IsRMBHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                return Mouse.current.rightButton.isPressed;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.GetMouseButton(1);
            }
            catch { }
#endif
            return false;
        }

        private static void EnsureSharedAssets()
        {
            if (_unlitMat == null)
            {
                _unlitMat = MagicFeedbackVfx.GetUnlitMaterial();
            }

            if (_barPixelSprite == null)
            {
                _barPixelSprite = MagicFeedbackVfx.GetWhiteQuadSprite();
            }
        }

        private static Sprite CreateThreadIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color col = Color.clear;
                    // Волнистая нить с узлами по диагонали
                    float diag = (x - y) * 0.7071f;
                    float along = (x + y - 64f) * 0.7071f;
                    float wave = Mathf.Sin(along * 0.25f) * 3.5f;
                    if (Mathf.Abs(diag - wave) <= 2.2f && Mathf.Abs(along) <= 26f)
                    {
                        col = new Color(0.88f, 0.45f, 1f, 1f);
                    }

                    float d1 = Vector2.Distance(new Vector2(x, y), new Vector2(18f, 20f));
                    float d2 = Vector2.Distance(new Vector2(x, y), new Vector2(46f, 44f));
                    if (d1 <= 5.5f || d2 <= 5.5f)
                    {
                        col = new Color(0.45f, 0.96f, 1f, 1f);
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Control;
            if (comboSequence == null || comboSequence.Length == 0)
            {
                comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.E };
            }
            EnsureThreadIcon();
        }
    }
}
