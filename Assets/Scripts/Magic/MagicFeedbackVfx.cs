// Assets/Scripts/Magic/MagicFeedbackVfx.cs
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using Combat.Audio;
using Combat.Cameras;

namespace Magic
{
    /// <summary>
    /// Централизованная система визуальной, звуковой и тактильной (тряска камеры) обратной связи
    /// для заклинаний "Бесплотность" и "Связь душ". Работает корректно даже при замедлении Time.timeScale.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicFeedbackVfx : MonoBehaviour
    {
        private sealed class ActiveRing
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public float elapsed;
            public float duration;
            public float startScale;
            public float endScale;
            public Color baseColor;
            public bool unscaled;
        }

        private sealed class ActiveParticle
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float elapsed;
            public float lifetime;
            public float startScale;
            public Color baseColor;
            public bool unscaled;
        }

        private sealed class ActiveFlash
        {
            public GameObject canvasObj;
            public Image img;
            public float elapsed;
            public float duration;
            public Color baseColor;
        }

        private sealed class ActiveAfterimage
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public float elapsed;
            public float duration;
            public Color baseColor;
        }

        private sealed class ActiveSlashStreak
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public float elapsed;
            public float duration;
            public Vector3 startScale;
            public Vector3 endScale;
            public Color baseColor;
        }

        private sealed class ActiveLightFlash
        {
            public GameObject obj;
            public Component lightComp;
            public PropertyInfo intensityProp;
            public float startIntensity;
            public float elapsed;
            public float duration;
            public bool unscaled;
        }

        private static MagicFeedbackVfx _instance;
        private static bool _isQuitting;

        private AudioSource _audioSource;
        private float _lastTransferSoundTime = -10f;
        private float _lastSlipSoundTime = -10f;
        private float _lastParkourSoundTime = -10f;
        private float _lastBufferFullSoundTime = -10f;

        private readonly List<ActiveRing> _rings = new List<ActiveRing>();
        private readonly List<ActiveParticle> _particles = new List<ActiveParticle>();
        private readonly List<ActiveFlash> _flashes = new List<ActiveFlash>();
        private readonly List<ActiveAfterimage> _afterimages = new List<ActiveAfterimage>();
        private readonly List<ActiveSlashStreak> _streaks = new List<ActiveSlashStreak>();
        private readonly List<ActiveLightFlash> _lightFlashes = new List<ActiveLightFlash>();

        private static Material _unlitMat;
        private static Material _glowParticleMat;
        private static Material _energyThreadMat;
        private static Material _pixelRiftMat;
        private static Material _mirrorReflectionMat;
        private static Sprite _circleSprite;
        private static Sprite _softOrbSprite;
        private static Sprite _ringSprite;
        private static Sprite _streakSprite;
        private static Sprite _crescentSprite;
        private static Sprite _whiteQuadSprite;
        private static Type _cachedLight2DType;
        private static bool _light2DLookedUp;

        private static AudioClip _clipEtherealEnter;
        private static AudioClip _clipEtherealExit;
        private static AudioClip _clipLowFocusTick;
        private static AudioClip _clipActionBlocked;
        private static AudioClip _clipSoulLinkOpen;
        private static AudioClip _clipSoulLinkHover;
        private static AudioClip _clipSoulLinkPickFirst;
        private static AudioClip _clipSoulLinkConnect;
        private static AudioClip _clipSoulLinkCancel;
        private static AudioClip _clipSoulLinkTransfer;
        private static AudioClip _clipSoulLinkBreak;
        private static AudioClip _clipKunaiThrow;
        private static AudioClip _clipKunaiStickEnemy;
        private static AudioClip _clipKunaiStickWall;
        private static AudioClip _clipKunaiRushStart;
        private static AudioClip _clipKunaiSlip;
        private static AudioClip _clipKunaiParkour;
        private static AudioClip _clipKunaiBuffer1;
        private static AudioClip _clipKunaiBuffer2;
        private static AudioClip _clipKunaiBufferFull;
        private static AudioClip _clipKunaiArrivalEnemy;
        private static AudioClip _clipKunaiArrivalWall;
        private static AudioClip _clipKunaiAccelSlash;
        private static AudioClip _clipAnchorPlace;
        private static AudioClip _clipAnchorRecallStart;
        private static AudioClip _clipAnchorArrive;
        private static AudioClip _clipAnchorShatter;
        private static AudioClip _clipAnchorExpire;
        private static AudioClip _clipThreadThrow;
        private static AudioClip _clipThreadPierce;
        private static AudioClip _clipThreadGrab;
        private static AudioClip _clipThreadTensionTick;
        private static AudioClip _clipThreadYankSnap;
        private static AudioClip _clipThreadSlack;

        public static Sprite GetCircleSprite()
        {
            EnsureAssets();
            return _circleSprite;
        }

        public static Sprite GetSoftOrbSprite()
        {
            EnsureAssets();
            return _softOrbSprite;
        }

        public static Sprite GetCrescentSprite()
        {
            EnsureAssets();
            return _crescentSprite;
        }

        public static Sprite GetWhiteQuadSprite()
        {
            EnsureAssets();
            return _whiteQuadSprite;
        }

        public static Material GetUnlitMaterial()
        {
            EnsureAssets();
            return _unlitMat;
        }

        public static Material GetGlowParticleMaterial()
        {
            EnsureAssets();
            return _glowParticleMat != null ? _glowParticleMat : _unlitMat;
        }

        public static Material GetEnergyThreadMaterial()
        {
            EnsureAssets();
            return _energyThreadMat != null ? _energyThreadMat : _unlitMat;
        }

        public static Material GetPixelRiftMaterial()
        {
            EnsureAssets();
            return _pixelRiftMat != null ? _pixelRiftMat : _unlitMat;
        }

        public static Material GetMirrorReflectionMaterial()
        {
            EnsureAssets();
            return _mirrorReflectionMat != null ? _mirrorReflectionMat : GetGlowParticleMaterial();
        }

        public static Component AttachPointLight2D(
            GameObject target,
            Color color,
            float outerRadius,
            float intensity,
            out PropertyInfo intensityProp,
            out PropertyInfo colorProp)
        {
            intensityProp = null;
            colorProp = null;
            if (target == null) return null;

            if (!_light2DLookedUp)
            {
                _light2DLookedUp = true;
                _cachedLight2DType = Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.2D.Runtime")
                                   ?? Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
            }

            if (_cachedLight2DType == null) return null;

            Component lightComp = target.GetComponent(_cachedLight2DType);
            if (lightComp == null)
            {
                lightComp = target.AddComponent(_cachedLight2DType);
            }

            try
            {
                colorProp = _cachedLight2DType.GetProperty("color");
                var outerRadiusProp = _cachedLight2DType.GetProperty("pointLightOuterRadius");
                var innerRadiusProp = _cachedLight2DType.GetProperty("pointLightInnerRadius");
                var falloffProp = _cachedLight2DType.GetProperty("falloffIntensity");
                intensityProp = _cachedLight2DType.GetProperty("intensity");

                if (colorProp != null) colorProp.SetValue(lightComp, color, null);
                if (outerRadiusProp != null) outerRadiusProp.SetValue(lightComp, outerRadius, null);
                if (innerRadiusProp != null) innerRadiusProp.SetValue(lightComp, Mathf.Min(0.45f, outerRadius * 0.18f), null);
                if (falloffProp != null) falloffProp.SetValue(lightComp, 0.62f, null);
                if (intensityProp != null) intensityProp.SetValue(lightComp, intensity, null);
            }
            catch { }

            return lightComp;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _isQuitting = false;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private static MagicFeedbackVfx GetOrCreate()
        {
            if (_isQuitting || !Application.isPlaying) return null;
            if (_instance != null) return _instance;

#if UNITY_6000_0_OR_NEWER
            _instance = FindAnyObjectByType<MagicFeedbackVfx>();
#else
            _instance = FindObjectOfType<MagicFeedbackVfx>();
#endif
            if (_instance == null)
            {
                var go = new GameObject("[MagicFeedbackVfx]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<MagicFeedbackVfx>();
            }
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            EnsureAudioSource();
            EnsureAssets();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void EnsureAudioSource()
        {
            if (_audioSource != null) return;
            _audioSource = gameObject.GetComponent<AudioSource>();
            if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            _audioSource.spatialBlend = 0f;
        }

        public static void ShakeCamera(float duration, float intensity)
        {
            if (_isQuitting || !Application.isPlaying) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            var follow = cam.GetComponent<CameraFollow2D>();
            if (follow != null)
            {
                follow.Shake(duration, intensity);
            }
        }

        public static void SpawnPulseRing(
            Vector3 pos,
            Color color,
            float startScale,
            float endScale,
            float duration,
            int sortingOrder = 140,
            bool useUnscaledTime = false)
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            EnsureAssets();

            var go = new GameObject("MagicVfx_Ring");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.localScale = Vector3.one * startScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = GetGlowParticleMaterial();
            sr.sprite = _ringSprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;

            inst._rings.Add(new ActiveRing
            {
                obj = go,
                sr = sr,
                elapsed = 0f,
                duration = Mathf.Max(0.05f, duration),
                startScale = startScale,
                endScale = endScale,
                baseColor = color,
                unscaled = useUnscaledTime
            });
        }

        public static void SpawnBurstParticles(
            Vector3 pos,
            Color color,
            int count,
            float minSpeed,
            float maxSpeed,
            float lifetime,
            float size = 0.14f,
            int sortingOrder = 140,
            bool useUnscaledTime = false)
        {
            var inst = GetOrCreate();
            if (inst == null || count <= 0) return;
            EnsureAssets();

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.42f, 0.42f);
                float speed = UnityEngine.Random.Range(minSpeed, maxSpeed);
                Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;

                var go = new GameObject("MagicVfx_Particle");
                go.hideFlags = HideFlags.DontSave;
                go.transform.position = new Vector3(pos.x, pos.y, 0f);
                bool bigOrb = (i % 3 == 0);
                float sizeMult = bigOrb ? UnityEngine.Random.Range(1.25f, 1.85f) : UnityEngine.Random.Range(0.45f, 0.95f);
                float s = size * sizeMult;
                go.transform.localScale = new Vector3(s, s, 1f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = GetGlowParticleMaterial();
                sr.sprite = bigOrb ? _softOrbSprite : _circleSprite;
                sr.color = color;
                sr.sortingOrder = sortingOrder;

                inst._particles.Add(new ActiveParticle
                {
                    obj = go,
                    sr = sr,
                    velocity = vel,
                    elapsed = 0f,
                    lifetime = Mathf.Max(0.08f, lifetime * UnityEngine.Random.Range(0.75f, 1.25f)),
                    startScale = s,
                    baseColor = color,
                    unscaled = useUnscaledTime
                });
            }
        }

        public static void SpawnDynamicLightFlash(
            Vector3 pos,
            Color color,
            float radius = 4.2f,
            float intensity = 1.6f,
            float duration = 0.25f,
            bool useUnscaledTime = false)
        {
            var inst = GetOrCreate();
            if (inst == null) return;

            var go = new GameObject("MagicVfx_LightFlash");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            Component comp = AttachPointLight2D(go, color, radius, intensity, out PropertyInfo intProp, out _);
            if (comp == null || intProp == null)
            {
                Destroy(go);
                return;
            }

            inst._lightFlashes.Add(new ActiveLightFlash
            {
                obj = go,
                lightComp = comp,
                intensityProp = intProp,
                startIntensity = intensity,
                elapsed = 0f,
                duration = Mathf.Max(0.06f, duration),
                unscaled = useUnscaledTime
            });
        }

        public static void SpawnScreenFlash(Color color, float duration)
        {
            var inst = GetOrCreate();
            if (inst == null) return;

            var canvasObj = new GameObject("MagicVfx_ScreenFlash");
            canvasObj.hideFlags = HideFlags.DontSave;
            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 460;

            var imgObj = new GameObject("FlashImage", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(canvasObj.transform, false);
            var rt = imgObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = imgObj.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;

            inst._flashes.Add(new ActiveFlash
            {
                canvasObj = canvasObj,
                img = img,
                elapsed = 0f,
                duration = Mathf.Max(0.06f, duration),
                baseColor = color
            });
        }

        public static void SpawnAfterimage(
            Sprite sprite,
            Vector3 pos,
            Vector3 scale,
            bool flipX,
            Color color,
            float duration = 0.20f,
            int sortingOrder = 108)
        {
            if (sprite == null) return;
            var inst = GetOrCreate();
            if (inst == null) return;
            EnsureAssets();

            var go = new GameObject("MagicVfx_Afterimage");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.localScale = scale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = _unlitMat;
            sr.sprite = sprite;
            sr.flipX = flipX;
            sr.color = color;
            sr.sortingOrder = sortingOrder;

            inst._afterimages.Add(new ActiveAfterimage
            {
                obj = go,
                sr = sr,
                elapsed = 0f,
                duration = Mathf.Max(0.05f, duration),
                baseColor = color
            });
        }

        public static void SpawnSlashStreak(
            Vector3 pos,
            float angleDeg,
            Color color,
            float length = 2.4f,
            float width = 0.22f,
            float duration = 0.16f,
            int sortingOrder = 135)
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            EnsureAssets();

            var go = new GameObject("MagicVfx_SlashStreak");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            Vector3 startScale = new Vector3(length * 0.45f, width * 1.25f, 1f);
            Vector3 endScale = new Vector3(length * 1.2f, width * 0.18f, 1f);
            go.transform.localScale = startScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = GetGlowParticleMaterial();
            sr.sprite = _streakSprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;

            inst._streaks.Add(new ActiveSlashStreak
            {
                obj = go,
                sr = sr,
                elapsed = 0f,
                duration = Mathf.Max(0.05f, duration),
                startScale = startScale,
                endScale = endScale,
                baseColor = color
            });
        }

        private void Update()
        {
            float dtScaled = Time.deltaTime;
            float dtUnscaled = Time.unscaledDeltaTime;

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                ActiveRing r = _rings[i];
                if (r.obj == null)
                {
                    _rings.RemoveAt(i);
                    continue;
                }

                r.elapsed += r.unscaled ? dtUnscaled : dtScaled;
                float t = Mathf.Clamp01(r.elapsed / r.duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                float scale = Mathf.Lerp(r.startScale, r.endScale, eased);
                r.obj.transform.localScale = new Vector3(scale, scale, 1f);

                Color c = r.baseColor;
                c.a = r.baseColor.a * (1f - t * t);
                r.sr.color = c;

                if (t >= 1f)
                {
                    Destroy(r.obj);
                    _rings.RemoveAt(i);
                }
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                ActiveParticle p = _particles[i];
                if (p.obj == null)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                float dt = p.unscaled ? dtUnscaled : dtScaled;
                p.elapsed += dt;
                float t = Mathf.Clamp01(p.elapsed / p.lifetime);

                p.velocity *= Mathf.Exp(-3.2f * dt);
                p.velocity.y += 1.4f * dt;
                p.obj.transform.position += (Vector3)(p.velocity * dt);
                float s = Mathf.Lerp(p.startScale, 0.01f, t);
                p.obj.transform.localScale = new Vector3(s, s, 1f);

                Color c = p.baseColor;
                c.a = p.baseColor.a * (1f - t * t);
                p.sr.color = c;

                if (t >= 1f)
                {
                    Destroy(p.obj);
                    _particles.RemoveAt(i);
                }
            }

            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                ActiveFlash f = _flashes[i];
                if (f.canvasObj == null)
                {
                    _flashes.RemoveAt(i);
                    continue;
                }

                f.elapsed += dtUnscaled;
                float t = Mathf.Clamp01(f.elapsed / f.duration);
                Color c = f.baseColor;
                c.a = f.baseColor.a * (1f - t * t);
                f.img.color = c;

                if (t >= 1f)
                {
                    Destroy(f.canvasObj);
                    _flashes.RemoveAt(i);
                }
            }

            for (int i = _afterimages.Count - 1; i >= 0; i--)
            {
                ActiveAfterimage a = _afterimages[i];
                if (a.obj == null)
                {
                    _afterimages.RemoveAt(i);
                    continue;
                }

                a.elapsed += dtScaled;
                float t = Mathf.Clamp01(a.elapsed / a.duration);
                Color c = a.baseColor;
                c.a = a.baseColor.a * (1f - t) * (1f - t);
                a.sr.color = c;

                if (t >= 1f)
                {
                    Destroy(a.obj);
                    _afterimages.RemoveAt(i);
                }
            }

            for (int i = _streaks.Count - 1; i >= 0; i--)
            {
                ActiveSlashStreak s = _streaks[i];
                if (s.obj == null)
                {
                    _streaks.RemoveAt(i);
                    continue;
                }

                s.elapsed += dtScaled;
                float t = Mathf.Clamp01(s.elapsed / s.duration);
                float eased = 1f - Mathf.Pow(1f - t, 2.5f);
                s.obj.transform.localScale = Vector3.Lerp(s.startScale, s.endScale, eased);

                Color c = s.baseColor;
                c.a = s.baseColor.a * (1f - t * t);
                s.sr.color = c;

                if (t >= 1f)
                {
                    Destroy(s.obj);
                    _streaks.RemoveAt(i);
                }
            }

            for (int i = _lightFlashes.Count - 1; i >= 0; i--)
            {
                ActiveLightFlash lf = _lightFlashes[i];
                if (lf.obj == null)
                {
                    _lightFlashes.RemoveAt(i);
                    continue;
                }

                float dt = lf.unscaled ? dtUnscaled : dtScaled;
                lf.elapsed += dt;
                float t = Mathf.Clamp01(lf.elapsed / lf.duration);
                float val = lf.startIntensity * (1f - t) * (1f - t);

                try
                {
                    lf.intensityProp.SetValue(lf.lightComp, val, null);
                }
                catch { }

                if (t >= 1f)
                {
                    Destroy(lf.obj);
                    _lightFlashes.RemoveAt(i);
                }
            }
        }

        // =========================================================================
        // ПРОЦЕДУРНЫЕ ЗВУКОВЫЕ ЭФФЕКТЫ
        // =========================================================================

        public static void PlayEtherealEnter()
        {
            if (_clipEtherealEnter == null) _clipEtherealEnter = BuildSweepClip("SFX_EtherealEnter", 0.52f, 260f, 680f, 0.36f, true);
            PlayOneShot(_clipEtherealEnter, 0.72f, 1.0f);
        }

        public static void PlayEtherealExit()
        {
            if (_clipEtherealExit == null) _clipEtherealExit = BuildSweepClip("SFX_EtherealExit", 0.42f, 620f, 210f, 0.34f, false);
            PlayOneShot(_clipEtherealExit, 0.70f, 1.0f);
        }

        public static void PlayEtherealLowFocusTick(float urgency01)
        {
            if (_clipLowFocusTick == null) _clipLowFocusTick = BuildChimeClip("SFX_LowFocusTick", 0.12f, 520f, 780f, 0.25f);
            float pitch = Mathf.Lerp(0.95f, 1.25f, Mathf.Clamp01(urgency01));
            float vol = Mathf.Lerp(0.30f, 0.55f, Mathf.Clamp01(urgency01));
            PlayOneShot(_clipLowFocusTick, vol, pitch);
        }

        public static void PlayActionBlocked()
        {
            if (_clipActionBlocked == null) _clipActionBlocked = BuildSweepClip("SFX_ActionBlocked", 0.14f, 260f, 130f, 0.28f, false);
            PlayOneShot(_clipActionBlocked, 0.45f, 1.0f);
        }

        public static void PlaySoulLinkOpen()
        {
            if (_clipSoulLinkOpen == null) _clipSoulLinkOpen = BuildChimeClip("SFX_SoulLinkOpen", 0.36f, 440f, 660f, 0.32f);
            PlayOneShot(_clipSoulLinkOpen, 0.65f, 1.0f);
        }

        public static void PlaySoulLinkHover()
        {
            if (_clipSoulLinkHover == null) _clipSoulLinkHover = BuildChimeClip("SFX_SoulLinkHover", 0.065f, 880f, 1175f, 0.18f);
            PlayOneShot(_clipSoulLinkHover, 0.32f, UnityEngine.Random.Range(0.97f, 1.04f));
        }

        public static void PlaySoulLinkPickFirst()
        {
            if (_clipSoulLinkPickFirst == null) _clipSoulLinkPickFirst = BuildChimeClip("SFX_SoulLinkPick1", 0.22f, 660f, 990f, 0.30f);
            PlayOneShot(_clipSoulLinkPickFirst, 0.62f, 1.0f);
        }

        public static void PlaySoulLinkConnect()
        {
            if (_clipSoulLinkConnect == null) _clipSoulLinkConnect = BuildLockChordClip("SFX_SoulLinkConnect", 0.42f, 523.25f, 783.99f, 1046.5f);
            PlayOneShot(_clipSoulLinkConnect, 0.72f, 1.0f);
        }

        public static void PlaySoulLinkCancel()
        {
            if (_clipSoulLinkCancel == null) _clipSoulLinkCancel = BuildSweepClip("SFX_SoulLinkCancel", 0.18f, 480f, 240f, 0.24f, false);
            PlayOneShot(_clipSoulLinkCancel, 0.48f, 1.0f);
        }

        public static void PlaySoulLinkTransfer()
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            if (Time.unscaledTime - inst._lastTransferSoundTime < 0.08f) return;
            inst._lastTransferSoundTime = Time.unscaledTime;

            if (_clipSoulLinkTransfer == null) _clipSoulLinkTransfer = BuildChimeClip("SFX_SoulLinkTransfer", 0.16f, 740f, 1110f, 0.28f);
            PlayOneShot(_clipSoulLinkTransfer, 0.56f, UnityEngine.Random.Range(0.94f, 1.08f));
        }

        public static void PlaySoulLinkBreak()
        {
            if (_clipSoulLinkBreak == null) _clipSoulLinkBreak = BuildSweepClip("SFX_SoulLinkBreak", 0.24f, 640f, 190f, 0.28f, false);
            PlayOneShot(_clipSoulLinkBreak, 0.55f, 1.0f);
        }

        public static void PlayKunaiThrow()
        {
            if (_clipKunaiThrow == null) _clipKunaiThrow = BuildSweepClip("SFX_KunaiThrow", 0.14f, 1150f, 420f, 0.30f, true);
            PlayOneShot(_clipKunaiThrow, 0.58f, UnityEngine.Random.Range(0.97f, 1.05f));
        }

        public static void PlayKunaiStick(bool inEnemy)
        {
            if (inEnemy)
            {
                if (_clipKunaiStickEnemy == null) _clipKunaiStickEnemy = BuildChimeClip("SFX_KunaiStickEnemy", 0.18f, 820f, 1230f, 0.32f);
                PlayOneShot(_clipKunaiStickEnemy, 0.65f, 1.0f);
            }
            else
            {
                if (_clipKunaiStickWall == null) _clipKunaiStickWall = BuildChimeClip("SFX_KunaiStickWall", 0.13f, 520f, 780f, 0.28f);
                PlayOneShot(_clipKunaiStickWall, 0.55f, 1.0f);
            }
        }

        public static void PlayKunaiRushStart()
        {
            if (_clipKunaiRushStart == null) _clipKunaiRushStart = BuildSweepClip("SFX_KunaiRushStart", 0.26f, 280f, 920f, 0.32f, true);
            PlayOneShot(_clipKunaiRushStart, 0.66f, 1.0f);
        }

        public static void PlayKunaiEnemySlip()
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            if (Time.unscaledTime - inst._lastSlipSoundTime < 0.10f) return;
            inst._lastSlipSoundTime = Time.unscaledTime;

            if (_clipKunaiSlip == null) _clipKunaiSlip = BuildSweepClip("SFX_KunaiSlip", 0.11f, 680f, 1180f, 0.26f, true);
            PlayOneShot(_clipKunaiSlip, 0.50f, UnityEngine.Random.Range(0.95f, 1.08f));
        }

        public static void PlayKunaiParkourStep()
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            if (Time.unscaledTime - inst._lastParkourSoundTime < 0.10f) return;
            inst._lastParkourSoundTime = Time.unscaledTime;

            if (_clipKunaiParkour == null) _clipKunaiParkour = BuildSweepClip("SFX_KunaiParkour", 0.09f, 420f, 780f, 0.24f, false);
            PlayOneShot(_clipKunaiParkour, 0.46f, UnityEngine.Random.Range(0.95f, 1.06f));
        }

        public static void PlayKunaiBufferCharge(int stackCount, int maxStacks)
        {
            if (stackCount >= maxStacks)
            {
                if (_clipKunaiBuffer2 == null) _clipKunaiBuffer2 = BuildLockChordClip("SFX_KunaiBufferMax", 0.28f, 880f, 1320f, 1760f);
                PlayOneShot(_clipKunaiBuffer2, 0.68f, 1.0f);
            }
            else
            {
                if (_clipKunaiBuffer1 == null) _clipKunaiBuffer1 = BuildChimeClip("SFX_KunaiBuffer1", 0.16f, 660f, 990f, 0.30f);
                PlayOneShot(_clipKunaiBuffer1, 0.58f, 1.0f);
            }
        }

        public static void PlayKunaiBufferFull()
        {
            var inst = GetOrCreate();
            if (inst == null) return;
            if (Time.unscaledTime - inst._lastBufferFullSoundTime < 0.22f) return;
            inst._lastBufferFullSoundTime = Time.unscaledTime;

            if (_clipKunaiBufferFull == null) _clipKunaiBufferFull = BuildSweepClip("SFX_KunaiBufferFull", 0.09f, 380f, 300f, 0.20f, false);
            PlayOneShot(_clipKunaiBufferFull, 0.38f, 1.0f);
        }

        public static void PlayKunaiArrivalImpact(bool isEnemy)
        {
            if (isEnemy)
            {
                if (_clipKunaiArrivalEnemy == null) _clipKunaiArrivalEnemy = BuildLockChordClip("SFX_KunaiArrivalEnemy", 0.24f, 520f, 780f, 1040f);
                PlayOneShot(_clipKunaiArrivalEnemy, 0.72f, 1.0f);
            }
            else
            {
                if (_clipKunaiArrivalWall == null) _clipKunaiArrivalWall = BuildChimeClip("SFX_KunaiArrivalWall", 0.15f, 620f, 930f, 0.26f);
                PlayOneShot(_clipKunaiArrivalWall, 0.52f, 1.0f);
            }
        }

        public static void PlayKunaiAcceleratedSlash(int hitNumber)
        {
            if (_clipKunaiAccelSlash == null) _clipKunaiAccelSlash = BuildSweepClip("SFX_KunaiAccelSlash", 0.14f, 1280f, 460f, 0.32f, true);
            float pitch = hitNumber >= 2 ? 1.14f : 1.0f;
            PlayOneShot(_clipKunaiAccelSlash, 0.68f, pitch);
        }

        public static void PlayAnchorPlace()
        {
            if (_clipAnchorPlace == null) _clipAnchorPlace = BuildChimeClip("SFX_AnchorPlace", 0.24f, 620f, 930f, 0.30f);
            PlayOneShot(_clipAnchorPlace, 0.66f, 1.0f);
        }

        public static void PlayAnchorRecallStart()
        {
            if (_clipAnchorRecallStart == null) _clipAnchorRecallStart = BuildSweepClip("SFX_AnchorRecallStart", 0.26f, 320f, 960f, 0.32f, true);
            PlayOneShot(_clipAnchorRecallStart, 0.70f, 1.0f);
        }

        public static void PlayAnchorArrive()
        {
            if (_clipAnchorArrive == null) _clipAnchorArrive = BuildLockChordClip("SFX_AnchorArrive", 0.22f, 587.33f, 880f, 1174.66f);
            PlayOneShot(_clipAnchorArrive, 0.64f, 1.0f);
        }

        public static void PlayAnchorShatter()
        {
            if (_clipAnchorShatter == null) _clipAnchorShatter = BuildSweepClip("SFX_AnchorShatter", 0.26f, 740f, 150f, 0.34f, false);
            PlayOneShot(_clipAnchorShatter, 0.72f, 1.0f);
        }

        public static void PlayAnchorExpire()
        {
            if (_clipAnchorExpire == null) _clipAnchorExpire = BuildSweepClip("SFX_AnchorExpire", 0.18f, 440f, 260f, 0.22f, false);
            PlayOneShot(_clipAnchorExpire, 0.45f, 1.0f);
        }

        public static void PlayThreadThrow()
        {
            if (_clipThreadThrow == null) _clipThreadThrow = BuildSweepClip("SFX_ThreadThrow", 0.15f, 960f, 520f, 0.28f, true);
            PlayOneShot(_clipThreadThrow, 0.58f, UnityEngine.Random.Range(0.97f, 1.04f));
        }

        public static void PlayThreadPierce(int pierceCount)
        {
            if (_clipThreadPierce == null) _clipThreadPierce = BuildChimeClip("SFX_ThreadPierce", 0.14f, 720f, 1080f, 0.28f);
            float pitch = Mathf.Clamp(1.0f + 0.08f * Mathf.Max(0, pierceCount - 1), 0.9f, 1.6f);
            PlayOneShot(_clipThreadPierce, 0.62f, pitch);
        }

        public static void PlayThreadGrab()
        {
            if (_clipThreadGrab == null) _clipThreadGrab = BuildSweepClip("SFX_ThreadGrab", 0.12f, 360f, 580f, 0.28f, false);
            PlayOneShot(_clipThreadGrab, 0.58f, 1.0f);
        }

        public static void PlayThreadTensionTick(float tension01)
        {
            if (_clipThreadTensionTick == null) _clipThreadTensionTick = BuildChimeClip("SFX_ThreadTensionTick", 0.09f, 520f, 780f, 0.24f);
            float pitch = Mathf.Lerp(0.95f, 1.38f, Mathf.Clamp01(tension01));
            PlayOneShot(_clipThreadTensionTick, 0.52f, pitch);
        }

        public static void PlayThreadYankSnap()
        {
            if (_clipThreadYankSnap == null) _clipThreadYankSnap = BuildLockChordClip("SFX_ThreadYankSnap", 0.26f, 440f, 660f, 1100f);
            PlayOneShot(_clipThreadYankSnap, 0.74f, 1.0f);
        }

        public static void PlayThreadSlack()
        {
            if (_clipThreadSlack == null) _clipThreadSlack = BuildSweepClip("SFX_ThreadSlack", 0.10f, 420f, 240f, 0.20f, false);
            PlayOneShot(_clipThreadSlack, 0.44f, 1.0f);
        }

        private static void PlayOneShot(AudioClip clip, float baseVolume, float pitch)
        {
            if (clip == null) return;
            var inst = GetOrCreate();
            if (inst == null) return;
            inst.EnsureAudioSource();

            float vol = baseVolume;
            if (SoundManager.Instance != null)
            {
                vol *= SoundManager.Instance.MasterVolume * SoundManager.Instance.SfxVolume;
            }
            if (vol <= 0.001f) return;

            inst._audioSource.pitch = pitch;
            inst._audioSource.PlayOneShot(clip, Mathf.Clamp01(vol));
        }

        private static AudioClip BuildSweepClip(string clipName, float duration, float freqStart, float freqEnd, float gain, bool shimmer)
        {
            const int sampleRate = 44100;
            int samples = Mathf.Max(256, Mathf.CeilToInt(sampleRate * duration));
            float[] data = new float[samples];
            float phase1 = 0f;
            float phase2 = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(1f - t, 0.65f);
                float freq = Mathf.Lerp(freqStart, freqEnd, t);
                phase1 += freq / sampleRate;
                phase2 += (freq * 1.5f) / sampleRate;

                float tone = Mathf.Sin(phase1 * Mathf.PI * 2f) * 0.68f +
                             Mathf.Sin(phase2 * Mathf.PI * 2f) * (shimmer ? 0.32f : 0.16f);
                data[i] = Mathf.Clamp(tone * env * gain, -1f, 1f);
            }

            var clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildChimeClip(string clipName, float duration, float freqA, float freqB, float gain)
        {
            const int sampleRate = 44100;
            int samples = Mathf.Max(256, Mathf.CeilToInt(sampleRate * duration));
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float sec = i / (float)sampleRate;
                float attack = Mathf.Clamp01(t * 14f);
                float decay = Mathf.Pow(1f - t, 1.7f);
                float env = attack * decay;

                float s = Mathf.Sin(sec * freqA * Mathf.PI * 2f) * 0.6f +
                          Mathf.Sin(sec * freqB * Mathf.PI * 2f) * 0.4f;
                data[i] = Mathf.Clamp(s * env * gain, -1f, 1f);
            }

            var clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildLockChordClip(string clipName, float duration, float f1, float f2, float f3)
        {
            const int sampleRate = 44100;
            int samples = Mathf.Max(256, Mathf.CeilToInt(sampleRate * duration));
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float sec = i / (float)sampleRate;
                float attack = Mathf.Clamp01(t * 18f);
                float decay = Mathf.Pow(1f - t, 1.35f);
                float env = attack * decay;

                float s = Mathf.Sin(sec * f1 * Mathf.PI * 2f) * 0.45f +
                          Mathf.Sin(sec * f2 * Mathf.PI * 2f) * 0.35f +
                          Mathf.Sin(sec * f3 * Mathf.PI * 2f) * 0.20f;
                data[i] = Mathf.Clamp(s * env * 0.36f, -1f, 1f);
            }

            var clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void EnsureAssets()
        {
            if (_unlitMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (s == null) s = Shader.Find("Sprites/Default");
                if (s != null) _unlitMat = new Material(s);
            }

            if (_glowParticleMat == null)
            {
                Shader s = Shader.Find("Custom/MagicGlowParticle");
                if (s != null) _glowParticleMat = new Material(s);
            }

            if (_energyThreadMat == null)
            {
                Shader s = Shader.Find("Custom/MagicEnergyThread");
                if (s != null) _energyThreadMat = new Material(s);
            }

            if (_pixelRiftMat == null)
            {
                Shader s = Shader.Find("Custom/MagicPixelRift");
                if (s != null) _pixelRiftMat = new Material(s);
            }

            if (_mirrorReflectionMat == null)
            {
                Shader s = Shader.Find("Custom/MagicMirrorReflection");
                if (s != null) _mirrorReflectionMat = new Material(s);
            }

            if (_circleSprite == null) _circleSprite = CreateCircleSprite(64);
            if (_softOrbSprite == null) _softOrbSprite = CreateSoftOrbSprite(64);
            if (_ringSprite == null) _ringSprite = CreateRingSprite(96);
            if (_streakSprite == null) _streakSprite = CreateStreakSprite(64, 16);
            if (_crescentSprite == null) _crescentSprite = CreateCrescentSprite(64);
            if (_whiteQuadSprite == null)
            {
                var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var px = new Color[32 * 32];
                for (int i = 0; i < px.Length; i++) px[i] = Color.white;
                tex.SetPixels(px);
                tex.Apply();
                _whiteQuadSprite = Sprite.Create(tex, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32f);
            }
        }

        private static Sprite CreateSoftOrbSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float core = Mathf.Clamp01((0.46f - d) / 0.20f);
                    float halo = Mathf.Pow(Mathf.Clamp01(1f - d), 2.4f);
                    float a = Mathf.Clamp01(Mathf.Max(core, halo * 0.72f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateCrescentSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float ringR = size * 0.39f;
            float thickness = size * 0.065f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    // Дуга длиной ~110 градусов с плавным сужением к концам
                    float arcT = Mathf.Abs(Mathf.DeltaAngle(ang, 35f)) / 55f;
                    float taper = Mathf.Clamp01(1f - arcT);
                    float radial = Mathf.Clamp01(1f - Mathf.Abs(r - ringR) / Mathf.Max(1f, thickness * (0.4f + 0.8f * taper)));
                    float a = radial * Mathf.Pow(taper, 0.65f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateStreakSprite(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float nx = Mathf.Abs(x - halfW) / halfW;
                    float ny = Mathf.Abs(y - halfH) / halfH;
                    float edgeY = Mathf.Clamp01(1f - ny / Mathf.Max(0.08f, 1f - nx * nx));
                    float falloffX = Mathf.Clamp01(1f - nx);
                    float a = edgeY * falloffX;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
        }

        private static Sprite CreateCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateRingSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float mid = size * 0.42f;
            float hw = size * 0.065f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - mid) / Mathf.Max(1f, hw));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
