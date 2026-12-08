using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Props
{
    /// <summary>Which authored root a breakable is installed on.</summary>
    public enum BreakableSceneKind
    {
        Platform = 0,
        Wall = 1
    }

    /// <summary>Runtime-only idempotence stamp; never authored or saved into the scene.</summary>
    [DisallowMultipleComponent]
    public sealed class BreakableBootstrapMarker : MonoBehaviour
    {
        public int Version { get; private set; }
        public BreakableSceneKind Kind { get; private set; }

        internal void Stamp(int version, BreakableSceneKind kind)
        {
            Version = version;
            Kind = kind;
        }
    }

    /// <summary>Result payload returned by <see cref="BreakableSceneBootstrap.Install"/> and Inspect.</summary>
    public sealed class BreakableBootstrapReport
    {
        public string ScenePath { get; internal set; }
        public bool Applied { get; internal set; }
        public int RootsFound { get; internal set; }
        public int RootsAlreadyInstalled { get; internal set; }
        public int CollidersCreated { get; internal set; }
        public int CollidersExisting { get; internal set; }
        public int CollidersPlanned { get; internal set; }
        public bool PlatformInstalled { get; internal set; }
        public bool WallInstalled { get; internal set; }
        public bool BehaviorAttached { get; internal set; }
        public string FragmentSprite { get; internal set; }
        public List<string> Messages { get; } = new List<string>();

        public override string ToString()
        {
            return string.Format(
                "[BreakableBootstrap] scene='{0}' applied={1} roots={2} already={3} collidersCreated={4} collidersExisting={5} collidersPlanned={6} platform={7} wall={8} attached={9} sprite={10}",
                ScenePath, Applied, RootsFound, RootsAlreadyInstalled, CollidersCreated,
                CollidersExisting, CollidersPlanned, PlatformInstalled, WallInstalled,
                BehaviorAttached, FragmentSprite ?? "none");
        }
    }

    /// <summary>
    /// Scene-scoped runtime bootstrap for the authored breakable roots in
    /// Assets/Scenes/MockupLevelComparison.unity.
    ///
    /// It never edits or saves the scene: after the exact scene loads it only adds runtime
    /// components to two exact top-level roots:
    ///   Broken_platform -> fitted BoxCollider2D + ProximityBarrelTrap2D
    ///   Broken_Wall     -> fitted BoxCollider2D + SwordBreakableWall2D
    ///
    /// Guarantees:
    ///  - one subscription per play session (BeforeSceneLoad), one run per load of the exact
    ///    scene path, additive loads included;
    ///  - only top-level roots with the exact names are touched;
    ///  - idempotent: existing colliders are reused and never modified, existing behaviour
    ///    components are reused, a marker records that a root was processed;
    ///  - deterministic: fixed root order, no Random/Time, barrel sprite picked by hierarchy path.
    ///
    /// <see cref="Install(Scene)"/> is public so play-mode verification/tests can drive it;
    /// <see cref="Inspect(Scene)"/> is the read-only dry run.
    /// </summary>
    public static class BreakableSceneBootstrap
    {
        public const string ScenePath = "Assets/Scenes/MockupLevelComparison.unity";
        public const string PlatformRootName = "Broken_platform";
        public const string WallRootName = "Broken_Wall";
        public const int MarkerVersion = 1;

        private static bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _subscribed = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (_subscribed) return;

            // Remove first so a stale handler from a previous play session
            // (domain reload disabled) cannot double-run.
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            _subscribed = true;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsTargetScene(scene)) return;
            Install(scene);
        }

        /// <summary>True only for the exact authored scene path, loaded and valid.</summary>
        public static bool IsTargetScene(Scene scene)
        {
            return scene.IsValid()
                && scene.isLoaded
                && string.Equals(scene.path, ScenePath, StringComparison.Ordinal);
        }

        /// <summary>
        /// Installs the breakable bootstrap into <paramref name="scene"/> if it is the exact
        /// target scene. Safe to call repeatedly; existing components are reused.
        /// </summary>
        public static BreakableBootstrapReport Install(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return Skipped(scene, "scene is not valid/loaded");
            }

            if (!string.Equals(scene.path, ScenePath, StringComparison.Ordinal))
            {
                return Skipped(scene, "not the target scene path");
            }

            return Process(scene, true);
        }

        /// <summary>
        /// Read-only dry run: reports exactly what <see cref="Install"/> would do.
        /// Performs no AddComponent and works on any loaded scene (useful for tests).
        /// </summary>
        public static BreakableBootstrapReport Inspect(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return Skipped(scene, "scene is not valid/loaded");
            }

            return Process(scene, false);
        }

        /// <summary>
        /// Resolves the sprite used by live barrels in this scene without loading or
        /// duplicating the texture asset. Returns null when no barrel sprite is available.
        /// </summary>
        public static Sprite ResolveBarrelSprite(Scene scene)
        {
            Sprite best = null;
            string bestKey = null;

            var barrels = UnityEngine.Object.FindObjectsByType<DestructibleBarrel>(FindObjectsInactive.Include);

            for (int i = 0; i < barrels.Length; i++)
            {
                var barrel = barrels[i];
                if (barrel == null) continue;
                if (barrel.gameObject.scene != scene) continue;

                var sr = barrel.GetComponentInChildren<SpriteRenderer>(true);
                if (sr == null || sr.sprite == null) continue;

                // Deterministic pick independent of FindObjectsByType ordering.
                string key = BuildHierarchyKey(barrel.transform);
                if (best == null || string.CompareOrdinal(key, bestKey) < 0)
                {
                    bestKey = key;
                    best = sr.sprite;
                }
            }

            return best;
        }

        private static string BuildHierarchyKey(Transform transform)
        {
            var builder = new System.Text.StringBuilder(64);
            AppendHierarchyKey(transform, builder);
            return builder.ToString();
        }

        private static void AppendHierarchyKey(Transform transform, System.Text.StringBuilder builder)
        {
            if (transform == null) return;
            AppendHierarchyKey(transform.parent, builder);
            builder.Append('/').Append(transform.GetSiblingIndex().ToString("D4")).Append(':').Append(transform.name);
        }

        private static BreakableBootstrapReport Skipped(Scene scene, string reason)
        {
            var report = new BreakableBootstrapReport
            {
                ScenePath = scene.IsValid() ? scene.path : string.Empty,
                Applied = false
            };
            report.Messages.Add(reason);
            return report;
        }

        private static BreakableBootstrapReport Process(Scene scene, bool apply)
        {
            var report = new BreakableBootstrapReport
            {
                ScenePath = scene.path,
                Applied = apply
            };

            var roots = scene.GetRootGameObjects();
            var platform = FindRoot(roots, PlatformRootName);
            var wall = FindRoot(roots, WallRootName);

            report.RootsFound = (platform != null ? 1 : 0) + (wall != null ? 1 : 0);

            Sprite fragmentSprite = ResolveBarrelSprite(scene);
            report.FragmentSprite = fragmentSprite != null ? fragmentSprite.name : null;

            if (report.RootsFound == 0)
            {
                report.Messages.Add("no exact roots '" + PlatformRootName + "' / '" + WallRootName + "' found at scene root level");
                if (apply)
                {
                    Debug.LogWarning("[BreakableBootstrap] Target scene loaded but neither breakable root was found. Roots may have been renamed.");
                }
                return report;
            }

            if (apply)
            {
                Debug.Log("[BreakableBootstrap] Processing scene '" + scene.name + "' with " + report.RootsFound + " root(s).");
            }

            if (platform != null)
            {
                InstallPlatform(platform, fragmentSprite, apply, report);
            }

            if (wall != null)
            {
                InstallWall(wall, apply, report);
            }

            return report;
        }

        private static GameObject FindRoot(GameObject[] roots, string exactName)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                var root = roots[i];
                if (root != null && root.name == exactName)
                {
                    return root;
                }
            }
            return null;
        }

        private static void InstallPlatform(GameObject root, Sprite fragmentSprite, bool apply, BreakableBootstrapReport report)
        {
            var marker = root.GetComponent<BreakableBootstrapMarker>();
            if (marker != null) report.RootsAlreadyInstalled++;

            var trap = root.GetComponent<ProximityBarrelTrap2D>();
            if (trap != null)
            {
                FillPlatformDefaults(trap, fragmentSprite);
                report.PlatformInstalled = true;
                report.Messages.Add(root.name + ": ProximityBarrelTrap2D already present");
                if (apply) EnsureMarker(root, BreakableSceneKind.Platform);
                return;
            }

            Collider2D collider = EnsureCollider(root, apply, report);
            if (collider == null)
            {
                if (!apply) report.Messages.Add(root.name + ": would add ProximityBarrelTrap2D (sprite=" + (fragmentSprite != null ? fragmentSprite.name : "none") + ")");
                return;
            }

            if (!apply)
            {
                report.Messages.Add(root.name + ": would add ProximityBarrelTrap2D (sprite=" + (fragmentSprite != null ? fragmentSprite.name : "none") + ")");
                return;
            }

            try
            {
                trap = AddComponentBeforeAwake<ProximityBarrelTrap2D>(root, component => FillPlatformDefaults(component, fragmentSprite));
            }
            catch (Exception exception)
            {
                Debug.LogError("[BreakableBootstrap] Failed to add ProximityBarrelTrap2D to '" + root.name + "': " + exception);
                trap = null;
            }

            if (trap == null)
            {
                report.Messages.Add(root.name + ": failed to add ProximityBarrelTrap2D");
                return;
            }

            report.PlatformInstalled = true;
            report.BehaviorAttached = true;
            report.Messages.Add(root.name + ": ProximityBarrelTrap2D attached (sprite=" + (trap.BarrelSprite != null ? trap.BarrelSprite.name : "none") + ")");

            EnsureMarker(root, BreakableSceneKind.Platform);
        }

        private static void InstallWall(GameObject root, bool apply, BreakableBootstrapReport report)
        {
            var marker = root.GetComponent<BreakableBootstrapMarker>();
            if (marker != null) report.RootsAlreadyInstalled++;

            var wall = root.GetComponent<SwordBreakableWall2D>();
            if (wall != null)
            {
                report.WallInstalled = true;
                report.Messages.Add(root.name + ": SwordBreakableWall2D already present");
                if (apply) EnsureMarker(root, BreakableSceneKind.Wall);
                return;
            }

            Collider2D collider = EnsureCollider(root, apply, report);
            if (collider == null)
            {
                if (!apply) report.Messages.Add(root.name + ": would add SwordBreakableWall2D");
                return;
            }

            if (!apply)
            {
                report.Messages.Add(root.name + ": would add SwordBreakableWall2D");
                return;
            }

            try
            {
                wall = root.AddComponent<SwordBreakableWall2D>();
            }
            catch (Exception exception)
            {
                Debug.LogError("[BreakableBootstrap] Failed to add SwordBreakableWall2D to '" + root.name + "': " + exception);
                wall = null;
            }

            if (wall == null)
            {
                report.Messages.Add(root.name + ": failed to add SwordBreakableWall2D");
                return;
            }

            report.WallInstalled = true;
            report.BehaviorAttached = true;
            report.Messages.Add(root.name + ": SwordBreakableWall2D attached");

            EnsureMarker(root, BreakableSceneKind.Wall);
        }

        private static void EnsureMarker(GameObject root, BreakableSceneKind kind)
        {
            var marker = root.GetComponent<BreakableBootstrapMarker>();
            if (marker == null)
            {
                marker = root.AddComponent<BreakableBootstrapMarker>();
            }
            marker.Stamp(MarkerVersion, kind);
        }

        /// <summary>
        /// Adds the behaviour while the root is temporarily inactive so serialized fields can
        /// be configured before Awake runs. The root's active state is restored immediately;
        /// these roots carry no other components that react to the toggle.
        /// </summary>
        private static T AddComponentBeforeAwake<T>(GameObject root, Action<T> configure) where T : Component
        {
            bool wasActive = root.activeSelf;
            if (wasActive) root.SetActive(false);

            T component;
            try
            {
                component = root.AddComponent<T>();
                if (configure != null) configure(component);
            }
            finally
            {
                if (wasActive) root.SetActive(true);
            }

            return component;
        }

        private static void FillPlatformDefaults(ProximityBarrelTrap2D trap, Sprite fragmentSprite)
        {
            if (trap.BarrelSprite == null && fragmentSprite != null)
            {
                trap.BarrelSprite = fragmentSprite;
            }
        }

        private static Collider2D EnsureCollider(GameObject root, bool apply, BreakableBootstrapReport report)
        {
            var existing = root.GetComponent<Collider2D>();
            if (existing != null)
            {
                report.CollidersExisting++;
                return existing;
            }

            Vector2 center;
            Vector2 size;
            if (!TryComputeLocalBounds(root, out center, out size))
            {
                report.Messages.Add(root.name + ": no sprite renderer children, collider not fitted");
                if (apply)
                {
                    Debug.LogWarning("[BreakableBootstrap] '" + root.name + "' has no SpriteRenderer children; skipping collider fit.");
                }
                return null;
            }

            if (!apply)
            {
                report.CollidersPlanned++;
                report.Messages.Add(root.name + ": would fit BoxCollider2D offset=" + center + " size=" + size);
                return null;
            }

            // Plain solid collider for both kinds. A PlatformEffector2D is deliberately not
            // added: these roots are breakable props, not authored jump-through traversal
            // surfaces, so one-way behaviour would be a gameplay guess.
            var box = root.AddComponent<BoxCollider2D>();
            box.offset = center;
            box.size = size;
            box.isTrigger = false;

            report.CollidersCreated++;
            report.Messages.Add(root.name + ": BoxCollider2D fitted offset=" + center + " size=" + size);
            return box;
        }

        /// <summary>
        /// Local-space AABB of all child sprite renderers, robust to child scale/offset
        /// and root rotation. Returns false when there is nothing to fit.
        /// </summary>
        private static bool TryComputeLocalBounds(GameObject root, out Vector2 center, out Vector2 size)
        {
            center = Vector2.zero;
            size = Vector2.zero;

            var scale = root.transform.lossyScale;
            if (Mathf.Abs(scale.x) < 1e-5f || Mathf.Abs(scale.y) < 1e-5f)
            {
                return false;
            }

            var renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            bool any = false;
            Vector2 min = Vector2.zero;
            Vector2 max = Vector2.zero;
            Transform rootTransform = root.transform;

            for (int r = 0; r < renderers.Length; r++)
            {
                var sr = renderers[r];
                if (sr == null || sr.sprite == null) continue;

                Bounds bounds = sr.bounds;
                for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
                {
                    float x = (cornerIndex == 0 || cornerIndex == 3) ? bounds.min.x : bounds.max.x;
                    float y = (cornerIndex < 2) ? bounds.min.y : bounds.max.y;
                    Vector3 local = rootTransform.InverseTransformPoint(new Vector3(x, y, bounds.center.z));

                    if (!any)
                    {
                        min = new Vector2(local.x, local.y);
                        max = min;
                        any = true;
                    }
                    else
                    {
                        min = Vector2.Min(min, new Vector2(local.x, local.y));
                        max = Vector2.Max(max, new Vector2(local.x, local.y));
                    }
                }
            }

            if (!any) return false;

            center = (min + max) * 0.5f;
            size = max - min;
            size.x = Mathf.Max(size.x, 0.01f);
            size.y = Mathf.Max(size.y, 0.01f);
            return true;
        }
    }
}
