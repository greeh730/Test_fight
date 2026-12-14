using System;
using UnityEngine;
using static Combat.Props.ShopUpgrade2D;

namespace Combat.Save
{
    [Serializable]
    public class GameSaveData
    {
        public string saveTimestamp;
        public string sceneName;
        public PlayerSaveData player = new PlayerSaveData();
        public EnemySaveData enemy = new EnemySaveData();
        public DummySaveData dummy = new DummySaveData();
    }

    [Serializable]
    public class PlayerSaveData
    {
        public float posX;
        public float posY;
        public float health = 100f;
        public float maxHealth = 100f;
        public bool isDead = false;
        public float facingDirection = 1f;
        public int healthUpgrades;
        public int damageUpgrades;
        public int speedUpgrades;
        public int archeBalance;
        public string[] collectedArcheCells;
        public string[] purchasedShopUpgrades;
        public bool astralUnlocked;
        public bool soulLinkUnlocked;
        public bool hasCustomShopTotals;
        public BonusValues healthShopTotal;
        public BonusValues damageShopTotal;
        public BonusValues speedShopTotal;

        public BonusValues GetShopTotal(UpgradeKind kind, int count, BonusValues saved)
        {
            if (hasCustomShopTotals) return saved;
            var defaults = DefaultBonuses(kind);
            count = Mathf.Max(0, count);
            return new BonusValues(defaults.first * count, defaults.second * count, defaults.third * count);
        }

        public Vector2 Position
        {
            get => new Vector2(posX, posY);
            set { posX = value.x; posY = value.y; }
        }
    }

    [Serializable]
    public class EnemySaveData
    {
        public float posX;
        public float posY;
        public float health = 100f;
        public float maxHealth = 100f;
        public float stamina = 100f;
        public float maxStamina = 100f;
        public bool isDead = false;
        public float facingDirection = -1f;

        public Vector2 Position
        {
            get => new Vector2(posX, posY);
            set { posX = value.x; posY = value.y; }
        }
    }

    [Serializable]
    public class DummySaveData
    {
        public float posX;
        public float posY;
        public float health = 200f;
        public float maxHealth = 200f;
        public bool isDead = false;

        public Vector2 Position
        {
            get => new Vector2(posX, posY);
            set { posX = value.x; posY = value.y; }
        }
    }
}
