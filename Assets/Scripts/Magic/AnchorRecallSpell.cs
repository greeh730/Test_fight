// Assets/Scripts/Magic/AnchorRecallSpell.cs
using UnityEngine;
using Combat.Audio;
using Combat.Common;
using Combat.Player;
using Fencing;

namespace Magic
{
    /// <summary>
    /// Заклинание категории Мобильность: "Якорь возврата" (комбинация Q R E + ПКМ).
    /// 1-е применение: ставит пространственный якорь на позиции игрока (по умолчанию 10с).
    /// По истечении времени якорь исчезает и ничего не происходит.
    /// Если игрок получает удар — якорь мгновенно ломается.
    /// 2-е применение (пока якорь активен и игрок в пределах ~27м):
    /// тянет игрока обратно к якорю с высокой скоростью; во время полёта нельзя атаковать
    /// и применять магию, нет неуязвимости (капканы и перехваты по-прежнему опасны),
    /// а стамина тратится при возврате (при нехватке — риск прилететь в Истощении).
    /// Нельзя активировать возврат в Root или Hitstun.
    /// </summary>
    [DisallowMultipleComponent]
    public class AnchorRecallSpell : BaseMagicSpell
    {
        [Header("--- Настройки якоря возврата ---")]
        [Tooltip("Время жизни точки возврата (сек)")]
        [SerializeField] private float anchorDuration = 10.0f;

        [Tooltip("Максимальная дистанция от игрока до якоря для возврата (метры)")]
        [SerializeField] private float maxRecallDistance = 27.0f;

        [Tooltip("Скорость притягивания игрока к точке возврата")]
        [SerializeField] private float recallSpeed = 16.5f;

        [Tooltip("Стоимость возврата в выносливости (если меньше текущей, уводит в Истощение)")]
        [SerializeField] private float recallStaminaCost = 65f;

        [Tooltip("Дистанция завершения возврата до якоря")]
        [SerializeField] private float arrivalDistance = 0.45f;

        [Tooltip("Максимальная длительность полёта к якорю (страховка от застревания)")]
        [SerializeField] private float maxRecallDuration = 3.5f;

        [Tooltip("Неуязвимость во время обратного полёта (по умолчанию выключена: капканы и перехваты опасны)")]
        [SerializeField] private bool invulnerableDuringRecall = false;

        [Tooltip("Тратить ли дополнительную ячейку на 2-й этап (возврат к уже поставленному якорю)")]
        [SerializeField] private bool chargeCellOnRecall = false;

        public static bool IsPlayerRecalling { get; private set; }
        public static bool IsPlayerInvulnerableDuringRecall { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsPlayerRecalling = false;
            IsPlayerInvulnerableDuringRecall = false;
        }

        private static Sprite _cachedIcon;
        private static Sprite _barPixelSprite;
        private static Material _unlitMat;

        private PlayerController2D _playerController;
        private PlayerHealth2D _playerHealth;
        private PlayerStamina2D _stamina;
        private FencingPlayer _fencingPlayer;
        private SpriteRenderer _sr;
        private Rigidbody2D _rb;
        private Collider2D _col;

        private bool _hasAnchor;
        private bool _isRecalling;
        private Vector2 _anchorPosition;
        private float _anchorRemaining;
        private float _recallElapsed;
        private float _stuckTimer;
        private float _afterimageTimer;
        private float _sparkleTimer;
        private float _tetherErrorFlashTimer;
        private bool _subscribedToHealth;

        private GameObject _anchorMarkerObj;
        private MagicBinaryAnchorEffect _binaryAnchor;
        private Transform _markerBarFillTransform;
        private SpriteRenderer _markerBarFillSr;
        private LineRenderer _tetherLine;
        private MaterialPropertyBlock _tetherMpb;

        private void Reset()
        {
            ApplyAnchorDefaults();
        }

        protected virtual void Awake()
        {
            ApplyAnchorDefaults();
            CachePlayerRefs();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            CachePlayerRefs();
            SubscribeHealthEvents();
        }

        protected override void OnDisable()
        {
            UnsubscribeHealthEvents();
            ForceCleanupAnchorAndRecall(playCancelVfx: false);
            base.OnDisable();
        }

        private void OnDestroy()
        {
            UnsubscribeHealthEvents();
            ForceCleanupAnchorAndRecall(playCancelVfx: false);
        }

        private void CachePlayerRefs()
        {
            if (_playerController == null) _playerController = GetComponent<PlayerController2D>();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
            if (_stamina == null) _stamina = GetComponent<PlayerStamina2D>();
            if (_fencingPlayer == null) _fencingPlayer = GetComponent<FencingPlayer>();
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_rb == null) _rb = GetComponent<Rigidbody2D>();
            if (_col == null) _col = GetComponent<Collider2D>();
        }

        private void SubscribeHealthEvents()
        {
            if (_subscribedToHealth || _playerHealth == null) return;
            _playerHealth.onDamaged.AddListener(HandlePlayerDamaged);
            _playerHealth.onDeath.AddListener(HandlePlayerDeath);
            _subscribedToHealth = true;
        }

        private void UnsubscribeHealthEvents()
        {
            if (!_subscribedToHealth || _playerHealth == null) return;
            _playerHealth.onDamaged.RemoveListener(HandlePlayerDamaged);
            _playerHealth.onDeath.RemoveListener(HandlePlayerDeath);
            _subscribedToHealth = false;
        }

        private void ApplyAnchorDefaults()
        {
            spellName = "Якорь возврата";
            category = MagicCategory.Mobility;
            comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.R, MagicRuneKey.E };
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Mobility);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Mobility);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Mobility);
            EnsureAnchorIcon();
        }

        private void EnsureAnchorIcon()
        {
            if (spellIcon != null) return;
            if (_cachedIcon == null) _cachedIcon = CreateAnchorIconSprite();
            spellIcon = _cachedIcon;
        }

        public override int GetEffectiveCellCost()
        {
            if (_hasAnchor && !chargeCellOnRecall)
            {
                return 0;
            }
            return base.GetEffectiveCellCost();
        }

        public override bool CanCastNow(out string failReason)
        {
            CachePlayerRefs();

            if (_playerHealth != null && _playerHealth.IsDead)
            {
                failReason = "Невозможно применить!";
                return false;
            }

            if (_isRecalling)
            {
                failReason = "Уже идёт возврат!";
                return false;
            }

            if (!_hasAnchor)
            {
                if (_playerController != null && _playerController.IsHitstunned)
                {
                    MagicFeedbackVfx.PlayActionBlocked();
                    failReason = "Оглушён — нельзя поставить якорь!";
                    return false;
                }

                failReason = null;
                return true;
            }

            // 2-я активация: возврат к якорю
            if (_playerController != null && _playerController.IsRooted)
            {
                MagicFeedbackVfx.PlayActionBlocked();
                failReason = "В путах — возврат невозможен!";
                return false;
            }

            if (_playerController != null && _playerController.IsHitstunned)
            {
                MagicFeedbackVfx.PlayActionBlocked();
                failReason = "Оглушён — возврат невозможен!";
                return false;
            }

            float dist = Vector2.Distance(GetPlayerCenter(), _anchorPosition);
            if (dist > maxRecallDistance)
            {
                _tetherErrorFlashTimer = 0.45f;
                MagicFeedbackVfx.PlayActionBlocked();
                MagicFeedbackVfx.SpawnPulseRing(GetPlayerCenter(), new Color(1f, 0.32f, 0.25f, 0.85f), 0.25f, 1.5f, 0.20f, 132);
                failReason = $"Слишком далеко ({dist:F1}м / {maxRecallDistance:F0}м)!";
                return false;
            }

            if (_stamina != null && (_stamina.IsExhausted || _stamina.CurrentStamina <= 0.01f))
            {
                MagicFeedbackVfx.PlayActionBlocked();
                failReason = "Истощение — нет сил на возврат!";
                return false;
            }

            failReason = null;
            return true;
        }

        protected override void OnCastSuccess()
        {
            if (!_hasAnchor)
            {
                PlaceAnchor();
            }
            else
            {
                StartRecall();
            }
        }

        protected override void OnCastFailure(string reason)
        {
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, "Сбой якоря!", new Color(1f, 0.35f, 0.35f, 1f), 0.85f);
        }

        private void PlaceAnchor()
        {
            CachePlayerRefs();
            DestroyAnchorVisuals();

            Vector2 pos = new Vector2(transform.position.x, transform.position.y);
            _anchorPosition = pos;
            _anchorRemaining = anchorDuration;
            _hasAnchor = true;
            _tetherErrorFlashTimer = 0f;

            CreateAnchorVisuals();
            UpdateAnchorVisuals(Time.time);

            Vector3 vfxCenter = GetAnchorVisualCenter();
            Color binPrimary = new Color(0.10f, 1.00f, 0.68f, 1f);
            Color binSecondary = new Color(0.28f, 0.96f, 1.00f, 1f);
            MagicFeedbackVfx.PlayAnchorPlace();
            MagicBinaryAnchorEffect.SpawnBurst(vfxCenter, binPrimary, binSecondary, 16, 1.05f, 0.48f, 130);
            MagicFeedbackVfx.SpawnDynamicLightFlash(vfxCenter, binPrimary, 4.4f, 1.5f, 0.24f);
            MagicFeedbackVfx.SpawnPulseRing(vfxCenter, binSecondary, 0.25f, 1.85f, 0.24f, 130);
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, $"ЯКОРЬ ({anchorDuration:0}с)", binPrimary, 0.8f, 0.68f, 0.068f, 36);
        }

        private void StartRecall()
        {
            CachePlayerRefs();
            if (!_hasAnchor || _playerController == null) return;

            if (_stamina != null)
            {
                _stamina.ConsumeForAction("AnchorRecall", recallStaminaCost);
            }

            if (_fencingPlayer != null)
            {
                _fencingPlayer.CancelPendingAttack();
            }
            _playerController.StopKunaiRush();
            if (magicManager != null)
            {
                magicManager.ClearInputBuffer();
            }

            _isRecalling = true;
            IsPlayerRecalling = true;
            IsPlayerInvulnerableDuringRecall = invulnerableDuringRecall;
            _recallElapsed = 0f;
            _stuckTimer = 0f;
            _afterimageTimer = 0f;
            _sparkleTimer = 0f;

            Vector3 origin = GetPlayerCenter();
            Color binPrimary = new Color(0.10f, 1.00f, 0.68f, 1f);
            Color binSecondary = new Color(0.28f, 0.96f, 1.00f, 1f);
            MagicFeedbackVfx.PlayAnchorRecallStart();
            MagicFeedbackVfx.ShakeCamera(0.06f, 0.09f);
            MagicFeedbackVfx.SpawnScreenFlash(new Color(0.10f, 0.95f, 0.72f, 0.07f), 0.12f);
            MagicBinaryAnchorEffect.SpawnBurst(origin, binPrimary, binSecondary, 18, 1.10f, 0.48f, 132);
            MagicFeedbackVfx.SpawnDynamicLightFlash(origin, binPrimary, 4.6f, 1.7f, 0.24f);
            MagicFeedbackVfx.SpawnPulseRing(origin, binSecondary, 0.25f, 2.0f, 0.22f, 132);
            if (_sr != null && _sr.sprite != null)
            {
                MagicFeedbackVfx.SpawnAfterimage(_sr.sprite, transform.position, transform.localScale, _sr.flipX, new Color(0.16f, 0.96f, 0.76f, 0.72f), 0.24f, 108);
            }
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, "ВОЗВРАТ!", binPrimary, 0.72f, 0.65f, 0.07f, 36);
        }

        private void FixedUpdate()
        {
            if (!_isRecalling) return;

            CachePlayerRefs();
            if (_playerController == null ||
                (_playerHealth != null && _playerHealth.IsDead) ||
                _playerController.IsHitstunned ||
                _playerController.IsRooted ||
                EtherealSpell.IsPlayerEthereal ||
                (_recallElapsed > 0.05f && !_playerController.IsAnchorRecalling))
            {
                StopRecall(arrived: false, interrupted: true);
                return;
            }

            float dt = Time.fixedDeltaTime;
            _recallElapsed += dt;

            Vector2 currentPos = new Vector2(transform.position.x, transform.position.y);
            Vector2 delta = _anchorPosition - currentPos;
            float dist = delta.magnitude;

            if (dist <= arrivalDistance)
            {
                StopRecall(arrived: true, interrupted: false);
                return;
            }

            float currentSpeed = _rb != null ? _rb.linearVelocity.magnitude : 0f;
            if (_recallElapsed > 0.10f && currentSpeed < 0.75f)
            {
                _stuckTimer += dt;
            }
            else
            {
                _stuckTimer = 0f;
            }

            if (_stuckTimer >= 0.25f || _recallElapsed >= maxRecallDuration)
            {
                StopRecall(arrived: false, interrupted: true);
                return;
            }

            Vector2 dir = delta / Mathf.Max(0.0001f, dist);
            _playerController.SetAnchorRecallState(true, dir * recallSpeed);
        }

        protected override void Update()
        {
            base.Update();

            if (_tetherErrorFlashTimer > 0f)
            {
                _tetherErrorFlashTimer = Mathf.Max(0f, _tetherErrorFlashTimer - Time.deltaTime);
            }

            if (!_hasAnchor) return;

            if (_isRecalling)
            {
                float dt = Time.deltaTime;
                UpdateAnchorVisuals(Time.time);

                _afterimageTimer -= dt;
                if (_afterimageTimer <= 0f)
                {
                    _afterimageTimer = 0.045f;
                    if (_sr != null && _sr.sprite != null)
                    {
                        MagicFeedbackVfx.SpawnAfterimage(_sr.sprite, transform.position, transform.localScale, _sr.flipX, new Color(0.35f, 0.96f, 0.88f, 0.58f), 0.20f, 108);
                    }
                }

                _sparkleTimer -= dt;
                if (_sparkleTimer <= 0f)
                {
                    _sparkleTimer = 0.05f;
                    MagicFeedbackVfx.SpawnBurstParticles(GetPlayerCenter(), new Color(0.45f, 0.96f, 0.88f, 0.85f), 2, 0.5f, 1.8f, 0.20f, 0.09f, 125);
                }
                return;
            }

            _anchorRemaining -= Time.deltaTime;
            if (_anchorRemaining <= 0f)
            {
                ExpireAnchor();
                return;
            }

            UpdateAnchorVisuals(Time.time);
        }

        private void StopRecall(bool arrived, bool interrupted)
        {
            _isRecalling = false;
            IsPlayerRecalling = false;
            IsPlayerInvulnerableDuringRecall = false;

            if (_playerController != null)
            {
                _playerController.StopAnchorRecall();
            }

            if (arrived)
            {
                Vector3 snapPos = new Vector3(_anchorPosition.x, _anchorPosition.y, transform.position.z);
                transform.position = snapPos;
                if (_rb != null)
                {
                    _rb.position = _anchorPosition;
                    _rb.linearVelocity = Vector2.zero;
                }
                Physics2D.SyncTransforms();

                _hasAnchor = false;
                DestroyAnchorVisuals();

                if (_playerController != null)
                {
                    _playerController.TriggerKunaiJuiceScale(1.24f, 0.80f);
                }

                Vector3 center = GetPlayerCenter();
                Color binPrimary = new Color(0.10f, 1.00f, 0.68f, 1f);
                Color binSecondary = new Color(0.28f, 0.96f, 1.00f, 1f);
                MagicFeedbackVfx.PlayAnchorArrive();
                MagicFeedbackVfx.ShakeCamera(0.06f, 0.10f);
                MagicBinaryAnchorEffect.SpawnBurst(center, binPrimary, binSecondary, 20, 1.18f, 0.50f, 132);
                MagicFeedbackVfx.SpawnDynamicLightFlash(center, binPrimary, 4.8f, 1.8f, 0.26f);
                MagicFeedbackVfx.SpawnPulseRing(center, binSecondary, 0.25f, 2.1f, 0.24f, 132);

                if (_stamina != null && _stamina.IsExhausted)
                {
                    CombatFloatingText.Spawn(transform.position + Vector3.up * 1.55f, "ВОЗВРАТ В ИСТОЩЕНИИ!", new Color(1f, 0.45f, 0.20f, 1f), 0.95f, 0.72f, 0.072f, 36);
                }
                else
                {
                    CombatFloatingText.Spawn(transform.position + Vector3.up * 1.45f, "ВОЗВРАТ!", new Color(0.35f, 0.96f, 0.85f, 1f), 0.7f, 0.65f, 0.068f, 36);
                }
            }
            else if (interrupted)
            {
                ShatterAnchor("ВОЗВРАТ ПРЕРВАН!");
            }
        }

        private void HandlePlayerDamaged()
        {
            if (_isRecalling)
            {
                StopRecall(arrived: false, interrupted: true);
            }
            else if (_hasAnchor)
            {
                ShatterAnchor("ЯКОРЬ СЛОМАН!");
            }
        }

        private void HandlePlayerDeath()
        {
            if (_isRecalling)
            {
                StopRecall(arrived: false, interrupted: true);
            }
            else if (_hasAnchor)
            {
                ShatterAnchor("ЯКОРЬ СЛОМАН!");
            }
        }

        private void ShatterAnchor(string text)
        {
            if (!_hasAnchor) return;

            Vector3 anchorCenter = GetAnchorVisualCenter();
            _hasAnchor = false;
            DestroyAnchorVisuals();

            Color errPrimary = new Color(1.00f, 0.22f, 0.26f, 1f);
            Color errSecondary = new Color(1.00f, 0.55f, 0.60f, 1f);
            MagicFeedbackVfx.PlayAnchorShatter();
            MagicFeedbackVfx.ShakeCamera(0.06f, 0.09f);
            MagicBinaryAnchorEffect.SpawnBurst(anchorCenter, errPrimary, errSecondary, 18, 1.10f, 0.46f, 132);
            MagicFeedbackVfx.SpawnDynamicLightFlash(anchorCenter, errPrimary, 4.6f, 1.7f, 0.24f);
            MagicFeedbackVfx.SpawnPulseRing(anchorCenter, errPrimary, 0.25f, 2.0f, 0.24f, 132);
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.55f, text, new Color(1f, 0.32f, 0.26f, 1f), 0.85f, 0.68f, 0.068f, 36);
        }

        private void ExpireAnchor()
        {
            if (!_hasAnchor) return;

            Vector3 anchorCenter = GetAnchorVisualCenter();
            _hasAnchor = false;
            DestroyAnchorVisuals();

            MagicFeedbackVfx.PlayAnchorExpire();
            MagicFeedbackVfx.SpawnBurstParticles(anchorCenter, new Color(0.55f, 0.85f, 0.85f, 0.65f), 6, 0.8f, 2.2f, 0.26f, 0.09f, 125);
        }

        private void ForceCleanupAnchorAndRecall(bool playCancelVfx)
        {
            bool wasRecalling = _isRecalling;
            _isRecalling = false;
            IsPlayerRecalling = false;
            IsPlayerInvulnerableDuringRecall = false;
            _hasAnchor = false;

            if (wasRecalling && _playerController != null)
            {
                _playerController.StopAnchorRecall();
            }

            if (playCancelVfx)
            {
                MagicFeedbackVfx.SpawnBurstParticles(GetPlayerCenter(), new Color(0.55f, 0.88f, 0.92f, 0.7f), 6, 1.0f, 3.0f, 0.24f, 0.10f, 126);
            }

            DestroyAnchorVisuals();
        }

        private Vector3 GetPlayerCenter()
        {
            if (_col != null) return _col.bounds.center;
            return transform.position + Vector3.up * 0.5f;
        }

        private Vector3 GetAnchorVisualCenter()
        {
            float offsetY = _col != null ? (_col.bounds.center.y - transform.position.y) : 0.45f;
            return new Vector3(_anchorPosition.x, _anchorPosition.y + offsetY, 0f);
        }

        private void CreateAnchorVisuals()
        {
            EnsureSharedAssets();
            Vector3 center = GetAnchorVisualCenter();

            _anchorMarkerObj = new GameObject("AnchorRecallMarker");
            _anchorMarkerObj.transform.position = center;

            _binaryAnchor = MagicBinaryAnchorEffect.CreatePersistent(
                center,
                _anchorMarkerObj.transform,
                scale: 1.15f,
                sortingOrder: 112);

            var barRoot = new GameObject("AnchorTimerBar");
            barRoot.transform.SetParent(_anchorMarkerObj.transform, false);
            barRoot.transform.localPosition = new Vector3(0f, 1.02f, 0f);

            var bgObj = new GameObject("BarBg");
            bgObj.transform.SetParent(barRoot.transform, false);
            bgObj.transform.localScale = new Vector3(0.92f, 0.10f, 1f);
            var bgSr = bgObj.AddComponent<SpriteRenderer>();
            bgSr.sprite = _barPixelSprite;
            bgSr.sharedMaterial = _unlitMat;
            bgSr.color = new Color(0.03f, 0.10f, 0.10f, 0.85f);
            bgSr.sortingOrder = 114;

            var fillObj = new GameObject("BarFill");
            fillObj.transform.SetParent(barRoot.transform, false);
            fillObj.transform.localPosition = Vector3.zero;
            fillObj.transform.localScale = new Vector3(0.86f, 0.065f, 1f);
            _markerBarFillTransform = fillObj.transform;
            _markerBarFillSr = fillObj.AddComponent<SpriteRenderer>();
            _markerBarFillSr.sprite = _barPixelSprite;
            _markerBarFillSr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            _markerBarFillSr.color = new Color(0.10f, 1.00f, 0.68f, 0.96f);
            _markerBarFillSr.sortingOrder = 115;

            var lineObj = new GameObject("AnchorTetherLine");
            _tetherLine = lineObj.AddComponent<LineRenderer>();
            _tetherLine.useWorldSpace = true;
            _tetherLine.positionCount = 2;
            _tetherLine.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            _tetherLine.sortingOrder = 109;
            _tetherLine.numCapVertices = 3;
            _tetherLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tetherLine.receiveShadows = false;
            _tetherMpb = new MaterialPropertyBlock();
        }

        private void UpdateAnchorVisuals(float time)
        {
            if (_anchorMarkerObj == null) return;

            bool hideInEthereal = EtherealSpell.IsPlayerEthereal;
            if (_anchorMarkerObj.activeSelf != !hideInEthereal)
            {
                _anchorMarkerObj.SetActive(!hideInEthereal);
            }
            if (_tetherLine != null && _tetherLine.enabled == hideInEthereal)
            {
                _tetherLine.enabled = !hideInEthereal;
            }
            if (hideInEthereal) return;

            float ratio = Mathf.Clamp01(_anchorRemaining / Mathf.Max(0.1f, anchorDuration));
            bool urgent = _anchorRemaining < 1.5f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * (urgent ? 14f : 5.5f));

            float dist = Vector2.Distance(GetPlayerCenter(), _anchorPosition);
            bool outOfRange = !_isRecalling && dist > maxRecallDistance;

            Color mainColor;
            Color secColor;
            float urgency01;
            if (_tetherErrorFlashTimer > 0f || outOfRange)
            {
                mainColor = new Color(1.00f, 0.22f, 0.26f, 1f);
                secColor = new Color(1.00f, 0.55f, 0.60f, 1f);
                urgency01 = 0.95f;
            }
            else if (urgent && !_isRecalling)
            {
                mainColor = new Color(1.00f, 0.68f, 0.16f, 1f);
                secColor = new Color(1.00f, 0.90f, 0.40f, 1f);
                urgency01 = Mathf.Clamp01(1f - _anchorRemaining / 1.5f);
            }
            else
            {
                mainColor = new Color(0.10f, 1.00f, 0.68f, 1f);
                secColor = new Color(0.28f, 0.96f, 1.00f, 1f);
                urgency01 = _isRecalling ? 0.6f : 0f;
            }

            if (_binaryAnchor != null)
            {
                _binaryAnchor.SetPalette(mainColor, secColor, urgency01);
                _binaryAnchor.SetIntensityScale(_isRecalling ? 1.25f : Mathf.Lerp(0.85f, 1.1f, pulse));
            }

            if (_markerBarFillTransform != null && _markerBarFillSr != null)
            {
                float fillWidth = _isRecalling ? 0.86f : (0.86f * ratio);
                _markerBarFillTransform.localScale = new Vector3(fillWidth, 0.065f, 1f);
                _markerBarFillTransform.localPosition = new Vector3(-(0.86f - fillWidth) * 0.5f, 0f, 0f);
                _markerBarFillSr.color = mainColor;
            }

            if (_tetherLine != null)
            {
                Vector3 start = GetPlayerCenter();
                Vector3 end = GetAnchorVisualCenter();
                start.z = 0f;
                end.z = 0f;
                _tetherLine.SetPosition(0, start);
                _tetherLine.SetPosition(1, end);

                if (_tetherMpb == null) _tetherMpb = new MaterialPropertyBlock();
                _tetherLine.GetPropertyBlock(_tetherMpb);
                _tetherMpb.SetFloat("_PixelSteps", 44f);

                if (_isRecalling)
                {
                    _tetherLine.startWidth = 0.15f;
                    _tetherLine.endWidth = 0.09f;
                    _tetherLine.startColor = new Color(0.15f, 1.00f, 0.72f, 0.96f);
                    _tetherLine.endColor = new Color(0.35f, 0.98f, 1.00f, 0.98f);
                    _tetherMpb.SetColor("_CoreColor", new Color(0.82f, 1.00f, 0.96f, 1f));
                    _tetherMpb.SetColor("_EdgeColor", mainColor);
                    _tetherMpb.SetFloat("_Tension", 0.95f);
                    _tetherMpb.SetFloat("_PulsePos", Mathf.Repeat(time * 2.8f, 1.4f) - 0.2f);
                }
                else
                {
                    float alpha = outOfRange ? Mathf.Lerp(0.55f, 0.90f, pulse) : Mathf.Lerp(0.28f, 0.52f, pulse);
                    _tetherLine.startWidth = outOfRange ? 0.080f : 0.060f;
                    _tetherLine.endWidth = 0.042f;
                    Color lineCol = mainColor;
                    lineCol.a = alpha;
                    _tetherLine.startColor = lineCol;
                    _tetherLine.endColor = new Color(secColor.r, secColor.g, secColor.b, alpha * 1.15f);
                    _tetherMpb.SetColor("_CoreColor", outOfRange ? new Color(1f, 0.70f, 0.65f, 1f) : new Color(0.75f, 1.00f, 0.95f, 1f));
                    _tetherMpb.SetColor("_EdgeColor", mainColor);
                    _tetherMpb.SetFloat("_Tension", outOfRange ? 0.85f : 0.35f);
                    _tetherMpb.SetFloat("_PulsePos", -1f);
                }

                _tetherMpb.SetFloat("_UnscaledTime", time);
                _tetherLine.SetPropertyBlock(_tetherMpb);
            }
        }

        private void DestroyAnchorVisuals()
        {
            if (_anchorMarkerObj != null)
            {
                Destroy(_anchorMarkerObj);
                _anchorMarkerObj = null;
            }
            if (_tetherLine != null)
            {
                Destroy(_tetherLine.gameObject);
                _tetherLine = null;
            }
            _binaryAnchor = null;
            _markerBarFillTransform = null;
            _markerBarFillSr = null;
        }

        private static void EnsureSharedAssets()
        {
            if (_unlitMat == null)
            {
                _unlitMat = MagicFeedbackVfx.GetUnlitMaterial();
            }

            if (_barPixelSprite == null)
            {
                _barPixelSprite = MagicFeedbackVfx.GetWhiteQuadSprite();
            }
        }

        private static Sprite CreateAnchorIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float cx = 32f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color col = Color.clear;
                    float dx = Mathf.Abs(x - cx);

                    // Верхнее кольцо якоря
                    float ringD = Vector2.Distance(new Vector2(x, y), new Vector2(cx, 50f));
                    if (ringD >= 3.0f && ringD <= 6.2f)
                    {
                        col = new Color(0.40f, 0.96f, 0.88f, 1f);
                    }
                    // Стержень якоря
                    else if (dx <= 2.3f && y >= 14f && y <= 45f)
                    {
                        col = new Color(1f, 0.90f, 0.35f, 1f);
                    }
                    // Перекладина
                    else if (dx <= 10.5f && Mathf.Abs(y - 38f) <= 2.2f)
                    {
                        col = new Color(1f, 0.90f, 0.35f, 1f);
                    }
                    // Дуга и лапы внизу
                    else
                    {
                        float arcD = Vector2.Distance(new Vector2(x, y), new Vector2(cx, 28f));
                        if (arcD >= 13.5f && arcD <= 17.5f && y <= 31f)
                        {
                            col = new Color(0.40f, 0.96f, 0.88f, 1f);
                        }
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Mobility;
            if (comboSequence == null || comboSequence.Length == 0)
            {
                comboSequence = new MagicRuneKey[] { MagicRuneKey.Q, MagicRuneKey.R, MagicRuneKey.E };
            }
            EnsureAnchorIcon();
        }
    }
}
