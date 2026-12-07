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

        [Header("--- Буфер атак во время рывка к кунаю ---")]
        [Tooltip("Максимум буферизованных атак во время рывка к метке куная")]
        [Range(1, 4)]
        [SerializeField] private int maxKunaiBufferedAttacks = 2;

        [Tooltip("Ускорение анимации удара для буферизованных атак после прибытия к метке куная")]
        [Range(1.1f, 3.5f)]
        [SerializeField] private float kunaiBufferedAttackSpeedMultiplier = 1.75f;

        private SpriteRenderer spriteRenderer;
        private Combat.Player.PlayerAnimationController2D animController;
        private Combat.Player.PlayerController2D _playerController;
        private Combat.Player.PlayerHealth2D _playerHealth;
        private bool _hasPendingAttack;
        private AttackDirection _pendingAttackDirection;
        private float _pendingAttackAngle;
        private readonly Queue<AttackDirection> _kunaiBufferedAttacks = new Queue<AttackDirection>(2);
        private bool _isExecutingKunaiBuffer;
        private int _kunaiBufferedComboIndex;
        private float _kunaiTintTimer;
        private Color _kunaiTintColor = Color.white;
        private GameObject _kunaiBufferHudObj;
        private SpriteRenderer[] _kunaiBufferOrbRenderers;
        private TextMesh _kunaiBufferArrowText;
        private float _bufferHudPopTimer;

        public StanceType CurrentStance => (fencingWheel != null) ? fencingWheel.CurrentStance : StanceType.Fencing;
        public bool IsAttacking => (animController != null && animController.IsAttacking);
        public int KunaiBufferedAttackCount => _kunaiBufferedAttacks.Count;

        public float AttackDuration
        {
            get => animController != null ? animController.AttackDuration : attackDuration;
            set
            {
                attackDuration = Mathf.Max(0.05f, value);
                if (animController != null) animController.AttackDuration = attackDuration;
            }
        }

        public void ToggleStance()
        {
            if (fencingWheel != null) fencingWheel.ToggleStance();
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
                fencingWheel.OnStanceChanged += HandleStanceChanged;
            }

            if (animController == null) animController = GetComponent<Combat.Player.PlayerAnimationController2D>();
            if (animController != null)
            {
                animController.OnAttackStrike += HandleAttackStrike;
                animController.OnAttackCancelled += HandleAttackCancelled;
                animController.OnAttackFinished += HandleAttackFinished;
            }
        }

        private void OnDisable()
        {
            if (fencingWheel != null)
            {
                fencingWheel.OnAttack -= HandleAttack;
                fencingWheel.OnStanceChanged -= HandleStanceChanged;
            }

            if (animController != null)
            {
                animController.OnAttackStrike -= HandleAttackStrike;
                animController.OnAttackCancelled -= HandleAttackCancelled;
                animController.OnAttackFinished -= HandleAttackFinished;
            }
            _hasPendingAttack = false;
            _kunaiTintTimer = 0f;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
            ClearKunaiBufferedAttacks();
        }

        private void Update()
        {
            if (Magic.EtherealSpell.IsPlayerEthereal)
            {
                if (_kunaiBufferHudObj != null && _kunaiBufferHudObj.activeSelf)
                {
                    _kunaiBufferHudObj.SetActive(false);
                }
                _kunaiTintTimer = 0f;
                return;
            }

            if (_kunaiTintTimer > 0f)
            {
                _kunaiTintTimer -= Time.deltaTime;
                if (spriteRenderer != null)
                {
                    float t = Mathf.Clamp01(_kunaiTintTimer / 0.18f);
                    spriteRenderer.color = Color.Lerp(Color.white, _kunaiTintColor, t);
                }
            }

            if (_bufferHudPopTimer > 0f)
            {
                _bufferHudPopTimer -= Time.deltaTime;
            }

            UpdateKunaiBufferHud();
        }

        private void HandleStanceChanged(StanceType stance)
        {
            string stanceName = (stance == StanceType.Magic) ? "МАГИЯ" : "ФЕХТОВАНИЕ";
            string colorHex = (stance == StanceType.Magic) ? "#38B6FF" : "#FF4444";
            Debug.Log($"<color={colorHex}>[STANCE]</color> Стойка изменена на: <b>{stanceName}</b>");

            string popupText = (stance == StanceType.Magic) ? "🔮 МАГИЧЕСКАЯ СТОЙКА 🔮" : "⚔️ СТОЙКА ФЕХТОВАНИЯ ⚔️";
            Color popupColor = (stance == StanceType.Magic) ? new Color(0.25f, 0.75f, 1f, 1f) : new Color(1f, 0.3f, 0.3f, 1f);
            StartCoroutine(StancePopupRoutine(popupText, popupColor));
        }

        private System.Collections.IEnumerator StancePopupRoutine(string text, Color color)
        {
            GameObject popupObj = new GameObject("StancePopup");
            popupObj.transform.position = transform.position + new Vector3(0f, 1.4f, 0f);

            TextMesh textMesh = popupObj.AddComponent<TextMesh>();
            textMesh.text = text;
            textMesh.fontSize = 24;
            textMesh.characterSize = 0.035f;
            textMesh.alignment = TextAlignment.Center;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.color = color;

            MeshRenderer mr = popupObj.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 15;

            Vector3 startPos = popupObj.transform.position;
            Vector3 endPos = startPos + new Vector3(0f, 0.7f, 0f);
            float duration = 0.65f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;

                if (popupObj != null)
                {
                    popupObj.transform.position = Vector3.Lerp(startPos, endPos, Mathf.SmoothStep(0f, 1f, t));
                    float scale = (t < 0.2f) ? Mathf.Lerp(0.5f, 1.15f, t / 0.2f) : Mathf.Lerp(1.15f, 1.0f, (t - 0.2f) / 0.8f);
                    popupObj.transform.localScale = Vector3.one * scale;

                    Color c = textMesh.color;
                    c.a = Mathf.Lerp(1f, 0f, t * t);
                    textMesh.color = c;
                }
                yield return null;
            }

            if (popupObj != null)
            {
                Destroy(popupObj);
            }
        }

        private void HandleAttack(AttackDirection direction)
        {
            // В магической стойке, в бесплотности, выборе Связи душ или возврате к якорю игрок не может бить мечом
            if (CurrentStance == StanceType.Magic || Magic.EtherealSpell.IsPlayerEthereal || Magic.SoulLinkSpell.IsSelectingTargets || Magic.AnchorRecallSpell.IsPlayerRecalling)
            {
                return;
            }

            if (_playerController == null) _playerController = GetComponent<Combat.Player.PlayerController2D>();
            if (_playerController != null && _playerController.IsKunaiRushing)
            {
                TryBufferKunaiAttack(direction);
                return;
            }

            // Нельзя прервать текущий удар или атаковать повторно, пока идет анимация
            if (IsAttacking)
            {
                return;
            }

            StartAttack(direction, speedMultiplier: 1.0f, isKunaiBuffered: false);
        }

        private void StartAttack(AttackDirection direction, float speedMultiplier, bool isKunaiBuffered)
        {
            string arrow = FencingWheelUI.GetDirectionArrow(direction);
            Debug.Log($"<color=#33CCFF>[Fencing Slash]</color> Игрок наносит удар в направлении: <b>{direction} {arrow}</b>{(isKunaiBuffered ? $" (Ускоренный x{speedMultiplier:0.00})" : string.Empty)}");

            if (animController == null) animController = GetComponent<Combat.Player.PlayerAnimationController2D>();
            if (_playerController == null) _playerController = GetComponent<Combat.Player.PlayerController2D>();
            float duration = attackDuration / Mathf.Max(0.1f, speedMultiplier);
            float angle = (fencingWheel != null) ? fencingWheel.GetSectorCenterAngle(direction) : direction.ToAngle();

            Vector2 dirVec = direction.ToVector2();
            if (Mathf.Abs(dirVec.x) > 0.05f)
            {
                if (_playerController != null) _playerController.SetFacing(dirVec.x);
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

            if (isKunaiBuffered)
            {
                Vector3 burstCenter = transform.position + Vector3.up * 0.3f;
                bool isSecondHit = _kunaiBufferedComboIndex >= 2;
                Color streakCol = isSecondHit ? new Color(0.42f, 0.96f, 1f, 0.96f) : new Color(1f, 0.90f, 0.35f, 0.95f);

                Magic.MagicFeedbackVfx.PlayKunaiAcceleratedSlash(_kunaiBufferedComboIndex);
                Magic.MagicFeedbackVfx.SpawnSlashStreak(burstCenter, angle, streakCol, 2.6f, 0.24f, 0.17f, 135);
                Magic.MagicFeedbackVfx.SpawnPulseRing(burstCenter, new Color(0.42f, 0.96f, 1f, 0.85f), 0.2f, 1.55f, 0.18f, 132);
                Magic.MagicFeedbackVfx.SpawnBurstParticles(burstCenter, streakCol, isSecondHit ? 10 : 7, 1.8f, 5.0f, 0.24f, 0.11f, 133);
                Magic.MagicFeedbackVfx.ShakeCamera(isSecondHit ? 0.13f : 0.09f, isSecondHit ? 0.18f : 0.12f);
                if (isSecondHit)
                {
                    Magic.MagicFeedbackVfx.SpawnScreenFlash(new Color(0.42f, 0.96f, 1f, 0.10f), 0.12f);
                }
                if (spriteRenderer != null && spriteRenderer.sprite != null)
                {
                    Magic.MagicFeedbackVfx.SpawnAfterimage(spriteRenderer.sprite, transform.position, transform.localScale, spriteRenderer.flipX, new Color(0.42f, 0.96f, 1f, 0.65f), 0.22f, 108);
                    _kunaiTintColor = streakCol;
                    _kunaiTintTimer = 0.18f;
                }
                Combat.Common.CombatFloatingText.Spawn(
                    transform.position + Vector3.up * (isSecondHit ? 1.75f : 1.50f),
                    isSecondHit ? $"ДВОЙНОЙ УДАР! ⚡ {arrow}" : $"БЫСТРЫЙ УДАР! ⚡ {arrow}",
                    streakCol, 0.62f, 0.58f, 0.064f, 36);

                if (_playerController != null)
                {
                    _playerController.TriggerKunaiJuiceScale(1.22f, 0.84f);
                }

                if (animController == null)
                {
                    if (_kunaiBufferedAttacks.Count > 0)
                    {
                        TryStartNextKunaiBufferedAttack();
                    }
                    else
                    {
                        _isExecutingKunaiBuffer = false;
                    }
                }
            }
        }

        private void TryBufferKunaiAttack(AttackDirection direction)
        {
            if (_kunaiBufferedAttacks.Count >= maxKunaiBufferedAttacks)
            {
                Magic.MagicFeedbackVfx.PlayKunaiBufferFull();
                _bufferHudPopTimer = 0.16f;
                return;
            }

            _kunaiBufferedAttacks.Enqueue(direction);
            int count = _kunaiBufferedAttacks.Count;
            string arrow = FencingWheelUI.GetDirectionArrow(direction);
            Color col = count == 1 ? new Color(1f, 0.90f, 0.35f, 1f) : new Color(0.42f, 0.96f, 1f, 1f);
            var col2D = GetComponent<Collider2D>();
            Vector3 center = col2D != null ? col2D.bounds.center : (transform.position + Vector3.up * 0.3f);

            Combat.Common.CombatFloatingText.Spawn(
                transform.position + Vector3.up * (1.55f + (count - 1) * 0.25f),
                $"БУФЕР {count}/{maxKunaiBufferedAttacks} {arrow}",
                col, 0.75f, 0.65f, 0.066f, 36);
            Magic.MagicFeedbackVfx.SpawnPulseRing(center, col, 0.2f, 1.35f, 0.18f, 132);
            Magic.MagicFeedbackVfx.SpawnBurstParticles(center, col, 6, 1.2f, 3.4f, 0.22f, 0.10f, 133);
            Magic.MagicFeedbackVfx.PlayKunaiBufferCharge(count, maxKunaiBufferedAttacks);

            if (count >= maxKunaiBufferedAttacks)
            {
                Magic.MagicFeedbackVfx.SpawnPulseRing(center, new Color(0.42f, 0.96f, 1f, 0.9f), 0.35f, 2.0f, 0.22f, 133);
                Magic.MagicFeedbackVfx.SpawnScreenFlash(new Color(0.42f, 0.96f, 1f, 0.08f), 0.10f);
                Magic.MagicFeedbackVfx.ShakeCamera(0.06f, 0.08f);
            }

            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                _kunaiTintColor = col;
                _kunaiTintTimer = 0.16f;
            }
            _bufferHudPopTimer = 0.16f;
            UpdateKunaiBufferHud();

            if (Combat.Audio.SoundManager.Instance != null)
            {
                Combat.Audio.SoundManager.Instance.PlaySmoke(0.25f);
            }
        }

        public void ClearKunaiBufferedAttacks()
        {
            _kunaiBufferedAttacks.Clear();
            _isExecutingKunaiBuffer = false;
            _kunaiBufferedComboIndex = 0;
            if (_kunaiBufferHudObj != null)
            {
                _kunaiBufferHudObj.SetActive(false);
            }
        }

        public void ReleaseKunaiBufferedAttacks()
        {
            if (_kunaiBufferedAttacks.Count == 0) return;

            if (_playerHealth == null) _playerHealth = GetComponent<Combat.Player.PlayerHealth2D>();
            if (CurrentStance == StanceType.Magic ||
                Magic.EtherealSpell.IsPlayerEthereal ||
                Magic.SoulLinkSpell.IsSelectingTargets ||
                (_playerHealth != null && _playerHealth.IsDead))
            {
                ClearKunaiBufferedAttacks();
                return;
            }

            _isExecutingKunaiBuffer = true;
            _kunaiBufferedComboIndex = 0;
            TryStartNextKunaiBufferedAttack();
        }

        private void HandleAttackFinished()
        {
            if (!_isExecutingKunaiBuffer) return;

            if (_kunaiBufferedAttacks.Count > 0)
            {
                TryStartNextKunaiBufferedAttack();
            }
            else
            {
                _isExecutingKunaiBuffer = false;
            }
        }

        private void TryStartNextKunaiBufferedAttack()
        {
            if (_playerController == null) _playerController = GetComponent<Combat.Player.PlayerController2D>();
            if (_playerHealth == null) _playerHealth = GetComponent<Combat.Player.PlayerHealth2D>();

            if (_kunaiBufferedAttacks.Count == 0 ||
                CurrentStance == StanceType.Magic ||
                Magic.EtherealSpell.IsPlayerEthereal ||
                Magic.SoulLinkSpell.IsSelectingTargets ||
                (_playerHealth != null && _playerHealth.IsDead) ||
                (_playerController != null && _playerController.IsHitstunned))
            {
                ClearKunaiBufferedAttacks();
                return;
            }

            AttackDirection nextDir = _kunaiBufferedAttacks.Dequeue();
            _kunaiBufferedComboIndex++;
            UpdateKunaiBufferHud();
            StartAttack(nextDir, kunaiBufferedAttackSpeedMultiplier, isKunaiBuffered: true);
        }

        private void EnsureKunaiBufferHud()
        {
            if (_kunaiBufferHudObj != null) return;

            _kunaiBufferHudObj = new GameObject("KunaiBufferHud");
            _kunaiBufferHudObj.transform.SetParent(transform, false);
            _kunaiBufferHudObj.transform.localPosition = new Vector3(0f, 1.35f, 0f);

            int slots = Mathf.Max(2, maxKunaiBufferedAttacks);
            _kunaiBufferOrbRenderers = new SpriteRenderer[slots];
            Sprite softOrb = Magic.MagicFeedbackVfx.GetSoftOrbSprite();
            Material glowMat = Magic.MagicFeedbackVfx.GetGlowParticleMaterial();
            float spacing = 0.28f;
            float startX = -((slots - 1) * spacing) * 0.5f;

            for (int i = 0; i < slots; i++)
            {
                var orbGo = new GameObject($"BufferOrb_{i}");
                orbGo.transform.SetParent(_kunaiBufferHudObj.transform, false);
                orbGo.transform.localPosition = new Vector3(startX + i * spacing, 0f, 0f);
                orbGo.transform.localScale = Vector3.one * 0.22f;

                var sr = orbGo.AddComponent<SpriteRenderer>();
                sr.sprite = softOrb;
                if (glowMat != null) sr.sharedMaterial = glowMat;
                sr.sortingOrder = 136;
                _kunaiBufferOrbRenderers[i] = sr;
            }

            var textGo = new GameObject("BufferArrowsText");
            textGo.transform.SetParent(_kunaiBufferHudObj.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            _kunaiBufferArrowText = textGo.AddComponent<TextMesh>();
            _kunaiBufferArrowText.fontSize = 24;
            _kunaiBufferArrowText.characterSize = 0.048f;
            _kunaiBufferArrowText.alignment = TextAlignment.Center;
            _kunaiBufferArrowText.anchor = TextAnchor.MiddleCenter;
            _kunaiBufferArrowText.color = Color.white;

            var mr = textGo.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 137;

            _kunaiBufferHudObj.SetActive(false);
        }

        private void UpdateKunaiBufferHud()
        {
            int count = _kunaiBufferedAttacks.Count;
            if (count <= 0 || Magic.EtherealSpell.IsPlayerEthereal)
            {
                if (_kunaiBufferHudObj != null && _kunaiBufferHudObj.activeSelf)
                {
                    _kunaiBufferHudObj.SetActive(false);
                }
                return;
            }

            EnsureKunaiBufferHud();
            if (!_kunaiBufferHudObj.activeSelf)
            {
                _kunaiBufferHudObj.SetActive(true);
            }

            Vector3 s = transform.localScale;
            float invX = Mathf.Abs(s.x) > 0.01f ? (1f / Mathf.Abs(s.x)) : 1f;
            float invY = Mathf.Abs(s.y) > 0.01f ? (1f / Mathf.Abs(s.y)) : 1f;
            _kunaiBufferHudObj.transform.localScale = new Vector3(Mathf.Sign(s.x) >= 0 ? invX : -invX, invY, 1f);

            float pop = _bufferHudPopTimer > 0f ? (1f + 0.35f * Mathf.Sin((_bufferHudPopTimer / 0.16f) * Mathf.PI)) : 1f;
            float pulse = 1f + 0.14f * Mathf.Sin(Time.time * (count >= maxKunaiBufferedAttacks ? 12f : 7f));

            if (_kunaiBufferOrbRenderers != null)
            {
                for (int i = 0; i < _kunaiBufferOrbRenderers.Length; i++)
                {
                    SpriteRenderer sr = _kunaiBufferOrbRenderers[i];
                    if (sr == null) continue;
                    bool activeSlot = i < count;
                    if (activeSlot)
                    {
                        sr.color = i == 0 ? new Color(1.45f, 1.25f, 0.40f, 1.00f) : new Color(0.45f, 1.55f, 1.80f, 1.00f);
                        float orbScale = 0.24f * pulse * pop;
                        sr.transform.localScale = new Vector3(orbScale, orbScale, 1f);
                    }
                    else
                    {
                        sr.color = new Color(0.32f, 0.36f, 0.48f, 0.35f);
                        sr.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
                    }
                }
            }

            if (_kunaiBufferArrowText != null)
            {
                string arrows = "⚡";
                foreach (var dir in _kunaiBufferedAttacks)
                {
                    arrows += " " + FencingWheelUI.GetDirectionArrow(dir);
                }
                _kunaiBufferArrowText.text = arrows;
                _kunaiBufferArrowText.color = count >= maxKunaiBufferedAttacks
                    ? new Color(0.45f, 0.96f, 1f, 1f)
                    : new Color(1f, 0.90f, 0.35f, 1f);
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
            _kunaiTintTimer = 0f;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
            ClearKunaiBufferedAttacks();
        }

        public void CancelPendingAttack()
        {
            _hasPendingAttack = false;
            _kunaiTintTimer = 0f;
            if (spriteRenderer != null && !Magic.EtherealSpell.IsPlayerEthereal)
            {
                spriteRenderer.color = Color.white;
            }
            ClearKunaiBufferedAttacks();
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
