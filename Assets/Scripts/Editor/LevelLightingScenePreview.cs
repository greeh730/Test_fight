using System;
using System.Collections.Generic;
using System.Reflection;
using Combat.Characters;
using Combat.Environment;
using Combat.Player;
using EasterEggs;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TestFight.Editor
{
    // Apply overrides for the Scene camera draw only. Saves, inspectors and Play Mode
    // continue to see the authored scene objects between renders.
    [InitializeOnLoad]
    internal static class LevelLightingScenePreview
    {
        private sealed class Source
        {
            public Light2D light;
            public AmbientLightSettings profile;
            public AmbientLightSettings original;
            public DramaturgEntityVisual actor;
            public Vector3 position;
            public bool moved;
        }

        private static readonly List<Source> sources = new List<Source>();
        private static Camera drawing;
        private static bool rebuild = true;
        // URP caches the culling sphere in LateUpdate, before the Scene camera renders.
        private static readonly Action<Light2D> UpdateBounds = typeof(Light2D)
            .GetMethod("UpdateBoundingSphere", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.CreateDelegate(typeof(Action<Light2D>)) as Action<Light2D>;

        static LevelLightingScenePreview()
        {
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            EditorApplication.hierarchyChanged += Refresh;
            EditorApplication.projectChanged += Refresh;
            Undo.undoRedoPerformed += Refresh;
            EditorApplication.playModeStateChanged += _ => Refresh();
            AssemblyReloadEvents.beforeAssemblyReload += Restore;
        }

        internal static void Refresh()
        {
            rebuild = true;
            SceneView.RepaintAll();
        }

        internal static bool HasSources => sources.Count > 0;

        private static void Collect()
        {
            rebuild = false;
            sources.Clear();
            var pools = Resources.LoadAll<LevelLightingPool>(LevelLightingPool.Directory);
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || string.IsNullOrEmpty(scene.path)) continue;
                var pool = Array.Find(pools, p => p.scenePaths.Contains(scene.path));
                if (!pool) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var light in root.GetComponentsInChildren<Light2D>(true))
                {
                    var profile = pool.Ambient(light);
                    DramaturgEntityVisual actor = null;
                    if (profile == null)
                    {
                        if (light.TryGetComponent<PixelFireFlicker2D>(out _)) profile = pool.Fire(light.transform);
                        else if (light.TryGetComponent<RobertGuardian2D>(out _)) profile = pool.robert;
                        else if ((actor = light.GetComponentInParent<DramaturgEntityVisual>(true)) && actor.ArcheLight == light)
                            profile = pool.dramaturg;
                        else if (light.GetComponentInParent<PlayerBreathingGlow2D>(true)?.AuraLight == light)
                            profile = pool.ivo;
                    }
                    if (profile != null)
                        sources.Add(new Source { light = light, profile = profile, actor = actor,
                            original = profile is LocalLightSettings ? new LocalLightSettings() : new AmbientLightSettings() });
                }
            }
        }

        private static void Begin(ScriptableRenderContext context, Camera camera)
        {
            if ((camera.cameraType != CameraType.SceneView && camera != LevelMannequinPreview.View) ||
                EditorApplication.isPlayingOrWillChangePlaymode || drawing) return;
            if (rebuild) Collect();
            drawing = camera;
            float time = (float)EditorApplication.timeSinceStartup;
            foreach (var s in sources)
            {
                if (!s.light) continue;
                s.original.Capture(s.light);
                s.profile.Apply(s.light);
                if (s.profile is FireLightSettings fire && fire.flicker)
                {
                    float t = fire.stepRateHz > 0.01f ? Mathf.Floor(time * fire.stepRateHz) / fire.stepRateHz : time;
                    var pos = s.light.transform.position;
                    float seed = Mathf.Abs(fire.seedOffset) > 0.001f ? fire.seedOffset :
                        Mathf.Abs(pos.x * 17.3f + pos.y * 31.7f + 5.1f) % 1000f;
                    PixelFireFlicker2D.Sample(t, seed, fire.speed, fire.crackleSharpness, fire.positionJitter,
                        out float noise, out Vector3 offset);
                    s.light.intensity = Mathf.Max(0f, fire.intensity * (1 + noise * fire.intensityAmplitude));
                    s.light.pointLightOuterRadius = Mathf.Max(0.1f, fire.outerRadius + noise * fire.radiusAmplitude);
                    if (offset != Vector3.zero)
                    {
                        s.position = s.light.transform.localPosition;
                        s.light.transform.localPosition = s.position + offset;
                        s.moved = true;
                    }
                }
                else if (s.profile is DramaturgLightSettings drama && s.actor)
                {
                    float phase = time * drama.speed;
                    s.light.intensity = Mathf.Max(0.1f, drama.intensity + drama.pulse *
                        (Mathf.Sin(phase) + 0.35f * Mathf.Cos(phase * 1.7f)));
                    s.light.color = Color.Lerp(drama.color, drama.tenseColor, s.actor.DramaticTension);
                }
                if (s.profile is LocalLightSettings) UpdateBounds?.Invoke(s.light);
            }
        }

        private static void End(ScriptableRenderContext context, Camera camera)
        {
            if (drawing == camera) Restore();
        }

        private static void Restore()
        {
            if (!drawing) return;
            foreach (var s in sources)
            {
                if (!s.light) continue;
                s.original.Apply(s.light);
                if (s.moved) s.light.transform.localPosition = s.position;
                s.moved = false;
                if (s.profile is LocalLightSettings) UpdateBounds?.Invoke(s.light);
            }
            drawing = null;
        }
    }
}
