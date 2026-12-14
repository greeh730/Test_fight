using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Combat.Environment
{
    [Serializable]
    public class AmbientLightSettings
    {
        [InspectorName("Включён")] public bool enabled = true;
        [InspectorName("Цвет")] public Color color = Color.white;
        [Min(0), InspectorName("Яркость")] public float intensity = 1f;

        public virtual void Capture(Light2D light)
        {
            enabled = light.enabled;
            color = light.color;
            intensity = light.intensity;
        }

        public virtual void Apply(Light2D light)
        {
            light.enabled = enabled;
            light.color = color;
            light.intensity = intensity;
        }
    }

    [Serializable]
    public class LocalLightSettings : AmbientLightSettings
    {
        [Min(0), InspectorName("Внутренний радиус")] public float innerRadius;
        [Min(0), InspectorName("Внешний радиус")] public float outerRadius = 3f;
        [Range(0,1), InspectorName("Спад яркости")] public float falloff = 0.5f;
        [Range(0,360), InspectorName("Внутренний угол")] public float innerAngle = 360;
        [Range(0,360), InspectorName("Внешний угол")] public float outerAngle = 360;
        [InspectorName("Тени")] public bool shadows;
        [Range(0,1), InspectorName("Плотность теней")] public float shadowStrength;
        [Range(0,1), InspectorName("Мягкость теней")] public float shadowSoftness;
        [InspectorName("Объёмный свет")] public bool volumetric;
        [Min(0), InspectorName("Яркость объёмного света")] public float volumeStrength;

        public override void Capture(Light2D light)
        {
            base.Capture(light);
            innerRadius = light.pointLightInnerRadius;
            outerRadius = light.pointLightOuterRadius;
            innerAngle = light.pointLightInnerAngle;
            outerAngle = light.pointLightOuterAngle;
            falloff = light.falloffIntensity;
            shadows = light.shadowsEnabled;
            shadowStrength = light.shadowIntensity;
            shadowSoftness = light.shadowSoftness;
            volumetric = light.volumetricEnabled;
            volumeStrength = light.volumeIntensity;
        }

        public override void Apply(Light2D light)
        {
            base.Apply(light);
            light.pointLightOuterRadius = outerRadius;
            light.pointLightInnerRadius = Mathf.Min(innerRadius, outerRadius);
            light.pointLightOuterAngle = outerAngle;
            light.pointLightInnerAngle = Mathf.Min(innerAngle, outerAngle);
            light.falloffIntensity = falloff;
            light.shadowsEnabled = shadows;
            light.shadowIntensity = shadowStrength;
            light.shadowSoftness = shadowSoftness;
            light.volumetricEnabled = volumetric;
            light.volumeIntensity = volumeStrength;
        }
    }

    [Serializable]
    public sealed class FireLightSettings : LocalLightSettings
    {
        [InspectorName("Мерцание")] public bool flicker = true;
        [Range(0,0.5f), InspectorName("Колебание яркости")] public float intensityAmplitude;
        [Range(0,0.5f), InspectorName("Колебание радиуса")] public float radiusAmplitude;
        [Range(0,0.08f), InspectorName("Дрожание позиции")] public float positionJitter;
        [Range(0.5f,20), InspectorName("Скорость мерцания")] public float speed;
        [Range(0,1), InspectorName("Резкость всполохов")] public float crackleSharpness;
        [Range(0,30), InspectorName("Частота обновления, Гц")] public float stepRateHz;
        [InspectorName("Сдвиг фазы (0 — автоматически)")] public float seedOffset;
    }

    [Serializable]
    public sealed class DramaturgLightSettings : LocalLightSettings
    {
        [InspectorName("Цвет в напряжении")] public Color tenseColor;
        [Min(0), InspectorName("Амплитуда пульсации")] public float pulse;
        [Min(0), InspectorName("Скорость пульсации")] public float speed;
        [Min(0), InspectorName("Усиление света при речи")] public float speechIntensity;
        [Min(0), InspectorName("Расширение при речи")] public float speechRadius;
    }

    public sealed class LevelLightingPool : ScriptableObject
    {
        public const string Directory = "LevelLighting";
        public List<string> scenePaths = new List<string>();
#if UNITY_EDITOR
        public List<UnityEditor.SceneAsset> levels = new List<UnityEditor.SceneAsset>();
        public void SyncPaths()
        {
            scenePaths.Clear();
            foreach (var level in levels)
                if (level) scenePaths.Add(UnityEditor.AssetDatabase.GetAssetPath(level));
        }
#endif
        public FireLightSettings candles = new FireLightSettings();
        public FireLightSettings torches = new FireLightSettings();
        public AmbientLightSettings world = new AmbientLightSettings();
        public AmbientLightSettings background = new AmbientLightSettings();
        public AmbientLightSettings characters = new AmbientLightSettings();
        public LocalLightSettings ivo = new LocalLightSettings();
        public LocalLightSettings robert = new LocalLightSettings();
        public DramaturgLightSettings dramaturg = new DramaturgLightSettings();

        private static LevelLightingPool[] pools;
        public static LevelLightingPool For(Scene scene)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(scene.path)) return null;
            pools ??= Resources.LoadAll<LevelLightingPool>(Directory);
            foreach (var pool in pools)
                if (pool.scenePaths.Contains(scene.path)) return pool;
            return null;
        }

        public AmbientLightSettings Ambient(Light2D light)
        {
            if (light.lightType != Light2D.LightType.Global) return null;
            if (light.name.EndsWith(" - Background", StringComparison.OrdinalIgnoreCase)) return background;
            if (light.name.EndsWith(" - Characters", StringComparison.OrdinalIgnoreCase)) return characters;
            return world;
        }

        public FireLightSettings Fire(Transform source)
        {
            for (var t = source; t; t = t.parent)
            {
                if (t.name.IndexOf("Candl", StringComparison.OrdinalIgnoreCase) >= 0) return candles;
                if (t.name.IndexOf("Torch", StringComparison.OrdinalIgnoreCase) >= 0) return torches;
            }
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            pools = null;
            SceneManager.sceneLoaded -= ApplyAmbient;
            SceneManager.sceneLoaded += ApplyAmbient;
        }

        private static void ApplyAmbient(Scene scene, LoadSceneMode mode)
        {
            var pool = For(scene);
            if (!pool) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light2D>(true))
                    pool.Ambient(light)?.Apply(light);
        }
    }
}
