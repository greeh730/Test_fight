using System.Collections;
using UnityEngine;
using Combat.Common;

namespace Combat.Characters
{
    /// <summary>
    /// Управляет парящей речью Драматурга (Сильваны) над сгустком тёмной Архе:
    /// посимвольно проявляет фразы сверху и синхронно заставляет сферу пульсировать
    /// (масштабом, свечением контура, светом и искрами) на каждом слоге.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DramaturgEntityVisual))]
    public class DramaturgSpeechController : MonoBehaviour
    {
        [Header("--- Monologue Lines ---")]
        [SerializeField] private string[] lines = new string[]
        {
            "Мне жаль...",
            "Я не хотела этого.",
            "Прости."
        };
        [SerializeField] private bool playOnStart = true;
        [SerializeField] private bool loopMonologue = true;
        [SerializeField] private float startDelay = 0.7f;
        [SerializeField] private float pauseBetweenLines = 1.3f;

        [Header("--- Typing & Fade Timing ---")]
        [SerializeField] private float charsPerSecond = 15f;
        [SerializeField] private float holdAfterTyping = 1.85f;
        [SerializeField] private float fadeInDuration = 0.22f;
        [SerializeField] private float fadeOutDuration = 0.55f;

        [Header("--- Overhead Text Visuals ---")]
        [SerializeField] private Vector3 textOffset = new Vector3(0f, 1.65f, 0f);
        [SerializeField] private Color textColor = new Color(0.95f, 0.90f, 1.0f, 1f);
        [SerializeField] private Color shadowColor = new Color(0.02f, 0.01f, 0.04f, 0.95f);
        [SerializeField] private Color backdropColor = new Color(0.03f, 0.015f, 0.06f, 0.72f);
        [SerializeField] private bool showBackdrop = true;
        [SerializeField] private int fontSize = 52;
        [SerializeField] private float characterSize = 0.044f;
        [SerializeField] private int sortingOrder = 200;

        [Header("--- Voice Pulse Cadence ---")]
        [SerializeField] private float syllablePulseDuration = 0.28f;
        [SerializeField] private float speechIdleFloor = 0.22f;
        [SerializeField] private int charsPerSyllablePulse = 3;
        [SerializeField] private int sparksPerSyllable = 3;

        [Header("--- Optional Audio ---")]
        [SerializeField] private AudioSource voiceAudioSource;
        [SerializeField] private AudioClip syllableClip;
        [SerializeField] private float minPitch = 0.88f;
        [SerializeField] private float maxPitch = 1.02f;

        private DramaturgEntityVisual _visual;
        private GameObject _speechRoot;
        private SpriteRenderer _backdropRenderer;
        private TextMesh _mainText;
        private TextMesh _shadowText;
        private Coroutine _sequenceRoutine;
        private float _activeSyllablePulse;
        private float _syllableTimer;
        private float _syllableDuration;
        private float _currentAlpha;
        private float _floatRiseOffset;

        public bool IsSpeaking { get; private set; }

        private void Awake()
        {
            _visual = GetComponent<DramaturgEntityVisual>();
            EnsureOverheadTextCreated();
            SetTextAlpha(0f);
        }

        private void Start()
        {
            if (playOnStart && lines != null && lines.Length > 0)
            {
                SpeakSequence(lines, loopMonologue, startDelay);
            }
        }

        private void OnDisable()
        {
            StopSpeaking();
        }

        private void Update()
        {
            // Плавный колоколообразный импульс каждого слога/фразы
            float pulse = 0f;
            if (_syllableTimer > 0f && _syllableDuration > 0.01f)
            {
                _syllableTimer = Mathf.Max(0f, _syllableTimer - Time.deltaTime);
                float progress = 1f - (_syllableTimer / _syllableDuration);
                float wave = Mathf.Sin(progress * Mathf.PI);
                wave = wave * wave * (3f - 2f * wave);
                pulse = wave;
            }

            float targetVisualPulse = IsSpeaking ? Mathf.Max(speechIdleFloor, pulse) : pulse;
            _activeSyllablePulse = targetVisualPulse;
            if (_visual != null)
            {
                _visual.SetSpeechPulse(_activeSyllablePulse);
            }

            // Мягкое покачивание текста над сферой
            if (_speechRoot != null && _speechRoot.activeSelf)
            {
                float bob = Mathf.Sin(Time.time * 1.5f) * 0.035f;
                _speechRoot.transform.localPosition = textOffset + new Vector3(0f, bob + _floatRiseOffset, 0f);
            }
        }

        public void SpeakLine(string message, float holdDuration = -1f)
        {
            float hold = holdDuration > 0f ? holdDuration : holdAfterTyping;
            SpeakSequence(new string[] { message }, false, 0f, hold);
        }

        public void SpeakSequence(string[] sequence, bool loop = false, float initialDelay = 0f, float customHold = -1f)
        {
            if (sequence == null || sequence.Length == 0) return;

            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
            }

            _sequenceRoutine = StartCoroutine(PlaySequenceRoutine(sequence, loop, initialDelay, customHold));
        }

        public void StopSpeaking()
        {
            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
                _sequenceRoutine = null;
            }

            IsSpeaking = false;
            _syllableTimer = 0f;
            if (_visual != null) _visual.SetSpeechPulse(0f);
            SetTextAlpha(0f);
            if (_speechRoot != null) _speechRoot.SetActive(false);
        }

        private IEnumerator PlaySequenceRoutine(string[] sequence, bool loop, float initialDelay, float customHold)
        {
            EnsureOverheadTextCreated();

            if (initialDelay > 0f)
            {
                yield return new WaitForSeconds(initialDelay);
            }

            do
            {
                for (int i = 0; i < sequence.Length; i++)
                {
                    string line = sequence[i];
                    if (string.IsNullOrEmpty(line)) continue;

                    yield return PlaySingleLineRoutine(line, customHold > 0f ? customHold : holdAfterTyping);

                    if ((i < sequence.Length - 1 || loop) && pauseBetweenLines > 0f)
                    {
                        yield return new WaitForSeconds(pauseBetweenLines);
                    }
                }
            }
            while (loop);

            _sequenceRoutine = null;
        }

        private IEnumerator PlaySingleLineRoutine(string fullLine, float holdTime)
        {
            EnsureOverheadTextCreated();
            if (_speechRoot == null || _mainText == null || _shadowText == null) yield break;

            _speechRoot.SetActive(true);
            _floatRiseOffset = -0.06f;
            _mainText.text = string.Empty;
            _shadowText.text = string.Empty;
            UpdateBackdropWidth(fullLine);

            IsSpeaking = true;
            TriggerSyllablePulse();

            // Плавное появление + посимвольный набор
            float charInterval = 1f / Mathf.Max(4f, charsPerSecond);
            float fadeElapsed = 0f;
            int charIndex = 0;
            float nextCharTimer = 0f;
            int nonSpaceCounter = 0;

            while (charIndex < fullLine.Length || fadeElapsed < fadeInDuration)
            {
                float dt = Time.deltaTime;
                fadeElapsed += dt;
                float alpha = fadeInDuration > 0.01f ? Mathf.Clamp01(fadeElapsed / fadeInDuration) : 1f;
                SetTextAlpha(alpha);
                _floatRiseOffset = Mathf.Lerp(-0.06f, 0f, alpha);

                nextCharTimer -= dt;
                while (charIndex < fullLine.Length && nextCharTimer <= 0f)
                {
                    char c = fullLine[charIndex];
                    charIndex++;
                    string slice = fullLine.Substring(0, charIndex);
                    _mainText.text = slice;
                    _shadowText.text = slice;

                    if (!char.IsWhiteSpace(c))
                    {
                        nonSpaceCounter++;
                        if (nonSpaceCounter == 1 || nonSpaceCounter % Mathf.Max(1, charsPerSyllablePulse) == 0)
                        {
                            TriggerSyllablePulse();
                        }
                    }

                    bool isPunctuation = c == '.' || c == ',' || c == '!' || c == '?' || c == '…';
                    nextCharTimer += isPunctuation ? charInterval * 2.2f : charInterval;
                }

                yield return null;
            }

            SetTextAlpha(1f);
            _floatRiseOffset = 0f;
            IsSpeaking = false;

            // Небольшая пауза чтения фразы
            if (holdTime > 0f)
            {
                yield return new WaitForSeconds(holdTime);
            }

            // Плавное растворение вверх
            float outElapsed = 0f;
            float fadeOut = Mathf.Max(0.1f, fadeOutDuration);
            while (outElapsed < fadeOut)
            {
                outElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(outElapsed / fadeOut);
                SetTextAlpha(1f - t);
                _floatRiseOffset = Mathf.Lerp(0f, 0.14f, t);
                yield return null;
            }

            SetTextAlpha(0f);
            _speechRoot.SetActive(false);
        }

        private void TriggerSyllablePulse()
        {
            _syllableDuration = Mathf.Max(0.12f, syllablePulseDuration);
            _syllableTimer = _syllableDuration;

            if (_visual != null && sparksPerSyllable > 0)
            {
                _visual.EmitSpeechSparks(sparksPerSyllable);
            }

            if (voiceAudioSource != null && syllableClip != null)
            {
                voiceAudioSource.pitch = Random.Range(minPitch, maxPitch);
                voiceAudioSource.PlayOneShot(syllableClip);
            }
        }

        private void EnsureOverheadTextCreated()
        {
            if (_speechRoot != null) return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            _speechRoot = new GameObject("OverheadSpeech");
            _speechRoot.transform.SetParent(transform, false);
            _speechRoot.transform.localPosition = textOffset;

            // Мягкая тёмная подложка для читаемости на любом фоне
            var bgGo = new GameObject("SpeechBackdrop");
            bgGo.transform.SetParent(_speechRoot.transform, false);
            bgGo.transform.localPosition = new Vector3(0f, 0f, 0f);
            _backdropRenderer = bgGo.AddComponent<SpriteRenderer>();
            _backdropRenderer.sprite = CombatSprites.WhiteBox;
            _backdropRenderer.color = backdropColor;
            _backdropRenderer.sortingOrder = sortingOrder - 2;
            bgGo.SetActive(showBackdrop);

            // Тень текста
            var shadowGo = new GameObject("SpeechShadow");
            shadowGo.transform.SetParent(_speechRoot.transform, false);
            shadowGo.transform.localPosition = new Vector3(0.025f, -0.025f, 0f);
            _shadowText = shadowGo.AddComponent<TextMesh>();
            if (font != null) _shadowText.font = font;
            _shadowText.alignment = TextAlignment.Center;
            _shadowText.anchor = TextAnchor.MiddleCenter;
            _shadowText.fontSize = fontSize;
            _shadowText.characterSize = characterSize;
            _shadowText.fontStyle = FontStyle.Normal;
            _shadowText.color = shadowColor;
            var shadowMr = shadowGo.GetComponent<MeshRenderer>();
            if (shadowMr != null)
            {
                if (font != null && font.material != null) shadowMr.sharedMaterial = font.material;
                shadowMr.sortingOrder = sortingOrder - 1;
            }

            // Основной текст
            var textGo = new GameObject("SpeechText");
            textGo.transform.SetParent(_speechRoot.transform, false);
            textGo.transform.localPosition = Vector3.zero;
            _mainText = textGo.AddComponent<TextMesh>();
            if (font != null) _mainText.font = font;
            _mainText.alignment = TextAlignment.Center;
            _mainText.anchor = TextAnchor.MiddleCenter;
            _mainText.fontSize = fontSize;
            _mainText.characterSize = characterSize;
            _mainText.fontStyle = FontStyle.Normal;
            _mainText.color = textColor;
            var textMr = textGo.GetComponent<MeshRenderer>();
            if (textMr != null)
            {
                if (font != null && font.material != null) textMr.sharedMaterial = font.material;
                textMr.sortingOrder = sortingOrder;
            }

            _speechRoot.SetActive(false);
        }

        private void UpdateBackdropWidth(string line)
        {
            if (_backdropRenderer == null) return;
            _backdropRenderer.gameObject.SetActive(showBackdrop);
            if (!showBackdrop) return;

            float width = Mathf.Max(1.9f, line.Length * 0.21f + 0.65f);
            _backdropRenderer.transform.localScale = new Vector3(width, 0.56f, 1f);
        }

        private void SetTextAlpha(float alpha)
        {
            _currentAlpha = Mathf.Clamp01(alpha);

            if (_mainText != null)
            {
                Color c = textColor;
                c.a *= _currentAlpha;
                _mainText.color = c;
            }

            if (_shadowText != null)
            {
                Color s = shadowColor;
                s.a *= _currentAlpha;
                _shadowText.color = s;
            }

            if (_backdropRenderer != null && showBackdrop)
            {
                Color b = backdropColor;
                b.a *= _currentAlpha;
                _backdropRenderer.color = b;
            }
        }
    }
}
