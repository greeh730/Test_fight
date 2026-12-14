using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Combat.UI;

namespace Combat.Dialogue
{
    /// <summary>
    /// Контроллер стилизованного UI диалогового окна.
    /// Переключает визуальную тему рамки под говорящего (Подземелье, Тёмная Архе, Аномалия Роберта),
    /// управляет плашкой имени, портретом и посимвольной печатью.
    /// </summary>
    [DisallowMultipleComponent]
    public class DialogueUI : MonoBehaviour, IPointerClickHandler
    {
        public static DialogueUI Instance { get; private set; }

        public event Action OnTypingCompleted;

        [Header("--- Root & Window ---")]
        [SerializeField] private CanvasGroup mainCanvasGroup;
        [SerializeField] private RectTransform windowRect;
        [SerializeField] private DialoguePanelGraphic windowGraphic;
        [SerializeField] private DialogueFrameVfxGraphic windowVfx;
        [SerializeField] private Font customFont;

        [Header("--- Speaker Nameplate ---")]
        [SerializeField] private GameObject speakerNamePlate;
        [SerializeField] private RectTransform speakerNamePlateRect;
        [SerializeField] private DialoguePanelGraphic speakerNamePlateGraphic;
        [SerializeField] private DialogueFrameVfxGraphic speakerNamePlateVfx;
        [SerializeField] private Graphic speakerDiamond;
        [SerializeField] private Text speakerNameText;


        [Header("--- Body & Continue Prompt ---")]
        [SerializeField] private Text dialogueText;
        private Text defaultColorText;
        private Color defaultDialogueTextColor;
        [SerializeField] private RectTransform dialogueTextRect;
        [SerializeField] private GameObject continuePrompt;
        [SerializeField] private RectTransform continuePromptRect;
        [SerializeField] private CanvasGroup continuePromptGroup;
        [SerializeField] private DialoguePanelGraphic keycapGraphic;
        [SerializeField] private Graphic continueArrowGraphic;
        [SerializeField] private RectTransform continueArrowRect;
        [SerializeField] private Text keyHintText;

        [Header("--- Animation & Polish ---")]
        [SerializeField] private float fadeDuration = 0.18f;
        [SerializeField] private float slideDistance = 18f;
        [SerializeField] private float accentLerpSpeed = 12f;
        [SerializeField] private float promptPulseSpeed = 3.2f;
        [SerializeField] private Color defaultAccentColor = new Color(0.65f, 0.88f, 1f, 1f);

        [Header("--- Optional Typing Audio ---")]
        [SerializeField] private AudioSource voiceAudioSource;
        [SerializeField] private AudioClip typeBlipClip;
        [SerializeField, Min(1)] private int charsPerBlip = 3;
        [SerializeField] private Vector2 blipPitchRange = new Vector2(0.92f, 1.08f);

        private Coroutine _fadeRoutine;
        private Coroutine _typewriterRoutine;
        private Action _onTypewriterFinished;
        private Combat.Characters.DramaturgEntityVisual _speakingDramaturg;
        private UnityEngine.Rendering.Universal.Light2D _speakerLight;
        private SpriteRenderer _speakerSprite;
        private Color _speakerBaseColor;
        private float _speakerBaseLight;
        private float _wordPulseRemaining;
        private const float WordPulseDuration = 0.22f;

        private string _targetFullText = string.Empty;
        private Vector2 _windowRestAnchoredPos = new Vector2(0f, 40f);
        private bool _hasRestPos;
        private bool _isVisible;
        private bool _hiddenByPause;

        private DialogueFrameStyle _activeStyle = DialogueFrameStyle.Dungeon;
        private Color _currentAccentColor = new Color(0.65f, 0.88f, 1f, 1f);
        private Color _targetAccentColor = new Color(0.65f, 0.88f, 1f, 1f);

#if UNITY_EDITOR
        private bool _editorPreviewRunning;
        private double _lastEditorUpdateTime;
#endif

        public bool IsTyping => _typewriterRoutine != null;
        public bool IsVisible => _isVisible;
        public DialogueFrameStyle ActiveStyle => _activeStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        public static DialogueUI EnsureExists()
        {
            if (Instance != null) return Instance;

            Instance = FindAnyObjectByType<DialogueUI>(FindObjectsInactive.Include);
            if (Instance != null)
            {
                Instance.EnsureUIBuilt();
                return Instance;
            }

            Canvas canvas = DialogueUIBuilder.CreateDialogueCanvas("DialogueCanvas", 520);
            var uiGo = new GameObject("DialogueUI", typeof(RectTransform), typeof(CanvasGroup), typeof(DialogueUI));
            uiGo.transform.SetParent(canvas.transform, false);

            var ui = uiGo.GetComponent<DialogueUI>();
            ui.EnsureUIBuilt();
            ui.SetVisible(false, instant: true);
            return ui;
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

            EnsureUIBuilt();
            CaptureRestPosition();
            _currentAccentColor = defaultAccentColor;
            _targetAccentColor = defaultAccentColor;

            if (Application.isPlaying)
            {
                SetVisible(false, instant: true);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
#if UNITY_EDITOR
            StopEditorPreviewLoop();
#endif
        }

        private void OnEnable()
        {
            DialogueManager.OnDialogueActiveChanged -= HandleDialogueActiveChanged;
            DialogueManager.OnDialogueActiveChanged += HandleDialogueActiveChanged;
            DialogueManager.OnLineStarted -= HandleLineStarted;
            DialogueManager.OnLineStarted += HandleLineStarted;
        }

        private void OnDisable()
        {
            ResetSpeakerPulse();
            DialogueManager.OnDialogueActiveChanged -= HandleDialogueActiveChanged;
            DialogueManager.OnLineStarted -= HandleLineStarted;
#if UNITY_EDITOR
            StopEditorPreviewLoop();
#endif
        }

        private void Update()
        {
            UpdateSpeakerPulse();
            if (!Application.isPlaying) return;

            bool pauseOpen = PauseMenuController.IsGamePaused || CombatSettingsUI.IsAnyOpen;
            if (pauseOpen != _hiddenByPause)
            {
                _hiddenByPause = pauseOpen;
                ApplyCanvasGroupPauseVisibility();
            }

            if (!_isVisible || _hiddenByPause) return;

            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;

            _currentAccentColor = Color.Lerp(_currentAccentColor, _targetAccentColor, 1f - Mathf.Exp(-accentLerpSpeed * dt));
            ApplyAccentColors(_currentAccentColor);
            StepFrameAnimations(dt, now);
            UpdateContinuePromptVisuals(now);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
            if (!_isVisible || _hiddenByPause) return;

            DialogueManager.Instance?.AdvanceLine();
        }

        private void HandleDialogueActiveChanged(bool active)
        {
            if (active)
            {
                SetVisible(true, instant: false);
            }
            else
            {
                StopTypewriterRoutine();
                SetVisible(false, instant: false);
            }
        }

        private void HandleLineStarted(DialogueLine line)
        {
            if (line == null) return;
            DisplayLine(line, null);
        }

        public void SetVisible(bool visible, bool instant = false)
        {
            EnsureUIBuilt();
            CaptureRestPosition();
            if (mainCanvasGroup == null) return;

            _isVisible = visible;
            if (_fadeRoutine != null)
            {
                StopCoroutine(_fadeRoutine);
                _fadeRoutine = null;
            }

            if (visible && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            float targetAlpha = visible ? 1f : 0f;
            Vector2 startPos = windowRect != null ? windowRect.anchoredPosition : _windowRestAnchoredPos;
            Vector2 endPos = visible ? _windowRestAnchoredPos : _windowRestAnchoredPos + Vector2.down * slideDistance;
            if (visible && mainCanvasGroup.alpha < 0.05f && windowRect != null)
            {
                windowRect.anchoredPosition = _windowRestAnchoredPos + Vector2.down * slideDistance;
                startPos = windowRect.anchoredPosition;
            }

            mainCanvasGroup.blocksRaycasts = visible && !_hiddenByPause;
            mainCanvasGroup.interactable = visible && !_hiddenByPause;

            if (instant || fadeDuration <= 0.001f || !Application.isPlaying)
            {
                mainCanvasGroup.alpha = _hiddenByPause ? 0f : targetAlpha;
                if (windowRect != null) windowRect.anchoredPosition = visible ? _windowRestAnchoredPos : endPos;
                if (!visible) ResetDisplay();
                return;
            }

            _fadeRoutine = StartCoroutine(FadeAndSlideRoutine(targetAlpha, startPos, endPos, fadeDuration, () =>
            {
                if (!visible) ResetDisplay();
            }));
        }

        public void DisplayLine(DialogueLine line, Action onTypewriterComplete = null)
        {
            if (line == null) return;

            EnsureUIBuilt();
            CaptureRestPosition();

            if (!_isVisible)
            {
                SetVisible(true, instant: false);
            }

            _onTypewriterFinished = onTypewriterComplete;
            _targetFullText = line.text ?? string.Empty;
            if (dialogueText != null)
            {
                if (defaultColorText != dialogueText)
                {
                    defaultColorText = dialogueText;
                    defaultDialogueTextColor = dialogueText.color;
                }
                dialogueText.color = line.textColor.a > 0f ? line.textColor : defaultDialogueTextColor;
            }

            _activeStyle = line.ResolveFrameStyle();
            _targetAccentColor = ResolveThemeAccent(line, _activeStyle);

            if (!Application.isPlaying || (mainCanvasGroup != null && mainCanvasGroup.alpha < 0.05f) || _currentAccentColor.a < 0.05f)
            {
                _currentAccentColor = _targetAccentColor;
            }

            ApplyFrameTheme(_activeStyle, _currentAccentColor);
            ApplyAccentColors(_currentAccentColor);

            SetupSpeakerName(line);
            ApplyTextLayout();

            if (continuePrompt != null)
            {
                continuePrompt.SetActive(false);
            }

            StopTypewriterRoutine();

            if (line.typingSpeed <= 0f || !Application.isPlaying)
            {
                if (dialogueText != null) dialogueText.text = _targetFullText;
                OnTypingFinished();
            }
            else
            {
                BindSpeaker(line.speakerActor);
                _typewriterRoutine = StartCoroutine(TypewriterRoutine(_targetFullText, line.typingSpeed));
            }
        }

        public void SkipTypewriter()
        {
            if (!IsTyping) return;

            StopTypewriterRoutine();
            if (dialogueText != null)
            {
                dialogueText.text = _targetFullText;
            }
            OnTypingFinished();
        }

        public void EnsureUIBuilt()
        {
            if (mainCanvasGroup != null && windowRect != null && dialogueText != null && windowGraphic != null)
            {
                return;
            }

            if (TryBindExistingChildren())
            {
                return;
            }

            var built = DialogueUIBuilder.BuildHierarchy(transform, customFont);
            ApplyBuiltRefs(built);
        }

        public void ApplyBuiltRefs(DialogueUIBuilder.BuiltRefs refs)
        {
            mainCanvasGroup = refs.MainCanvasGroup;
            windowRect = refs.WindowRect;
            windowGraphic = refs.WindowGraphic;
            windowVfx = refs.WindowVfx;

            speakerNamePlate = refs.NamePlateGo;
            speakerNamePlateRect = refs.NamePlateRect;
            speakerNamePlateGraphic = refs.NamePlateGraphic;
            speakerNamePlateVfx = refs.NamePlateVfx;
            speakerDiamond = refs.SpeakerDiamond;
            speakerNameText = refs.SpeakerNameText;


            dialogueText = refs.DialogueText;
            dialogueTextRect = refs.DialogueTextRect;

            continuePrompt = refs.ContinuePrompt;
            continuePromptRect = refs.ContinuePromptRect;
            continuePromptGroup = refs.ContinuePromptGroup;
            keycapGraphic = refs.KeycapGraphic;
            continueArrowGraphic = refs.ContinueArrowGraphic;
            continueArrowRect = refs.ContinueArrowRect;
            keyHintText = refs.KeyHintText;

            _hasRestPos = false;
            CaptureRestPosition();
        }

        private bool TryBindExistingChildren()
        {
            Transform win = transform.Find("DialogueWindow");
            if (win == null) return false;

            mainCanvasGroup = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            windowRect = win as RectTransform;
            windowGraphic = win.GetComponent<DialoguePanelGraphic>();
            windowVfx = win.Find("WindowVfx")?.GetComponent<DialogueFrameVfxGraphic>();

            Transform np = win.Find("SpeakerNamePlate");
            if (np != null)
            {
                speakerNamePlate = np.gameObject;
                speakerNamePlateRect = np as RectTransform;
                speakerNamePlateGraphic = np.GetComponent<DialoguePanelGraphic>();
                speakerNamePlateVfx = np.Find("NamePlateVfx")?.GetComponent<DialogueFrameVfxGraphic>();
                speakerDiamond = np.Find("SpeakerDiamond")?.GetComponent<Graphic>();
                speakerNameText = np.Find("SpeakerNameText")?.GetComponent<Text>();
            }

            Transform body = win.Find("DialogueText");
            if (body != null)
            {
                dialogueText = body.GetComponent<Text>();
                dialogueTextRect = body as RectTransform;
            }

            Transform prompt = win.Find("ContinuePrompt");
            if (prompt != null)
            {
                continuePrompt = prompt.gameObject;
                continuePromptRect = prompt as RectTransform;
                continuePromptGroup = prompt.GetComponent<CanvasGroup>();
                keycapGraphic = prompt.Find("KeycapBadge")?.GetComponent<DialoguePanelGraphic>();
                Transform arrow = prompt.Find("ContinueArrow");
                if (arrow != null)
                {
                    continueArrowGraphic = arrow.GetComponent<Graphic>();
                    continueArrowRect = arrow as RectTransform;
                }
                keyHintText = prompt.Find("KeycapBadge/KeyHintText")?.GetComponent<Text>();
            }

            return windowRect != null && windowGraphic != null && dialogueText != null;
        }

        private void CaptureRestPosition()
        {
            if (_hasRestPos || windowRect == null) return;
            _windowRestAnchoredPos = windowRect.anchoredPosition;
            _hasRestPos = true;
        }

        private void ApplyCanvasGroupPauseVisibility()
        {
            if (mainCanvasGroup == null) return;
            if (_hiddenByPause)
            {
                mainCanvasGroup.alpha = 0f;
                mainCanvasGroup.blocksRaycasts = false;
                mainCanvasGroup.interactable = false;
            }
            else if (_isVisible)
            {
                mainCanvasGroup.alpha = 1f;
                mainCanvasGroup.blocksRaycasts = true;
                mainCanvasGroup.interactable = true;
            }
        }

        public static Color RobertAccent => new Color(0.82f, 0.68f, 0.30f, 1f);

        private Color ResolveThemeAccent(DialogueLine line, DialogueFrameStyle style)
        {
            if (line.speakerColor.a > 0.01f)
            {
                return line.speakerColor;
            }

            if (style == DialogueFrameStyle.DarkArche) return new Color(0.84f, 0.62f, 1f, 1f);
            if (style == DialogueFrameStyle.RobertAnomaly) return RobertAccent;
            return defaultAccentColor;
        }

        private void ApplyFrameTheme(DialogueFrameStyle style, Color accent)
        {
            if (windowGraphic != null) windowGraphic.SetTheme(style, accent);
            if (speakerNamePlateGraphic != null) speakerNamePlateGraphic.SetTheme(style, accent);
            if (keycapGraphic != null) keycapGraphic.SetTheme(style, accent);

            if (windowVfx != null)
            {
                windowVfx.SetTheme(style);
                if (style == DialogueFrameStyle.DarkArche) windowVfx.TriggerLightningBurst();
            }
            if (speakerNamePlateVfx != null) speakerNamePlateVfx.SetTheme(style);
        }

        private void StepFrameAnimations(float dt, float unscaledTime)
        {
            if (windowGraphic != null) windowGraphic.SetAnimTime(unscaledTime);
            if (speakerNamePlateGraphic != null) speakerNamePlateGraphic.SetAnimTime(unscaledTime);
            if (keycapGraphic != null) keycapGraphic.SetAnimTime(unscaledTime);

            if (windowVfx != null) windowVfx.StepSimulation(dt, unscaledTime);
            if (speakerNamePlateVfx != null) speakerNamePlateVfx.StepSimulation(dt, unscaledTime);
        }

        private void SetupSpeakerName(DialogueLine line)
        {
            if (speakerNamePlate == null || speakerNameText == null) return;

            bool hasName = !string.IsNullOrWhiteSpace(line.speakerName);
            speakerNamePlate.SetActive(hasName);
            if (!hasName) return;

            speakerNameText.text = line.speakerName.Trim();

            if (speakerNamePlateRect != null)
            {
                float textW = speakerNameText.preferredWidth;
                float plateWidth = Mathf.Clamp(textW + 68f, 155f, 460f);
                speakerNamePlateRect.sizeDelta = new Vector2(plateWidth, speakerNamePlateRect.sizeDelta.y);
                speakerNamePlateGraphic?.SetVerticesDirty();
            }
        }

        private void ApplyTextLayout()
        {
            if (dialogueTextRect != null)
            {
                dialogueTextRect.offsetMin = new Vector2(46f, 44f);
                dialogueTextRect.offsetMax = new Vector2(-46f, -38f);
            }

            if (speakerNamePlateRect != null)
            {
                speakerNamePlateRect.anchoredPosition = new Vector2(32f, 0f);
            }

            if (continuePromptRect != null)
            {
                continuePromptRect.anchoredPosition = new Vector2(-34f, 16f);
            }
        }

        private void ApplyAccentColors(Color accent)
        {
            if (windowGraphic != null) windowGraphic.AccentColor = accent;
            if (speakerNamePlateGraphic != null) speakerNamePlateGraphic.AccentColor = accent;
            if (keycapGraphic != null) keycapGraphic.AccentColor = accent;

            if (speakerDiamond != null) speakerDiamond.color = accent;
            if (speakerNameText != null) speakerNameText.color = Color.Lerp(accent, Color.white, 0.25f);
            if (continueArrowGraphic != null) continueArrowGraphic.color = accent;
        }

        private void UpdateContinuePromptVisuals(float unscaledTime)
        {
            if (continuePrompt == null || !continuePrompt.activeSelf) return;

            float wave = 0.5f + 0.5f * Mathf.Sin(unscaledTime * promptPulseSpeed * Mathf.PI);
            if (continuePromptGroup != null)
            {
                continuePromptGroup.alpha = Mathf.Lerp(0.65f, 1f, wave);
            }
            if (continueArrowRect != null)
            {
                continueArrowRect.anchoredPosition = new Vector2(Mathf.Lerp(-2f, 2f, wave), 0f);
            }
        }

        private IEnumerator TypewriterRoutine(string fullText, float charsPerSec)
        {
            if (dialogueText != null) dialogueText.text = string.Empty;

            List<RichTextTypewriter.Frame> frames = RichTextTypewriter.BuildFrames(fullText);
            float baseDelay = 1f / Mathf.Max(1f, charsPerSec);
            int nonSpaceCounter = 0;
            bool withinWord = false;

            for (int i = 0; i < frames.Count; i++)
            {
                while (PauseMenuController.IsGamePaused || CombatSettingsUI.IsAnyOpen)
                {
                    yield return null;
                }

                RichTextTypewriter.Frame frame = frames[i];
                bool isWord = char.IsLetterOrDigit(frame.Character);
                if (isWord && !withinWord)
                {
                    _wordPulseRemaining = WordPulseDuration;
                    if (_speakingDramaturg) _speakingDramaturg.EmitSpeechSparks();
                }
                withinWord = isWord;
                if (dialogueText != null)
                {
                    dialogueText.text = frame.Text;
                }

                if (!char.IsWhiteSpace(frame.Character))
                {
                    nonSpaceCounter++;
                    if (nonSpaceCounter == 1 || nonSpaceCounter % Mathf.Max(1, charsPerBlip) == 0)
                    {
                        PlayTypingBlip();
                    }
                }

                float wait = baseDelay;
                char c = frame.Character;
                if (c == '.' || c == '!' || c == '?' || c == '…')
                {
                    wait = baseDelay * 2.4f;
                }
                else if (c == ',' || c == ';' || c == ':' || c == '—')
                {
                    wait = baseDelay * 1.5f;
                }

                yield return WaitRealtimePauseAware(wait);
            }

            if (dialogueText != null) dialogueText.text = fullText;
            _typewriterRoutine = null;
            OnTypingFinished();
        }

        private IEnumerator WaitRealtimePauseAware(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                if (!PauseMenuController.IsGamePaused && !CombatSettingsUI.IsAnyOpen)
                {
                    elapsed += Time.unscaledDeltaTime;
                }
                yield return null;
            }
        }

        private void PlayTypingBlip()
        {
            if (voiceAudioSource == null || typeBlipClip == null) return;
            voiceAudioSource.pitch = UnityEngine.Random.Range(blipPitchRange.x, blipPitchRange.y);
            voiceAudioSource.PlayOneShot(typeBlipClip);
        }

        private void StopTypewriterRoutine()
        {
            ResetSpeakerPulse();
            if (_typewriterRoutine != null)
            {
                StopCoroutine(_typewriterRoutine);
                _typewriterRoutine = null;
            }
        }

        private void BindSpeaker(Transform actor)
        {
            if (!actor) return;
            _speakingDramaturg = actor.GetComponent<Combat.Characters.DramaturgEntityVisual>();
            if (_speakingDramaturg) return;
            _speakerLight = actor.GetComponentInChildren<UnityEngine.Rendering.Universal.Light2D>(true);
            _speakerSprite = actor.GetComponentInChildren<SpriteRenderer>(true);
            if (_speakerLight) _speakerBaseLight = _speakerLight.intensity;
            if (_speakerSprite) _speakerBaseColor = _speakerSprite.color;
        }

        private void UpdateSpeakerPulse()
        {
            if (_wordPulseRemaining <= 0f || PauseMenuController.IsGamePaused || CombatSettingsUI.IsAnyOpen) return;
            _wordPulseRemaining = Mathf.Max(0f, _wordPulseRemaining - Time.unscaledDeltaTime);
            float pulse = Mathf.Sin(Mathf.PI * _wordPulseRemaining / WordPulseDuration);
            if (_speakingDramaturg) _speakingDramaturg.DialogueSpeechPulse = pulse;
            if (_speakerLight) _speakerLight.intensity = _speakerBaseLight * (1f + pulse * 0.55f);
            if (_speakerSprite)
                _speakerSprite.color = new Color(_speakerBaseColor.r * (1f + pulse * 0.35f),
                    _speakerBaseColor.g * (1f + pulse * 0.35f), _speakerBaseColor.b * (1f + pulse * 0.35f), _speakerBaseColor.a);
        }

        private void ResetSpeakerPulse()
        {
            if (_speakingDramaturg) _speakingDramaturg.DialogueSpeechPulse = 0f;
            if (_speakerLight) _speakerLight.intensity = _speakerBaseLight;
            if (_speakerSprite) _speakerSprite.color = _speakerBaseColor;
            _speakingDramaturg = null;
            _speakerLight = null;
            _speakerSprite = null;
            _wordPulseRemaining = 0f;
        }

        private void OnTypingFinished()
        {
            _typewriterRoutine = null;

            if (continuePrompt != null)
            {
                continuePrompt.SetActive(true);
            }

            OnTypingCompleted?.Invoke();

            var callback = _onTypewriterFinished;
            _onTypewriterFinished = null;
            callback?.Invoke();
        }

        private IEnumerator FadeAndSlideRoutine(float targetAlpha, Vector2 startPos, Vector2 endPos, float duration, Action onComplete)
        {
            float startAlpha = mainCanvasGroup.alpha;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                if (!_hiddenByPause)
                {
                    mainCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
                }
                if (windowRect != null)
                {
                    windowRect.anchoredPosition = Vector2.Lerp(startPos, endPos, t);
                }
                yield return null;
            }

            if (!_hiddenByPause)
            {
                mainCanvasGroup.alpha = targetAlpha;
            }
            if (windowRect != null)
            {
                windowRect.anchoredPosition = endPos;
            }
            _fadeRoutine = null;
            onComplete?.Invoke();
        }

        private void ResetDisplay()
        {
            if (dialogueText != null) dialogueText.text = string.Empty;
            if (speakerNameText != null) speakerNameText.text = string.Empty;
            if (continuePrompt != null) continuePrompt.SetActive(false);
            _targetFullText = string.Empty;
        }

#if UNITY_EDITOR
        [ContextMenu("Preview Dungeon (Vova)")]
        public void EditorPreviewVova()
        {
            Sprite vovaFace = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Prefabs/Enemies/Vova/Art/Vova_face.png");
            var line = new DialogueLine(
                "Вова",
                "Владыка, я не против, но мне ещё замок помогать обставлять... Не уверен, что разумно сейчас драться.",
                new Color(0.65f, 0.88f, 1f, 1f),
                vovaFace,
                true,
                "",
                DialogueFrameStyle.Dungeon);
            ShowEditorPreviewLine(line);
        }

        [ContextMenu("Preview Dark Arche (Dramaturg)")]
        public void EditorPreviewDramaturg()
        {
            var line = new DialogueLine(
                "Драматург",
                "Трепещи, Иво, ибо сцена уже готова... и зрители ждут твоего последнего акта.",
                new Color(0.84f, 0.62f, 1f, 1f),
                null,
                false,
                "",
                DialogueFrameStyle.DarkArche);
            ShowEditorPreviewLine(line);
        }

        [ContextMenu("Preview Robert (Anomaly)")]
        public void EditorPreviewRobert()
        {
            Sprite robertSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/EasterEggs/Robert.png");
            var line = new DialogueLine(
                "Роберт",
                "Ты не должен был заходить так далеко. Границы этого мира трещат под моей Архе!",
                new Color(0.82f, 0.68f, 0.30f, 1f),
                robertSprite,
                true,
                "",
                DialogueFrameStyle.RobertAnomaly);
            ShowEditorPreviewLine(line);
        }

        [ContextMenu("Hide Preview")]
        public void EditorHidePreview()
        {
            StopEditorPreviewLoop();
            SetVisible(false, instant: true);
            RefreshEditorPreviewViews();
        }

        private void ShowEditorPreviewLine(DialogueLine line)
        {
            SetVisible(true, instant: true);
            DisplayLine(line);
            StepFrameAnimations(0.03f, (float)UnityEditor.EditorApplication.timeSinceStartup);
            StartEditorPreviewLoop();
            RefreshEditorPreviewViews();
        }

        private void StartEditorPreviewLoop()
        {
            if (Application.isPlaying || _editorPreviewRunning) return;
            _editorPreviewRunning = true;
            _lastEditorUpdateTime = UnityEditor.EditorApplication.timeSinceStartup;
            UnityEditor.EditorApplication.update -= OnEditorPreviewTick;
            UnityEditor.EditorApplication.update += OnEditorPreviewTick;
        }

        private void StopEditorPreviewLoop()
        {
            if (!_editorPreviewRunning) return;
            _editorPreviewRunning = false;
            UnityEditor.EditorApplication.update -= OnEditorPreviewTick;
        }

        private void OnEditorPreviewTick()
        {
            if (this == null || Application.isPlaying || !_isVisible || !gameObject.activeInHierarchy)
            {
                StopEditorPreviewLoop();
                return;
            }

            double now = UnityEditor.EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - _lastEditorUpdateTime), 0.001f, 0.05f);
            if (dt < 0.025f) return;
            _lastEditorUpdateTime = now;

            StepFrameAnimations(dt, (float)now);
            UnityEditor.SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        private static void RefreshEditorPreviewViews()
        {
            Canvas.ForceUpdateCanvases();
            UnityEditor.SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
#endif
    }
}
