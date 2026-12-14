using System.Collections;
using UnityEngine;

namespace Combat.Cutscene
{
    [DisallowMultipleComponent]
    public sealed class IntroSoundscape : MonoBehaviour
    {
        [SerializeField] private AudioClip ambient, windLoop, approach, interference, emergence, conversation, departure, fall;
        private AudioSource _ambient, _wind, _echo;
        private AudioSource[] _cues;
        private Coroutine[] _envelopes;
        private float _ambientGain = .26f, _windGain = .15f, _echoGain;
        private bool _falling, _landed;

        private void Start()
        {
            _ambient = NewSource("Void ambience", ambient, ambient != null);
            _wind = NewSource("Continuous wind", windLoop, true);
            _echo = NewSource("Shaft reflections", windLoop, true);
            var echo = _echo.gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 185f;
            echo.decayRatio = .36f;
            echo.dryMix = 0f;
            echo.wetMix = .85f;
            var lowPass = _echo.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 2900f;
            double start = AudioSettings.dspTime + .08;
            foreach (var source in new[] { _ambient, _wind, _echo })
                if (source.clip != null) source.PlayScheduled(start);
            _cues = new AudioSource[6];
            _envelopes = new Coroutine[_cues.Length];
            for (int i = 0; i < _cues.Length; i++) _cues[i] = NewSource("Cue " + i, null, false);
        }

        private AudioSource NewSource(string label, AudioClip clip, bool loop)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = loop;
            source.clip = clip;
            source.volume = 0f;
            return source;
        }

        private void Update()
        {
            if (_wind == null) return;
            float dt = Time.unscaledDeltaTime;
            _ambient.volume = Mathf.MoveTowards(_ambient.volume, _ambientGain, dt * .19f);
            _wind.volume = Mathf.MoveTowards(_wind.volume, _windGain, dt * (_landed ? 2.1f : .65f));
            _echo.volume = Mathf.MoveTowards(_echo.volume, _echoGain, dt * (_landed ? 1.35f : .42f));
            if (_landed && _wind.volume == 0f && _wind.isPlaying) _wind.Stop();
            if (_landed && _echo.volume == 0f && _echo.isPlaying) _echo.Stop();
        }

        public void Approach(float duration) => Cue(0, approach, .27f, 1f, .8f, duration + .45f, .18f, .40f);
        public void Emerge(float pitch) => Cue(1, emergence, .38f, pitch, 0f, 1.2f, .045f, .19f);
        public void Depart(bool upwards, float duration) => Cue(2, departure, upwards ? .29f : .37f, upwards ? .96f : 1.07f, 0f, duration, .045f, .37f, upwards ? 0f : .32f);
        public void Interference(float duration) => Cue(3, interference, .21f, 1f, .45f, duration, .16f, .12f);
        public void Voice(bool robert, int syllable, float duration) => Cue(4, conversation, robert ? .58f : .66f, robert ? 1.18f : .81f, (robert ? 13.2f : 3.8f) + syllable * .61f, duration, .06f, .11f, robert ? .22f : -.11f);

        public void FallBegin()
        {
            _falling = true;
            _landed = false;
            Cue(5, fall, .42f, 1f, 0f, 5f, .38f, .55f);
        }

        public void FallMix(float speed, float morph)
        {
            if (!_falling) return;
            _ambientGain = Mathf.Lerp(.26f, .045f, morph);
            _windGain = Mathf.Lerp(.15f, .42f, speed) * Mathf.Lerp(1f, .73f, morph);
            _echoGain = morph * Mathf.Lerp(.06f, .23f, speed);
        }

        public void Impact()
        {
            _falling = false;
            _landed = true;
            _windGain = _echoGain = 0f;
            _ambientGain = .04f;
            if (_cues != null && _cues[5].isPlaying)
            {
                if (_envelopes[5] != null) StopCoroutine(_envelopes[5]);
                _envelopes[5] = StartCoroutine(Release(_cues[5], .11f));
            }
        }

        public void StopCutsceneCuesForSkip()
        {
            if (_cues == null) return;
            for (int i = 0; i < 5 && i < _cues.Length; i++)
            {
                if (_envelopes != null && _envelopes[i] != null)
                {
                    StopCoroutine(_envelopes[i]);
                    _envelopes[i] = null;
                }
                if (_cues[i] != null) _cues[i].Stop();
            }
        }

        private void Cue(int channel, AudioClip clip, float volume, float pitch, float offset, float duration, float attack, float release, float pan = 0f)
        {
            if (clip == null || _cues == null) return;
            if (_envelopes[channel] != null) StopCoroutine(_envelopes[channel]);
            var source = _cues[channel];
            source.Stop();
            source.clip = clip;
            source.pitch = pitch;
            source.panStereo = pan;
            source.time = Mathf.Clamp(offset, 0f, Mathf.Max(0f, clip.length - .05f));
            float length = Mathf.Min(duration, (clip.length - source.time) / pitch);
            source.volume = 0f;
            source.Play();
            _envelopes[channel] = StartCoroutine(Envelope(source, volume, length, attack, release));
        }

        private static IEnumerator Envelope(AudioSource source, float gain, float length, float attack, float release)
        {
            for (float t = 0f; t < length; t += Time.unscaledDeltaTime)
            {
                source.volume = gain * Mathf.SmoothStep(0f, 1f, t / attack) * Mathf.SmoothStep(0f, 1f, (length - t) / release);
                yield return null;
            }
            source.Stop();
        }

        private static IEnumerator Release(AudioSource source, float length)
        {
            float gain = source.volume;
            for (float t = 0f; t < length; t += Time.unscaledDeltaTime)
            {
                source.volume = gain * (1f - Mathf.Clamp01(t / length));
                yield return null;
            }
            source.Stop();
        }
    }
}
