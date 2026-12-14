using System.Collections.Generic;
using UnityEngine;
using LevelGeneration;

namespace Combat
{
    /// <summary>
    /// Удерживает привязанных врагов строго внутри заданной комнаты (по BoxCollider2D):
    /// 1) Враг не видит и не агрится на игрока, пока игрок не войдёт внутрь комнаты.
    /// 2) Враг не может выйти из комнаты (ограничение X + физический барьер EnemyBlockerBarrier2D на входе,
    ///    через который игрок проходит свободно).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class EnemyRoomLock2D : MonoBehaviour
    {
        [Header("--- Confined Enemies ---")]
        [SerializeField] private List<EnemyAIController2D> enemies = new List<EnemyAIController2D>();

        [Tooltip("Автоматически подхватить всех EnemyAIController2D, оказавшихся внутри комнаты при старте.")]
        [SerializeField] private bool autoCaptureEnemiesInside = true;

        [Header("--- Room Confinement ---")]
        [Tooltip("Отступ от левой и правой границы комнаты для тела врага.")]
        [Range(0.1f, 1.5f)]
        [SerializeField] private float wallMargin = 0.45f;

        [Tooltip("Создать/обновить физический барьер для врагов на левом входе в комнату.")]
        [SerializeField] private bool useLeftDoorwayBarrier = true;
        [SerializeField] private EnemyBlockerBarrier2D leftBarrier;

        [Tooltip("Создать/обновить физический барьер для врагов на правом краю комнаты.")]
        [SerializeField] private bool useRightDoorwayBarrier = false;
        [SerializeField] private EnemyBlockerBarrier2D rightBarrier;

        private BoxCollider2D _roomTrigger;

        private void OnEnable()
        {
            EnsureRoomTrigger();
            if (Application.isPlaying)
            {
                CaptureAndApplyBounds();
            }
            else
            {
                SyncBarriers();
            }
        }

        private void Start()
        {
            if (Application.isPlaying)
            {
                CaptureAndApplyBounds();
            }
        }

        private void OnValidate()
        {
            EnsureRoomTrigger();
            SyncBarriers();
            if (Application.isPlaying)
            {
                ApplyBoundsToAll();
            }
        }

        private void EnsureRoomTrigger()
        {
            if (_roomTrigger == null) _roomTrigger = GetComponent<BoxCollider2D>();
            if (_roomTrigger != null)
            {
                _roomTrigger.isTrigger = true;
            }
            gameObject.layer = 2; // Ignore Raycast
        }

        public Bounds GetRoomWorldBounds()
        {
            EnsureRoomTrigger();
            if (_roomTrigger != null)
            {
                Vector3 worldCenter = transform.TransformPoint(_roomTrigger.offset);
                Vector3 lossy = transform.lossyScale;
                Vector3 worldSize = new Vector3(
                    Mathf.Abs(_roomTrigger.size.x * lossy.x),
                    Mathf.Abs(_roomTrigger.size.y * lossy.y),
                    10f);
                return new Bounds(worldCenter, worldSize);
            }
            return new Bounds(transform.position, new Vector3(5f, 5f, 10f));
        }

        public void RegisterEnemy(EnemyAIController2D enemy)
        {
            if (enemy == null) return;
            if (!enemies.Contains(enemy)) enemies.Add(enemy);
            ApplyBoundsToEnemy(enemy);
        }

        private void CaptureAndApplyBounds()
        {
            EnsureRoomTrigger();
            SyncBarriers();

            if (autoCaptureEnemiesInside)
            {
                Bounds b = GetRoomWorldBounds();
                var allEnemies = FindObjectsByType<EnemyAIController2D>(FindObjectsSortMode.None);
                for (int i = 0; i < allEnemies.Length; i++)
                {
                    var e = allEnemies[i];
                    if (e == null || enemies.Contains(e)) continue;
                    Vector3 p = e.transform.position;
                    if (b.Contains(new Vector3(p.x, p.y, b.center.z)))
                    {
                        enemies.Add(e);
                    }
                }
            }

            ApplyBoundsToAll();
        }

        private void ApplyBoundsToAll()
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] != null)
                {
                    ApplyBoundsToEnemy(enemies[i]);
                }
            }
        }

        private void ApplyBoundsToEnemy(EnemyAIController2D enemy)
        {
            if (enemy == null) return;
            Bounds b = GetRoomWorldBounds();
            float minMoveX = Mathf.Min(b.center.x, b.min.x + wallMargin);
            float maxMoveX = Mathf.Max(b.center.x, b.max.x - wallMargin);
            enemy.SetRoomBounds(b, minMoveX, maxMoveX);

            if (leftBarrier != null)
            {
                var cols = enemy.GetComponentsInChildren<Collider2D>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null && cols[i].isTrigger)
                    {
                        leftBarrier.IgnoreCollider(cols[i]);
                    }
                }
            }
        }

        private void SyncBarriers()
        {
            Bounds b = GetRoomWorldBounds();
            float thickness = 0.35f;

            if (useLeftDoorwayBarrier)
            {
                leftBarrier = EnsureBarrierChild(leftBarrier, "LeftDoorway_EnemyBlocker",
                    new Vector3(b.min.x - thickness * 0.5f, b.center.y, 0f),
                    new Vector2(thickness, b.size.y));
            }
            else if (leftBarrier != null)
            {
                leftBarrier.gameObject.SetActive(false);
            }

            if (useRightDoorwayBarrier)
            {
                rightBarrier = EnsureBarrierChild(rightBarrier, "RightDoorway_EnemyBlocker",
                    new Vector3(b.max.x + thickness * 0.5f, b.center.y, 0f),
                    new Vector2(thickness, b.size.y));
            }
            else if (rightBarrier != null)
            {
                rightBarrier.gameObject.SetActive(false);
            }
        }

        private EnemyBlockerBarrier2D EnsureBarrierChild(EnemyBlockerBarrier2D existing, string childName, Vector3 worldCenter, Vector2 size)
        {
            if (existing == null)
            {
                Transform t = transform.Find(childName);
                if (t != null) existing = t.GetComponent<EnemyBlockerBarrier2D>();
                if (existing == null)
                {
                    var go = new GameObject(childName);
                    go.transform.SetParent(transform, false);
                    existing = go.AddComponent<EnemyBlockerBarrier2D>();
                }
            }

            existing.gameObject.SetActive(true);
            existing.transform.position = worldCenter;
            existing.ConfigureGeometry(size, Vector2.zero);
            return existing;
        }

        private void OnDrawGizmos()
        {
            Bounds b = GetRoomWorldBounds();
            Gizmos.color = new Color(0.2f, 0.9f, 0.5f, 0.12f);
            Gizmos.DrawCube(b.center, new Vector3(b.size.x, b.size.y, 0.1f));

            Gizmos.color = new Color(0.2f, 0.95f, 0.55f, 0.75f);
            Gizmos.DrawWireCube(b.center, new Vector3(b.size.x, b.size.y, 0.1f));

            if (useLeftDoorwayBarrier)
            {
                Gizmos.color = new Color(1f, 0.5f, 0.15f, 0.85f);
                Vector3 pTop = new Vector3(b.min.x, b.max.y, 0f);
                Vector3 pBot = new Vector3(b.min.x, b.min.y, 0f);
                Gizmos.DrawLine(pTop, pBot);
            }
        }
    }
}
