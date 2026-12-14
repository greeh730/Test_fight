using System;
using UnityEngine;
using Combat.Player;

namespace Combat.Props
{
    /// <summary>
    /// Физическая частица валюты Архе: при выпадении разлетается в разные стороны,
    /// отскакивает от пола/стен, а при приближении игрока плавно притягивается и всасывается в него.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArcheParticlePickup : MonoBehaviour
    {
        public static int CollectedArche { get; private set; }
        public static event Action<int, int> OnArcheChanged;

        public static bool TrySpend(int price)
        {
            if (price <= 0 || CollectedArche < price) return false;
            CollectedArche -= price;
            OnArcheChanged?.Invoke(-price, CollectedArche);
            return true;
        }

        public static void RestoreBalance(int balance)
        {
            int previous = CollectedArche;
            CollectedArche = Mathf.Max(0, balance);
            if (CollectedArche != previous) OnArcheChanged?.Invoke(CollectedArche - previous, CollectedArche);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            CollectedArche = 0;
            OnArcheChanged = null;
        }

        [Header("--- Currency & Pickup ---")]
        [Tooltip("Если выключено, частица не притягивается и не подбирается игроком (удобно для настройки в сцене).")]
        [SerializeField] private bool canBePickedUp = true;
        [SerializeField, Min(1)] private int value = 1;
        public int Value => value;
        [Tooltip("Сколько HP восстанавливает одна частица при подборе. 0 отключает лечение.")]
        [SerializeField, Min(0f)] private float healAmount = 5f;
        [Tooltip("Задержка после спавна, чтобы частицы успели разлететься перед притягиванием.")]
        [SerializeField, Min(0f)] private float pickupDelay = 0.35f;
        [Tooltip("Радиус, в пределах которого частица начинает втягиваться в игрока.")]
        [SerializeField, Min(0.2f)] private float magnetRadius = 3.2f;
        [Tooltip("Дистанция до центра игрока, на которой частица засчитывается и исчезает.")]
        [SerializeField, Min(0.05f)] private float collectRadius = 0.38f;

        public bool CanBePickedUp
        {
            get => canBePickedUp;
            set => canBePickedUp = value;
        }

        [Header("--- Magnet Pull Motion ---")]
        [SerializeField] private float initialPullSpeed = 6.5f;
        [SerializeField] private float pullAcceleration = 28f;
        [SerializeField] private float maxPullSpeed = 24f;

        [Header("--- Scatter & Bounce Physics ---")]
        [SerializeField] private float gravity = 18f;
        [SerializeField] private float colliderRadius = 0.055f;
        [SerializeField] private float groundRestOffset = 0.065f;
        [SerializeField, Range(0f, 0.9f)] private float bounciness = 0.42f;
        [SerializeField] private float bounceStopThreshold = 1.6f;
        [SerializeField, Range(0f, 1f)] private float groundBounceFriction = 0.68f;
        [SerializeField] private float airDragX = 1.4f;

        [Header("--- Floating & Visuals ---")]
        [SerializeField] private float bobbingAmplitude = 0.025f;
        [SerializeField] private float bobbingSpeed = 4.5f;
        [SerializeField] private float pulseScaleAmount = 0.08f;
        [SerializeField] private float pulseSpeed = 5f;
        [SerializeField] private AudioClip pickupSound;

        [Header("--- Trail ---")]
        [SerializeField] private TrailRenderer trailRenderer;
        [SerializeField] private Material trailMaterial;
        [SerializeField] private float trailDuration = 0.16f;
        [SerializeField] private float trailWidth = 0.095f;
        [SerializeField, Range(0f, 1f)] private float trailMaxAlpha = 0.42f;

        private Vector2 _velocity;
        private Vector3 _initialScale = Vector3.one;
        private float _spawnTime;
        private float _phaseOffset;
        private float _restBaseY;
        private float _pullSpeed;
        private bool _isSettled;
        private bool _isBeingAbsorbed;
        private bool _isCollected;
        private float _focusReward;

        private PlayerHealth2D _playerHealth;
        private Collider2D _playerCollider;
        private readonly RaycastHit2D[] _castHits = new RaycastHit2D[8];

        private void Awake()
        {
            _initialScale = transform.localScale;
            _spawnTime = Time.time;
            _phaseOffset = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            EnsureTrailSetup();
        }

        public void Launch(Vector2 initialVelocity)
        {
            _velocity = initialVelocity;
            _isSettled = false;
            _isBeingAbsorbed = false;
            _isCollected = false;
            _spawnTime = Time.time;
            transform.localScale = _initialScale;

            EnsureTrailSetup();
            if (trailRenderer != null)
            {
                trailRenderer.Clear();
                trailRenderer.emitting = true;
            }
        }

        private void Update()
        {
            if (_isCollected) return;

            EnsurePlayerReference();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool playerValid = _playerHealth != null && !_playerHealth.IsDead;
            Vector3 playerCenter = playerValid ? GetPlayerCenter() : Vector3.zero;

            if (!_isBeingAbsorbed)
            {
                UpdateScatterMotion(dt);

                if (trailRenderer != null)
                {
                    trailRenderer.emitting = !_isSettled;
                }

                if (canBePickedUp && playerValid && Time.time - _spawnTime >= pickupDelay)
                {
                    float dist = Vector2.Distance(transform.position, playerCenter);
                    if (dist <= magnetRadius)
                    {
                        _isBeingAbsorbed = true;
                        _isSettled = false;
                        _pullSpeed = Mathf.Max(initialPullSpeed, _velocity.magnitude * 0.6f);
                        if (trailRenderer != null) trailRenderer.emitting = true;
                    }
                }
            }

            if (_isBeingAbsorbed)
            {
                if (!canBePickedUp || !playerValid)
                {
                    _isBeingAbsorbed = false;
                    return;
                }

                if (trailRenderer != null) trailRenderer.emitting = true;

                _pullSpeed = Mathf.Min(maxPullSpeed, _pullSpeed + pullAcceleration * dt);
                Vector3 nextPos = Vector3.MoveTowards(transform.position, playerCenter, _pullSpeed * dt);
                transform.position = nextPos;

                float dist = Vector2.Distance(nextPos, playerCenter);
                float tShrink = Mathf.Clamp01(dist / Mathf.Max(0.1f, magnetRadius));
                transform.localScale = _initialScale * Mathf.Lerp(0.42f, 1.0f, tShrink);

                if (dist <= collectRadius)
                {
                    Collect();
                    return;
                }
            }
            else
            {
                float scalePulse = 1f + Mathf.Sin(Time.time * pulseSpeed + _phaseOffset) * pulseScaleAmount;
                transform.localScale = _initialScale * scalePulse;
            }
        }

        private void UpdateScatterMotion(float dt)
        {
            if (_isSettled)
            {
                float bob = Mathf.Sin((Time.time - _spawnTime) * bobbingSpeed + _phaseOffset) * bobbingAmplitude;
                Vector3 p = transform.position;
                p.y = _restBaseY + bob;
                transform.position = p;
                return;
            }

            _velocity.y -= gravity * dt;
            _velocity.x = Mathf.MoveTowards(_velocity.x, 0f, airDragX * dt);

            Vector2 pos = transform.position;

            // Горизонтальное движение и отскок от статических стен
            float dx = _velocity.x * dt;
            if (Mathf.Abs(dx) > 0.0001f)
            {
                Vector2 dirX = new Vector2(Mathf.Sign(dx), 0f);
                if (TryCastStaticEnvironment(pos, dirX, Mathf.Abs(dx) + colliderRadius, out RaycastHit2D wallHit) &&
                    Mathf.Abs(wallHit.normal.x) > 0.55f)
                {
                    float stopDist = Mathf.Max(0f, wallHit.distance - colliderRadius);
                    pos.x += dirX.x * stopDist;
                    _velocity.x = -_velocity.x * 0.5f;
                }
                else
                {
                    pos.x += dx;
                }
            }

            // Вертикальное движение и приземление/отскок от пола и платформ
            float dy = _velocity.y * dt;
            if (_velocity.y <= 0f)
            {
                float castDist = Mathf.Abs(dy) + groundRestOffset;
                if (TryCastStaticEnvironment(pos, Vector2.down, castDist, out RaycastHit2D groundHit) &&
                    groundHit.normal.y > 0.55f)
                {
                    pos.y = groundHit.point.y + groundRestOffset;
                    if (Mathf.Abs(_velocity.y) > bounceStopThreshold)
                    {
                        _velocity.y = -_velocity.y * bounciness;
                        _velocity.x *= groundBounceFriction;
                    }
                    else
                    {
                        _velocity = Vector2.zero;
                        _isSettled = true;
                        _restBaseY = pos.y;
                    }
                }
                else
                {
                    pos.y += dy;
                }
            }
            else
            {
                if (TryCastStaticEnvironment(pos, Vector2.up, Mathf.Abs(dy) + colliderRadius, out RaycastHit2D ceilHit) &&
                    ceilHit.normal.y < -0.55f)
                {
                    pos.y = ceilHit.point.y - colliderRadius;
                    _velocity.y = 0f;
                }
                else
                {
                    pos.y += dy;
                }
            }

            transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        }

        private bool TryCastStaticEnvironment(Vector2 origin, Vector2 direction, float distance, out RaycastHit2D bestHit)
        {
            bestHit = default;
            var filter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = false
            };

            int count = Physics2D.CircleCast(origin, colliderRadius * 0.75f, direction, filter, _castHits, distance);
            float minDistance = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = _castHits[i];
                Collider2D col = hit.collider;
                if (col == null || col.isTrigger) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (hit.rigidbody != null && hit.rigidbody.bodyType != RigidbodyType2D.Static) continue;

                if (hit.distance < minDistance)
                {
                    minDistance = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }

            return found;
        }

        private void EnsurePlayerReference()
        {
            if (_playerHealth == null)
            {
                _playerHealth = FindAnyObjectByType<PlayerHealth2D>();
                if (_playerHealth != null)
                {
                    _playerCollider = _playerHealth.GetComponent<Collider2D>();
                }
            }
        }

        private Vector3 GetPlayerCenter()
        {
            if (_playerCollider != null && _playerCollider.enabled)
            {
                return _playerCollider.bounds.center;
            }
            return _playerHealth.transform.position + Vector3.up * 0.45f;
        }

        private void Collect()
        {
            if (_isCollected) return;
            _isCollected = true;

            CollectedArche += value;
            if (_focusReward > 0f)
            {
                FocusManager.Instance.AddFocus(_focusReward);
            }
            if (_playerHealth != null && _playerHealth.CurrentHealth < _playerHealth.MaxHealth)
            {
                _playerHealth.Heal(healAmount);
            }
            OnArcheChanged?.Invoke(value, CollectedArche);

            if (trailRenderer != null)
            {
                trailRenderer.emitting = false;
                trailRenderer.autodestruct = true;
                trailRenderer.transform.SetParent(null, true);
                trailRenderer = null;
            }

            if (pickupSound != null)
            {
                AudioSource.PlayClipAtPoint(pickupSound, transform.position, 0.75f);
            }

            Destroy(gameObject);
        }

        public void EnsureTrailSetup()
        {
            if (trailRenderer == null)
            {
                trailRenderer = GetComponentInChildren<TrailRenderer>(true);
            }

            if (trailRenderer == null)
            {
                var trailGo = new GameObject("Trail");
                trailGo.transform.SetParent(transform, false);
                trailGo.transform.localPosition = Vector3.zero;
                trailRenderer = trailGo.AddComponent<TrailRenderer>();
            }

            if (trailMaterial == null)
            {
                Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
                if (unlitShader != null)
                {
                    trailMaterial = new Material(unlitShader);
                }
            }

            if (trailMaterial != null)
            {
                trailRenderer.sharedMaterial = trailMaterial;
            }

            trailRenderer.time = trailDuration;
            trailRenderer.minVertexDistance = 0.03f;
            trailRenderer.numCapVertices = 2;
            trailRenderer.numCornerVertices = 2;
            trailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trailRenderer.receiveShadows = false;
            trailRenderer.sortingLayerName = "Default";
            trailRenderer.sortingOrder = 14;

            var widthCurve = new AnimationCurve(
                new Keyframe(0f, trailWidth),
                new Keyframe(0.6f, trailWidth * 0.42f),
                new Keyframe(1f, 0f)
            );
            trailRenderer.widthCurve = widthCurve;
            trailRenderer.widthMultiplier = 1f;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.92f, 0.35f), 0f),
                    new GradientColorKey(new Color(1.0f, 0.72f, 0.08f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(trailMaxAlpha, 0f),
                    new GradientAlphaKey(trailMaxAlpha * 0.5f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            trailRenderer.colorGradient = gradient;
        }

        public static void SpawnBurst(
            GameObject prefab,
            Vector3 origin,
            int count,
            float minHorizontalSpeed = 2.0f,
            float maxHorizontalSpeed = 5.2f,
            float minVerticalSpeed = 4.6f,
            float maxVerticalSpeed = 7.6f,
            bool canBePickedUp = true,
            float focusRewardPerParticle = 0f)
        {
            if (count <= 0 || prefab == null) return;

            for (int i = 0; i < count; i++)
            {
                float spreadT = count > 1 ? Mathf.Lerp(-1f, 1f, i / (float)(count - 1)) : 0f;
                float jitterT = Mathf.Clamp(spreadT + UnityEngine.Random.Range(-0.22f, 0.22f), -1.15f, 1.15f);
                if (Mathf.Abs(jitterT) < 0.15f && count > 1)
                {
                    jitterT = (i % 2 == 0 ? 1f : -1f) * 0.35f;
                }

                float vx = jitterT * UnityEngine.Random.Range(minHorizontalSpeed, maxHorizontalSpeed);
                float vy = UnityEngine.Random.Range(minVerticalSpeed, maxVerticalSpeed);

                Vector3 offset = new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f), UnityEngine.Random.Range(0f, 0.25f), 0f);
                GameObject instance = Instantiate(prefab, origin + offset, Quaternion.identity);

                var pickup = instance.GetComponent<ArcheParticlePickup>();
                if (pickup == null) pickup = instance.AddComponent<ArcheParticlePickup>();
                pickup.CanBePickedUp = canBePickedUp;
                pickup._focusReward = focusRewardPerParticle;
                pickup.Launch(new Vector2(vx, vy));
            }
        }

        public static int ClearAll()
        {
            var all = FindObjectsByType<ArcheParticlePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int removed = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null)
                {
                    all[i].gameObject.SetActive(false);
                    Destroy(all[i].gameObject);
                    removed++;
                }
            }
            return removed;
        }
    }
}
