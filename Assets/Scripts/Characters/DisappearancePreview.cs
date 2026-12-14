using System.Collections;
using UnityEngine;

namespace Combat.Characters
{
    public sealed class DisappearancePreview : MonoBehaviour
    {
        [SerializeField] private Transform actor;
        [SerializeField] private Color accent = Color.green;

        private ActorDisappearance activeEffect;

        private void OnEnable()
        {
            if (actor) StartCoroutine(Loop());
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            activeEffect?.Cancel();
            activeEffect = null;
            if (actor) actor.gameObject.SetActive(true);
        }

        private IEnumerator Loop()
        {
            while (actor)
            {
                actor.gameObject.SetActive(true);
                yield return new WaitForSeconds(1.4f);

                activeEffect = new ActorDisappearance(actor, accent);
                yield return activeEffect.Play();
                activeEffect = null;
                yield return new WaitForSeconds(1.35f);
            }
        }
    }

    public sealed class ActorDisappearance
    {
        private const float TrembleDuration = 0.72f;
        private const float CollapseDuration = 0.28f;

        private readonly Transform actor;
        private readonly Color accent;
        private readonly Vector3 originalScale;
        private readonly Vector3 originalPosition;
        private readonly Vector3 localCenter;
        private Material sparkMaterial;
        private ParticleSystem sparks;
        private bool complete;

        public ActorDisappearance(Transform actor, Color accent)
        {
            this.actor = actor;
            this.accent = accent;
            originalScale = actor.localScale;
            originalPosition = actor.localPosition;
            localCenter = actor.TryGetComponent<SpriteRenderer>(out var sprite) && sprite.sprite
                ? actor.InverseTransformPoint(sprite.bounds.center) : Vector3.zero;
        }

        public static bool TryGetAccent(Transform actor, out Color accent)
        {
            accent = default;
            if (!actor) return false;
            if (actor.GetComponent<DramaturgEntityVisual>())
            {
                accent = new Color(0.73f, 0.29f, 1f);
                return true;
            }
            if (actor.GetComponent<EasterEggs.RobertGuardian2D>() ||
                (actor.name == "Роберт" && actor.GetComponent<SpriteRenderer>()))
            {
                accent = new Color(0.23f, 1f, 0.24f);
                return true;
            }
            return false;
        }

        public IEnumerator Play()
        {
            for (float elapsed = 0f; elapsed < TrembleDuration && CanAnimate; elapsed += Time.deltaTime)
            {
                float progress = elapsed / TrembleDuration;
                float intensity = progress * progress;
                Vector2 shake = Random.insideUnitCircle * Mathf.Lerp(0.028f, 0.14f, intensity);
                float pulse = Mathf.Sin(elapsed * Mathf.Lerp(12f, 28f, progress));
                actor.localPosition = originalPosition + (Vector3)shake;
                actor.localScale = originalScale * (1f + pulse * Mathf.Lerp(0.04f, 0.15f, intensity));
                yield return null;
            }
            if (!CanAnimate)
            {
                Cancel();
                yield break;
            }

            RestoreTransform();
            Vector3 center = actor.TransformPoint(localCenter);
            CreateParticles(center);
            EmitInwardParticles();
            for (float elapsed = 0f; elapsed < CollapseDuration && CanAnimate; elapsed += Time.deltaTime)
            {
                float progress = elapsed / CollapseDuration;
                actor.localScale = originalScale * (1.17f * (1f - progress * progress));
                actor.position += center - actor.TransformPoint(localCenter);
                yield return null;
            }

            if (CanAnimate) actor.gameObject.SetActive(false);
            Cancel();
        }

        private bool CanAnimate => !complete && actor && actor.gameObject.activeInHierarchy;

        public void Cancel()
        {
            if (complete) return;
            complete = true;
            if (actor) RestoreTransform();
            if (sparks) Object.Destroy(sparks.gameObject);
            if (sparkMaterial) Object.Destroy(sparkMaterial);
        }

        private void RestoreTransform()
        {
            actor.localPosition = originalPosition;
            actor.localScale = originalScale;
        }

        private void CreateParticles(Vector3 center)
        {
            var burst = new GameObject("Частицы исчезновения");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(burst, actor.gameObject.scene);
            burst.transform.position = center;
            burst.SetActive(false);
            sparks = burst.AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.maxParticles = 80;
            var emission = sparks.emission;
            emission.enabled = false;
            var colors = sparks.colorOverLifetime;
            colors.enabled = true;
            colors.color = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0, 1) }
            };
            var sparkRenderer = burst.GetComponent<ParticleSystemRenderer>();
            sparkMaterial = new Material(Shader.Find("Sprites/Default"));
            sparkRenderer.sharedMaterial = sparkMaterial;
            sparkRenderer.sortingLayerName = "Foreground";
            sparkRenderer.sortingOrder = 30;
            sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparkRenderer.lengthScale = 1.6f;
            burst.SetActive(true);
        }

        private void EmitInwardParticles()
        {
            sparks.Play();
            for (int i = 0; i < 28; i++)
            {
                Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(0.35f, 0.85f);
                float lifetime = Random.Range(0.18f, CollapseDuration);
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = offset,
                    velocity = -offset / lifetime,
                    startLifetime = lifetime,
                    startSize = Random.Range(0.018f, 0.05f),
                    startColor = Color.Lerp(accent, Color.white, Random.Range(0f, 0.65f))
                }, 1);
            }
        }
    }
}
