// Assets/Scripts/Props/Editor/PropBreakageSelfTest.cs
// Editor-only self-test for proximity barrel trap + sword-breakable wall.
// Runs in a throwaway additive scene so the live scene is never touched or saved.
using System;
using System.Text;
using Combat;
using Combat.Common;
using Combat.Props;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Props.EditorTests
{
    public static class PropBreakageSelfTest
    {
        [MenuItem("Tools/Tests/Run Prop Breakage Self Test")]
        public static void RunMenu()
        {
            Debug.Log(Run());
        }

        /// <summary>Runs all checks; returns a report or throws on the first failure.</summary>
        public static string Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new Exception("Run outside play mode");

            var log = new StringBuilder();
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                TestPlatform(preview, log);
                TestWall(preview, log);
                log.Append("PASS");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
            return log.ToString();
        }

        private static void TestPlatform(Scene scene, StringBuilder log)
        {
            GameObject root = NewRoot(scene, "TestPlatform", Vector3.zero);

            GameObject art = new GameObject("Art");
            SceneManager.MoveGameObjectToScene(art, scene);
            art.transform.SetParent(root.transform, false);
            art.transform.localScale = new Vector3(4f, 0.5f, 1f);
            var artSr = art.AddComponent<SpriteRenderer>();
            artSr.sprite = CombatSprites.WhiteBox;

            var trap = root.AddComponent<ProximityBarrelTrap2D>();
            trap.DebrisEnabled = false;

            GameObject player = NewRoot(scene, "FakePlayer", new Vector3(20f, 0f, 0f));
            trap.Initialize(player.transform);

            Check(trap.PlatformCollider != null, "platform collider auto-created", log);
            Check(trap.PlatformCollider != null && trap.PlatformCollider.enabled, "platform collider enabled before break", log);
            Check(trap.BarrelVisual != null, "barrel visual spawned", log);
            Check(trap.BarrelVisual != null && trap.BarrelVisual.GetComponent<Collider2D>() == null, "barrel has no collider (cannot push/damage player)", log);
            Check(trap.BarrelVisual != null && trap.BarrelVisual.GetComponent<SpriteRenderer>().enabled, "barrel visible before drop", log);

            for (int i = 0; i < 10; i++) trap.Tick(0.02f);
            Check(!trap.IsTriggered, "no trigger while player is far", log);
            Check(!trap.IsPlatformBroken, "platform intact while player is far", log);

            player.transform.position = new Vector3(0.5f, 0.6f, 0f);
            trap.Tick(0.02f);
            Check(trap.IsTriggered, "triggered by one-shot player proximity", log);

            Vector3 playerBefore = player.transform.position;
            int ticks = 0;
            while (!trap.IsPlatformBroken && ticks < 500)
            {
                trap.Tick(0.02f);
                ticks++;
            }

            Check(trap.IsPlatformBroken, "platform broken after barrel contact", log);
            Check(trap.PlatformCollider == null || !trap.PlatformCollider.enabled, "platform collider removed on break", log);
            Check(!artSr.enabled, "platform sprite hidden on break", log);
            Check(trap.BarrelVisual == null, "barrel consumed on impact", log);
            Check(player.transform.position == playerBefore, "player untouched by falling barrel", log);
            log.Append("  platform broke after ").Append(ticks).Append(" ticks\n");
        }

        private static void TestWall(Scene scene, StringBuilder log)
        {
            GameObject root = NewRoot(scene, "TestWall", Vector3.zero);

            GameObject art = new GameObject("Art");
            SceneManager.MoveGameObjectToScene(art, scene);
            art.transform.SetParent(root.transform, false);
            art.transform.localScale = new Vector3(1.2f, 2.4f, 1f);
            var artSr = art.AddComponent<SpriteRenderer>();
            artSr.sprite = CombatSprites.WhiteBox;

            var wall = root.AddComponent<SwordBreakableWall2D>();
            wall.DebrisEnabled = false;
            wall.Initialize();

            Check(wall.WallCollider != null && wall.WallCollider.enabled, "wall collider present and enabled", log);
            Check(!(wall is IHurtboxTarget2D), "wall is not IHurtboxTarget2D (spell/projectile path excluded)", log);
            Check(!wall.IsBroken, "wall intact initially", log);

            // Non-sword damage signal (fireball / focus AoE use SendMessage("TakeDamage")).
            root.SendMessage("TakeDamage", 999f, SendMessageOptions.DontRequireReceiver);
            Check(!wall.IsBroken, "wall ignores non-sword TakeDamage signal", log);

            // Sword path: SwordHitbox fallback sends AttackConfig via SendMessage("TakeHit").
            var attack = new AttackConfig { attackName = "Sword", damage = 25f };
            root.SendMessage("TakeHit", attack, SendMessageOptions.DontRequireReceiver);

            Check(wall.IsBroken, "wall breaks from sword TakeHit signal", log);
            Check(wall.WallCollider == null || !wall.WallCollider.enabled, "wall collider removed on break", log);
            Check(!artSr.enabled, "wall sprite hidden on break", log);
            Check(wall.HitsTaken == 1, "wall recorded exactly one sword hit", log);
        }

        private static GameObject NewRoot(Scene scene, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = pos;
            return go;
        }

        private static void Check(bool condition, string name, StringBuilder log)
        {
            if (!condition) throw new Exception("FAILED: " + name);
            log.Append("ok - ").Append(name).Append('\n');
        }
    }
}
