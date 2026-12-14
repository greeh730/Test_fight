using Combat.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Props
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class AstralUnlockPickup : MonoBehaviour
    {
        public static bool IsUnlocked { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetUnlock()
        {
            IsUnlocked = false;
            SceneManager.sceneLoaded -= InstallOnScenePlayer;
            SceneManager.sceneLoaded += InstallOnScenePlayer;
        }

        public static void RestoreUnlock(bool unlocked)
        {
            IsUnlocked = unlocked;
            if (unlocked) InstallOnScenePlayer(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            foreach (var pickup in FindObjectsByType<AstralUnlockPickup>(FindObjectsInactive.Include))
                pickup.gameObject.SetActive(!unlocked);
        }

        private static void InstallOnScenePlayer(Scene scene, LoadSceneMode mode)
        {
            if (!IsUnlocked && scene.name != "VisualTestScene") return;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var player in root.GetComponentsInChildren<PlayerHealth2D>(true))
                EnsureSpell(player);
        }

        private static void EnsureSpell(PlayerHealth2D player)
        {
            if (!player.GetComponent<Magic.EtherealSpell>()) player.gameObject.AddComponent<Magic.EtherealSpell>();
        }

        private void Awake()
        {
            GetComponent<CircleCollider2D>().isTrigger = true;
            if (IsUnlocked) gameObject.SetActive(false);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            var player = other.GetComponentInParent<PlayerHealth2D>();
            if (IsUnlocked || !player || player.IsDead) return;
            EnsureSpell(player);
            RestoreUnlock(true);
            if (player.gameObject.scene.name == "Second_Area")
                player.GetComponent<Magic.EtherealSpell>().ShowUnlockHint();
        }
    }
}
