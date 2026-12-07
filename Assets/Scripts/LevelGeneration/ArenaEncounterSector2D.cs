// Assets/Scripts/LevelGeneration/ArenaEncounterSector2D.cs
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Common;

namespace LevelGeneration
{
    /// <summary>
    /// Контроллер отдельного боевого отсека на длинной арене.
    /// Позволяет разделять большую волну врагов на несколько независимых столкновений (по 2-3 врага):
    /// - До входа игрока в триггер враги этого отсека выключены и не агрятся через двери.
    /// - При входе игрока двери запираются, враги отсека активируются.
    /// - После победы над всеми врагами отсека открывается выходная решётка и даётся награда.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class ArenaEncounterSector2D : MonoBehaviour
    {
        [Header("--- Настройки отсека ---")]
        [SerializeField] private string sectorTitle = "БОЙ 1/3";
        [SerializeField] private SectorBarrierDoor2D entranceDoor;
        [SerializeField] private SectorBarrierDoor2D exitDoor;
        [SerializeField] private bool openEntranceOnClear = true;
        [SerializeField] private float clearLiquidBonus = 100f;

        [Header("--- Враги этого отсека ---")]
        [SerializeField] private List<EnemyAIController2D> sectorEnemies = new List<EnemyAIController2D>();

        [Header("--- Награда при зачистке (опционально) ---")]
        [SerializeField] private GameObject healPickupPrefab;
        [SerializeField] private Transform rewardSpawnPoint;

        private BoxCollider2D _trigger;
        private bool _isActivated;
        private bool _isCleared;

        public string SectorTitle => sectorTitle;
        public bool IsActivated => _isActivated;
        public bool IsCleared => _isCleared;
        public IReadOnlyList<EnemyAIController2D> SectorEnemies => sectorEnemies;

        public void Configure(
            string title,
            SectorBarrierDoor2D entrance,
            SectorBarrierDoor2D exit,
            List<EnemyAIController2D> enemies,
            GameObject pickupPrefab = null,
            Transform pickupSpawn = null)
        {
            sectorTitle = title;
            entranceDoor = entrance;
            exitDoor = exit;
            sectorEnemies = enemies ?? new List<EnemyAIController2D>();
            healPickupPrefab = pickupPrefab;
            rewardSpawnPoint = pickupSpawn;
        }

        private void Awake()
        {
            _trigger = GetComponent<BoxCollider2D>();
            if (_trigger != null) _trigger.isTrigger = true;
        }

        private void Start()
        {
            // Прячем врагов отсека до входа игрока, чтобы не стреляли/не агрились сквозь решётку
            for (int i = 0; i < sectorEnemies.Count; i++)
            {
                if (sectorEnemies[i] != null)
                {
                    sectorEnemies[i].gameObject.SetActive(false);
                }
            }

            if (exitDoor != null)
            {
                exitDoor.SetClosed(true);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_isActivated || _isCleared || other == null) return;
            if (!other.CompareTag("Player")) return;

            ActivateSector(other.transform.position);
        }

        private void ActivateSector(Vector3 playerPos)
        {
            _isActivated = true;

            if (entranceDoor != null) entranceDoor.SetClosed(true);
            if (exitDoor != null) exitDoor.SetClosed(true);

            int aliveCount = 0;
            for (int i = 0; i < sectorEnemies.Count; i++)
            {
                var enemy = sectorEnemies[i];
                if (enemy == null) continue;
                enemy.gameObject.SetActive(true);
                aliveCount++;
            }

            CombatFloatingText.Spawn(
                playerPos + Vector3.up * 1.9f,
                $"{sectorTitle} ({aliveCount} враг.)",
                new Color(1f, 0.72f, 0.25f, 1f),
                1.05f);

            if (aliveCount == 0)
            {
                ClearSector();
            }
        }

        private void Update()
        {
            if (!_isActivated || _isCleared) return;

            int alive = 0;
            for (int i = 0; i < sectorEnemies.Count; i++)
            {
                var e = sectorEnemies[i];
                if (e != null && !e.IsDead)
                {
                    alive++;
                }
            }

            if (alive == 0)
            {
                ClearSector();
            }
        }

        private void ClearSector()
        {
            if (_isCleared) return;
            _isCleared = true;

            if (exitDoor != null) exitDoor.SetClosed(false);
            if (openEntranceOnClear && entranceDoor != null) entranceDoor.SetClosed(false);

            if (clearLiquidBonus > 0f && FocusManager.Instance != null)
            {
                FocusManager.Instance.AddFocus(clearLiquidBonus);
            }

            if (healPickupPrefab != null && rewardSpawnPoint != null)
            {
                Instantiate(healPickupPrefab, rewardSpawnPoint.position, Quaternion.identity);
            }

            var player = GameObject.FindWithTag("Player");
            Vector3 msgPos = player != null ? player.transform.position + Vector3.up * 1.9f : transform.position + Vector3.up * 2f;
            CombatFloatingText.Spawn(msgPos, "ПРОХОД ОТКРЫТ!", new Color(0.25f, 1f, 0.65f, 1f), 1.1f);
        }
    }
}
