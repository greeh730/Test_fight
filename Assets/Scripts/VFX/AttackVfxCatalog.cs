// Assets/Scripts/VFX/AttackVfxCatalog.cs
using UnityEngine;

namespace Combat.VFX
{
    /// <summary>
    /// Каталог преднастроенных спрайтов VFX для обычных атак (Удар 1..3) и фокусного удара (Фокус).
    /// Загружается из Resources/VFX/AttackVfxCatalog.
    /// </summary>
    [CreateAssetMenu(fileName = "AttackVfxCatalog", menuName = "Combat/VFX/Attack VFX Catalog")]
    public class AttackVfxCatalog : ScriptableObject
    {
        private static AttackVfxCatalog _cached;

        [Header("Обычные удары (75x19, PPU=50)")]
        public Sprite[] slash1Frames = new Sprite[0];
        public Sprite[] slash2Frames = new Sprite[0];
        public Sprite[] slash3Frames = new Sprite[0];

        [Header("Фокусный удар (300x60, PPU=50, Pivot 0;0.5)")]
        public Sprite[] focusStrikeFrames = new Sprite[0];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            _cached = null;
        }

        public static AttackVfxCatalog Load()
        {
            if (_cached == null)
            {
                _cached = Resources.Load<AttackVfxCatalog>("VFX/AttackVfxCatalog");
            }
            return _cached;
        }
    }
}
