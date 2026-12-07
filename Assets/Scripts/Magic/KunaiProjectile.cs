// Assets/Scripts/Magic/KunaiProjectile.cs
using System;
using UnityEngine;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Player;

namespace Magic
{
    /// <summary>
    /// Снаряд-кунай: летит по прямой к цели, втыкается во врага (нанося лёгкий урон и отслеживая его)
    /// или в твёрдую поверхность (стену/пол), оставляя светящийся маячок для рывка.
    /// </summary>
    [DisallowMultipleComponent]
    public class KunaiProjectile : MonoBehaviour
    {
        private Transform _owner;
        private Vector2 _direction = Vector2.right;
        private float _speed = 24f;
        private float _damage = 12f;
        private float _maxDistance = 28f;
        private float _stuckLifetime = 10f;
        private LayerMask _solidMask = ~0;

        private Vector3 _spawnPos;
        private Vector2 _prevPos;
        private float _traveledDistance;
        private float _stuckElapsed;
        private bool _isDisposing;

        private ICombatEntity2D _stuckEntity;
        private IHurtboxTarget2D _stuckTarget;
        private Collider2D _stuckEntityCol;
        private Vector2 _stuckNormal = Vector2.up;

        private SpriteRenderer _kunaiSr;
        private TrailRenderer _trail;
        private MagicShinobiSealEffect _shinobiSeal;

        private static Sprite _kunaiSprite;

        public bool IsStuck { get; private set; }
        public bool IsStuckInEnemy => IsStuck && _stuckEntity != null && !_stuckEntity.IsDead;
        public ICombatEntity2D StuckEntity => _stuckEntity;
        public IHurtboxTarget2D StuckTarget => _stuckTarget;
        public Vector2 StuckSurfaceNormal => _stuckNormal;

        public void Initialize(
            Transform owner,
            Vector2 direction,
            float speed,
            float hitDamage,
            float maxFlightDistance,
            float stuckLifetime,
            LayerMask solidMask)
        {
            _owner = owner;
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            _speed = Mathf.Max(2f, speed);
            _damage = Mathf.Max(0f, hitDamage);
            _maxDistance = Mathf.Max(2f, maxFlightDistance);
            _stuckLifetime = Mathf.Max(1f, stuckLifetime);
            _solidMask = solidMask;

            _spawnPos = transform.position;
            _prevPos = new Vector2(_spawnPos.x, _spawnPos.y);
            _traveledDistance = 0f;
            IsStuck = false;

            EnsureAssets();
            BuildVisuals();

            float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        public Vector3 GetTargetWorldPosition()
        {
            if (IsStuckInEnemy)
            {
                return SoulLinkTether.GetEntityCenter(_stuckEntity, _stuckEntityCol);
            }
            Vector3 p = transform.position;
            return new Vector3(p.x, p.y, 0f);
        }

        public bool IsValidForRush()
        {
            if (!IsStuck || _isDisposing || gameObject == null || !gameObject.activeInHierarchy) return false;
            if (_stuckEntity != null)
            {
                if (_stuckEntity.IsDead || _stuckEntity.gameObject == null || !_stuckEntity.gameObject.activeInHierarchy)
                {
                    return false;
                }
            }
            return true;
        }

        public void RetrieveAndDestroy()
        {
            if (_isDisposing) return;
            _isDisposing = true;

            Vector3 pos = GetTargetWorldPosition();
            MagicFeedbackVfx.SpawnPulseRing(pos, new Color(1f, 0.88f, 0.32f, 0.95f), 0.3f, 2.2f, 0.24f, 130);
            MagicFeedbackVfx.SpawnBurstParticles(pos, new Color(1f, 0.92f, 0.45f, 0.95f), 10, 2.0f, 5.2f, 0.34f, 0.13f, 131);
            Destroy(gameObject);
        }

        public void ApplyArrivalStrikeAndRetrieve(Transform attacker, float arrivalDamage, Vector2 rushDir)
        {
            if (_isDisposing) return;
            _isDisposing = true;

            Vector3 pos = GetTargetWorldPosition();
            if (IsStuckInEnemy && _stuckTarget != null && arrivalDamage > 0f)
            {
                Vector2 hitDir = rushDir.sqrMagnitude > 0.001f ? rushDir.normalized : _direction;
                var arrivalAttack = new AttackConfig(
                    "Удар куная",
                    CombatZone.Mid,
                    Vector2.zero,
                    new Vector2(0.8f, 0.6f),
                    0.01f, 0.05f, 0.05f,
                    arrivalDamage,
                    new Vector2(4.2f, 2.8f),
                    new Color(0.45f, 0.95f, 1f, 1f),
                    false, false, 0f
                )
                {
                    attacker = attacker != null ? attacker.gameObject : null
                };

                _stuckTarget.TakeHit(arrivalAttack, CombatZone.Mid, pos, hitDir);

                float baseAngle = Mathf.Atan2(hitDir.y, hitDir.x) * Mathf.Rad2Deg;
                MagicFeedbackVfx.PlayKunaiArrivalImpact(isEnemy: true);
                MagicFeedbackVfx.SpawnSlashStreak(pos, baseAngle + 35f, new Color(0.45f, 0.96f, 1f, 0.95f), 2.5f, 0.24f, 0.17f, 134);
                MagicFeedbackVfx.SpawnSlashStreak(pos, baseAngle - 35f, new Color(1f, 0.90f, 0.35f, 0.95f), 2.5f, 0.24f, 0.17f, 134);
                MagicFeedbackVfx.SpawnPulseRing(pos, new Color(0.45f, 0.95f, 1f, 0.95f), 0.35f, 2.6f, 0.26f, 132);
                MagicFeedbackVfx.SpawnPulseRing(pos, new Color(1f, 0.88f, 0.32f, 0.9f), 0.2f, 1.9f, 0.20f, 131);
                MagicFeedbackVfx.SpawnBurstParticles(pos, new Color(0.55f, 0.96f, 1f, 0.95f), 12, 2.5f, 6.2f, 0.34f, 0.14f, 133);
                MagicFeedbackVfx.SpawnScreenFlash(new Color(0.45f, 0.95f, 1f, 0.13f), 0.14f);

                if (SoundManager.Instance != null)
                {
                    SoundManager.Instance.PlayEnemyHit();
                }
            }
            else
            {
                MagicFeedbackVfx.PlayKunaiArrivalImpact(isEnemy: false);
                MagicFeedbackVfx.SpawnPulseRing(pos, new Color(1f, 0.88f, 0.32f, 0.95f), 0.3f, 2.2f, 0.24f, 130);
                MagicFeedbackVfx.SpawnBurstParticles(pos, new Color(0.65f, 0.96f, 1f, 0.95f), 10, 2.0f, 5.2f, 0.34f, 0.13f, 131);
            }

            Destroy(gameObject);
        }

        private void DissolveAndDestroy()
        {
            if (_isDisposing) return;
            _isDisposing = true;

            Vector3 pos = transform.position;
            MagicFeedbackVfx.SpawnBurstParticles(pos, new Color(0.55f, 0.92f, 1f, 0.75f), 6, 1.0f, 3.0f, 0.28f, 0.10f, 120);
            Destroy(gameObject);
        }

        private void FixedUpdate()
        {
            if (IsStuck || _isDisposing) return;

            float step = _speed * Time.fixedDeltaTime;
            Vector2 nextPos = _prevPos + _direction * step;
            Vector2 delta = nextPos - _prevPos;
            float dist = delta.magnitude;

            if (dist > 0.0001f)
            {
                RaycastHit2D[] hits = Physics2D.RaycastAll(_prevPos, delta / dist, dist);
                if (hits != null && hits.Length > 0)
                {
                    Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    for (int i = 0; i < hits.Length; i++)
                    {
                        RaycastHit2D h = hits[i];
                        if (TryHandleHit(h))
                        {
                            return;
                        }
                    }
                }
            }

            transform.position = new Vector3(nextPos.x, nextPos.y, 0f);
            _prevPos = nextPos;
            _traveledDistance += step;

            if (_traveledDistance >= _maxDistance)
            {
                DissolveAndDestroy();
            }
        }

        private void Update()
        {
            if (!IsStuck || _isDisposing) return;

            if (_stuckEntity != null && (_stuckEntity.IsDead || _stuckEntity.gameObject == null || !_stuckEntity.gameObject.activeInHierarchy))
            {
                DissolveAndDestroy();
                return;
            }

            _stuckElapsed += Time.deltaTime;
            if (_stuckElapsed >= _stuckLifetime)
            {
                DissolveAndDestroy();
                return;
            }

            if (_shinobiSeal != null)
            {
                _shinobiSeal.transform.rotation = Quaternion.identity;
                float remain = _stuckLifetime - _stuckElapsed;
                bool expiring = remain < 2.5f;
                float speed = expiring ? 14f : 5.5f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * speed);
                _shinobiSeal.SetState(IsStuckInEnemy, expiring, pulse);
            }
        }

        private bool TryHandleHit(RaycastHit2D hit)
        {
            Collider2D c = hit.collider;
            if (c == null) return false;
            if (_owner != null && (c.transform == _owner || c.transform.IsChildOf(_owner))) return false;
            if (c.GetComponentInParent<PlayerHealth2D>() != null) return false;

            var hurtbox = c.GetComponent<CombatHurtbox2D>();
            IHurtboxTarget2D target = c.GetComponent<IHurtboxTarget2D>() ?? c.GetComponentInParent<IHurtboxTarget2D>();

            if (c.isTrigger && hurtbox == null && target == null)
            {
                return false;
            }

            if (target != null)
            {
                ICombatEntity2D entity = c.GetComponentInParent<ICombatEntity2D>();
                if (entity != null && entity.IsDead) return false;

                EmbedIntoTarget(hit.point, target, entity, c);
                return true;
            }

            if (!c.isTrigger && ((1 << c.gameObject.layer) & _solidMask.value) != 0)
            {
                EmbedIntoWall(hit.point, hit.normal, c);
                return true;
            }

            return false;
        }

        private void EmbedIntoTarget(Vector2 hitPoint, IHurtboxTarget2D target, ICombatEntity2D entity, Collider2D hitCol)
        {
            IsStuck = true;
            transform.position = new Vector3(hitPoint.x, hitPoint.y, 0f);
            if (_trail != null) _trail.emitting = false;

            var kunaiAttack = new AttackConfig(
                "Бросок куная",
                CombatZone.Mid,
                Vector2.zero,
                new Vector2(0.6f, 0.4f),
                0.01f, 0.05f, 0.05f,
                _damage,
                new Vector2(2.5f, 0.5f),
                new Color(1f, 0.86f, 0.25f, 1f),
                false, false, 0f
            )
            {
                attacker = _owner != null ? _owner.gameObject : null
            };

            _stuckTarget = target;
            target.TakeHit(kunaiAttack, CombatZone.Mid, hitPoint, _direction);

            if (entity != null && !entity.IsDead && entity.gameObject != null)
            {
                _stuckEntity = entity;
                _stuckEntityCol = entity.gameObject.GetComponent<Collider2D>() ?? hitCol;
                transform.SetParent(entity.transform, true);
                ActivateBeacon(new Color(1f, 0.85f, 0.25f, 0.95f));
                CombatFloatingText.Spawn(hitPoint + Vector2.up * 0.8f, "МЕТКА!", new Color(1f, 0.88f, 0.30f, 1f), 0.75f, 0.65f, 0.07f, 36);
            }
            else
            {
                // Если цель умерла от самого броска или это разрушаемый объект — просто остаёмся в точке попадания на короткое время
                ActivateBeacon(new Color(0.45f, 0.92f, 1f, 0.9f));
            }

            MagicFeedbackVfx.PlayKunaiStick(inEnemy: true);
            MagicFeedbackVfx.ShakeCamera(0.08f, 0.10f);
            float dirAngle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            MagicShinobiSealEffect.SpawnBladeCrossBurst(hitPoint, new Color(1f, 0.86f, 0.25f, 1f), new Color(0.28f, 0.96f, 0.88f, 1f), 1.35f, 130);
            MagicFeedbackVfx.SpawnDynamicLightFlash(hitPoint, new Color(0.95f, 0.85f, 0.35f, 1f), 3.8f, 1.5f, 0.20f);
            MagicFeedbackVfx.SpawnSlashStreak(hitPoint, dirAngle, new Color(1f, 0.88f, 0.35f, 0.92f), 1.8f, 0.18f, 0.14f, 132);
            MagicFeedbackVfx.SpawnPulseRing(hitPoint, new Color(1f, 0.88f, 0.3f, 0.9f), 0.25f, 1.8f, 0.22f, 130);
            MagicFeedbackVfx.SpawnBurstParticles(hitPoint, new Color(1f, 0.85f, 0.35f, 0.95f), 10, 1.8f, 4.8f, 0.28f, 0.11f, 131);

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayEnemyHit();
            }
        }

        private void EmbedIntoWall(Vector2 hitPoint, Vector2 hitNormal, Collider2D wallCol)
        {
            IsStuck = true;
            _stuckNormal = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : -_direction;
            Vector2 embedPos = hitPoint - _direction * 0.08f;
            transform.position = new Vector3(embedPos.x, embedPos.y, 0f);
            if (_trail != null) _trail.emitting = false;

            if (wallCol != null)
            {
                transform.SetParent(wallCol.transform, true);
            }

            ActivateBeacon(new Color(0.45f, 0.92f, 1f, 0.9f));
            MagicFeedbackVfx.PlayKunaiStick(inEnemy: false);
            MagicShinobiSealEffect.SpawnBladeCrossBurst(hitPoint, new Color(0.28f, 0.96f, 0.86f, 1f), new Color(0.92f, 0.98f, 1f, 1f), 1.15f, 130);
            MagicFeedbackVfx.SpawnDynamicLightFlash(hitPoint, new Color(0.35f, 0.95f, 0.85f, 1f), 3.2f, 1.3f, 0.18f);
            MagicFeedbackVfx.SpawnPulseRing(hitPoint, new Color(0.45f, 0.92f, 1f, 0.88f), 0.22f, 1.6f, 0.22f, 130);
            MagicFeedbackVfx.SpawnBurstParticles(hitPoint, new Color(0.65f, 0.96f, 1f, 0.9f), 9, 1.5f, 4.2f, 0.26f, 0.10f, 131);

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlayBlockHit();
            }
        }

        private void ActivateBeacon(Color color)
        {
            if (_shinobiSeal == null)
            {
                _shinobiSeal = MagicShinobiSealEffect.CreatePersistent(
                    transform.position,
                    transform,
                    scale: IsStuckInEnemy ? 0.96f : 0.82f,
                    sortingOrder: 110);
                _shinobiSeal.transform.rotation = Quaternion.identity;
            }
        }

        private void BuildVisuals()
        {
            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();
            _kunaiSr = gameObject.AddComponent<SpriteRenderer>();
            _kunaiSr.sharedMaterial = glowMat;
            _kunaiSr.sprite = _kunaiSprite;
            _kunaiSr.color = new Color(1.1f, 1.1f, 1.1f, 1f);
            _kunaiSr.sortingOrder = 112;
            transform.localScale = new Vector3(0.95f, 0.95f, 1f);

            MagicFeedbackVfx.AttachPointLight2D(gameObject, new Color(0.45f, 0.96f, 0.85f, 1f), 2.5f, 1.0f, out _, out _);

            var trailObj = new GameObject("KunaiTrail");
            trailObj.transform.SetParent(transform, false);
            _trail = trailObj.AddComponent<TrailRenderer>();
            _trail.time = 0.20f;
            _trail.minVertexDistance = 0.03f;
            _trail.startWidth = 0.16f;
            _trail.endWidth = 0.01f;
            _trail.sortingOrder = 111;
            _trail.sharedMaterial = glowMat;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.receiveShadows = false;
            _trail.numCapVertices = 3;

            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.92f, 0.45f), 0f),
                    new GradientColorKey(new Color(0.28f, 0.95f, 0.85f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.90f, 0f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            _trail.colorGradient = grad;
        }

        private static void EnsureAssets()
        {
            if (_kunaiSprite == null) _kunaiSprite = CreateKunaiSprite();
        }

        private static Sprite CreateKunaiSprite()
        {
            const int w = 64;
            const int h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color col = Color.clear;
                    float dy = Mathf.Abs(y - cy);

                    // Остриё куная (правая часть x: 26..61)
                    if (x >= 26 && x <= 61)
                    {
                        float halfThick = x < 34
                            ? Mathf.Lerp(1.5f, 6.2f, (x - 26f) / 8f)
                            : Mathf.Lerp(6.2f, 0.2f, (x - 34f) / 27f);
                        if (dy <= halfThick)
                        {
                            bool edge = dy >= halfThick - 1.35f;
                            col = edge
                                ? new Color(0.55f, 0.94f, 1f, 1f)
                                : (y >= cy ? new Color(0.96f, 0.98f, 1f, 1f) : new Color(0.75f, 0.82f, 0.92f, 1f));
                        }
                    }
                    // Рукоять (x: 11..25)
                    else if (x >= 11 && x < 26 && dy <= 1.85f)
                    {
                        col = (x % 4 < 2)
                            ? new Color(0.95f, 0.78f, 0.22f, 1f)
                            : new Color(0.18f, 0.20f, 0.28f, 1f);
                    }
                    // Кольцо на конце (центр x = 7, y = cy)
                    else
                    {
                        float ringDist = Vector2.Distance(new Vector2(x, y), new Vector2(7f, cy));
                        if (ringDist >= 2.2f && ringDist <= 4.6f)
                        {
                            col = new Color(1f, 0.86f, 0.28f, 1f);
                        }
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 48f);
        }
    }
}
