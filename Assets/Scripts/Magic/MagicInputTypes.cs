// Assets/Scripts/Magic/MagicInputTypes.cs
using UnityEngine;

namespace Magic
{
    public enum MagicCategory
    {
        Damage = 0,
        Control = 1,
        Mobility = 2,
        Ethereal = 3
    }

    public enum MagicRuneKey
    {
        Q = 0,
        E = 1,
        R = 2
    }

    public static class MagicCategoryUtility
    {
        public static string GetDisplayName(MagicCategory category)
        {
            switch (category)
            {
                case MagicCategory.Damage:   return "УРОН";
                case MagicCategory.Control:  return "КОНТРОЛЬ";
                case MagicCategory.Mobility: return "МОБИЛЬНОСТЬ";
                case MagicCategory.Ethereal: return "БЕСПЛОТНОСТЬ";
                default:                     return "";
            }
        }

        public static Color GetCardBorderColor(MagicCategory category)
        {
            switch (category)
            {
                case MagicCategory.Damage:   return new Color(1.0f, 0.30f, 0.14f, 1f);
                case MagicCategory.Control:  return new Color(0.24f, 0.72f, 1.0f, 1f);
                case MagicCategory.Mobility: return new Color(1.0f, 0.82f, 0.18f, 1f);
                case MagicCategory.Ethereal: return new Color(0.76f, 0.45f, 1.0f, 1f);
                default:                     return Color.white;
            }
        }

        public static Color GetCardAccentColor(MagicCategory category)
        {
            switch (category)
            {
                case MagicCategory.Damage:   return new Color(1.0f, 0.68f, 0.20f, 1f);
                case MagicCategory.Control:  return new Color(0.80f, 0.94f, 1.0f, 1f);
                case MagicCategory.Mobility: return new Color(1.0f, 0.96f, 0.65f, 1f);
                case MagicCategory.Ethereal: return new Color(1.0f, 0.92f, 0.35f, 1f);
                default:                     return Color.white;
            }
        }

        public static Color GetCardFillColor(MagicCategory category)
        {
            switch (category)
            {
                case MagicCategory.Damage:   return new Color(0.14f, 0.03f, 0.02f, 0.96f);
                case MagicCategory.Control:  return new Color(0.03f, 0.08f, 0.15f, 0.96f);
                case MagicCategory.Mobility: return new Color(0.13f, 0.10f, 0.02f, 0.96f);
                case MagicCategory.Ethereal: return new Color(0.08f, 0.04f, 0.14f, 0.96f);
                default:                     return new Color(0.04f, 0.04f, 0.06f, 0.96f);
            }
        }

        public static string GetRuneLabel(MagicRuneKey rune)
        {
            switch (rune)
            {
                case MagicRuneKey.Q: return "Q";
                case MagicRuneKey.E: return "E";
                case MagicRuneKey.R: return "R";
                default:             return "?";
            }
        }

        public static MagicCategory Next(MagicCategory category)
        {
            int next = ((int)category + 1) % 4;
            return (MagicCategory)next;
        }

        public static MagicCategory Previous(MagicCategory category)
        {
            int prev = ((int)category + 3) % 4;
            return (MagicCategory)prev;
        }
    }
}
