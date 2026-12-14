using UnityEngine;

namespace Combat.UI
{
    public sealed class GameExit : MonoBehaviour
    {
        public void Quit() => QuitApplication();

        public static void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
