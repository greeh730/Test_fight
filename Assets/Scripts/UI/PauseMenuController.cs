using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Combat.Cutscene;
using Combat.Settings;

namespace Combat.UI
{
    /// <summary>
    /// Контроллер меню паузы (Pause Menu).
    /// Останавливает игровой мир (Time.timeScale = 0), блокирует игровой ввод
    /// и отображает интерактивное меню с кнопками.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class PauseMenuController : MonoBehaviour
    {
        public static PauseMenuController Instance { get; private set; }
        public static bool IsGamePaused => Instance != null && Instance.IsPaused;
        public static bool SuppressPauseInput { get; set; }

        public static event Action<bool> OnPauseToggled;

        [Header("--- Hotkeys ---")]
        [Tooltip("Основная клавиша вызова паузы")]
        [SerializeField] private KeyCode pauseKey = KeyCode.Escape;

        [Tooltip("Дополнительная клавиша вызова паузы (по умолчанию None)")]
        [SerializeField] private KeyCode alternativeKey = KeyCode.None;

        [Header("--- UI References ---")]
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private CanvasGroup panelCanvasGroup;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button quickSaveButton;
        [SerializeField] private Button quickLoadButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Text feedbackText;
        [SerializeField] private CombatSettingsUI settingsUI;

        [Header("--- Settings ---")]
        [SerializeField] private float fadeDuration = 0.15f;

        public bool IsPaused { get; private set; } = false;

        private float _previousTimeScale = 1.0f;
        private Coroutine _fadeRoutine;
        private Coroutine _feedbackRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterMenu()
        {
            SceneManager.sceneLoaded -= EnsureMenu;
            SceneManager.sceneLoaded += EnsureMenu;
        }

        private static void EnsureMenu(Scene scene, LoadSceneMode mode)
        {
            if (!Instance) new GameObject("Pause Menu").AddComponent<PauseMenuController>();
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            SetupButtons();
        }

        private void OnEnable()
        {
            CombatSettingsUI.OnSettingsClosed += HandleSettingsClosed;
        }

        private void OnDisable()
        {
            CombatSettingsUI.OnSettingsClosed -= HandleSettingsClosed;
        }

        private void HandleSettingsClosed()
        {
            if (IsPaused)
            {
                var tut = Combat.Tutorial.TutorialManager.Instance;
                if (tut != null && tut.CurrentPhase == Combat.Tutorial.TutorialPhase.SettingsWheelStep)
                {
                    ResumeGame();
                    return;
                }
                SetPanelVisible(true, instant: false);
            }
        }

        private void Start()
        {
            if (settingsUI == null)
            {
                settingsUI = FindAnyObjectByType<CombatSettingsUI>();
            }

            // По умолчанию игра не на паузе, панель скрыта
            SetPanelVisible(false, instant: true);
        }

        private void SetupButtons()
        {
            Bind(resumeButton, "Продолжить", ResumeGame);
            Bind(quickSaveButton, "Загрузиться", ReloadScene);
            Bind(quickLoadButton, MuteLabel, ToggleMute);
            Bind(settingsButton, "Выйти", QuitGame);
        }

        private static void Bind(Button button, string label, UnityEngine.Events.UnityAction action)
        {
            if (!button) return;
            button.GetComponentInChildren<Text>(true).text = label;
            button.onClick.AddListener(action);
        }

        private static string MuteLabel => AudioListener.pause ? "Включить звук" : "Выключить звук";

        private void OnGUI()
        {
            if (pausePanel || !IsPaused || (settingsUI && settingsUI.IsOpen)) return;
            float scale = Mathf.Min(Screen.width / 800f, Screen.height / 500f);
            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width / 2f, Screen.height / 2f), Quaternion.identity, Vector3.one * scale);
            GUILayout.BeginArea(new Rect(-155, -130, 310, 260), GUI.skin.window);
            GUILayout.Label("Пауза");
            if (GUILayout.Button("Продолжить", GUILayout.Height(48))) ResumeGame();
            if (GUILayout.Button("Загрузиться", GUILayout.Height(48))) ReloadScene();
            if (GUILayout.Button(MuteLabel, GUILayout.Height(48))) ToggleMute();
            if (GUILayout.Button("Выйти", GUILayout.Height(48))) QuitGame();
            GUILayout.EndArea();
            GUI.matrix = previousMatrix;
        }

        private void Update()
        {
            if (SuppressPauseInput && !IsPaused) return;

            if (IsPauseKeyPressed())
            {
                if (!IsPaused && IsCutscenePlaying()) return;
                // Если сейчас открыто меню настроек, то клавиша паузы закрывает настройки
                if (settingsUI != null && settingsUI.IsOpen)
                {
                    settingsUI.CloseSettings();
                    return;
                }

                var tutorialMgr = Combat.Tutorial.TutorialManager.Instance;
                if (tutorialMgr != null && tutorialMgr.CurrentPhase == Combat.Tutorial.TutorialPhase.SettingsWheelStep)
                {
                    if (settingsUI != null && !settingsUI.IsOpen)
                    {
                        PauseGame();
                        SetPanelVisible(false, instant: true);
                        settingsUI.OpenSettings();
                        return;
                    }
                }

                TogglePause();
            }
        }

        private bool IsPauseKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (pauseKey == KeyCode.Tab && kb.tabKey.wasPressedThisFrame) return true;
                if (pauseKey == KeyCode.Escape && kb.escapeKey.wasPressedThisFrame) return true;
                if (alternativeKey == KeyCode.Escape && kb.escapeKey.wasPressedThisFrame) return true;
                if (alternativeKey == KeyCode.Tab && kb.tabKey.wasPressedThisFrame) return true;
            }
#endif
            try
            {
                if (pauseKey != KeyCode.None && Input.GetKeyDown(pauseKey)) return true;
                if (alternativeKey != KeyCode.None && Input.GetKeyDown(alternativeKey)) return true;
            }
            catch
            {
                // Fallback для нестандартных платформ
            }

            return false;
        }

        public void TogglePause()
        {
            if (IsPaused)
            {
                ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }

        public void PauseGame()
        {
            if (IsPaused) return;

            if (quickLoadButton) quickLoadButton.GetComponentInChildren<Text>(true).text = MuteLabel;
            IsPaused = true;
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;

            SetPanelVisible(true, instant: false);
            ClearFeedback();

            OnPauseToggled?.Invoke(true);
            Debug.Log("<color=#4EE2EC>[PAUSE]</color> Игра поставлена на паузу (Time.timeScale = 0).");
        }

        public void ResumeGame()
        {
            if (!IsPaused) return;

            // Если были открыты настройки, закрываем их
            if (settingsUI != null && settingsUI.IsOpen)
            {
                settingsUI.CloseSettings();
            }

            IsPaused = false;
            Time.timeScale = _previousTimeScale;

            SetPanelVisible(false, instant: false);

            OnPauseToggled?.Invoke(false);
            Debug.Log($"<color=#4EE2EC>[PAUSE]</color> Игра возобновлена (Time.timeScale = {Time.timeScale}).");
        }

        private static bool IsCutscenePlaying()
        {
            var intro = FindAnyObjectByType<IntroCutsceneSequencer>();
            if (intro && intro.isActiveAndEnabled && !intro.IsFallFinished) return true;
            var recovery = FindAnyObjectByType<IntroIvoRecovery2D>();
            if (recovery && recovery.IsRecoveryRunning) return true;
            foreach (var trigger in FindObjectsByType<CutsceneTrigger2D>(FindObjectsSortMode.None))
                if (trigger.IsPlaying) return true;
            return false;
        }

        private void ReloadScene()
        {
            ResumeGame();
            PlayerDeathScreenUI.RestartGame();
        }

        private void ToggleMute()
        {
            bool mute = !AudioListener.pause;
            var sound = Combat.Audio.SoundManager.Instance;
            if (sound) sound.IsMuted = mute;
            else AudioListener.pause = mute;
            var manager = CombatSettingsManager.Instance;
            if (manager)
            {
                manager.CurrentSettings.isMuted = mute;
                manager.SaveSettings();
            }
            if (quickLoadButton) quickLoadButton.GetComponentInChildren<Text>(true).text = MuteLabel;
        }

        private void QuitGame()
        {
            ResumeGame();
            GameExit.QuitApplication();
        }

        private void SetPanelVisible(bool visible, bool instant)
        {
            if (pausePanel != null)
            {
                pausePanel.SetActive(visible);
            }

            if (panelCanvasGroup != null)
            {
                if (instant || fadeDuration <= 0.01f)
                {
                    panelCanvasGroup.alpha = visible ? 1f : 0f;
                    panelCanvasGroup.interactable = visible;
                    panelCanvasGroup.blocksRaycasts = visible;
                }
                else
                {
                    if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
                    _fadeRoutine = StartCoroutine(FadeRoutine(visible));
                }
            }
        }

        private System.Collections.IEnumerator FadeRoutine(bool visible)
        {
            panelCanvasGroup.blocksRaycasts = visible;
            panelCanvasGroup.interactable = visible;

            float targetAlpha = visible ? 1f : 0f;
            float startAlpha = panelCanvasGroup.alpha;
            float elapsed = 0f;

            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                panelCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / fadeDuration);
                yield return null;
            }

            panelCanvasGroup.alpha = targetAlpha;
            _fadeRoutine = null;
        }

        private void ShowFeedback(string message)
        {
            if (feedbackText == null) return;

            feedbackText.text = message;
            if (_feedbackRoutine != null) StopCoroutine(_feedbackRoutine);
            _feedbackRoutine = StartCoroutine(FeedbackRoutine());
        }

        private System.Collections.IEnumerator FeedbackRoutine()
        {
            if (feedbackText == null) yield break;
            Color c = feedbackText.color;
            c.a = 1f;
            feedbackText.color = c;

            yield return new WaitForSecondsRealtime(2.0f);

            float elapsed = 0f;
            while (elapsed < 0.5f)
            {
                elapsed += Time.unscaledDeltaTime;
                c.a = Mathf.Lerp(1f, 0f, elapsed / 0.5f);
                feedbackText.color = c;
                yield return null;
            }

            c.a = 0f;
            feedbackText.color = c;
            feedbackText.text = string.Empty;
            _feedbackRoutine = null;
        }

        private void ClearFeedback()
        {
            if (feedbackText != null)
            {
                feedbackText.text = string.Empty;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
