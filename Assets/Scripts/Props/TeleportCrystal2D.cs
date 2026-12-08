// Assets/Scripts/Props/TeleportCrystal2D.cs
using UnityEngine;
using UnityEngine.UI;
using Combat.Player;
using Combat.Common;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Props
{
    /// <summary>
    /// Кристалл телепортации, связанный с парным кристаллом.
    /// При подходе игрока показывает подсказку [E], по нажатию переносит игрока к связанному кристаллу.
    /// Корректно работает как при обычной, так и при перевёрнутой на 180° гравитации/камере.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class TeleportCrystal2D : MonoBehaviour
    {
        [Header("--- Связь телепортации ---")]
        [Tooltip("Парный кристалл, к которому телепортируется игрок")]
        [SerializeField] private TeleportCrystal2D linkedCrystal;

        [SerializeField] private float interactRadius = 2.0f;
        [SerializeField] private float teleportCooldown = 0.6f;
        [SerializeField] private Vector2 arrivalOffset = new Vector2(0f, 0.25f);

        [Header("--- Анимация и подсказка ---")]
        [SerializeField] private bool enableHover = true;
        [SerializeField] private float hoverSpeed = 2.6f;
        [SerializeField] private float hoverAmplitude = 0.1f;
        [SerializeField] private Vector3 promptLocalOffset = new Vector3(0f, 1.45f, 0f);
        [SerializeField] private string promptText = "[E] Телепорт";

        private Vector3 _baseLocalPos;
        private float _timeOffset;
        private float _cooldownUntil;
        private bool _playerInRange;
        private Transform _playerTransform;
        private Camera _mainCam;
        private GameObject _promptGo;

        public TeleportCrystal2D LinkedCrystal
        {
            get => linkedCrystal;
            set => linkedCrystal = value;
        }

        public static void LinkPair(TeleportCrystal2D a, TeleportCrystal2D b)
        {
            if (a != null) a.linkedCrystal = b;
            if (b != null) b.linkedCrystal = a;
        }

        private void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                if (col.size.x < 1f || col.size.y < 1f)
                {
                    col.size = new Vector2(2.0f, 2.4f);
                }
            }

            _baseLocalPos = transform.localPosition;
            _timeOffset = Random.Range(0f, 6.28f);
        }

        private void OnEnable()
        {
            _baseLocalPos = transform.localPosition;
            _playerInRange = false;
            SetPromptVisible(false);
        }

        private void Start()
        {
            _mainCam = Camera.main;
            EnsurePromptObject();
            SetPromptVisible(false);
        }

        private void Update()
        {
            if (enableHover)
            {
                float dy = Mathf.Sin((Time.time + _timeOffset) * hoverSpeed) * hoverAmplitude;
                transform.localPosition = _baseLocalPos + new Vector3(0f, dy, 0f);
            }

            if (linkedCrystal == null)
            {
                SetPromptVisible(false);
                return;
            }

            if (_playerTransform == null)
            {
                var pc = FindAnyObjectByType<PlayerController2D>();
                if (pc != null) _playerTransform = pc.transform;
            }

            bool nearByDist = _playerTransform != null &&
                              Vector2.Distance(_playerTransform.position, transform.position) <= interactRadius;

            bool canInteract = (_playerInRange || nearByDist) &&
                               Time.time >= _cooldownUntil &&
                               Time.time >= linkedCrystal._cooldownUntil;

            SetPromptVisible(canInteract);

            if (canInteract && _promptGo != null)
            {
                if (_mainCam == null) _mainCam = Camera.main;
                float camZ = _mainCam != null ? _mainCam.transform.eulerAngles.z : 0f;
                _promptGo.transform.rotation = Quaternion.Euler(0f, 0f, camZ);
                float bob = Mathf.Sin(Time.unscaledTime * 4.2f) * 0.06f;
                _promptGo.transform.position = transform.position + Quaternion.Euler(0f, 0f, camZ) * (promptLocalOffset + new Vector3(0f, bob, 0f));
            }

            if (canInteract && WasInteractPressedThisFrame())
            {
                TeleportPlayer();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsPlayerCollider(other))
            {
                _playerInRange = true;
                _playerTransform = other.GetComponentInParent<PlayerController2D>()?.transform ?? other.transform;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (IsPlayerCollider(other))
            {
                _playerInRange = false;
            }
        }

        private void TeleportPlayer()
        {
            if (linkedCrystal == null || _playerTransform == null) return;

            var pc = _playerTransform.GetComponentInParent<PlayerController2D>();
            Transform targetRoot = pc != null ? pc.transform : _playerTransform;

            _cooldownUntil = Time.time + teleportCooldown;
            linkedCrystal._cooldownUntil = Time.time + teleportCooldown;
            _playerInRange = false;
            SetPromptVisible(false);

            bool inverted = pc != null && pc.IsGravityInverted;
            Vector3 dest = linkedCrystal.transform.position + new Vector3(
                arrivalOffset.x,
                inverted ? -arrivalOffset.y : arrivalOffset.y,
                0f);

            CombatHitSparks.SpawnWhiteSparks(targetRoot.position, Vector2.up, 14);
            targetRoot.position = dest;

            var rb = targetRoot.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
            }

            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam != null)
            {
                Vector3 camPos = _mainCam.transform.position;
                _mainCam.transform.position = new Vector3(dest.x, dest.y, camPos.z);
            }

            CombatHitSparks.SpawnWhiteSparks(dest, inverted ? Vector2.down : Vector2.up, 16);
            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayParry();
            }
        }

        private void EnsurePromptObject()
        {
            if (_promptGo != null) return;

            _promptGo = new GameObject("CrystalPrompt_E");
            _promptGo.transform.SetParent(transform, false);
            _promptGo.transform.localPosition = promptLocalOffset;

            var canvas = _promptGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 60;
            var rt = _promptGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(240f, 70f);
            rt.localScale = new Vector3(0.014f, 0.014f, 1f);

            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_promptGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.05f, 0.1f, 0.16f, 0.9f);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(_promptGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.text = promptText;
            txt.fontSize = 30;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.45f, 0.95f, 1f, 1f);
        }

        private void SetPromptVisible(bool visible)
        {
            if (_promptGo != null && _promptGo.activeSelf != visible)
            {
                _promptGo.SetActive(visible);
            }
        }

        private static bool IsPlayerCollider(Collider2D other)
        {
            if (other == null) return false;
            return other.CompareTag("Player") || other.GetComponentInParent<PlayerController2D>() != null;
        }

        private static bool WasInteractPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        private void OnDrawGizmos()
        {
            if (linkedCrystal != null)
            {
                Gizmos.color = new Color(0.25f, 0.9f, 1f, 0.8f);
                Gizmos.DrawLine(transform.position, linkedCrystal.transform.position);
            }
        }
    }
}
