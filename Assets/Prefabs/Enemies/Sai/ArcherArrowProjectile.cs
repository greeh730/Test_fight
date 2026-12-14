// Assets/Prefabs/Enemies/Sai/ArcherArrowProjectile.cs
using UnityEngine;
using Combat.Common;
using Combat.Player;

namespace Combat
{
    /// <summary>
    /// Снаряд стрелы лучника:
    /// - Полёт с лёгкой гравитационной дугой (ballistic arc) и автоповоротом по вектору скорости.
    /// - Настроенный шлейф (TrailRenderer).
    /// - Защита от пролёта сквозь стены/игрока (Linecast sweep + OnTriggerEnter2D).
    /// - Возможность отбить стрелу взмахом меча (SwordHitbox).
    /// - Втыкание в препятствия с плавным исчезновением.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArcherArrowProjectile : MonoBehaviour, IHurtboxTarget2D
    {
        [Header("--- Баланс и физика полёта ---")]
        [SerializeField] private float damage = 18f;
        [SerializeField] private float gravity = 7.5f;
        [SerializeField] private float maxLifetime = 4.0f;
        [SerializeField] private float stickDuration = 1.5f;
        [SerializeField] private Vector2 knockbackForce = new Vector2(5.5f, 2.2f);
        [SerializeField] private bool canBeDeflectedBySword = true;

        [Header("--- Трейл и визуал стрелы ---")]
        [SerializeField] private Color trailStartColor = new Color(1.0f, 0.88f, 0.45f, 0.95f);
        [SerializeField] private Color trailEndColor = new Color(1.0f, 0.55f, 0.15f, 0.0f);
        [SerializeField] private float trailTime = 0.22f;
        [SerializeField] private float trailStartWidth = 0.14f;

        [Header("--- Слои столкновений ---")]
        [SerializeField] private LayerMask solidGroundLayers = ~0;

        private Transform _shooter;
        private Vector2 _velocity;
        private float _lifeTimer;
        private float _stickTimer;
        private bool _isStuck;
        private bool _hasConsumed;
        private bool _isDeflected;

        private SpriteRenderer _sr;
        private Rigidbody2D _rb;
        private BoxCollider2D _col;
        private TrailRenderer _trail;

        private static Sprite _cachedArrowSprite;
        private static Material _cachedTrailMaterial;

        private void Reset()
        {
            EnsureComponents();
        }

        private void Awake()
        {
            EnsureComponents();
        }

        public void EnsureComponents()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            if (_sr.sprite == null)
            {
                _sr.sprite = GetOrCreateArrowSprite();
            }
            _sr.sortingOrder = 25;

            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody2D>();
            _rb.bodyType = RigidbodyType2D.Kinematic;
            _rb.gravityScale = 0f;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            if (_col == null) _col = GetComponent<BoxCollider2D>();
            if (_col == null) _col = gameObject.AddComponent<BoxCollider2D>();
            _col.isTrigger = true;
            _col.size = new Vector2(0.85f, 0.22f);

            if (_trail == null) _trail = GetComponent<TrailRenderer>();
            if (_trail == null) _trail = gameObject.AddComponent<TrailRenderer>();
            ConfigureTrail(_trail, trailStartColor, trailEndColor);
        }

        private void ConfigureTrail(TrailRenderer trail, Color startCol, Color endCol)
        {
            if (trail == null) return;
            trail.time = trailTime;
            trail.startWidth = trailStartWidth;
            trail.endWidth = 0.01f;
            trail.minVertexDistance = 0.05f;
            trail.sortingOrder = 24;
            trail.emitting = true;

            if (_cachedTrailMaterial == null)
            {
                Shader s = Shader.Find("Sprites/Default");
                if (s != null) _cachedTrailMaterial = new Material(s);
            }
            if (_cachedTrailMaterial != null && trail.sharedMaterial == null)
            {
                trail.sharedMaterial = _cachedTrailMaterial;
            }

            var grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(startCol, 0f),
                    new GradientColorKey(endCol, 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(startCol.a, 0f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            trail.colorGradient = grad;
        }

        public void Initialize(Transform shooterTransform, Vector2 initialVelocity, float arrowDamage, float arrowGravity, Vector2 knockback)
        {
            EnsureComponents();

            _shooter = shooterTransform;
            _velocity = initialVelocity;
            damage = Mathf.Max(0f, arrowDamage);
            gravity = Mathf.Max(0f, arrowGravity);
            knockbackForce = knockback;
            _lifeTimer = 0f;
            _stickTimer = 0f;
            _isStuck = false;
            _hasConsumed = false;
            _isDeflected = false;

            if (_col != null) _col.enabled = true;
            if (_sr != null) _sr.color = Color.white;
            if (_trail != null)
            {
                ConfigureTrail(_trail, trailStartColor, trailEndColor);
                _trail.Clear();
                _trail.emitting = true;
            }

            UpdateRotation();
        }

        private void FixedUpdate()
        {
            if (_hasConsumed) return;

            if (_isStuck)
            {
                _stickTimer += Time.fixedDeltaTime;
                if (_sr != null && stickDuration > 0.4f && _stickTimer > stickDuration - 0.4f)
                {
                    float alpha = Mathf.Clamp01((stickDuration - _stickTimer) / 0.4f);
                    _sr.color = new Color(1f, 1f, 1f, alpha);
                }
                if (_stickTimer >= stickDuration)
                {
                    Destroy(gameObject);
                }
                return;
            }

            _lifeTimer += Time.fixedDeltaTime;
            if (_lifeTimer >= maxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            Vector2 currentPos = transform.position;
            _velocity.y -= gravity * Time.fixedDeltaTime;
            Vector2 nextPos = currentPos + _velocity * Time.fixedDeltaTime;

            RaycastHit2D[] hits = Physics2D.LinecastAll(currentPos, nextPos);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D col = hits[i].collider;
                if (col == null) continue;
                if (HandleCollision(col, hits[i].point))
                {
                    return;
                }
            }

            transform.position = new Vector3(nextPos.x, nextPos.y, transform.position.z);
            UpdateRotation();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_hasConsumed || _isStuck || other == null) return;
            Vector2 hitPoint = other.ClosestPoint(transform.position);
            HandleCollision(other, hitPoint);
        }

        private bool HandleCollision(Collider2D other, Vector2 hitPoint)
        {
            if (other == null) return false;
            if (other.gameObject == gameObject) return false;

            if (!_isDeflected && _shooter != null && (other.transform == _shooter || other.transform.IsChildOf(_shooter)))
            {
                return false;
            }

            if (other.isTrigger)
            {
                if (!_isDeflected)
                {
                    if (Magic.EtherealSpell.IsPlayerEthereal) return false;
                    var pHealth = other.GetComponent<PlayerHealth2D>() ?? other.GetComponentInParent<PlayerHealth2D>();
                    if (pHealth != null)
                    {
                        HitPlayer(pHealth, hitPoint);
                        return true;
                    }
                }
                else
                {
                    var enemy = other.GetComponent<EnemyAIController2D>() ?? other.GetComponentInParent<EnemyAIController2D>();
                    if (enemy != null)
                    {
                        HitEnemy(enemy, hitPoint);
                        return true;
                    }
                }
                return false;
            }

            if (!_isDeflected)
            {
                if (Magic.EtherealSpell.IsPlayerEthereal) return false;
                var playerHealth = other.GetComponent<PlayerHealth2D>() ?? other.GetComponentInParent<PlayerHealth2D>();
                if (playerHealth != null)
                {
                    HitPlayer(playerHealth, hitPoint);
                    return true;
                }
            }
            else
            {
                var enemy = other.GetComponent<EnemyAIController2D>() ?? other.GetComponentInParent<EnemyAIController2D>();
                if (enemy != null)
                {
                    HitEnemy(enemy, hitPoint);
                    return true;
                }

                var dummy = other.GetComponent<CombatDummy2D>() ?? other.GetComponentInParent<CombatDummy2D>();
                if (dummy != null)
                {
                    HitDummy(dummy, hitPoint);
                    return true;
                }
            }

            if (!_isDeflected && (other.GetComponentInParent<EnemyAIController2D>() != null || other.GetComponentInParent<CombatDummy2D>() != null))
            {
                return false;
            }

            if (((1 << other.gameObject.layer) & solidGroundLayers.value) != 0)
            {
                StickIntoSurface(hitPoint);
                return true;
            }

            return false;
        }

        private void HitPlayer(PlayerHealth2D playerHealth, Vector2 hitPoint)
        {
            if (playerHealth == null || playerHealth.IsDead) return;

            _hasConsumed = true;
            Vector2 dir = _velocity.sqrMagnitude > 0.01f ? _velocity.normalized : Vector2.left;

            var attackConfig = new AttackConfig(
                "Выстрел лучника",
                CombatZone.Mid,
                Vector2.zero,
                new Vector2(0.8f, 0.3f),
                0.05f,
                0.1f,
                0.1f,
                damage,
                knockbackForce,
                new Color(1f, 0.75f, 0.2f, 1f)
            )
            {
                attacker = _shooter != null ? _shooter.gameObject : gameObject
            };

            playerHealth.TakeHit(attackConfig, CombatZone.Mid, hitPoint, dir);
            CombatHitSparks.SpawnWhiteSparks(hitPoint, -dir, 10);

            CleanupAndDestroy();
        }

        private void HitEnemy(EnemyAIController2D enemy, Vector2 hitPoint)
        {
            if (enemy == null || enemy.IsDead) return;

            _hasConsumed = true;
            Vector2 dir = _velocity.sqrMagnitude > 0.01f ? _velocity.normalized : Vector2.right;
            enemy.TakeDirectDamage(damage * 1.5f, new Vector2(dir.x * 5f, 2.5f));
            CombatHitSparks.SpawnWhiteSparks(hitPoint, -dir, 12);

            CleanupAndDestroy();
        }

        private void HitDummy(CombatDummy2D dummy, Vector2 hitPoint)
        {
            if (dummy == null || dummy.IsDead) return;

            _hasConsumed = true;
            Vector2 dir = _velocity.sqrMagnitude > 0.01f ? _velocity.normalized : Vector2.right;
            var attackConfig = new AttackConfig("Отражённая стрела", CombatZone.Mid, Vector2.zero, Vector2.one * 0.4f, 0.02f, 0.05f, 0.05f, damage * 1.5f, knockbackForce, Color.cyan);
            dummy.TakeHit(attackConfig, CombatZone.Mid, hitPoint, dir);
            CombatHitSparks.SpawnWhiteSparks(hitPoint, -dir, 10);

            CleanupAndDestroy();
        }

        private void StickIntoSurface(Vector2 hitPoint)
        {
            _isStuck = true;
            _stickTimer = 0f;
            _velocity = Vector2.zero;

            transform.position = new Vector3(hitPoint.x, hitPoint.y, transform.position.z);
            if (_col != null) _col.enabled = false;
            if (_trail != null) _trail.emitting = false;

            CombatHitSparks.SpawnWhiteSparks(hitPoint, -transform.right, 5);
        }

        private void CleanupAndDestroy()
        {
            if (_col != null) _col.enabled = false;
            if (_sr != null) _sr.enabled = false;
            if (_trail != null)
            {
                _trail.emitting = false;
                Destroy(gameObject, trailTime);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public void TakeHit(AttackConfig attack, CombatZone hitZone, Vector2 hitPoint, Vector2 knockbackDirection)
        {
            if (!canBeDeflectedBySword || _hasConsumed || _isStuck || _isDeflected) return;

            _isDeflected = true;
            _lifeTimer = 0f;
            _velocity = -_velocity * 1.25f;
            if (_velocity.sqrMagnitude < 16f)
            {
                _velocity = (knockbackDirection.sqrMagnitude > 0.01f ? knockbackDirection.normalized : Vector2.right) * 18f;
            }
            UpdateRotation();

            Color cyanTrailStart = new Color(0.35f, 0.95f, 1.0f, 1.0f);
            Color cyanTrailEnd = new Color(0.2f, 0.7f, 1.0f, 0.0f);
            ConfigureTrail(_trail, cyanTrailStart, cyanTrailEnd);

            CombatHitSparks.SpawnWhiteSparks(transform.position, _velocity.normalized, 10);
            CombatFloatingText.Spawn(transform.position + Vector3.up * 0.45f, "ОТРАЖЕНО!", new Color(0.35f, 0.95f, 1f, 1f), 0.75f);
            global::FocusManager.Instance?.NotifyParry();
        }

        private void UpdateRotation()
        {
            if (_velocity.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        private static Sprite GetOrCreateArrowSprite()
        {
            if (_cachedArrowSprite != null) return _cachedArrowSprite;

            const int w = 48;
            const int h = 14;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color shaft = new Color(0.62f, 0.40f, 0.20f, 1f);
            Color tip = new Color(0.95f, 0.95f, 1.0f, 1f);
            Color tipEdge = new Color(1.0f, 0.80f, 0.25f, 1f);
            Color fletch = new Color(0.92f, 0.28f, 0.22f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            for (int x = 4; x <= 38; x++)
            {
                tex.SetPixel(x, 6, shaft);
                tex.SetPixel(x, 7, shaft);
            }

            for (int x = 1; x <= 9; x++)
            {
                int spread = (9 - x) / 2 + 1;
                for (int dy = 1; dy <= spread; dy++)
                {
                    if (7 + dy < h) tex.SetPixel(x, 7 + dy, fletch);
                    if (6 - dy >= 0) tex.SetPixel(x, 6 - dy, fletch);
                }
            }

            for (int x = 37; x < w; x++)
            {
                int halfH = Mathf.Max(0, (w - 1 - x) / 2);
                for (int dy = -halfH; dy <= halfH; dy++)
                {
                    int py = 6 + dy;
                    if (py >= 0 && py < h)
                    {
                        bool isEdge = (Mathf.Abs(dy) == halfH);
                        tex.SetPixel(x, py, isEdge ? tipEdge : tip);
                    }
                }
            }

            tex.Apply();
            _cachedArrowSprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 44f);
            _cachedArrowSprite.name = "ArcherArrow_Procedural";
            return _cachedArrowSprite;
        }
    }
}
