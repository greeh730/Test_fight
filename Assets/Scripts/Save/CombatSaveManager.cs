using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Player;
using Combat.Props;
using static Combat.Props.ShopUpgrade2D;

namespace Combat.Save
{
    /// <summary>
    /// Главный менеджер сохранения и загрузки состояния игры.
    /// Сериализует состояние Игрока, Врага и Манекена в JSON.
    /// Предоставляет методы для Меню Паузы и горячие клавиши (F5 / F9).
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatSaveManager : MonoBehaviour
    {
        public static CombatSaveManager Instance { get; private set; }

        public static event Action<bool, string> OnSaveCompleted;
        public static event Action<bool, string> OnLoadCompleted;

        [Header("--- Hotkeys ---")]
        [SerializeField] private KeyCode quickSaveKey = KeyCode.F5;
        [SerializeField] private KeyCode quickLoadKey = KeyCode.F9;

        [Header("--- Save Settings ---")]
        [SerializeField] private string defaultSaveSlot = "quicksave";

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }
        }

        private void Update()
        {
            if (IsKeyPressed(quickSaveKey))
            {
                SaveGame();
            }
            else if (IsKeyPressed(quickLoadKey))
            {
                LoadGame();
            }
        }

        private static bool IsKeyPressed(KeyCode key)
        {
            if (key == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (key == KeyCode.F5 && kb.f5Key.wasPressedThisFrame) return true;
                if (key == KeyCode.F9 && kb.f9Key.wasPressedThisFrame) return true;
            }
#endif
            try
            {
                return Input.GetKeyDown(key);
            }
            catch
            {
                return false;
            }
        }

        public string GetSaveFilePath(string slotName = null)
        {
            string slot = string.IsNullOrEmpty(slotName) ? defaultSaveSlot : slotName;
            return Path.Combine(Application.persistentDataPath, $"{slot}.json");
        }

        public bool HasSave(string slotName = null)
        {
            return File.Exists(GetSaveFilePath(slotName));
        }

        /// <summary>
        /// Выполняет сохранение текущего состояния мира.
        /// </summary>
        public bool SaveGame(string slotName = null)
        {
            try
            {
                var saveData = new GameSaveData
                {
                    saveTimestamp = DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss"),
                    sceneName = SceneManager.GetActiveScene().name
                };

                var player = FindAnyObjectByType<PlayerController2D>();
                var playerHealth = FindAnyObjectByType<PlayerHealth2D>();
                saveData.player.archeBalance = ArcheParticlePickup.CollectedArche;
                saveData.player.collectedArcheCells = ArcheCellPickup.GetCollectedCells();
                saveData.player.purchasedShopUpgrades = ShopUpgrade2D.GetPurchases();
                saveData.player.astralUnlocked = AstralUnlockPickup.IsUnlocked;
                saveData.player.soulLinkUnlocked = SoulLinkUnlockPickup.IsUnlocked;
                if (player != null)
                {
                    saveData.player.Position = player.transform.position;
                    saveData.player.facingDirection = player.CurrentFacing;
                }
                if (playerHealth != null)
                {
                    saveData.player.health = playerHealth.CurrentHealth;
                    saveData.player.maxHealth = playerHealth.MaxHealth;
                    saveData.player.isDead = playerHealth.IsDead;
                    saveData.player.healthUpgrades = playerHealth.HealthUpgradeCount;
                    saveData.player.damageUpgrades = playerHealth.DamageUpgradeCount;
                    saveData.player.speedUpgrades = playerHealth.SpeedUpgradeCount;
                    saveData.player.hasCustomShopTotals = true;
                    saveData.player.healthShopTotal = playerHealth.GetShopBonuses(UpgradeKind.Health);
                    saveData.player.damageShopTotal = playerHealth.GetShopBonuses(UpgradeKind.Damage);
                    saveData.player.speedShopTotal = playerHealth.GetShopBonuses(UpgradeKind.Speed);
                }

                // 2. Сохранение Врага
                var enemy = FindAnyObjectByType<EnemyAIController2D>();
                if (enemy != null)
                {
                    saveData.enemy.Position = enemy.transform.position;
                    saveData.enemy.health = enemy.CurrentHealth;
                    saveData.enemy.maxHealth = enemy.MaxHealth;
                    saveData.enemy.stamina = enemy.CurrentStamina;
                    saveData.enemy.maxStamina = enemy.MaxStamina;
                    saveData.enemy.isDead = enemy.IsDead;
                    saveData.enemy.facingDirection = enemy.FacingDirection;
                }

                // 3. Сохранение Манекена
                var dummy = FindAnyObjectByType<CombatDummy2D>();
                if (dummy != null)
                {
                    saveData.dummy.Position = dummy.transform.position;
                    saveData.dummy.health = dummy.CurrentHealth;
                    saveData.dummy.maxHealth = dummy.MaxHealth;
                    saveData.dummy.isDead = dummy.IsDead;
                }

                // Запись в файл
                string filePath = GetSaveFilePath(slotName);
                string json = JsonUtility.ToJson(saveData, true);
                File.WriteAllText(filePath, json);

                string msg = $"Сохранение выполнено [{saveData.saveTimestamp}]";
                Debug.Log($"<color=#4EE2EC><b>[SAVE SYSTEM]</b></color> {msg} -> {filePath}");
                OnSaveCompleted?.Invoke(true, msg);
                return true;
            }
            catch (Exception ex)
            {
                string err = "Ошибка сохранения: " + ex.Message;
                Debug.LogError($"[SAVE SYSTEM] {err}");
                OnSaveCompleted?.Invoke(false, err);
                return false;
            }
        }

        /// <summary>
        /// Выполняет загрузку сохраненного состояния мира.
        /// </summary>
        public bool LoadGame(string slotName = null)
        {
            string filePath = GetSaveFilePath(slotName);
            if (!File.Exists(filePath))
            {
                string notFound = "Файл сохранения не найден!";
                Debug.LogWarning($"<color=yellow>[SAVE SYSTEM]</color> {notFound} ({filePath})");
                OnLoadCompleted?.Invoke(false, notFound);
                return false;
            }

            try
            {
                string json = File.ReadAllText(filePath);
                var saveData = JsonUtility.FromJson<GameSaveData>(json);
                if (saveData == null)
                {
                    throw new Exception("Не удалось прочитать структуру сохранения");
                }

                // Очистка динамических объектов (ловушки, якоря, шипы, дым), чтобы не оставлять сиротских эффектов
                CleanupDynamicHazards();

                // 1. Восстановление Игрока
                var player = FindAnyObjectByType<PlayerController2D>();
                var playerHealth = FindAnyObjectByType<PlayerHealth2D>();
                ArcheParticlePickup.RestoreBalance(saveData.player.archeBalance);
                ArcheCellPickup.RestoreCollectedCells(saveData.player.collectedArcheCells);
                ShopUpgrade2D.RestorePurchases(saveData.player.purchasedShopUpgrades);
                AstralUnlockPickup.RestoreUnlock(saveData.player.astralUnlocked);
                SoulLinkUnlockPickup.RestoreUnlock(saveData.player.soulLinkUnlocked);
                if (playerHealth != null)
                {
                    var progress = saveData.player;
                    playerHealth.RestoreShopUpgrades(progress.healthUpgrades, progress.damageUpgrades, progress.speedUpgrades,
                        progress.GetShopTotal(UpgradeKind.Health, progress.healthUpgrades, progress.healthShopTotal),
                        progress.GetShopTotal(UpgradeKind.Damage, progress.damageUpgrades, progress.damageShopTotal),
                        progress.GetShopTotal(UpgradeKind.Speed, progress.speedUpgrades, progress.speedShopTotal));
                    playerHealth.RestoreState(saveData.player.Position, saveData.player.health, saveData.player.isDead);
                }
                if (player != null)
                {
                    player.transform.position = saveData.player.Position;
                    player.SetFacing(saveData.player.facingDirection);
                }

                // 2. Восстановление Врага
                var enemy = FindAnyObjectByType<EnemyAIController2D>();
                if (enemy != null)
                {
                    enemy.RestoreState(
                        saveData.enemy.Position,
                        saveData.enemy.health,
                        saveData.enemy.stamina,
                        saveData.enemy.facingDirection,
                        saveData.enemy.isDead
                    );
                }

                // 3. Восстановление Манекена
                var dummy = FindAnyObjectByType<CombatDummy2D>();
                if (dummy != null)
                {
                    dummy.RestoreState(
                        saveData.dummy.Position,
                        saveData.dummy.health,
                        saveData.dummy.isDead
                    );
                }

                string msg = $"Загрузка завершена [{saveData.saveTimestamp}]";
                Debug.Log($"<color=#4EE2EC><b>[SAVE SYSTEM]</b></color> {msg}");
                OnLoadCompleted?.Invoke(true, msg);
                return true;
            }
            catch (Exception ex)
            {
                string err = "Ошибка загрузки: " + ex.Message;
                Debug.LogError($"[SAVE SYSTEM] {err}");
                OnLoadCompleted?.Invoke(false, err);
                return false;
            }
        }

                private void CleanupDynamicHazards()
        {
        }
    }
}
