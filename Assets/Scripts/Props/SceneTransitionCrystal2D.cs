using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Combat.Common;
using Combat.Player;
using Combat.UI;

namespace Combat.Props
{
    /// <summary>
    /// Кристалл перехода на следующую сцену после подтверждения игроком.
    /// Если targetSceneName не задан, загружает следующую сцену по Build Settings (buildIndex + 1).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider2D))]
    public class SceneTransitionCrystal2D : MonoBehaviour
    {
        [Header("--- Переход на сцену ---")]
        [Tooltip("Имя целевой сцены. Если пусто — загружается следующая сцена из Build Settings.")]
        [SerializeField] private string targetSceneName = "";
        [Tooltip("Окно, которое открывается после подтверждения выхода на последней арене.")]
        [SerializeField] private GameObject endingWindow;

        [Tooltip("Длительность плавного затемнения перед загрузкой сцены.")]
        [SerializeField] private float fadeDuration = 0.45f;

        [Header("--- Эффекты ---")]
        [SerializeField] private bool spawnSparksOnTouch = true;

        private bool _triggered;
        private bool confirming;
        private readonly HashSet<Collider2D> contacts = new();
        private PlayerController2D player;
        private SpriteRenderer visual;
        private static SceneTransitionCrystal2D current;
        public static bool HasInteraction => current && current.player && current.player.isActiveAndEnabled;

        private void Reset()
        {
            EnsureTriggerCollider();
        }

        private void Awake()
        {
            EnsureTriggerCollider();
            visual = GetComponentInChildren<SpriteRenderer>();
        }

        private void EnsureTriggerCollider()
        {
            var col = GetComponent<Collider2D>();
            if (col != null && !col.isTrigger)
            {
                col.isTrigger = true;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_triggered || other == null) return;

            var controller = other.GetComponentInParent<PlayerController2D>();
            if (!controller) return;
            player = controller;
            contacts.Add(other);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (contacts.Remove(other) && contacts.Count == 0) CancelPrompt();
        }

        private void OnDisable()
        {
            contacts.Clear();
            CancelPrompt();
        }

        private void CancelPrompt()
        {
            if (current == this) current = null;
            confirming = false;
        }

        private void Update()
        {
            if (_triggered) return;
            if (contacts.Count == 0) return;
            contacts.RemoveWhere(c => !c || !c.enabled || !c.gameObject.activeInHierarchy);
            if (contacts.Count == 0 || !player || !player.isActiveAndEnabled || Time.timeScale <= 0f)
            {
                CancelPrompt();
                return;
            }
            if (current && current != this) return;
            current = this;
            if (Keyboard.current?.eKey.wasPressedThisFrame != true) return;
            if (!confirming)
            {
                confirming = true;
                return;
            }
            confirming = false;
            _triggered = true;

            if (spawnSparksOnTouch)
            {
                CombatHitSparks.SpawnWhiteSparks(transform.position, Vector2.up, 16);
            }

            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayParry();
            }

            if (endingWindow)
            {
                CancelPrompt();
                endingWindow.SetActive(true);
                return;
            }

            LoadNextScene();
        }

        private void OnGUI()
        {
            if (current != this || _triggered || !Camera.main) return;
            var cam = Camera.main;
            var center = visual ? visual.bounds.center : GetComponent<Collider2D>().bounds.center;
            float height = visual ? visual.bounds.extents.magnitude : 0.8f;
            Vector3 point = cam.WorldToScreenPoint(center + cam.transform.up * (height + 0.18f));
            if (point.z <= 0f) return;
            float scale = Mathf.Clamp(Screen.height / 720f, 0.65f, 2f);
            float width = Mathf.Min(330f * scale, Screen.width);
            float x = Mathf.Clamp(point.x, width / 2f, Screen.width - width / 2f);
            float y = Mathf.Clamp(Screen.height - point.y, 100f * scale, Screen.height - 2f);
            var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = Mathf.RoundToInt(16f * scale) };
            if (confirming)
                GUI.Box(new Rect(x - width / 2f, y - 98f * scale, width, 58f * scale),
                    "Вы уверены, что хотите перейти на следующий уровень?", style);
            style.fontSize = Mathf.RoundToInt(22f * scale);
            GUI.Box(new Rect(x - 19f * scale, y - 36f * scale, 38f * scale, 36f * scale), "E", style);
        }

        private void LoadNextScene()
        {
            if (!string.IsNullOrWhiteSpace(targetSceneName))
            {
                ScreenFadeTransition2D.FadeAndLoadScene(targetSceneName, fadeDuration);
                return;
            }

            int nextBuildIndex = SceneManager.GetActiveScene().buildIndex + 1;
            if (nextBuildIndex >= SceneManager.sceneCountInBuildSettings)
            {
                Debug.LogWarning($"[SceneTransitionCrystal2D] Нет следующей сцены в Build Settings (текущий индекс: {SceneManager.GetActiveScene().buildIndex}).", this);
                _triggered = false;
                return;
            }

            if (ScreenFadeTransition2D.Instance != null)
            {
                ScreenFadeTransition2D.Instance.StartFadeOut(fadeDuration, 0f, () =>
                {
                    Time.timeScale = 1.0f;
                    SceneManager.LoadScene(nextBuildIndex);
                });
            }
            else
            {
                Time.timeScale = 1.0f;
                SceneManager.LoadScene(nextBuildIndex);
            }
        }
    }
}
