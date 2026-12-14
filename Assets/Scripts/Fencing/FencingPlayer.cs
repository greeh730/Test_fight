// Assets/Scripts/Fencing/FencingPlayer.cs
using System.Collections.Generic;
using UnityEngine;

namespace Fencing
{
    /// <summary>
    /// Тестовый персонаж игрока.
    /// Визуализируется как 2D-прямоугольник, слушает события OnAttack от FencingWheel
    /// и активирует видимый хитбокс меча в заданном направлении.
    /// </summary>
    public class FencingPlayer : MonoBehaviour
    {
        [Header("Ссылки")]
        [Tooltip("Ссылка на колесо фехтования")]
        [SerializeField] private FencingWheel fencingWheel;

        [Tooltip("Хитбокс рассечения мечом")]
        [SerializeField] private SwordHitbox swordHitbox;

        [Header("--- Настройки атаки ---")]
        [Tooltip("Длительность анимации удара в секундах (синхронизируется с PlayerAnimationController2D)")]
        [Min(0.01f)]
        [SerializeField] private float attackDuration = 1.0f;

        private SpriteRenderer spriteRenderer;
        private Combat.Player.PlayerAnimationController2D animController;
        private Combat.Player.PlayerController2D _playerController;
        private Combat.Player.PlayerHealth2D _playerHealth;
        private bool _hasPendingAttack;
        private AttackDirection _pendingAttackDirection;
        private float _pendingAttackAngle;

        public bool IsAttacking => (animController != null && animController.IsAttacking);

        public float AttackDuration
        {
            get => animController != null ? animController.AttackDuration : attackDuration;
            set
            {
                attackDuration = Mathf.Max(0.05f, value);
                if (animController != null) animController.AttackDuration = attackDuration;
            }
        }


        private void Awake()
        {
            if (fencingWheel == null)
            {
#if UNITY_6000_0_OR_NEWER
                fencingWheel = FindAnyObjectByType<FencingWheel>();
#else
                fencingWheel = FindObjectOfType<FencingWheel>();
#endif
            }

            if (swordHitbox == null)
            {
                swordHitbox = GetComponentInChildren<SwordHitbox>();
                if (swordHitbox == null)
                {
                    GameObject hitboxObj = new GameObject("SwordHitbox");
                    hitboxObj.transform.SetParent(transform, false);
                    swordHitbox = hitboxObj.AddComponent<SwordHitbox>();
                }
            }

            animController = GetComponent<Combat.Player.PlayerAnimationController2D>();
            _playerController = GetComponent<Combat.Player.PlayerController2D>();
            _playerHealth = GetComponent<Combat.Player.PlayerHealth2D>();
            if (animController != null)
            {
                if (Mathf.Abs(attackDuration - 1.0f) > 0.001f)
                {
                    animController.AttackDuration = attackDuration;
                }
                else
                {
                    attackDuration = animController.AttackDuration;
                }
            }

            SetupPlayerVisual();
        }

        private void OnEnable()
        {
            if (fencingWheel != null)
            {
                fencingWheel.OnAttack += HandleAttack;
            }

            if (animController == null) animController = GetComponent<Combat.Player.PlayerAnimationController2D>();
            if (animController != null)
            {
                animController.OnAttackStrike += HandleAttackStrike;
                animController.OnAttackCancelled += HandleAttackCancelled;
            }
        }

        private void OnDisable()
        {
            if (fencingWheel != null)
            {
                fencingWheel.OnAttack -= HandleAttack;
            }

            if (animController != null)
            {
                animController.OnAttackStrike -= HandleAttackStrike;
                animController.OnAttackCancelled -= HandleAttackCancelled;
            }
            _hasPendingAttack = false;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
        }

        private void HandleAttack(AttackDirection direction)
        {
            if (Magic.EtherealSpell.IsPlayerEthereal || Magic.SoulLinkSpell.IsSelectingTargets)
            {
                return;
            }

            // Нельзя прервать текущий удар или атаковать повторно, пока идет анимация
            if (IsAttacking)
            {
                return;
            }

            var upgrades = GetComponent<Combat.Player.PlayerHealth2D>();
            StartAttack(direction, upgrades ? upgrades.ShopAttackSpeedMultiplier : 1f);
        }

        private void StartAttack(AttackDirection direction, float speedMultiplier)
        {
            string arrow = FencingWheelUI.GetDirectionArrow(direction);
            Debug.Log($"<color=#33CCFF>[Fencing Slash]</color> Игрок наносит удар в направлении: <b>{direction} {arrow}</b>");

            if (animController == null) animController = GetComponent<Combat.Player.PlayerAnimationController2D>();
            if (_playerController == null) _playerController = GetComponent<Combat.Player.PlayerController2D>();
            float duration = attackDuration / Mathf.Max(0.1f, speedMultiplier);
            float angle = (fencingWheel != null) ? fencingWheel.GetSectorCenterAngle(direction) : direction.ToAngle();

            Vector2 dirVec = direction.ToVector2();
            if (Mathf.Abs(dirVec.x) > 0.05f)
            {
                if (_playerController != null)
                {
                    if (!_playerController.HasMoveInput) _playerController.SetFacing(dirVec.x);
                }
                else if (spriteRenderer != null) spriteRenderer.flipX = (dirVec.x < 0f);
            }

            if (animController != null)
            {
                _pendingAttackDirection = direction;
                _pendingAttackAngle = angle;
                _hasPendingAttack = true;

                animController.PlayAttackAnimation(direction, speedMultiplier);
                duration = animController.EffectiveAttackDuration;

                if (_playerController != null)
                {
                    _playerController.ApplyAttackLock(duration);
                }
            }
            else
            {
                if (_playerController != null)
                {
                    _playerController.ApplyAttackLock(duration);
                }
                ExecuteAttackStrike(direction, angle);
            }
        }

        private void HandleAttackStrike()
        {
            if (!_hasPendingAttack) return;
            _hasPendingAttack = false;
            ExecuteAttackStrike(_pendingAttackDirection, _pendingAttackAngle);
        }

        private void HandleAttackCancelled()
        {
            _hasPendingAttack = false;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
        }

        public void CancelPendingAttack()
        {
            _hasPendingAttack = false;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
        }

        private void ExecuteAttackStrike(AttackDirection direction, float angle)
        {
            if (swordHitbox != null)
            {
                swordHitbox.PerformSlash(direction, angle);
            }

            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlayPlayerAttack();
            }
        }

        private void SetupPlayerVisual()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null)
            {
                spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            }

            // Если у персонажа уже настроен спрайт (или анимации), не перезаписываем его
            if (spriteRenderer.sprite != null) return;
            int width = 32;
            int height = 56;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);

            Color knightBlue = new Color(0.2f, 0.45f, 0.85f, 1f);
            Color border = new Color(0.1f, 0.2f, 0.4f, 1f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool isBorder = (x == 0 || x == width - 1 || y == 0 || y == height - 1);
                    tex.SetPixel(x, y, isBorder ? border : knightBlue);
                }
            }
            tex.Apply();

            spriteRenderer.sprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 32f);
            spriteRenderer.sortingOrder = 2;
        }

        /// <summary>
        /// Отображает всплывающее сообщение над игроком при успешном парировании.
        /// Текст плавно взлетает вверх, вспыхивает и исчезает.
        /// </summary>
        public void ShowParryFeedback()
        {
            if (FocusManager.Instance != null)
            {
                FocusManager.Instance.NotifyParry();
            }
            StartCoroutine(ParryPopupRoutine());
        }

        private System.Collections.IEnumerator ParryPopupRoutine()
        {
            GameObject popupObj = new GameObject("ParryPopup");
            popupObj.transform.position = transform.position + new Vector3(0f, 1.25f, 0f);

            TextMesh textMesh = popupObj.AddComponent<TextMesh>();
            textMesh.text = "✨ ПАРИРОВАНИЕ! ✨";
            textMesh.fontSize = 28;
            textMesh.characterSize = 0.038f;
            textMesh.alignment = TextAlignment.Center;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.color = new Color(0.2f, 1f, 0.85f, 1f); // Неоновый бирюзово-золотой

            MeshRenderer mr = popupObj.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 15;

            // Кратковременная вспышка игрока
            if (spriteRenderer != null)
            {
                spriteRenderer.color = new Color(0.6f, 0.9f, 1f, 1f);
            }

            Vector3 startPos = popupObj.transform.position;
            Vector3 endPos = startPos + new Vector3(0f, 0.85f, 0f);
            float duration = 0.75f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;

                if (popupObj != null)
                {
                    popupObj.transform.position = Vector3.Lerp(startPos, endPos, Mathf.SmoothStep(0f, 1f, t));
                    float scale = (t < 0.2f) ? Mathf.Lerp(0.5f, 1.25f, t / 0.2f) : Mathf.Lerp(1.25f, 1.0f, (t - 0.2f) / 0.8f);
                    popupObj.transform.localScale = Vector3.one * scale;

                    Color c = textMesh.color;
                    c.a = Mathf.Lerp(1f, 0f, t * t);
                    textMesh.color = c;
                }

                if (spriteRenderer != null)
                {
                    spriteRenderer.color = Color.Lerp(new Color(0.6f, 0.9f, 1f, 1f), Color.white, t * 2f);
                }

                yield return null;
            }

            if (popupObj != null)
            {
                Destroy(popupObj);
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }

        /// <summary>
        /// Вызывается при пропуске удара от врага (если игрок не спарировал атаку).
        /// </summary>
        public void TakeEnemyHit(AttackDirection dir)
        {
            Debug.Log($"<color=#FF4444>[УДАР ВРАГА!]</color> Игрок пропустил удар в зону: <b>{dir}</b>!");
            StartCoroutine(HurtFlashRoutine());
        }

        private System.Collections.IEnumerator HurtFlashRoutine()
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.color = new Color(1f, 0.25f, 0.25f, 1f);
            }

            yield return new WaitForSeconds(0.14f);

            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
            }
        }
    }
}
