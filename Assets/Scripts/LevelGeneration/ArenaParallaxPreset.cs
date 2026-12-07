// Assets/Scripts/LevelGeneration/ArenaParallaxPreset.cs
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Background
{
    /// <summary>
    /// Единый пресет трёхслойного фона арены. Используется и генератором сцены
    /// (ShowcaseAndBattleSceneBuilder), и редакторской утилитой
    /// (BackgroundParallaxSetupUtility), чтобы обе ветки давали одинаковый результат.
    ///
    /// Глубина: parallaxFactor — доля следования за камерой (1 = бесконечно далеко).
    /// Дальний слой = 0.96, средний = 0.80, ближний = 0.57 (НЕ наоборот).
    /// Y-факторы дают вертикальный параллакс; baseOffset.Y — мировая Y низа спрайта.
    /// </summary>
    public static class ArenaParallaxPreset
    {
        // Точка отсчёта: середина арены (арена X = 58..150), номинальная Y камеры.
        public const float ReferenceCameraX = 92f;
        public const float ReferenceCameraY = 2.5f;

        // Клип параллакса в совмещённой сцене: правее начала арены.
        public const float ClipMinWorldX = 58f;

        // Клип низа (только Showcase): низ спрайта на мировой Y пола.
        public const float ClipMinWorldY = -1f;

        public const float FarFactorX = 0.94f;
        public const float FarFactorY = 0.14f;
        public const float MidFactorX = 0.78f;
        public const float MidFactorY = 0.08f;
        public const float NearFactorX = 0.55f;
        public const float NearFactorY = 0.05f;

        public const float FarBaseX = 92f;
        public const float FarBaseY = -2.80f;
        public const float MidBaseX = 98f;
        public const float MidBaseY = -3.75f;
        public const float NearBaseX = 88f;
        public const float NearBaseY = -0.50f;

        public const float FarScale = 1.45f;
        public const float MidScale = 1.24f;
        public const float NearScale = 1.12f;

        public const float FarZ = 2.0f;
        public const float MidZ = 1.5f;
        public const float NearZ = 1.0f;

        public const int FarOrder = -100;
        public const int MidOrder = -90;
        public const int NearOrder = -80;

        // Низкий контраст, холодный тон. Alpha = 1: средний/ближний полностью непрозрачны,
        // исходная alpha-карта спрайта (арки/проёмы) сохраняется.
        public static readonly Color FarTint = new Color(0.79f, 0.89f, 1f, 1f);
        public static readonly Color MidTint = new Color(0.69f, 0.83f, 0.98f, 1f);
        public static readonly Color NearTint = new Color(0.77f, 0.87f, 1f, 1f);

        public static List<ArenaParallaxController2D.ParallaxLayerConfig> CreateLayers(
            Sprite far, Sprite mid, Sprite near, bool shortNames = false)
        {
            return new List<ArenaParallaxController2D.ParallaxLayerConfig>
            {
                new ArenaParallaxController2D.ParallaxLayerConfig
                {
                    layerName = shortNames ? "Layer_Far" : "Layer_0_Far_Arena1",
                    sprite = far,
                    parallaxFactor = new Vector2(FarFactorX, FarFactorY),
                    baseOffset = new Vector2(FarBaseX, FarBaseY),
                    spriteScale = FarScale,
                    mirrorXTiles = true,
                    zOffset = FarZ,
                    sortingLayerName = "Default",
                    sortingOrder = FarOrder,
                    tint = FarTint
                },
                new ArenaParallaxController2D.ParallaxLayerConfig
                {
                    layerName = shortNames ? "Layer_Mid" : "Layer_1_Mid_Arena2",
                    sprite = mid,
                    parallaxFactor = new Vector2(MidFactorX, MidFactorY),
                    baseOffset = new Vector2(MidBaseX, MidBaseY),
                    spriteScale = MidScale,
                    mirrorXTiles = true,
                    zOffset = MidZ,
                    sortingLayerName = "Default",
                    sortingOrder = MidOrder,
                    tint = MidTint
                },
                new ArenaParallaxController2D.ParallaxLayerConfig
                {
                    layerName = shortNames ? "Layer_Near" : "Layer_2_Near_Arena4",
                    sprite = near,
                    parallaxFactor = new Vector2(NearFactorX, NearFactorY),
                    baseOffset = new Vector2(NearBaseX, NearBaseY),
                    spriteScale = NearScale,
                    mirrorXTiles = true,
                    zOffset = NearZ,
                    sortingLayerName = "Default",
                    sortingOrder = NearOrder,
                    tint = NearTint
                }
            };
        }

        /// <summary>
        /// Применяет пресет к контроллеру: слои + опорная позиция + опциональный X-клип (58).
        /// clipX=true обрезает параллакс левее начала арены (совмещённая сцена Showcase);
        /// clipBottom=true включает нижний клип по Y = -1 (только сцена Showcase).
        /// </summary>
        public static void ApplyTo(ArenaParallaxController2D controller, Sprite far, Sprite mid, Sprite near,
            bool shortNames = false, bool clipX = true, bool clipBottom = false)
        {
            if (controller == null) return;

            controller.Configure(
                new Vector2(ReferenceCameraX, ReferenceCameraY),
                clipX,
                clipX ? ClipMinWorldX : 0f,
                clipBottom,
                clipBottom ? ClipMinWorldY : 0f);

            controller.SetLayers(CreateLayers(far, mid, near, shortNames));
        }
    }
}
