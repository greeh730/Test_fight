// Assets/Scripts/Cutscene/CutsceneTrigger2D.cs
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Combat.Cameras;
using Combat.Characters;
using Combat.Dialogue;
using Combat.Player;
using Fencing;
using Magic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Триггерная зона и исполнитель 2D кат-сцен:
    /// - Управляет камерой (панорама, зум, тряска, возврат к игроку)
    /// - Воспроизводит диалоги через DialogueManager (или встроенный fallback-UI, если менеджера нет)
    /// - Двигает и разворачивает персонажей (игрока или NPC), запускает анимации
    /// - Добавляет кинематографичные чёрные полосы и блокирует управление на время сцены.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class CutsceneTrigger2D : MonoBehaviour
    {
        [Header("--- Основные настройки кат-сцены ---")]
        public string cutsceneName = "Новая кат-сцена";
        public bool playOnce = true;
        public bool playOnStart = false;
        public bool lockPlayerControl = true;
        public bool teachFocusAfterDialogue;
        public bool FocusHudUnlocked { get; private set; }
        private GameObject _lessonCanvas;
        private FocusManager _lessonFocus;
        private float _lessonBalance;
        private int _lessonOriginalCapacity;
        public bool showLetterboxBars = true;
        public bool allowSkipWithEscape = true;
        public bool returnCameraAtEnd;
        [Min(0f)] public float cameraReturnDuration = 0.65f;

        [Header("--- Шаги кат-сцены ---")]
        public List<CutsceneStep> steps = new List<CutsceneStep>();

        [Header("--- События ---")]
        public UnityEvent onCutsceneStarted = new UnityEvent();
        public UnityEvent onCutsceneFinished = new UnityEvent();

        private bool _hasPlayed;
        private static CutsceneTrigger2D _activeCutscene;
        [SerializeField] private List<EnemyAIController2D> waitingEnemies = new();
        private static readonly HashSet<CutsceneTrigger2D> _pendingEnemyCutscenes = new();
        private bool _releasedWaitingEnemies;

        internal static bool PausesEnemiesIn(UnityEngine.SceneManagement.Scene scene) =>
            _activeCutscene && _activeCutscene.gameObject.scene == scene;

        internal static bool IsEnemyWaiting(EnemyAIController2D enemy)
        {
            foreach (var cutscene in _pendingEnemyCutscenes)
                if (cutscene && cutscene.waitingEnemies.Contains(enemy)) return true;
            return false;
        }

        private void RefreshEnemyPause()
        {
            foreach (var enemy in EnemyAIController2D.ActiveEnemies)
                if (enemy && enemy.gameObject.scene == gameObject.scene) enemy.RefreshAIPause();
        }
        private DialogueManager _activeDialogue;
        private int _parallelSteps;
        private bool _isPlaying;
        private Coroutine _playRoutine;
        private readonly List<Coroutine> _activeSubRoutines = new List<Coroutine>();
        private readonly Dictionary<Transform, System.Action> _movingActors = new Dictionary<Transform, System.Action>();
        private readonly HashSet<GameObject> _revealedActors = new HashSet<GameObject>();
        private readonly Dictionary<Transform, ActorDisappearance> _disappearingActors = new();

        // Сохранённое состояние игрока и камеры для гарантированного восстановления
        private PlayerController2D _playerController;
        private FencingPlayer _fencingPlayer;
        private PlayerFocusController _focusController;
        private PlayerMagicManager _magicManager;
        private Rigidbody2D _playerRb;

        private bool _savedPlayerCtrlEnabled;
        private bool _savedGravityInverted;
        private bool _savedFencingEnabled;
        private bool _savedFocusEnabled;
        private bool _savedMagicEnabled;
        private bool _playerStateSaved;

        private Camera _mainCam;
        private CameraFollow2D _camFollow;
        private bool _savedCamFollowEnabled;
        private float _savedOrthoSize;
        private bool _cameraStateSaved;
        private bool _cameraTakenOver;
        private Vector3 _cameraCenter;
        private Vector2 _cutsceneCursorOffset;
        private Vector2 _cutsceneCursorVelocity;
        private float _minimumCameraWidth;

        private Vector3 CameraCenter
        {
            get => _cameraTakenOver ? _cameraCenter : _mainCam.transform.position;
            set
            {
                if (_cameraTakenOver) _cameraCenter = value;
                else _mainCam.transform.position = value;
            }
        }

        private void TakeOverCamera()
        {
            if (_cameraTakenOver) return;
            _cameraCenter = _mainCam.transform.position;
            _cutsceneCursorOffset = Vector2.zero;
            _cutsceneCursorVelocity = Vector2.zero;
            if (_camFollow) _camFollow.enabled = false;
            _cameraTakenOver = true;
        }

        private void LateUpdate()
        {
            if (!_cameraTakenOver || !_mainCam) return;
            if (_camFollow)
                _cutsceneCursorOffset = _camFollow.SmoothCutsceneCursorOffset(_cutsceneCursorOffset, ref _cutsceneCursorVelocity);
            Vector2 offset = _minimumCameraWidth > 0f
                ? Vector2.ClampMagnitude(_cutsceneCursorOffset, 0.55f)
                : _cutsceneCursorOffset;
            _mainCam.transform.position = _cameraCenter + (Vector3)offset;
        }
        private bool _resumePreviewPhysics;

        // Fallback UI и letterbox
        private GameObject _runtimeOverlayGo;
        private RectTransform _topBarRect;
        private RectTransform _bottomBarRect;
        private GameObject _fallbackDialoguePanel;
        private Text _fallbackSpeakerText;
        private Text _fallbackBodyText;
        private GameObject _joJoOverlayRoot;
        private bool _fallbackAdvancePressed;
        private bool _fallbackWaitingInput;
        private bool _abortedBySkip;
        private float _savedCamRotZ;

        public bool IsPlaying => _isPlaying;
        public bool HasPlayed => _hasPlayed;

        private void Reset()
        {
            returnCameraAtEnd = true;
            var col = GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.size = new Vector2(4f, 5f);
            }
        }

        private void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void Start()
        {
            if (IsEditorPreview) return;
            if (playOnStart && (!_hasPlayed || !playOnce))
            {
                PlayCutscene();
            }
        }

        private void OnEnable()
        {
            if (!_releasedWaitingEnemies && waitingEnemies.Count > 0)
                _pendingEnemyCutscenes.Add(this);
        }

        private void OnDisable()
        {
            _pendingEnemyCutscenes.Remove(this);
            if (_isPlaying) StopCutscene();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsEditorPreview) return;
            if (_isPlaying) return;
            if (playOnce && _hasPlayed) return;
            if (!IsPlayerCollider(other)) return;

            PlayCutscene();
        }

        internal static bool IsEditorPreview
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.SessionState.GetBool("CutscenePreview.Active", false);
#else
                return false;
#endif
            }
        }

        private void Update()
        {
            if (!_isPlaying) return;

            if (allowSkipWithEscape && !teachFocusAfterDialogue && WasEscapePressed())
            {
                StopCutscene();
                return;
            }

            if (_fallbackWaitingInput && WasAdvancePressed())
            {
                _fallbackAdvancePressed = true;
            }
        }

        private static int PreviewStepIndex
        {
            get
            {
#if UNITY_EDITOR
                if (IsEditorPreview) return UnityEditor.SessionState.GetInt("CutscenePreview.Step", -1);
#endif
                return -1;
            }
        }

        [ContextMenu("Запустить кат-сцену")]
        public void PlayCutscene()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || _activeCutscene != null) return;

            _hasPlayed = true;
            _isPlaying = true;
            _activeCutscene = this;
            RefreshEnemyPause();
            _playRoutine = StartCoroutine(RunCutsceneRoutine());
        }

        public void StopCutscene()
        {
            if (!_isPlaying) return;

            _abortedBySkip = true;
            if (_playRoutine != null)
            {
                StopCoroutine(_playRoutine);
                _playRoutine = null;
            }

            for (int i = 0; i < _activeSubRoutines.Count; i++)
            {
                if (_activeSubRoutines[i] != null) StopCoroutine(_activeSubRoutines[i]);
            }
            _activeSubRoutines.Clear();
            _parallelSteps = 0;

            CleanupRuntimeState();
            _abortedBySkip = false;
            if (PreviewStepIndex < 0) onCutsceneFinished?.Invoke();
        }

        private IEnumerator RunCutsceneRoutine()
        {
            CacheReferences();
            SaveAndLockState();

            int previewStep = PreviewStepIndex;
            if (previewStep >= 0 && previewStep < steps.Count && steps[previewStep] != null)
            {
                var step = steps[previewStep];
                int cameraStep = steps.FindLastIndex(previewStep, previewStep + 1,
                    candidate => candidate?.stepType == CutsceneStepType.CameraMove &&
                                 !ReferenceEquals(candidate, step));
                if (cameraStep >= 0) yield return ExecuteCameraMove(steps[cameraStep], instant: true);
                if (step.stepType == CutsceneStepType.DramaturgLightning && step.lightningCaster)
                {
                    int move = steps.FindLastIndex(previewStep, previewStep + 1,
                        candidate => candidate?.stepType == CutsceneStepType.MoveActor && candidate.actor == step.lightningCaster);
                    if (move >= 0)
                    {
                        var placement = steps[move];
                        step.lightningCaster.position = placement.moveTargetPoint ? placement.moveTargetPoint.position :
                            new Vector3(placement.moveFallbackPos.x, placement.moveFallbackPos.y, step.lightningCaster.position.z);
                    }
                }
                yield return ExecuteStepRoutine(step);
                // Keep the result on screen for inspection until preview is stopped.
                while (_isPlaying) yield return null;
                yield break;
            }

            int initialCameraStep = -1;
            if (IsEditorPreview && _mainCam != null)
            {
                initialCameraStep = steps.FindIndex(step => step?.stepType == CutsceneStepType.CameraMove);
                if (initialCameraStep >= 0)
                    yield return ExecuteCameraMove(steps[initialCameraStep], instant: true);
            }

            if (showLetterboxBars)
            {
                EnsureOverlayCanvas();
                yield return AnimateLetterbox(true, 0.3f);
            }

            onCutsceneStarted?.Invoke();

            for (int i = 0; i < steps.Count; i++)
            {
                if (!_isPlaying) yield break;
                CutsceneStep step = steps[i];
                if (step == null || i == initialCameraStep) continue;

                if (step.waitForCompletion || step.stepType == CutsceneStepType.Dialogue)
                {
                    yield return ExecuteStepRoutine(step);
                }
                else
                {
                    _parallelSteps++;
                    Coroutine sub = StartCoroutine(ExecuteParallelStep(step));
                    _activeSubRoutines.Add(sub);
                }
            }

            while (_parallelSteps > 0) yield return null;
            _activeSubRoutines.Clear();
            if (returnCameraAtEnd && _cameraTakenOver)
            {
                yield return ExecuteCameraReturn(new CutsceneStep { duration = cameraReturnDuration });
            }

            if (showLetterboxBars && _runtimeOverlayGo != null)
            {
                yield return AnimateLetterbox(false, 0.25f);
            }

            if (teachFocusAfterDialogue) yield return TeachFocus();
            CleanupRuntimeState();
            onCutsceneFinished?.Invoke();
            _playRoutine = null;
        }

        private IEnumerator TeachFocus()
        {
            var strike = steps.FindLast(s => s?.stepType == CutsceneStepType.DramaturgLightning);
            if (strike == null || !strike.dramaturgLightningTarget || !strike.lightningCaster || !_playerController) yield break;
            var target = strike.dramaturgLightningTarget;
            var caster = strike.lightningCaster;
            var focus = FocusManager.Instance;
            if (!focus) yield break;
            _lessonFocus = focus;
            _lessonBalance = focus.focusPercent;
            _lessonOriginalCapacity = focus.MaxCells;
            focus.LessonTarget = target;
            focus.SetMaxCells(1);
            focus.RestoreFocusToFull();
            _lessonCanvas = new GameObject("Обучение фокусу", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _lessonCanvas.transform.SetParent(transform, false);
            var canvas = _lessonCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = _lessonCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            var icon = new GameObject("Жест фокуса", typeof(RectTransform), typeof(Combat.Tutorial.MouseGestureGraphic))
                .GetComponent<Combat.Tutorial.MouseGestureGraphic>();
            icon.transform.SetParent(_lessonCanvas.transform, false);
            icon.focusLesson = true;
            icon.raycastTarget = false;
            FocusHudUnlocked = true;
            var body = _playerController.GetComponent<Collider2D>();
            float elapsed = 0;
            while (target && !target.IsDead)
            {
                Vector3 head = body.bounds.center + Vector3.up * body.bounds.extents.y;
                Vector3 screen = _mainCam.WorldToScreenPoint(head);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(screen.x / Screen.width, screen.y / Screen.height);
                icon.rectTransform.anchoredPosition = Vector2.up * 43f;
                icon.facing = target.transform.position.x >= head.x ? 1 : -1;
                elapsed += Time.unscaledDeltaTime;
                icon.SetTime(elapsed);
                yield return null;
            }
            EndFocusLesson(completed: true);
            var line = new DialogueLine("Драматург", "Отлично. Видишь, с него выпали частицы Архе? Они нам понадобятся дальше.",
                new Color32(171, 12, 241, 255)) { speakerActor = caster };
            yield return ExecuteDialogue(new CutsceneStep { dialogueLines = new List<DialogueLine> { line } });
            yield return HideActor(new CutsceneStep { actor = caster });
        }

        private void EndFocusLesson(bool completed = false)
        {
            if (_lessonCanvas) Destroy(_lessonCanvas);
            if (!_lessonFocus) return;
            _lessonFocus.ExitFocus();
            _lessonFocus.LessonTarget = null;
            if (completed) _lessonFocus.CompleteFocusLesson();
            else
            {
                _lessonFocus.SetMaxCells(_lessonOriginalCapacity);
                _lessonFocus.SetFocus(_lessonBalance, instantVisual: true);
            }
            _lessonFocus = null;
        }

        private IEnumerator ExecuteParallelStep(CutsceneStep step)
        {
            yield return ExecuteStepRoutine(step);
            _parallelSteps--;
        }

        private IEnumerator ExecuteStepRoutine(CutsceneStep step)
        {
            switch (step.stepType)
            {
                case CutsceneStepType.Wait:
                    yield return new WaitForSeconds(Mathf.Max(0f, step.duration));
                    break;

                case CutsceneStepType.CameraMove:
                    yield return ExecuteCameraMove(step);
                    break;

                case CutsceneStepType.CameraReturnToPlayer:
                    yield return ExecuteCameraReturn(step);
                    break;

                case CutsceneStepType.CameraShake:
                    yield return ExecuteCameraShake(step.shakeIntensity, Mathf.Max(0.05f, step.duration));
                    break;

                case CutsceneStepType.Dialogue:
                    yield return ExecuteDialogue(step);
                    break;

                case CutsceneStepType.MoveActor:
                    yield return ExecuteMoveActor(step);
                    break;

                case CutsceneStepType.FaceDirection:
                    ExecuteFaceDirection(step);
                    break;

                case CutsceneStepType.PlayAnimation:
                    ExecutePlayAnimation(step);
                    break;

                case CutsceneStepType.SetObjectActive:
                    if (step.targetObject != null) step.targetObject.SetActive(step.setActive);
                    break;

                case CutsceneStepType.ShowActor:
                    ShowActor(step);
                    break;

                case CutsceneStepType.HideActor:
                    yield return HideActor(step);
                    break;

                case CutsceneStepType.KillActor:
                    yield return ExecuteActorDeath(step);
                    break;

                case CutsceneStepType.RobertLightning:
                    yield return ExecuteRobertLightning(step);
                    break;

                case CutsceneStepType.DramaturgLightning:
                    yield return ExecuteDramaturgLightning(step);
                    break;

                case CutsceneStepType.UnityEventAction:
                    step.onExecute?.Invoke();
                    break;

                case CutsceneStepType.BarrelDrop:
                    yield return ExecuteBarrelDrop(step);
                    break;

                case CutsceneStepType.SoulLink:
                    Magic.SoulLinkTether.Create(step.linkedEnemy, step.secondLinkedEnemy, Mathf.Max(0.1f, step.duration), maxActiveLinks: 0);
                    break;

                case CutsceneStepType.LevitateBarrelAttack:
                    yield return ExecuteLevitateBarrelAttack(step);
                    break;

                case CutsceneStepType.CameraRotate:
                    yield return ExecuteCameraRotate(step);
                    break;

                case CutsceneStepType.SpawnPrefab:
                    yield return ExecuteSpawnPrefab(step);
                    break;

                case CutsceneStepType.JoJoOverlay:
                    ExecuteJoJoOverlay(step);
                    break;
            }
        }

        private void ShowActor(CutsceneStep step)
        {
            Transform actor = step.actor;
            if (!actor || actor.GetComponentInParent<PlayerController2D>()) return;

            if (_disappearingActors.Remove(actor, out var disappearance)) disappearance.Cancel();
            if (step.placeActorOnShow && step.appearancePoint)
                actor.position = step.appearancePoint.position;
            if (!actor.gameObject.activeSelf) _revealedActors.Add(actor.gameObject);
            actor.gameObject.SetActive(true);
        }

        private IEnumerator HideActor(CutsceneStep step)
        {
            Transform actor = step.actor;
            if (!ActorDisappearance.TryGetAccent(actor, out Color accent) || _disappearingActors.ContainsKey(actor))
                yield break;

            if (PreviewStepIndex >= 0 && !actor.gameObject.activeSelf)
            {
                int previousShow = steps.FindLastIndex(PreviewStepIndex, PreviewStepIndex + 1,
                    candidate => candidate?.stepType == CutsceneStepType.ShowActor && candidate.actor == actor);
                if (previousShow >= 0) ShowActor(steps[previousShow]);
                else
                {
                    _revealedActors.Add(actor.gameObject);
                    actor.gameObject.SetActive(true);
                }
            }

            if (!actor.gameObject.activeInHierarchy) yield break;
            var disappearance = new ActorDisappearance(actor, accent);
            _disappearingActors.Add(actor, disappearance);
            yield return disappearance.Play();
            if (_disappearingActors.TryGetValue(actor, out var current) && current == disappearance)
                _disappearingActors.Remove(actor);
        }

        private static Material lightningMaterial;

        private IEnumerator ExecuteRobertLightning(CutsceneStep step)
        {
            Transform caster = step.lightningCaster;
            if (!caster || !caster.gameObject.activeInHierarchy || step.lightningTargets == null) yield break;
            var sprite = caster.GetComponentInChildren<SpriteRenderer>();
            Vector3 origin = sprite ? sprite.bounds.center : caster.position;
            Color accent = DialogueUI.RobertAccent;
            for (int i = steps.IndexOf(step) - 1; i >= 0; i--)
            {
                var previous = steps[i];
                if (previous?.stepType != CutsceneStepType.Dialogue || previous.dialogueLines == null) continue;
                var line = previous.dialogueLines.FindLast(l => l != null && l.speakerActor == caster);
                if (line == null) continue;
                if (line.speakerColor.a > 0.01f) accent = line.speakerColor;
                break;
            }

            bool struck = false;
            foreach (var enemy in step.lightningTargets)
            {
                if (!enemy || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;
                var hitbox = enemy.GetComponent<Collider2D>();
                Vector3 impact = hitbox && hitbox.enabled ? hitbox.bounds.center : enemy.transform.position;
                DrawLightningBolt(origin, impact, accent, "Молния Роберта");
                enemy.DieFromRobertLightning();
                struck = true;
            }
            if (struck) yield return new WaitForSeconds(0.18f);
        }

        private IEnumerator ExecuteDramaturgLightning(CutsceneStep step)
        {
            var caster = step.lightningCaster;
            var enemy = step.dramaturgLightningTarget;
            if (!caster || !caster.gameObject.activeInHierarchy ||
                !caster.TryGetComponent<DramaturgEntityVisual>(out var visual) ||
                !enemy || enemy.IsDead || !enemy.gameObject.activeInHierarchy) yield break;

            visual.PlayLightningCast();
            yield return new WaitForSeconds(0.16f);
            if (!visual || !visual.isActiveAndEnabled || !enemy || enemy.IsDead || !enemy.gameObject.activeInHierarchy) yield break;

            var hitbox = enemy.GetComponent<Collider2D>();
            Vector3 impact = hitbox && hitbox.enabled ? hitbox.bounds.center : enemy.transform.position;
            var accent = new Color(0.78f, 0.32f, 1f);
            DrawLightningBolt(caster.position, impact, accent, "Молния Драматурга");
            DrawLightningBolt(caster.position, impact, Color.Lerp(accent, Color.white, 0.65f), "Вспышка Архе", 0.45f);
            Combat.Common.CombatHitSparks.SpawnWhiteSparks(impact, (impact - caster.position).normalized, 14);
            enemy.ApplyCutsceneLightningStun();
            yield return new WaitForSeconds(0.5f);
        }

        private static void DrawLightningBolt(Vector3 origin, Vector3 impact, Color accent, string effectName, float width = 1f)
        {
            var bolt = new GameObject(effectName);
            Destroy(bolt, 0.18f);
            var line = bolt.AddComponent<LineRenderer>();
            if (!lightningMaterial) lightningMaterial = new Material(Shader.Find("Sprites/Default"));
            line.sharedMaterial = lightningMaterial;
            line.sortingOrder = 200;
            line.startColor = line.endColor = accent;
            line.startWidth = 0.075f * width;
            line.endWidth = 0.025f * width;
            Vector3 delta = impact - origin;
            Vector3 normal = new Vector3(-delta.y, delta.x, 0f).normalized;
            int segments = Mathf.Clamp(Mathf.CeilToInt(delta.magnitude * 4f), 4, 40);
            line.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float jitter = i == 0 || i == segments ? 0f : Random.Range(-0.13f, 0.13f);
                line.SetPosition(i, Vector3.Lerp(origin, impact, (float)i / segments) + normal * jitter);
            }
        }

        private IEnumerator ExecuteActorDeath(CutsceneStep step)
        {
            Transform actor = step.actor;
            if (!actor || !actor.gameObject.activeInHierarchy || actor.GetComponentInParent<PlayerController2D>()) yield break;

            if (actor.TryGetComponent(out EnemyAIController2D enemy) &&
                (enemy.isActiveAndEnabled || waitingEnemies.Contains(enemy)))
            {
                enemy.Die(Vector2.zero);
                yield break;
            }

            if (!string.IsNullOrEmpty(step.animatorStateName) || !string.IsNullOrEmpty(step.animatorTrigger))
            {
                ExecutePlayAnimation(step);
                yield return new WaitForSeconds(Mathf.Max(0f, step.duration));
            }
            if (actor != null) actor.gameObject.SetActive(false);
        }

        private IEnumerator ExecuteLevitateBarrelAttack(CutsceneStep step)
        {
            var body = step.fallingBarrel;
            var target = step.linkedEnemy;
            if (!body || !target || target.IsDead || !body.TryGetComponent<Combat.Props.DestructibleBarrel>(out var barrel))
                yield break;

            var actor = body.transform;
            Vector3 start = actor.position;
            bool simulated = body.simulated;
            _movingActors.Add(actor, () =>
            {
                if (!body) return;
                body.position = actor.position;
                body.simulated = simulated;
                body.linearVelocity = Vector2.zero;
            });
            body.simulated = false;
            var lifted = start + Vector3.up * 2.45f;
            var impact = target.transform.position;
            float liftTime = 0.8f;
            for (float elapsed = 0f; elapsed < liftTime && body; elapsed += Time.deltaTime)
            {
                actor.position = Vector3.Lerp(start, lifted, Mathf.SmoothStep(0f, 1f, elapsed / liftTime));
                yield return null;
            }
            yield return new WaitForSeconds(0.15f);
            for (float elapsed = 0f; elapsed < 0.34f && body; elapsed += Time.deltaTime)
            {
                actor.position = Vector3.Lerp(lifted, impact, Mathf.SmoothStep(0f, 1f, elapsed / 0.34f));
                yield return null;
            }
            if (!_movingActors.Remove(actor, out var restore)) yield break;
            if (body) actor.position = impact;
            restore();
            if (!barrel || !target || target.IsDead) yield break;

            Vector2 direction = ((Vector2)(impact - lifted)).normalized;
            barrel.BreakBarrel(direction);
            target.Stun(step.duration);
            yield return new WaitForSeconds(0.35f);
        }

        private IEnumerator ExecuteBarrelDrop(CutsceneStep step)
        {
            var barrel = step.fallingBarrel;
            var floor = step.breakableFloor;
            var cells = step.breakableFloorCells;
            if (!barrel || !floor || cells == null || cells.Length == 0 ||
                !barrel.TryGetComponent<Collider2D>(out var barrelCollider)) yield break;

            var target = floor.GetCellCenterWorld(cells[cells.Length / 2]);
            float direction = Mathf.Sign(target.x - barrel.position.x);
            barrel.linearVelocity = new Vector2(direction * step.barrelPushSpeed, barrel.linearVelocity.y);
            float floorTop = target.y + Mathf.Abs(floor.cellSize.y * floor.transform.lossyScale.y) * 0.5f;
            float edgeA = floor.GetCellCenterWorld(cells[0]).x;
            float edgeB = floor.GetCellCenterWorld(cells[cells.Length - 1]).x;
            float halfCell = Mathf.Abs(floor.cellSize.x * floor.transform.lossyScale.x) * 0.5f;

            for (float elapsed = 0f; elapsed < 4f && barrelCollider; elapsed += Time.deltaTime)
            {
                var bounds = barrelCollider.bounds;
                if (bounds.min.y <= floorTop + 0.1f &&
                    bounds.max.x >= Mathf.Min(edgeA, edgeB) - halfCell &&
                    bounds.min.x <= Mathf.Max(edgeA, edgeB) + halfCell)
                {
                    foreach (var cell in cells) Combat.Props.BreakableTerrainTile.BreakCell(floor, cell);
                    yield return new WaitForSeconds(0.5f);
                    yield break;
                }
                yield return null;
            }
        }

        private IEnumerator ExecuteCameraMove(CutsceneStep step, bool instant = false)
        {
            if (_mainCam == null) yield break;

            TakeOverCamera();

            Vector3 startPos = CameraCenter;
            Vector2 target2D = step.cameraTargetPoint != null
                ? (Vector2)step.cameraTargetPoint.position
                : step.cameraFallbackPos;
            Vector3 endPos = new Vector3(target2D.x, target2D.y, startPos.z);

            float startOrtho = _mainCam.orthographicSize;
            float endOrtho = step.changeOrthoSize ? Mathf.Max(1f, step.targetOrthoSize) : startOrtho;
            _minimumCameraWidth = step.minimumCameraWidth;
            endOrtho = Mathf.Max(endOrtho, _minimumCameraWidth / (2f * _mainCam.aspect));
            float dur = instant ? 0f : Mathf.Max(0f, step.duration);

            if (dur <= 0.001f)
            {
                CameraCenter = endPos;
                _mainCam.orthographicSize = endOrtho;
                yield break;
            }

            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float eased = step.easeCurve != null && step.easeCurve.length > 0
                    ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);
                CameraCenter = Vector3.LerpUnclamped(startPos, endPos, eased);
                _mainCam.orthographicSize = Mathf.LerpUnclamped(startOrtho, endOrtho, eased);
                yield return null;
            }

            CameraCenter = endPos;
            _mainCam.orthographicSize = endOrtho;
        }

        private IEnumerator ExecuteCameraReturn(CutsceneStep step)
        {
            if (_mainCam == null) yield break;
            _minimumCameraWidth = 0f;

            Vector3 startPos = CameraCenter;
            Vector3 targetXY = _playerController != null ? _playerController.transform.position : startPos;
            if (_camFollow != null && _camFollow.Target != null)
            {
                targetXY = _camFollow.Target.position + (Vector3)_camFollow.Offset;
            }
            Vector3 endPos = new Vector3(targetXY.x, targetXY.y, startPos.z);

            float startOrtho = _mainCam.orthographicSize;
            float endOrtho = _cameraStateSaved ? _savedOrthoSize : startOrtho;
            float dur = Mathf.Max(0f, step.duration);

            if (dur > 0.001f)
            {
                float t = 0f;
                while (t < dur)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float eased = step.easeCurve != null && step.easeCurve.length > 0
                        ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);
                    CameraCenter = Vector3.LerpUnclamped(startPos, endPos, eased);
                    _mainCam.orthographicSize = Mathf.LerpUnclamped(startOrtho, endOrtho, eased);
                    yield return null;
                }
            }

            CameraCenter = endPos;
            _mainCam.orthographicSize = endOrtho;

            if (_camFollow != null && _cameraStateSaved)
            {
                _camFollow.enabled = _savedCamFollowEnabled;
            }
            _mainCam.transform.position = endPos + (Vector3)_cutsceneCursorOffset;
            _cameraTakenOver = false;
        }

        private IEnumerator ExecuteCameraShake(float intensity, float duration)
        {
            if (_mainCam == null) yield break;

            Vector3 origin = CameraCenter;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float fade = 1f - Mathf.Clamp01(elapsed / duration);
                Vector2 offset = Random.insideUnitCircle * (intensity * fade);
                CameraCenter = new Vector3(origin.x + offset.x, origin.y + offset.y, origin.z);
                yield return null;
            }
            CameraCenter = origin;
        }

        private IEnumerator ExecuteDialogue(CutsceneStep step)
        {
            if (step.dialogueLines == null || step.dialogueLines.Count == 0) yield break;

            var dialogue = DialogueManager.EnsureExists();
            if (dialogue != null)
            {
                bool finished = false;
                _activeDialogue = dialogue;
                dialogue.PlaySequence(step.dialogueLines, () => finished = true);
                while (!finished && _isPlaying && dialogue != null && dialogue.IsDialogueActive)
                {
                    yield return null;
                }
                _activeDialogue = null;
                yield break;
            }

            // Встроенный fallback UI, если на сцене нет DialogueManager
            EnsureOverlayCanvas();
            EnsureFallbackDialogueUI();
            _fallbackDialoguePanel.SetActive(true);

            for (int i = 0; i < step.dialogueLines.Count; i++)
            {
                if (!_isPlaying) break;
                DialogueLine line = step.dialogueLines[i];
                if (line == null) continue;

                _fallbackSpeakerText.text = string.IsNullOrEmpty(line.speakerName) ? "..." : line.speakerName;
                _fallbackSpeakerText.color = line.speakerColor;
                _fallbackBodyText.text = line.text;
                _fallbackBodyText.color = line.textColor.a > 0f ? line.textColor : Color.white;

                _fallbackAdvancePressed = false;
                _fallbackWaitingInput = true;
                float autoTimer = line.autoAdvanceDelay > 0f ? line.autoAdvanceDelay : -1f;

                while (_isPlaying && !_fallbackAdvancePressed)
                {
                    if (autoTimer > 0f)
                    {
                        autoTimer -= Time.deltaTime;
                        if (autoTimer <= 0f) break;
                    }
                    yield return null;
                }

                _fallbackWaitingInput = false;
                yield return null;
            }

            if (_fallbackDialoguePanel != null) _fallbackDialoguePanel.SetActive(false);
        }

        private IEnumerator ExecuteMoveActor(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null || !actorT.gameObject.activeInHierarchy || _movingActors.ContainsKey(actorT)) yield break;

            Vector3 targetWorld = step.moveTargetPoint != null
                ? step.moveTargetPoint.position
                : new Vector3(step.moveFallbackPos.x, step.moveFallbackPos.y, actorT.position.z);

            float speed = Mathf.Max(0.1f, step.moveSpeed);
            Animator anim = actorT.GetComponentInChildren<Animator>();
            bool hasMoveParam = !string.IsNullOrEmpty(step.animatorMoveParam) && HasAnimatorParameter(anim, step.animatorMoveParam);

            if (step.autoFlipX && Mathf.Abs(targetWorld.x - actorT.position.x) > 0.05f)
            {
                ApplyFacing(actorT, targetWorld.x > actorT.position.x);
            }

            if (hasMoveParam) SetAnimatorMove(anim, step.animatorMoveParam, step.animatorMoveValue);

            var rb = actorT.GetComponent<Rigidbody2D>();
            // In preview the player arrives without the gameplay lead-in. Nearby AI can
            // already be standing in the path, so let the authored move drive the body.
            bool previewPlayer = IsEditorPreview && rb && _playerController && actorT == _playerController.transform;
            bool wasSimulated = rb && rb.simulated;
            if (previewPlayer)
            {
                _resumePreviewPhysics |= wasSimulated;
                rb.simulated = false;
            }
            var enemy = actorT.GetComponent<EnemyAIController2D>();
            bool scriptedEnemy = enemy && (enemy.IsAIStopped || (enemy.isActiveAndEnabled && enemy.RefreshAIPause()));
            bool hadEnemyAI = enemy != null && enemy.enabled && !scriptedEnemy;
            if (hadEnemyAI) enemy.enabled = false;
            var navAgent = actorT.GetComponent<UnityEngine.AI.NavMeshAgent>();
            bool hadNavAgent = navAgent != null && navAgent.enabled && !scriptedEnemy;
            if (hadNavAgent) navAgent.enabled = false;
            _movingActors.Add(actorT, () =>
            {
                if (previewPlayer && rb)
                {
                    rb.position = actorT.position;

                }
                if (hadNavAgent && navAgent != null) navAgent.enabled = true;
                if (hadEnemyAI && enemy != null) enemy.enabled = true;
                if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
                    rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                if (hasMoveParam && anim != null) SetAnimatorMove(anim, step.animatorMoveParam, 0f);
            });

            float initialDist = Vector2.Distance(actorT.position, targetWorld);
            float maxDuration = Mathf.Max(2.5f, (initialDist / speed) + 2.5f);
            float elapsed = 0f;

            while (_isPlaying && actorT != null && actorT.gameObject.activeInHierarchy && elapsed < maxDuration)
            {
                elapsed += Time.deltaTime;
                Vector3 pos = actorT.position;
                float dx = targetWorld.x - pos.x;
                float dy = targetWorld.y - pos.y;

                if (!previewPlayer && !scriptedEnemy && rb != null && rb.bodyType == RigidbodyType2D.Dynamic && Mathf.Abs(dy) < 2.2f)
                {
                    // При шаге по земле двигаем только по X, сохраняя гравитацию и не вдавливая в пол
                    if (Mathf.Abs(dx) <= 0.14f) break;
                    float dirX = Mathf.Sign(dx);
                    rb.linearVelocity = new Vector2(dirX * speed, rb.linearVelocity.y);
                }
                else
                {
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist <= 0.08f)
                    {
                        if (previewPlayer) actorT.position = new Vector3(targetWorld.x, targetWorld.y, pos.z);
                        break;
                    }
                    Vector3 next = Vector3.MoveTowards(pos, new Vector3(targetWorld.x, targetWorld.y, pos.z), speed * Time.deltaTime);
                    actorT.position = next;
                    if (scriptedEnemy && rb) rb.position = next;
                }
                yield return null;
            }

            if (_movingActors.Remove(actorT, out var restoreActor)) restoreActor();
        }

        private void ExecuteFaceDirection(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null) return;

            bool shouldFaceRight = step.faceRight;
            if (step.lookAtTarget != null)
            {
                shouldFaceRight = step.lookAtTarget.position.x >= actorT.position.x;
            }
            ApplyFacing(actorT, shouldFaceRight);
        }

        private IEnumerator ExecuteCameraRotate(CutsceneStep step)
        {
            if (_mainCam == null) yield break;

            TakeOverCamera();

            float startZ = _mainCam.transform.eulerAngles.z;
            float endZ = step.targetRotationZ;
            Vector3 originPos = CameraCenter;
            float baseOrtho = _mainCam.orthographicSize;
            float dur = Mathf.Max(0.1f, step.duration);

            bool shouldFlipPlayer = step.flipPlayerWithCamera && _playerController != null && _playerRb != null;
            bool playerFlipped = false;
            float playerStartZ = shouldFlipPlayer ? _playerController.transform.eulerAngles.z : 0f;
            bool targetInverted = Mathf.Abs(Mathf.DeltaAngle(endZ, 180f)) < 45f;
            // The room's gravity can flip without turning the whole view upside down.
            // Keep camera-only rotations working when the step does not flip the player.
            float cameraEndZ = step.flipPlayerWithCamera ? startZ : endZ;

            float t = 0f;
            while (t < dur && _isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float eased = step.easeCurve != null ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);

                float currentZ = Mathf.LerpAngle(startZ, cameraEndZ, eased);
                _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, currentZ);

                if (shouldFlipPlayer)
                {
                    float pu = Mathf.Clamp01((u - 0.25f) / 0.45f);
                    float pe = Mathf.SmoothStep(0f, 1f, pu);
                    _playerController.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(playerStartZ, endZ, pe));

                    if (!playerFlipped && u >= 0.35f)
                    {
                        playerFlipped = true;
                        _playerController.SetGravityInverted(targetInverted);
                        _playerRb.gravityScale = targetInverted
                            ? -Mathf.Abs(_playerController.BaseGravityScale)
                            : Mathf.Abs(_playerController.BaseGravityScale);
                    }
                }

                if (step.shakeIntensity > 0.001f)
                {
                    float rumble = Mathf.Sin(u * Mathf.PI) * step.shakeIntensity;
                    Vector2 off = Random.insideUnitCircle * rumble;
                    CameraCenter = new Vector3(originPos.x + off.x, originPos.y + off.y, originPos.z);
                }

                if (Mathf.Abs(step.zoomPulseAmount) > 0.001f)
                {
                    _mainCam.orthographicSize = Mathf.Max(1f, baseOrtho + Mathf.Sin(u * Mathf.PI) * step.zoomPulseAmount);
                }

                yield return null;
            }

            _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, cameraEndZ);
            if (shouldFlipPlayer)
            {
                _playerController.SetGravityInverted(targetInverted);
            }
            CameraCenter = originPos;
            _mainCam.orthographicSize = baseOrtho;
        }

        private IEnumerator ExecuteSpawnPrefab(CutsceneStep step)
        {
            if (step.prefabToSpawn == null) yield break;
            Vector3 pos = step.spawnPoint != null
                ? step.spawnPoint.position
                : new Vector3(step.spawnFallbackPos.x, step.spawnFallbackPos.y, 0f);
            GameObject spawned = Instantiate(step.prefabToSpawn, pos, Quaternion.identity);
            if (step.spawnDestroyAfter > 0f && spawned != null)
            {
                Destroy(spawned, step.spawnDestroyAfter);
            }
            if (!spawned || !spawned.activeSelf || step.spawnFlightDuration <= 0f) yield break;

            Vector3 landing = pos + (Vector3)step.spawnFlightOffset;
            for (float elapsed = 0f; elapsed < step.spawnFlightDuration && spawned && spawned.activeSelf; elapsed += Time.deltaTime)
            {
                float progress = elapsed / step.spawnFlightDuration;
                spawned.transform.position = Vector3.Lerp(pos, landing, progress) +
                    Vector3.up * (4f * progress * (1f - progress) * step.spawnFlightArcHeight);
                yield return null;
            }
            if (spawned && spawned.activeSelf) spawned.transform.position = landing;
        }

        private void ExecuteJoJoOverlay(CutsceneStep step)
        {
            if (!step.showJoJoOverlay)
            {
                if (_joJoOverlayRoot != null) _joJoOverlayRoot.SetActive(false);
                return;
            }

            EnsureOverlayCanvas();
            if (_joJoOverlayRoot == null)
            {
                _joJoOverlayRoot = new GameObject("JoJoOverlay", typeof(RectTransform));
                _joJoOverlayRoot.transform.SetParent(_runtimeOverlayGo.transform, false);
                var rt = _joJoOverlayRoot.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                CreateJoJoLabel(_joJoOverlayRoot.transform, "JoJoLeft", font,
                    new Vector2(0.06f, 0.45f), new Vector2(0.32f, 0.72f), 12f);
                CreateJoJoLabel(_joJoOverlayRoot.transform, "JoJoRight", font,
                    new Vector2(0.68f, 0.48f), new Vector2(0.94f, 0.75f), -10f);
            }

            string text = string.IsNullOrEmpty(step.joJoText) ? "ゴ  ゴ  ゴ  ゴ" : step.joJoText;
            foreach (var txt in _joJoOverlayRoot.GetComponentsInChildren<Text>(true))
            {
                txt.text = text;
            }
            _joJoOverlayRoot.SetActive(true);
        }

        private static void CreateJoJoLabel(Transform parent, string labelName, Font font, Vector2 anchorMin, Vector2 anchorMax, float rotZ)
        {
            var go = new GameObject(labelName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);

            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = 44;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(0.75f, 0.25f, 1f, 0.95f);
            t.raycastTarget = false;
        }

        private void ExecutePlayAnimation(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null) return;

            Animator anim = actorT.GetComponentInChildren<Animator>();
            if (anim == null) return;

            if (!string.IsNullOrEmpty(step.animatorTrigger))
            {
                anim.SetTrigger(step.animatorTrigger);
            }
            if (!string.IsNullOrEmpty(step.animatorStateName))
            {
                anim.Play(step.animatorStateName, 0, 0f);
            }
        }

        private Transform ResolveActorTransform(bool usePlayer, Transform explicitActor)
        {
            if (usePlayer)
            {
                if (_playerController != null) return _playerController.transform;
                var p = FindFirstObjectByType<PlayerController2D>();
                return p != null ? p.transform : null;
            }
            return explicitActor;
        }

        private static void ApplyFacing(Transform actorT, bool faceRight)
        {
            Vector3 scale = actorT.localScale;
            float absX = Mathf.Abs(scale.x) > 0.001f ? Mathf.Abs(scale.x) : 1f;

            // Враги (EnemyAIController2D) в рантайме разворачиваются через SpriteRenderer.flipX.
            // Если кат-сцена отражает их отрицательным localScale, ИИ затем тоже выставит flipX —
            // спрайт зеркалится дважды и враг идёт/бьёт спиной к игроку. Поэтому для врагов
            // переворачиваем через flipX, а scale оставляем положительным.
            if (actorT.GetComponent<EnemyAIController2D>() != null)
            {
                var sr = actorT.GetComponent<SpriteRenderer>();
                if (sr != null) sr.flipX = !faceRight;
                scale.x = absX;
                actorT.localScale = scale;
                return;
            }

            scale.x = faceRight ? absX : -absX;
            actorT.localScale = scale;
        }

        private static bool HasAnimatorParameter(Animator anim, string paramName)
        {
            if (anim == null || string.IsNullOrEmpty(paramName)) return false;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name == paramName) return true;
            }
            return false;
        }

        private static void SetAnimatorMove(Animator anim, string paramName, float value)
        {
            if (anim == null) return;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name != paramName) continue;
                if (parameters[i].type == AnimatorControllerParameterType.Float)
                {
                    anim.SetFloat(paramName, value);
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Bool)
                {
                    anim.SetBool(paramName, value > 0.01f);
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Int)
                {
                    anim.SetInteger(paramName, Mathf.RoundToInt(value));
                }
                return;
            }
        }

        private void CacheReferences()
        {
            if (_playerController == null) _playerController = FindFirstObjectByType<PlayerController2D>();
            if (_playerController != null)
            {
                _fencingPlayer = _playerController.GetComponent<FencingPlayer>();
                _focusController = _playerController.GetComponent<PlayerFocusController>();
                _magicManager = _playerController.GetComponent<PlayerMagicManager>();
                _playerRb = _playerController.GetComponent<Rigidbody2D>();
            }

            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam != null && _camFollow == null) _camFollow = _mainCam.GetComponent<CameraFollow2D>();
        }

        private void SaveAndLockState()
        {
            if (_mainCam != null && !_cameraStateSaved)
            {
                _savedOrthoSize = _mainCam.orthographicSize;
                _savedCamRotZ = _mainCam.transform.eulerAngles.z;
                _savedCamFollowEnabled = _camFollow != null && _camFollow.enabled;
                _cameraStateSaved = true;
            }

            if (lockPlayerControl && _playerController != null && !_playerStateSaved)
            {
                _savedPlayerCtrlEnabled = _playerController.enabled;
                _savedGravityInverted = _playerController.IsGravityInverted;
                _savedFencingEnabled = _fencingPlayer != null && _fencingPlayer.enabled;
                _savedFocusEnabled = _focusController != null && _focusController.enabled;
                _savedMagicEnabled = _magicManager != null && _magicManager.enabled;
                _playerStateSaved = true;

                _playerController.enabled = false;
                if (_fencingPlayer != null) _fencingPlayer.enabled = false;
                if (_focusController != null) _focusController.enabled = false;
                if (_magicManager != null) _magicManager.enabled = false;

                if (_playerRb != null)
                {
                    _playerRb.linearVelocity = new Vector2(0f, _playerRb.linearVelocity.y);
                }
            }
        }

        private void CleanupRuntimeState()
        {
            EndFocusLesson();
            _isPlaying = false;
            if (_activeCutscene == this) _activeCutscene = null;
            foreach (var disappearance in _disappearingActors.Values) disappearance.Cancel();
            _disappearingActors.Clear();
            foreach (var restoreActor in _movingActors.Values) restoreActor();
            _movingActors.Clear();
            if (PreviewStepIndex < 0)
            {
                _releasedWaitingEnemies = true;
                _pendingEnemyCutscenes.Remove(this);
                foreach (var enemy in waitingEnemies)
                {
                    if (!enemy || enemy.IsDead) continue;
                    enemy.KeepStanding = false;
                    enemy.enabled = true;
                }
            }
            RefreshEnemyPause();
            if (_resumePreviewPhysics && _playerRb) _playerRb.simulated = true;
            _resumePreviewPhysics = false;
            if (_abortedBySkip)
            {
                foreach (var actor in _revealedActors)
                    if (actor != null) actor.SetActive(false);
            }
            _revealedActors.Clear();
            if (_activeDialogue != null)
            {
                var dialogue = _activeDialogue;
                _activeDialogue = null;
                dialogue.CloseDialogue();
            }
            _fallbackWaitingInput = false;

            if (_cameraTakenOver && _mainCam != null && _cameraStateSaved)
            {
                _mainCam.orthographicSize = _savedOrthoSize;
                if (_abortedBySkip)
                {
                    _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, _savedCamRotZ);
                }
            }
            if (_camFollow != null && _cameraStateSaved)
            {
                _camFollow.enabled = _savedCamFollowEnabled;
            }
            _cameraTakenOver = false;
            _cameraStateSaved = false;
            _minimumCameraWidth = 0f;

            if (_playerStateSaved)
            {
                if (_abortedBySkip && _playerController != null)
                {
                    _playerController.SetGravityInverted(_savedGravityInverted);
                }
                if (_playerController != null) _playerController.enabled = _savedPlayerCtrlEnabled;
                if (_fencingPlayer != null) _fencingPlayer.enabled = _savedFencingEnabled;
                if (_focusController != null) _focusController.enabled = _savedFocusEnabled;
                if (_magicManager != null) _magicManager.enabled = _savedMagicEnabled;
                _playerStateSaved = false;
            }

            if (_runtimeOverlayGo != null)
            {
                Destroy(_runtimeOverlayGo);
                _runtimeOverlayGo = null;
                _topBarRect = null;
                _bottomBarRect = null;
                _fallbackDialoguePanel = null;
                _joJoOverlayRoot = null;
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (_runtimeOverlayGo != null) return;

            _runtimeOverlayGo = new GameObject($"[CutsceneOverlay]_{name}");
            var canvas = _runtimeOverlayGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            _runtimeOverlayGo.AddComponent<CanvasScaler>();
            _runtimeOverlayGo.AddComponent<GraphicRaycaster>();

            _topBarRect = CreateLetterboxBar(_runtimeOverlayGo.transform, "TopBar", true);
            _bottomBarRect = CreateLetterboxBar(_runtimeOverlayGo.transform, "BottomBar", false);
        }

        private static RectTransform CreateLetterboxBar(Transform parent, string barName, bool top)
        {
            var go = new GameObject(barName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = Color.black;
            img.raycastTarget = false;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = top ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
            rt.anchorMax = top ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
            rt.pivot = top ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(0f, 0f);
            return rt;
        }

        private IEnumerator AnimateLetterbox(bool show, float duration)
        {
            if (_topBarRect == null || _bottomBarRect == null) yield break;

            float targetHeight = show ? 78f : 0f;
            float startHeight = _topBarRect.sizeDelta.y;
            float t = 0f;

            while (t < duration)
            {
                t += Time.deltaTime;
                float h = Mathf.Lerp(startHeight, targetHeight, Mathf.Clamp01(t / duration));
                _topBarRect.sizeDelta = new Vector2(0f, h);
                _bottomBarRect.sizeDelta = new Vector2(0f, h);
                yield return null;
            }

            _topBarRect.sizeDelta = new Vector2(0f, targetHeight);
            _bottomBarRect.sizeDelta = new Vector2(0f, targetHeight);
        }

        private void EnsureFallbackDialogueUI()
        {
            if (_fallbackDialoguePanel != null) return;

            _fallbackDialoguePanel = new GameObject("FallbackDialoguePanel", typeof(RectTransform), typeof(Image));
            _fallbackDialoguePanel.transform.SetParent(_runtimeOverlayGo.transform, false);
            var bg = _fallbackDialoguePanel.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.07f, 0.11f, 0.92f);

            var panelRt = _fallbackDialoguePanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.15f, 0.12f);
            panelRt.anchorMax = new Vector2(0.85f, 0.30f);
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var speakerGo = new GameObject("Speaker", typeof(RectTransform), typeof(Text));
            speakerGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var spRt = speakerGo.GetComponent<RectTransform>();
            spRt.anchorMin = new Vector2(0.03f, 0.68f);
            spRt.anchorMax = new Vector2(0.97f, 0.94f);
            spRt.offsetMin = Vector2.zero;
            spRt.offsetMax = Vector2.zero;
            _fallbackSpeakerText = speakerGo.GetComponent<Text>();
            _fallbackSpeakerText.font = font;
            _fallbackSpeakerText.fontSize = 22;
            _fallbackSpeakerText.fontStyle = FontStyle.Bold;

            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = new Vector2(0.03f, 0.16f);
            bodyRt.anchorMax = new Vector2(0.97f, 0.66f);
            bodyRt.offsetMin = Vector2.zero;
            bodyRt.offsetMax = Vector2.zero;
            _fallbackBodyText = bodyGo.GetComponent<Text>();
            _fallbackBodyText.font = font;
            _fallbackBodyText.fontSize = 19;
            _fallbackBodyText.color = Color.white;

            var hintGo = new GameObject("Hint", typeof(RectTransform), typeof(Text));
            hintGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var hintRt = hintGo.GetComponent<RectTransform>();
            hintRt.anchorMin = new Vector2(0.55f, 0.02f);
            hintRt.anchorMax = new Vector2(0.98f, 0.18f);
            hintRt.offsetMin = Vector2.zero;
            hintRt.offsetMax = Vector2.zero;
            var hintText = hintGo.GetComponent<Text>();
            hintText.font = font;
            hintText.fontSize = 13;
            hintText.alignment = TextAnchor.LowerRight;
            hintText.color = new Color(0.7f, 0.75f, 0.85f, 0.85f);
            hintText.text = "[Space / E / ЛКМ] — далее";
        }

        private static bool IsPlayerCollider(Collider2D col)
        {
            if (col == null) return false;
            return col.CompareTag("Player") || col.GetComponentInParent<PlayerController2D>() != null;
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
#endif
            try { return Input.GetKeyDown(KeyCode.Escape); } catch { return false; }
        }

        private static bool WasAdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                return true;
#endif
            try
            {
                return Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return);
            }
            catch { return false; }
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box != null)
            {
                Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.18f);
                Vector3 center = transform.TransformPoint(box.offset);
                Vector3 size = Vector3.Scale(box.size, transform.lossyScale);
                Gizmos.DrawCube(center, size);
                Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.9f);
                Gizmos.DrawWireCube(center, size);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (steps == null) return;

            for (int i = 0; i < steps.Count; i++)
            {
                CutsceneStep s = steps[i];
                if (s == null) continue;

                if (s.stepType == CutsceneStepType.CameraMove)
                {
                    Vector3 camPos = s.cameraTargetPoint != null
                        ? s.cameraTargetPoint.position
                        : new Vector3(s.cameraFallbackPos.x, s.cameraFallbackPos.y, 0f);
                    Gizmos.color = new Color(1f, 0.78f, 0.2f, 0.9f);
                    Gizmos.DrawSphere(camPos, 0.22f);
                }
                else if (s.stepType == CutsceneStepType.MoveActor)
                {
                    Transform actorT = s.actor;
                    Vector3 to = s.moveTargetPoint != null
                        ? s.moveTargetPoint.position
                        : new Vector3(s.moveFallbackPos.x, s.moveFallbackPos.y, 0f);

                    Gizmos.color = new Color(0.35f, 1f, 0.45f, 0.9f);
                    if (actorT != null)
                    {
                        Gizmos.DrawLine(actorT.position, to);
                    }
                    Gizmos.DrawSphere(to, 0.2f);
                }
            }
        }
    }
}

