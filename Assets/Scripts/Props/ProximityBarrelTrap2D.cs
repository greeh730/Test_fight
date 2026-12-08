// Assets/Scripts/Props/ProximityBarrelTrap2D.cs
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Common;

namespace Combat.Props
{
    /// <summary>
    /// Разрушаемая платформа-ловушка: при первом приближении игрока сверху падает бочка,
    /// доходит до визуального контакта с платформой и разрушает её.
    /// Полностью кинематическая (без Rigidbody/физики), бочка не имеет коллайдера,
    /// поэтому не толкает, не блокирует и не ранит игрока. Срабатывает один раз.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProximityBarrelTrap2D : MonoBehaviour
    {
        [Header("Триггер (одноразовый)")]
        [Tooltip("Радиус вокруг платформы, при входе в который игрок запускает падение")]
        [SerializeField] private float proximityRadius = 3.2f;

        [Tooltip("Игрок должен находиться не ниже уровня платформы (не срабатывает из-под неё)")]
        [SerializeField] private bool requirePlayerAtOrAboveSurface = true;

        [Header("Бочка (только визуал)")]
        [Tooltip("Спрайт бочки (например barrel_wood из префаба DestructibleBarrel). Пусто = белый прямоугольник.")]
        [SerializeField] private Sprite barrelSprite;

        [Tooltip("Масштаб бочки")]
        [SerializeField] private float barrelScale = 1f;

        [Tooltip("Высота старта над верхней гранью платформы")]
        [SerializeField] private float dropHeight = 3.5f;

        [Tooltip("Начальная скорость падения")]
        [SerializeField] private float fallSpeed = 4.5f;

        [Tooltip("Ускорение падения (0 = равномерное)")]
        [SerializeField] private float fallAcceleration = 14f;

        [Tooltip("Порядок сортировки спрайта бочки")]
        [SerializeField] private int barrelSortingOrder = 25;

        [Header("Разрушение платформы")]
        [Tooltip("Разрушать платформу при касании бочки")]
        [SerializeField] private bool breakPlatform = true;

        [Tooltip("Отключать коллайдеры платформы при разрушении")]
        [SerializeField] private bool disableCollidersOnBreak = true;

        [Tooltip("Скрывать спрайты платформы при разрушении")]
        [SerializeField] private bool hideRenderersOnBreak = true;

        [Tooltip("Задержка между касанием бочки и разрушением платформы")]
        [SerializeField] private float breakDelay = 0.05f;

        [Header("Осколки (необязательный визуальный фидбек)")]
        [SerializeField] private bool spawnDebris = true;
        [SerializeField] private int debrisCount = 8;
        [SerializeField] private Color debrisColor = new Color(0.55f, 0.36f, 0.2f, 1f);

        [Header("Интеграция")]
        [Tooltip("Поверхность, о которую разбивается бочка. Пусто = коллайдер этой платформы.")]
        [SerializeField] private Collider2D impactSurface;

        [Tooltip("Создать BoxCollider2D по границам спрайтов, если коллайдера нет")]
        [SerializeField] private bool autoCreateCollider = true;

        public event Action Triggered;
        public event Action BarrelImpact;
        public event Action PlatformBroken;

        public bool IsTriggered { get; private set; }
        public bool IsBarrelFalling { get; private set; }
        public bool IsPlatformBroken { get; private set; }

        /// <summary>Тестовый шов: отключает создание осколков.</summary>
        public bool DebrisEnabled { get => spawnDebris; set => spawnDebris = value; }

        public GameObject BarrelVisual => _barrelGo;
        public Collider2D PlatformCollider => _platformCollider;
        public float ProximityRadius { get => proximityRadius; set => proximityRadius = Mathf.Max(0.05f, value); }
        public float DropHeight { get => dropHeight; set => dropHeight = Mathf.Max(0.05f, value); }
        public float FallSpeed { get => fallSpeed; set => fallSpeed = Mathf.Max(0f, value); }
        public Sprite BarrelSprite { get => barrelSprite; set => barrelSprite = value; }
        public Collider2D ImpactSurface { get => impactSurface; set => impactSurface = value; }

        private Transform _player;
        private Collider2D _platformCollider;
        private SpriteRenderer[] _platformRenderers = Array.Empty<SpriteRenderer>();
        private GameObject _barrelGo;
        private SpriteRenderer _barrelSr;
        private float _barrelHalfHeight;
        private float _surfaceTop;
        private float _velocity;
        private float _impactTimer = -1f;
        private float _playerSearchTimer;
        private bool _initialized;

        private void Awake()
        {
            Initialize();
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и напрямую из тестов.</summary>
        public void Initialize(Transform playerOverride = null)
        {
            if (_initialized)
            {
                if (playerOverride != null) _player = playerOverride;
                return;
            }
            _initialized = true;

            if (playerOverride != null) _player = playerOverride;

            _platformCollider = impactSurface != null ? impactSurface : GetComponent<Collider2D>();
            if (_platformCollider == null) _platformCollider = GetComponentInChildren<Collider2D>(true);
            if (_platformCollider == null && autoCreateCollider)
            {
                _platformCollider = PropBreakFx.CreateFittedCollider(gameObject);
            }

            _platformRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            _surfaceTop = _platformCollider != null ? _platformCollider.bounds.max.y : transform.position.y;

            CreateBarrel();
        }

        /// <summary>Продвижение симуляции. Вызывается из Update; в тестах — вручную.</summary>
        public void Tick(float deltaTime)
        {
            if (IsPlatformBroken || deltaTime <= 0f) return;

            if (!IsTriggered)
            {
                if (!TryDetectPlayer(deltaTime)) return;
                IsTriggered = true;
                IsBarrelFalling = true;
                Triggered?.Invoke();
            }

            if (_barrelGo == null) return;

            if (_impactTimer >= 0f)
            {
                _impactTimer -= deltaTime;
                if (_impactTimer <= 0f) BreakPlatformNow();
                return;
            }

            _velocity += fallAcceleration * deltaTime;
            _barrelGo.transform.position += Vector3.down * (_velocity * deltaTime);

            float bottom = _barrelGo.transform.position.y - _barrelHalfHeight;
            if (bottom <= _surfaceTop)
            {
                OnBarrelContact();
            }
        }

        /// <summary>Тестовый шов / ручной запуск падения.</summary>
        public void TriggerDrop()
        {
            if (IsTriggered || IsPlatformBroken) return;
            IsTriggered = true;
            IsBarrelFalling = true;
            Triggered?.Invoke();
        }

        private bool TryDetectPlayer(float deltaTime)
        {
            if (_player == null)
            {
                _playerSearchTimer -= deltaTime;
                if (_playerSearchTimer > 0f) return false;
                _playerSearchTimer = 0.5f;

                var playerGo = GameObject.FindWithTag("Player");
                if (playerGo != null) _player = playerGo.transform;
            }
            if (_player == null) return false;

            Vector3 p = _player.position;
            if (requirePlayerAtOrAboveSurface && p.y < _surfaceTop - 0.25f) return false;

            return Vector2.Distance(transform.position, p) <= proximityRadius;
        }

        private void CreateBarrel()
        {
#if UNITY_EDITOR
            if (barrelSprite == null)
            {
                // Удобный дефолт для сцены: тот же спрайт, что у префаба DestructibleBarrel.
                barrelSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Props/barrel_wood.png");
            }
#endif
            _barrelGo = new GameObject("FallingBarrel");
            MoveToOwnerScene(_barrelGo);
            _barrelGo.transform.localScale = Vector3.one * Mathf.Max(0.05f, barrelScale);

            _barrelSr = _barrelGo.AddComponent<SpriteRenderer>();
            _barrelSr.sprite = barrelSprite != null ? barrelSprite : CombatSprites.WhiteBox;
            _barrelSr.sortingOrder = barrelSortingOrder;

            _barrelHalfHeight = _barrelSr.bounds.extents.y;
            _barrelGo.transform.position = new Vector3(
                transform.position.x,
                _surfaceTop + dropHeight + _barrelHalfHeight,
                transform.position.z);

            _velocity = Mathf.Max(0f, fallSpeed);
        }

        private void OnBarrelContact()
        {
            _barrelGo.transform.position = new Vector3(
                _barrelGo.transform.position.x,
                _surfaceTop + _barrelHalfHeight,
                _barrelGo.transform.position.z);

            IsBarrelFalling = false;
            BarrelImpact?.Invoke();

            if (spawnDebris)
            {
                PropBreakFx.SpawnDebris(_barrelGo.transform.position, debrisColor, debrisCount, 0.35f);
            }
            if (_barrelSr != null) _barrelSr.enabled = false;

            if (!breakPlatform)
            {
                _impactTimer = -1f;
                DestroyBarrel();
                return;
            }

            _impactTimer = Mathf.Max(0f, breakDelay);
            if (_impactTimer <= 0f) BreakPlatformNow();
        }

        private void BreakPlatformNow()
        {
            _impactTimer = -1f;
            if (IsPlatformBroken) return;
            IsPlatformBroken = true;

            if (disableCollidersOnBreak)
            {
                foreach (var col in GetComponentsInChildren<Collider2D>(true))
                {
                    if (col != null) col.enabled = false;
                }
            }

            if (hideRenderersOnBreak)
            {
                foreach (var r in _platformRenderers)
                {
                    if (r != null) r.enabled = false;
                }
            }

            if (spawnDebris)
            {
                PropBreakFx.SpawnDebris(
                    new Vector3(transform.position.x, _surfaceTop, transform.position.z),
                    debrisColor,
                    Mathf.Max(4, debrisCount),
                    0.6f);
            }

            DestroyBarrel();
            PlatformBroken?.Invoke();
        }

        private void DestroyBarrel()
        {
            if (_barrelGo == null) return;
            if (Application.isPlaying) Destroy(_barrelGo, 0.05f);
            else DestroyImmediate(_barrelGo);
            _barrelGo = null;
        }

        private void MoveToOwnerScene(GameObject go)
        {
            if (go.scene != gameObject.scene)
            {
                SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, proximityRadius);
        }
    }
}
