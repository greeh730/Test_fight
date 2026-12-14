// Assets/Scripts/Magic/SoulLinkSpell.cs
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Player;
using Combat.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Magic
{
    /// <summary>
    /// R открывает выбор целей. ЛКМ связывает каждого следующего врага с первым.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoulLinkSpell : BaseMagicSpell
    {
        private sealed class CandidateMarker
        {
            public ICombatEntity2D entity;
            public Collider2D collider;
            public GameObject markerObj;
            public MagicSpectralMirrorAura aura;
        }

        [Header("--- Настройки заклинания Связь душ ---")]
        [Tooltip("Замедление времени во время выбора целей")]
        [Range(0.05f, 0.5f)]
        [SerializeField] private float selectionTimeScale = 0.15f;

        [Tooltip("Время расхода одной ячейки во время выбора целей, в реальных секундах")]
        [Min(1f)]
        [SerializeField] private float maxSelectionDuration = 7.0f;

        [Tooltip("Длительность связи между противниками в секундах (<= 0 — пока один не погибнет)")]
        [SerializeField] private float linkDuration = 12.0f;

        private readonly HashSet<ICombatEntity2D> selectedTargets = new HashSet<ICombatEntity2D>();
        private float drainedCellFraction;
        private int selectionEndedFrame = -1;

        [Tooltip("Разрешить выбирать тренировочные манекены в качестве целей")]
        [SerializeField] private bool allowDummyTargets = true;

        [Tooltip("Радиус захвата цели вокруг курсора в мировых единицах")]
        [Min(0.4f)]
        [SerializeField] private float targetPickRadius = 1.65f;

        [Tooltip("Задержка перед возможностью отмены выбора по ПКМ")]
        [SerializeField] private float cancelRmbGracePeriod = 0.25f;

        public static bool IsSelectingTargets { get; private set; }
        public static SoulLinkSpell ActiveInstance { get; private set; }

        private static Sprite _cachedIcon;
        private static Sprite _vignetteSprite;
        private static Material _unlitMat;

        private readonly List<CandidateMarker> _candidates = new List<CandidateMarker>();
        private ICombatEntity2D _firstTarget;
        private ICombatEntity2D _lastHoveredTarget;
        private PlayerHealth2D _playerHealth;
        private float _selectionStartTime;

        private LineRenderer _previewLine;
        private MaterialPropertyBlock _previewMpb;
        private GameObject _overlayCanvasObj;
        private Text _promptText;
        private RectTransform _timerBarFillRt;
        private Image _timerBarFillImg;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsSelectingTargets = false;
            ActiveInstance = null;
        }

        private void Reset()
        {
            ApplySoulLinkDefaults();
        }

        protected virtual void Awake()
        {
            ApplySoulLinkDefaults();
            _playerHealth = GetComponent<PlayerHealth2D>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth2D>();
        }

        protected override void OnDisable()
        {
            if (IsSelectingTargets && ActiveInstance == this)
            {
                EndTargetSelectionRestoreTime();
            }
            if (ActiveInstance == this) ActiveInstance = null;
            base.OnDisable();
        }

        private void OnDestroy()
        {
            if (IsSelectingTargets && ActiveInstance == this)
            {
                EndTargetSelectionRestoreTime();
            }
            if (ActiveInstance == this) ActiveInstance = null;
        }

        private void ApplySoulLinkDefaults()
        {
            spellName = "Связь душ";
            category = MagicCategory.Control;
            comboSequence = System.Array.Empty<MagicRuneKey>();
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Control);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Control);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Control);
            EnsureIcon();
        }

        private void EnsureIcon()
        {
            if (spellIcon != null) return;
            if (_cachedIcon == null) _cachedIcon = CreateSoulLinkIconSprite();
            spellIcon = _cachedIcon;
        }

        public override int GetEffectiveCellCost() => 0; // Оплата постепенно во время выбора.

        public override bool CanCastNow(out string failReason)
        {
            if (!Combat.Props.SoulLinkUnlockPickup.IsUnlocked && gameObject.scene.name != "VisualTestScene")
            {
                failReason = "Связывание ещё не открыто";
                return false;
            }
            if (!FocusManager.Instance.HasCells(1))
            {
                failReason = "Нужна одна ячейка Архе";
                return false;
            }
            List<ICombatEntity2D> found = CollectLivingTargets();
            if (found.Count < 2)
            {
                failReason = "Нужно минимум 2 врага!";
                return false;
            }

            failReason = null;
            return true;
        }

        protected override void OnCastSuccess()
        {
            BeginTargetSelection();
        }

        protected override void OnCastFailure(string reason)
        {
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.4f, "Сбой связи!", new Color(0.95f, 0.3f, 0.65f, 1f), 0.95f);
        }

        private void BeginTargetSelection()
        {
            List<ICombatEntity2D> targets = CollectLivingTargets();
            if (targets.Count < 2)
            {
                CombatFloatingText.Spawn(transform.position + Vector3.up * 1.5f, "Нужно минимум 2 врага!", borderColor, 0.95f);
                return;
            }

            if (FocusManager.Instance != null && FocusManager.Instance.isFocusActive)
            {
                FocusManager.Instance.ExitFocus();
            }

            EnsureVisualAssets();
            EnsureOverlayCanvas();

            IsSelectingTargets = true;
            ActiveInstance = this;
            _firstTarget = null;
            _lastHoveredTarget = null;
            drainedCellFraction = 0f;
            _selectionStartTime = Time.unscaledTime;

            Time.timeScale = selectionTimeScale;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;

            Cursor.visible = true;
            BuildCandidateMarkers(targets);
            UpdatePromptText("СВЯЗЬ ДУШ  •  ЛКМ: выберите 1-го врага  •  R / ПКМ / Esc: закончить");

            if (_overlayCanvasObj != null) _overlayCanvasObj.SetActive(true);
            MagicFeedbackVfx.PlaySoulLinkOpen();
            if (SoundManager.Instance != null) SoundManager.Instance.PlaySmoke(0.55f);
        }

        protected override void Update()
        {
            base.Update();

            if (!IsSelectingTargets || ActiveInstance != this) return;

            if (PauseMenuController.IsGamePaused || (_playerHealth != null && _playerHealth.IsDead))
            {
                CancelTargetSelection();
                return;
            }

            float selectionElapsed = Time.unscaledTime - _selectionStartTime;
            float fraction = Mathf.Clamp01(selectionElapsed / Mathf.Max(0.1f, maxSelectionDuration));
            var focus = FocusManager.Instance;
            focus.ConsumeFocus((fraction - drainedCellFraction) * focus.UnitsPerCell);
            drainedCellFraction = fraction;
            if (fraction >= 1f || focus.focusPercent <= 0f)
            {
                EndTargetSelectionRestoreTime();
                return;
            }

            if (_timerBarFillRt != null)
            {
                float remain01 = Mathf.Clamp01(1f - selectionElapsed / Mathf.Max(0.1f, maxSelectionDuration));
                _timerBarFillRt.localScale = new Vector3(remain01, 1f, 1f);
                if (_timerBarFillImg != null)
                {
                    _timerBarFillImg.color = remain01 < 0.25f
                        ? new Color(1f, 0.32f, 0.38f, 0.95f)
                        : new Color(0.92f, 0.45f, 1f, 0.95f);
                }
            }

            bool cancelPressed = DirectKeyPressed() || ReadEscapeDown() ||
                                 (selectionElapsed >= cancelRmbGracePeriod && ReadRmbDown());
            if (cancelPressed)
            {
                EndTargetSelectionRestoreTime();
                return;
            }

            if (_firstTarget != null && (!(_firstTarget as UnityEngine.Object) || _firstTarget.IsDead))
            {
                EndTargetSelectionRestoreTime();
                return;
            }

            Vector2 worldPos = GetCursorWorldPos2D();
            ICombatEntity2D hovered = FindHoveredCandidate(worldPos);
            if (hovered != null && !ReferenceEquals(hovered, _lastHoveredTarget))
            {
                _lastHoveredTarget = hovered;
                MagicFeedbackVfx.PlaySoulLinkHover();
                MagicFeedbackVfx.SpawnPulseRing(
                    SoulLinkTether.GetEntityCenter(hovered),
                    new Color(1f, 0.92f, 0.4f, 0.85f),
                    0.8f, 2.0f, 0.22f, 134, useUnscaledTime: true);
            }
            else if (hovered == null)
            {
                _lastHoveredTarget = null;
            }

            UpdateCandidateMarkersVisuals(hovered);
            UpdatePreviewLine(worldPos, hovered);

            if (ReadLmbDown() && hovered != null)
            {
                if (_firstTarget == null)
                {
                    _firstTarget = hovered;
                    selectedTargets.Add(hovered);
                    _lastHoveredTarget = null;
                    UpdatePromptText("СВЯЗЬ ДУШ  •  ЛКМ: добавить врага  •  R / ПКМ / Esc: закончить");
                    Vector3 pos1 = SoulLinkTether.GetEntityCenter(_firstTarget);
                    Color goldMagenta = new Color(1f, 0.58f, 0.94f, 0.95f);
                    MagicFeedbackVfx.PlaySoulLinkPickFirst();
                    MagicFeedbackVfx.SpawnDynamicLightFlash(pos1, goldMagenta, 2.8f, 0.9f, 0.18f, useUnscaledTime: true);
                    for (int k = 0; k < _candidates.Count; k++)
                    {
                        if (ReferenceEquals(_candidates[k].entity, _firstTarget) && _candidates[k].aura != null)
                        {
                            _candidates[k].aura.TriggerEchoFlash(1f);
                            break;
                        }
                    }
                    CombatFloatingText.Spawn(pos1 + Vector3.up * 1.0f, "ЦЕЛЬ 1", new Color(1f, 0.9f, 0.45f, 1f), 0.7f, 0.7f, 0.07f, 36);
                    if (SoundManager.Instance != null) SoundManager.Instance.PlaySmoke(0.5f);
                    EnsurePreviewLine();
                }
                else if (!ReferenceEquals(hovered, _firstTarget))
                {
                    ICombatEntity2D first = _firstTarget;
                    ICombatEntity2D second = hovered;

                    SoulLinkTether tether = SoulLinkTether.Create(first, second, linkDuration, 0);
                    if (tether != null)
                    {
                        selectedTargets.Add(second);
                        Vector3 pos1 = SoulLinkTether.GetEntityCenter(first);
                        Vector3 pos2 = SoulLinkTether.GetEntityCenter(second);
                        Vector3 mid = (pos1 + pos2) * 0.5f;
                        Color linkCol = new Color(0.92f, 0.62f, 1f, 0.95f);

                        MagicFeedbackVfx.PlaySoulLinkConnect();
                        MagicFeedbackVfx.ShakeCamera(0.03f, 0.07f);
                        tether.TriggerConnectEcho();
                        MagicFeedbackVfx.SpawnDynamicLightFlash(pos1, linkCol, 3.2f, 1.1f, 0.20f);
                        MagicFeedbackVfx.SpawnDynamicLightFlash(pos2, linkCol, 3.2f, 1.1f, 0.20f);

                        CombatFloatingText.Spawn(mid + Vector3.up * 1.1f, "СВЯЗАНЫ!", linkCol, 1.0f);
                        if (SoundManager.Instance != null) SoundManager.Instance.PlaySmoke(0.9f);
                    }
                }
            }
        }

        internal static bool DirectKeyPressed()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            return keyboard != null && keyboard.rKey.wasPressedThisFrame &&
                !keyboard.leftCtrlKey.isPressed && !keyboard.rightCtrlKey.isPressed;
        }

        private bool showUnlockHint;
        private GUIStyle unlockHintStyle;

        public void ShowUnlockHint() => showUnlockHint = true;

        private void OnGUI()
        {
            if (showUnlockHint) EtherealSpell.DrawAbilityKeyHint(this, "R", ref unlockHintStyle);
        }

        private void LateUpdate()
        {
            if (selectionEndedFrame == Time.frameCount || !DirectKeyPressed() || IsSelectingTargets || EtherealSpell.IsPlayerEthereal ||
                (!Combat.Props.SoulLinkUnlockPickup.IsUnlocked && gameObject.scene.name != "VisualTestScene") ||
                !_playerHealth || _playerHealth.IsDead || Time.timeScale <= 0f || PauseMenuController.IsGamePaused ||
                Combat.Dialogue.DialogueManager.Instance?.IsDialogueActive == true ||
                !TryGetComponent<PlayerController2D>(out var controller) || !controller.isActiveAndEnabled ||
                FocusManager.Instance.isFocusActive) return;

            showUnlockHint = false;

            if (!CanCastNow(out string reason))
            {
                CombatFloatingText.Spawn(transform.position + Vector3.up * 1.4f, reason, borderColor, 0.95f);
                return;
            }

            TryExecuteComboSuccess();
        }

        public void CancelTargetSelection()
        {
            if (!IsSelectingTargets) return;
            EndTargetSelectionRestoreTime();
            MagicFeedbackVfx.PlaySoulLinkCancel();
            CombatFloatingText.Spawn(transform.position + Vector3.up * 1.4f, "Отмена связи", new Color(0.75f, 0.85f, 0.95f, 1f), 0.75f);
        }

        private void EndTargetSelectionRestoreTime()
        {
            selectionEndedFrame = Time.frameCount;
            selectedTargets.Clear();
            IsSelectingTargets = false;
            _firstTarget = null;
            _lastHoveredTarget = null;

            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;

            DestroyCandidateMarkers();
            DestroyPreviewLine();

            if (_overlayCanvasObj != null) _overlayCanvasObj.SetActive(false);
        }

        private List<ICombatEntity2D> CollectLivingTargets()
        {
            var result = new List<ICombatEntity2D>();

#if UNITY_6000_0_OR_NEWER
            var enemies = FindObjectsByType<EnemyAIController2D>();
#else
            var enemies = FindObjectsOfType<EnemyAIController2D>();
#endif
            for (int i = 0; i < enemies.Length; i++)
            {
                var e = enemies[i];
                if (e != null && e.gameObject.activeInHierarchy && !e.IsDead)
                {
                    result.Add(e);
                }
            }

            if (allowDummyTargets)
            {
#if UNITY_6000_0_OR_NEWER
                var dummies = FindObjectsByType<CombatDummy2D>();
#else
                var dummies = FindObjectsOfType<CombatDummy2D>();
#endif
                for (int i = 0; i < dummies.Length; i++)
                {
                    var d = dummies[i];
                    if (d != null && d.gameObject.activeInHierarchy && !d.IsDead)
                    {
                        result.Add(d);
                    }
                }
            }

            return result;
        }

        private void BuildCandidateMarkers(List<ICombatEntity2D> targets)
        {
            DestroyCandidateMarkers();
            for (int i = 0; i < targets.Count; i++)
            {
                ICombatEntity2D ent = targets[i];
                if (ent == null || ent.gameObject == null) continue;

                var markerObj = new GameObject($"SoulLinkMarker_{ent.gameObject.name}");
                markerObj.transform.position = Vector3.zero;

                MagicSpectralMirrorAura aura = MagicSpectralMirrorAura.CreatePersistent(
                    ent,
                    null,
                    markerObj.transform,
                    new Color(0.62f, 0.88f, 1.00f, 0.60f),
                    new Color(0.78f, 0.55f, 0.98f, 0.72f),
                    fallbackSortingOrder: 130,
                    useUnscaledTime: true,
                    lightIntensityMult: 0.35f,
                    showInEthereal: true);

                _candidates.Add(new CandidateMarker
                {
                    entity = ent,
                    collider = ent.gameObject.GetComponent<Collider2D>(),
                    markerObj = markerObj,
                    aura = aura
                });
            }
        }

        private void DestroyCandidateMarkers()
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i].markerObj != null) Destroy(_candidates[i].markerObj);
            }
            _candidates.Clear();
        }

        private ICombatEntity2D FindHoveredCandidate(Vector2 worldPos)
        {
            ICombatEntity2D best = null;
            float bestDist = targetPickRadius;

            for (int i = 0; i < _candidates.Count; i++)
            {
                CandidateMarker c = _candidates[i];
                if (c.entity == null || c.entity.IsDead || c.entity.gameObject == null || !c.entity.gameObject.activeInHierarchy) continue;
                if (selectedTargets.Contains(c.entity)) continue;

                if (c.collider != null && c.collider.OverlapPoint(worldPos))
                {
                    return c.entity;
                }

                Vector2 center = SoulLinkTether.GetEntityCenter(c.entity, c.collider);
                float dist = Vector2.Distance(worldPos, center);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = c.entity;
                }
            }

            return best;
        }

        private void UpdateCandidateMarkersVisuals(ICombatEntity2D hovered)
        {
            for (int i = _candidates.Count - 1; i >= 0; i--)
            {
                CandidateMarker c = _candidates[i];
                if (c.entity == null || c.entity.IsDead || c.entity.gameObject == null || !c.entity.gameObject.activeInHierarchy)
                {
                    if (c.markerObj != null) Destroy(c.markerObj);
                    _candidates.RemoveAt(i);
                    continue;
                }

                c.markerObj.transform.position = Vector3.zero;
                c.markerObj.transform.localScale = Vector3.one;

                bool isFirst = selectedTargets.Contains(c.entity);
                bool isHovered = hovered != null && ReferenceEquals(c.entity, hovered);

                if (isFirst)
                {
                    if (c.aura != null)
                    {
                        c.aura.SetPalette(
                            new Color(0.88f, 0.52f, 1.00f, 0.82f),
                            new Color(1.00f, 0.90f, 0.56f, 0.94f),
                            1.12f,
                            1.25f);
                    }
                }
                else if (isHovered)
                {
                    if (c.aura != null)
                    {
                        c.aura.SetPalette(
                            new Color(1.00f, 0.92f, 0.62f, 0.82f),
                            new Color(0.78f, 0.96f, 1.00f, 0.94f),
                            1.05f,
                            1.20f);
                    }
                }
                else
                {
                    if (c.aura != null)
                    {
                        c.aura.SetPalette(
                            new Color(0.58f, 0.86f, 1.00f, 0.56f),
                            new Color(0.76f, 0.54f, 0.98f, 0.66f),
                            0.68f,
                            0.90f);
                    }
                }
            }
        }

        private const int PreviewSegments = 12;

        private void EnsurePreviewLine()
        {
            if (_previewLine != null) return;
            var go = new GameObject("SoulLinkPreviewLine");
            _previewLine = go.AddComponent<LineRenderer>();
            _previewLine.useWorldSpace = true;
            _previewLine.positionCount = PreviewSegments;
            _previewLine.startWidth = 0.06f;
            _previewLine.endWidth = 0.035f;
            _previewLine.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            _previewLine.startColor = new Color(1.0f, 0.42f, 0.92f, 0.95f);
            _previewLine.endColor = new Color(1.0f, 0.92f, 0.40f, 0.85f);
            _previewLine.sortingOrder = 132;
            _previewLine.numCapVertices = 4;
            _previewLine.numCornerVertices = 4;
            _previewLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _previewLine.receiveShadows = false;
            _previewMpb = new MaterialPropertyBlock();
        }

        private Vector3 GetCandidateMirrorPos(ICombatEntity2D ent)
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (ReferenceEquals(_candidates[i].entity, ent) && _candidates[i].aura != null)
                {
                    return _candidates[i].aura.MirrorCenter;
                }
            }
            if (ent != null && ent.gameObject != null)
            {
                Collider2D col = ent.gameObject.GetComponent<Collider2D>();
                if (col != null) return new Vector3(col.bounds.center.x, col.bounds.min.y, 0f);
                return new Vector3(ent.transform.position.x, ent.transform.position.y, 0f);
            }
            return Vector3.zero;
        }

        private void UpdatePreviewLine(Vector2 worldPos, ICombatEntity2D hovered)
        {
            if (_firstTarget == null || _previewLine == null) return;

            Vector3 start = GetCandidateMirrorPos(_firstTarget);
            Vector3 end = hovered != null ? GetCandidateMirrorPos(hovered) : new Vector3(worldPos.x, worldPos.y, 0f);
            Vector3 delta = end - start;
            float dist = delta.magnitude;
            Vector3 dir = dist > 0.001f ? delta / dist : Vector3.right;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f);
            float tNow = Time.unscaledTime;

            for (int i = 0; i < PreviewSegments; i++)
            {
                float u = i / (float)(PreviewSegments - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                float wave = Mathf.Sin(u * 8f - tNow * 10f) * 0.10f * env * Mathf.Clamp01(dist * 0.4f);
                Vector3 pt = Vector3.Lerp(start, end, u) + perp * wave;
                pt.z = 0f;
                _previewLine.SetPosition(i, pt);
            }

            if (_previewMpb == null) _previewMpb = new MaterialPropertyBlock();
            _previewLine.GetPropertyBlock(_previewMpb);
            if (hovered != null)
            {
                _previewLine.startColor = new Color(1f, 0.92f, 0.35f, 1f);
                _previewLine.endColor = new Color(1f, 0.45f, 0.95f, 1f);
                _previewLine.startWidth = 0.10f;
                _previewLine.endWidth = 0.065f;
                _previewMpb.SetColor("_CoreColor", Color.white);
                _previewMpb.SetColor("_EdgeColor", new Color(1f, 0.55f, 0.92f, 1f));
                _previewMpb.SetFloat("_Tension", 0.92f);
                _previewMpb.SetFloat("_PulsePos", Mathf.Repeat(tNow * 2.2f, 1.4f) - 0.2f);
            }
            else
            {
                _previewLine.startColor = new Color(1.0f, 0.42f, 0.92f, 0.90f);
                _previewLine.endColor = new Color(0.45f, 0.90f, 1.0f, 0.72f);
                _previewLine.startWidth = 0.06f;
                _previewLine.endWidth = 0.035f;
                _previewMpb.SetColor("_CoreColor", new Color(1f, 0.82f, 0.98f, 1f));
                _previewMpb.SetColor("_EdgeColor", new Color(0.95f, 0.35f, 0.88f, 1f));
                _previewMpb.SetFloat("_Tension", 0.45f);
                _previewMpb.SetFloat("_PulsePos", -1f);
            }
            _previewMpb.SetFloat("_UnscaledTime", tNow);
            _previewLine.SetPropertyBlock(_previewMpb);
        }

        private void DestroyPreviewLine()
        {
            if (_previewLine != null)
            {
                Destroy(_previewLine.gameObject);
                _previewLine = null;
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (_overlayCanvasObj != null) return;

            _overlayCanvasObj = new GameObject("SoulLinkOverlayCanvas");
            _overlayCanvasObj.transform.SetParent(transform, false);

            var canvas = _overlayCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 440;

            var scaler = _overlayCanvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var vigObj = new GameObject("Vignette", typeof(RectTransform), typeof(Image));
            vigObj.transform.SetParent(_overlayCanvasObj.transform, false);
            var vrt = vigObj.GetComponent<RectTransform>();
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = Vector2.zero;
            vrt.offsetMax = Vector2.zero;
            var vigImg = vigObj.GetComponent<Image>();
            vigImg.sprite = _vignetteSprite;
            vigImg.color = new Color(0.45f, 0.14f, 0.58f, 0.36f);
            vigImg.raycastTarget = false;

            var labelObj = new GameObject("PromptLabel", typeof(RectTransform), typeof(Text), typeof(Outline));
            labelObj.transform.SetParent(_overlayCanvasObj.transform, false);
            var lrt = labelObj.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.5f, 1f);
            lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(0f, -26f);
            lrt.sizeDelta = new Vector2(820f, 44f);

            _promptText = labelObj.GetComponent<Text>();
            _promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _promptText.fontSize = 22;
            _promptText.fontStyle = FontStyle.Bold;
            _promptText.alignment = TextAnchor.MiddleCenter;
            _promptText.color = new Color(0.95f, 0.82f, 1.0f, 0.96f);
            _promptText.raycastTarget = false;

            var outline = labelObj.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var timerBgObj = new GameObject("TimerBarBg", typeof(RectTransform), typeof(Image));
            timerBgObj.transform.SetParent(_overlayCanvasObj.transform, false);
            var bgRt = timerBgObj.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.5f, 1f);
            bgRt.anchorMax = new Vector2(0.5f, 1f);
            bgRt.pivot = new Vector2(0.5f, 1f);
            bgRt.anchoredPosition = new Vector2(0f, -72f);
            bgRt.sizeDelta = new Vector2(360f, 7f);
            var bgImg = timerBgObj.GetComponent<Image>();
            bgImg.color = new Color(0.08f, 0.05f, 0.12f, 0.85f);
            bgImg.raycastTarget = false;

            var timerFillObj = new GameObject("TimerBarFill", typeof(RectTransform), typeof(Image));
            timerFillObj.transform.SetParent(timerBgObj.transform, false);
            _timerBarFillRt = timerFillObj.GetComponent<RectTransform>();
            _timerBarFillRt.anchorMin = Vector2.zero;
            _timerBarFillRt.anchorMax = Vector2.one;
            _timerBarFillRt.pivot = new Vector2(0f, 0.5f);
            _timerBarFillRt.offsetMin = Vector2.zero;
            _timerBarFillRt.offsetMax = Vector2.zero;
            _timerBarFillImg = timerFillObj.GetComponent<Image>();
            _timerBarFillImg.color = new Color(0.92f, 0.45f, 1f, 0.95f);
            _timerBarFillImg.raycastTarget = false;

            _overlayCanvasObj.SetActive(false);
        }

        private void UpdatePromptText(string msg)
        {
            if (_promptText != null) _promptText.text = msg;
        }

        private static Vector2 GetCursorWorldPos2D()
        {
            Camera cam = Camera.main;
            if (cam == null) return Vector2.zero;

            Vector2 screenPos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null) screenPos = Mouse.current.position.ReadValue();
#else
            screenPos = Input.mousePosition;
#endif
            float depth = Mathf.Abs(cam.transform.position.z);
            Vector3 w = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, depth));
            return new Vector2(w.x, w.y);
        }

        private static bool ReadLmbDown()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null) return Mouse.current.leftButton.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try { return Input.GetMouseButtonDown(0); } catch { }
#endif
            return false;
        }

        private static bool ReadRmbDown()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null) return Mouse.current.rightButton.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try { return Input.GetMouseButtonDown(1); } catch { }
#endif
            return false;
        }

        private static bool ReadEscapeDown()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) return Keyboard.current.escapeKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try { return Input.GetKeyDown(KeyCode.Escape); } catch { }
#endif
            return false;
        }

        private static void EnsureVisualAssets()
        {
            if (_unlitMat == null)
            {
                _unlitMat = MagicFeedbackVfx.GetUnlitMaterial();
            }

            if (_vignetteSprite == null) _vignetteSprite = CreateVignetteSprite(128);
        }

        private static Sprite CreateVignetteSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01((r - 0.50f) / 0.85f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Control;
            comboSequence = System.Array.Empty<MagicRuneKey>();
            EnsureIcon();
        }

        private static Sprite CreateSoulLinkIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            Vector2 pA = new Vector2(18f, 18f);
            Vector2 pB = new Vector2(46f, 46f);
            Vector2 line = pB - pA;
            float lineLenSq = line.sqrMagnitude;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float dA = Vector2.Distance(p, pA);
                    float dB = Vector2.Distance(p, pB);

                    float t = lineLenSq > 0.01f ? Mathf.Clamp01(Vector2.Dot(p - pA, line) / lineLenSq) : 0f;
                    float dLine = Vector2.Distance(p, pA + t * line);

                    Color col = Color.clear;
                    if (dA <= 8.5f || dB <= 8.5f)
                    {
                        float dMin = Mathf.Min(dA, dB);
                        float alpha = Mathf.Clamp01((8.5f - dMin) * 0.8f);
                        col = dMin <= 4.5f
                            ? new Color(1f, 0.92f, 1f, 1f)
                            : new Color(0.92f, 0.30f, 0.85f, alpha);
                    }
                    else if (dLine <= 3.2f)
                    {
                        float alpha = Mathf.Clamp01(1f - dLine / 3.2f);
                        col = dLine <= 1.4f
                            ? new Color(1f, 0.92f, 1f, 0.98f)
                            : new Color(0.35f, 0.88f, 1f, alpha * 0.9f);
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
