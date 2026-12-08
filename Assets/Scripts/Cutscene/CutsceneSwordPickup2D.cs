// Assets/Scripts/Cutscene/CutsceneSwordPickup2D.cs
using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Combat.Player;
using Combat.Common;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Сюжетный подбор меча, упавшего на скелета Вову после переворота комнаты:
    /// - Показывает UI-подсказку [E] при подходе игрока (учитывает переворот камеры на 180°).
    /// - По нажатию [E] игрок подбирает меч, получает возможность бить, отключает фокус (опционально)
    ///   и открывает заблокированный проход дальше.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class CutsceneSwordPickup2D : MonoBehaviour
    {
        [Header("--- Визуал и подсказка ---")]
        [SerializeField] private GameObject swordVisualRoot;
        [SerializeField] private GameObject puddleVisualRoot;
        [SerializeField] private GameObject promptRoot;
        [SerializeField] private string promptKeyText = "E";
        [SerializeField] private Vector3 promptLocalOffset = new Vector3(0f, 1.55f, 0f);

        [Header("--- Падение после переворота ---")]
        [SerializeField] private Transform sourceCeilingSword;
        [SerializeField] private bool dropWithGravityOnEnable = true;
        [SerializeField] private float surfaceOffset = 0.25f;

        [Header("--- Эффекты подбора ---")]
        [SerializeField] private bool disableFocusOnPickup = true;
        [SerializeField] private float bonusSwordDamage = 0f;
        [SerializeField] private float interactRadius = 2.1f;

        [Header("--- Разблокировка прохода ---")]
        [SerializeField] private GameObject[] objectsToDisableOnPickup;
        [SerializeField] private UnityEvent onPickedUp;

        public bool HasPickedUpSword { get; private set; }
        public event Action OnSwordPickedUp;

        private bool _playerInRange;
        private Transform _playerTransform;
        private Camera _mainCam;
        private GameObject _runtimePromptGo;
        private bool _isDropping;
        private float _dropSpeed;
        private float _dropTargetY;
        private float _dropDirY;

        private void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                if (col.size.x < 1f || col.size.y < 1f)
                {
                    col.size = new Vector2(2.6f, 2.6f);
                }
            }

            if (promptRoot != null)
            {
                promptRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (HasPickedUpSword || !dropWithGravityOnEnable) return;

            if (sourceCeilingSword != null)
            {
                Vector3 p = sourceCeilingSword.position;
                transform.position = new Vector3(p.x, p.y, transform.position.z);
            }

            // The sword follows room gravity, not camera roll. The player controller
            // may be disabled during the cutscene, but its gravity state is still valid.
            var player = _playerTransform != null
                ? _playerTransform.GetComponentInParent<PlayerController2D>()
                : FindAnyObjectByType<PlayerController2D>();
            _dropDirY = player != null && player.IsGravityInverted ? 1f : -1f;
            _dropSpeed = 0f;
            _isDropping = false;

            Vector2 origin = transform.position;
            Vector2 dir = new Vector2(0f, _dropDirY);
            var hits = Physics2D.RaycastAll(origin, dir, 16f);
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<PlayerController2D>() != null) continue;
                if (h.collider.GetComponentInParent<Combat.EnemyAIController2D>() != null) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    _dropTargetY = h.point.y - _dropDirY * surfaceOffset;
                    _isDropping = true;
                }
            }
        }

        private void Start()
        {
            _mainCam = Camera.main;
            EnsurePromptObject();
            SetPromptVisible(false);
        }

        private void Update()
        {
            if (HasPickedUpSword) return;

            if (_isDropping)
            {
                _dropSpeed += 26f * Time.deltaTime;
                Vector3 pos = transform.position;
                float nextY = pos.y + _dropDirY * _dropSpeed * Time.deltaTime;
                bool landed = (_dropDirY > 0f && nextY >= _dropTargetY) || (_dropDirY < 0f && nextY <= _dropTargetY);
                if (landed)
                {
                    pos.y = _dropTargetY;
                    transform.position = pos;
                    _isDropping = false;
                    CombatHitSparks.SpawnWhiteSparks(pos, new Vector2(0f, -_dropDirY), 10);
                }
                else
                {
                    pos.y = nextY;
                    transform.position = pos;
                }
            }

            if (_playerTransform == null)
            {
                var pc = FindAnyObjectByType<PlayerController2D>();
                if (pc != null) _playerTransform = pc.transform;
            }

            bool nearByDist = _playerTransform != null &&
                              Vector2.Distance(_playerTransform.position, transform.position) <= interactRadius;

            bool shouldShow = _playerInRange || nearByDist;
            SetPromptVisible(shouldShow);

            if (shouldShow && _runtimePromptGo != null)
            {
                if (_mainCam == null) _mainCam = Camera.main;
                float camZ = _mainCam != null ? _mainCam.transform.eulerAngles.z : 0f;
                _runtimePromptGo.transform.rotation = Quaternion.Euler(0f, 0f, camZ);
                float bob = Mathf.Sin(Time.unscaledTime * 4.5f) * 0.08f;
                _runtimePromptGo.transform.position = transform.position + Quaternion.Euler(0f, 0f, camZ) * (promptLocalOffset + new Vector3(0f, bob, 0f));
            }

            if (shouldShow && WasInteractPressedThisFrame())
            {
                CollectSword();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (HasPickedUpSword) return;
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

        private void CollectSword()
        {
            if (HasPickedUpSword) return;
            HasPickedUpSword = true;
            _playerInRange = false;

            if (swordVisualRoot != null) swordVisualRoot.SetActive(false);
            SetPromptVisible(false);

            // Включаем боевую систему игрока (на случай если меч был выключен) и применяем бонус
            var pc = _playerTransform != null
                ? _playerTransform.GetComponentInParent<PlayerController2D>()
                : FindAnyObjectByType<PlayerController2D>();

            if (pc != null)
            {
                var fencingPlayer = pc.GetComponent<Fencing.FencingPlayer>();
                if (fencingPlayer != null && !fencingPlayer.enabled)
                {
                    fencingPlayer.enabled = true;
                }

                var wheel = FindAnyObjectByType<Fencing.FencingWheel>();
                if (wheel != null && !wheel.enabled)
                {
                    wheel.enabled = true;
                }

                if (bonusSwordDamage > 0.01f)
                {
                    var hitbox = pc.GetComponentInChildren<Fencing.SwordHitbox>(true);
                    if (hitbox != null)
                    {
                        hitbox.Damage += bonusSwordDamage;
                    }
                }

                if (disableFocusOnPickup)
                {
                    var focusCtrl = pc.GetComponent<PlayerFocusController>();
                    if (focusCtrl != null) focusCtrl.enabled = false;
                }
            }

            if (disableFocusOnPickup && global::FocusManager.Instance != null)
            {
                global::FocusManager.Instance.enabled = false;
            }

            if (objectsToDisableOnPickup != null)
            {
                for (int i = 0; i < objectsToDisableOnPickup.Length; i++)
                {
                    if (objectsToDisableOnPickup[i] != null)
                    {
                        objectsToDisableOnPickup[i].SetActive(false);
                    }
                }
            }

            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayParry();
            }

            CombatFloatingText.Spawn(transform.position, "Меч подобран!", new Color(1f, 0.9f, 0.35f), 1.3f, 0.9f);

            OnSwordPickedUp?.Invoke();
            onPickedUp?.Invoke();
        }

        private void EnsurePromptObject()
        {
            if (promptRoot != null)
            {
                _runtimePromptGo = promptRoot;
                return;
            }

            _runtimePromptGo = new GameObject("SwordPrompt_E");
            _runtimePromptGo.transform.SetParent(transform, false);
            _runtimePromptGo.transform.localPosition = promptLocalOffset;

            var canvas = _runtimePromptGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 60;
            var rt = _runtimePromptGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(110f, 80f);
            rt.localScale = new Vector3(0.014f, 0.014f, 1f);

            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_runtimePromptGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.08f, 0.08f, 0.12f, 0.92f);

            var txtGo = new GameObject("KeyText", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(_runtimePromptGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.text = $"[{promptKeyText}]";
            txt.fontSize = 42;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(1f, 0.9f, 0.35f, 1f);
        }

        private void SetPromptVisible(bool visible)
        {
            if (_runtimePromptGo != null && _runtimePromptGo.activeSelf != visible)
            {
                _runtimePromptGo.SetActive(visible);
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
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            {
                return true;
            }
            return false;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }
    }
}
