// Assets/Scripts/Props/SwordBreakableWall2D.cs
using System;
using UnityEngine;
using Combat.Common;

namespace Combat.Props
{
    /// <summary>
    /// Стена, разрушаемая ТОЛЬКО ударом меча игрока.
    /// Намеренно не реализует IHurtboxTarget2D и не имеет TakeDamage(float),
    /// поэтому магия, снаряды, кунаи и AoE (которые бьют через IHurtboxTarget2D
    /// или SendMessage("TakeDamage")) её не ломают.
    /// Точка входа меча — SendMessage("TakeHit", AttackConfig) из SwordHitbox (fallback-ветка).
    /// </summary>
    [DisallowMultipleComponent]
    public class SwordBreakableWall2D : MonoBehaviour
    {
        [Header("Прочность")]
        [Tooltip("Сколько ударов мечом нужно, чтобы разрушить стену")]
        [SerializeField] private int hitsToBreak = 1;

        [Header("Разрушение")]
        [Tooltip("Отключать коллайдеры стены при разрушении (перестаёт блокировать игрока)")]
        [SerializeField] private bool disableCollidersOnBreak = true;

        [Tooltip("Скрывать спрайты стены при разрушении")]
        [SerializeField] private bool hideRenderersOnBreak = true;

        [Header("Осколки (необязательный визуальный фидбек)")]
        [SerializeField] private bool spawnDebris = true;
        [SerializeField] private int debrisCount = 10;
        [SerializeField] private Color debrisColor = new Color(0.62f, 0.6f, 0.55f, 1f);

        [Header("Интеграция")]
        [Tooltip("Создать BoxCollider2D по границам спрайтов, если коллайдера нет")]
        [SerializeField] private bool autoCreateCollider = true;

        public event Action Broken;

        public bool IsBroken { get; private set; }
        public int HitsTaken { get; private set; }

        /// <summary>Тестовый шов: отключает создание осколков.</summary>
        public bool DebrisEnabled { get => spawnDebris; set => spawnDebris = value; }

        public Collider2D WallCollider => _wallCollider;
        public int HitsToBreak { get => hitsToBreak; set => hitsToBreak = Mathf.Max(1, value); }

        private Collider2D _wallCollider;
        private SpriteRenderer[] _renderers = Array.Empty<SpriteRenderer>();
        private bool _initialized;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и напрямую из тестов.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            _wallCollider = GetComponent<Collider2D>();
            if (_wallCollider == null) _wallCollider = GetComponentInChildren<Collider2D>(true);
            if (_wallCollider == null && autoCreateCollider)
            {
                _wallCollider = PropBreakFx.CreateFittedCollider(gameObject);
            }

            _renderers = GetComponentsInChildren<SpriteRenderer>(true);
        }

        /// <summary>
        /// Единственный канал разрушения: удар меча игрока.
        /// SwordHitbox отправляет этот вызов через SendMessage для целей без IHurtboxTarget2D.
        /// </summary>
        public void TakeHit(AttackConfig attack)
        {
            if (IsBroken) return;

            HitsTaken++;
            if (HitsTaken >= Mathf.Max(1, hitsToBreak))
            {
                BreakWall();
            }
        }

        private void BreakWall()
        {
            if (IsBroken) return;
            IsBroken = true;

            if (disableCollidersOnBreak)
            {
                foreach (var col in GetComponentsInChildren<Collider2D>(true))
                {
                    if (col != null) col.enabled = false;
                }
            }

            if (hideRenderersOnBreak)
            {
                foreach (var r in _renderers)
                {
                    if (r != null) r.enabled = false;
                }
            }

            if (spawnDebris)
            {
                PropBreakFx.SpawnDebris(transform.position, debrisColor, debrisCount, 0.45f);
            }

            Broken?.Invoke();
        }

        private void OnDrawGizmosSelected()
        {
            var col = GetComponent<Collider2D>();
            if (col == null) return;
            Gizmos.color = new Color(0.9f, 0.3f, 0.3f, 0.5f);
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
    }
}
