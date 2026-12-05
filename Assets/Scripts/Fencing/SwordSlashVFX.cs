// Assets/Scripts/Fencing/SwordSlashVFX.cs
using System.Collections;
using UnityEngine;

namespace Fencing
{
    /// <summary>
    /// Pixel-art визуальный эффект взмаха меча (дуга рассечения воздухом/энергией).
    /// Перекрывает дистанцию между клинком персонажа и дальним краем хитбокса,
    /// визуализируя дальность удара в стиле pixel art.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SwordSlashVFX : MonoBehaviour
    {
        [Header("--- Спрайты взмаха ---")]
        [Tooltip("Кадры pixel-art дуги взмаха (по умолчанию slash_00..slash_04)")]
        [SerializeField] private Sprite[] slashFrames;

        [Header("--- Тайминги анимации ---")]
        [Tooltip("Длительность каждого кадра анимации в секундах")]
        [Range(0.01f, 0.15f)]
        [SerializeField] private float frameDuration = 0.038f;

        [Header("--- Визуальные параметры ---")]
        [Tooltip("Цветовой оттенок эффекта взмаха")]
        [SerializeField] private Color slashColor = Color.white;

        [Tooltip("Перекрашивать последние кадры эффекта взмаха в отдельный цвет")]
        [SerializeField] private bool overrideTailFramesColor = false;

        [Tooltip("Количество последних кадров для перекраски (например, 2 = последние 2 кадра)")]
        [Min(1)]
        [SerializeField] private int tailFramesCount = 2;

        [Tooltip("Цвет последних кадров взмаха")]
        [SerializeField] private Color tailFramesColor = new Color(1f, 0.12f, 0.12f, 1f);

        [Tooltip("Базовый масштаб спрайта эффекта (1.0 для точного совпадения со спрайтом 1.50x0.38м)")]
        [SerializeField] private Vector3 baseScale = Vector3.one;

        [Tooltip("Угол наклона для атак вверх/вниз в градусах (0 = строго горизонтально под хитбокс)")]
        [SerializeField] private float tiltAngle = 0f;

        [Tooltip("Сортировочный слой для отображения поверх персонажей")]
        [SerializeField] private int sortingOrder = 25;

        private SpriteRenderer _sr;
        private Coroutine _activeRoutine;

        public SpriteRenderer SpriteRenderer => _sr;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_sr == null)
            {
                _sr = GetComponent<SpriteRenderer>();
                if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            }

            _sr.sortingOrder = sortingOrder;

            if (slashFrames == null || slashFrames.Length == 0)
            {
                LoadDefaultFrames();
            }

            if (_activeRoutine == null && Application.isPlaying)
            {
                _sr.enabled = false;
            }
        }

        private void LoadDefaultFrames()
        {
#if UNITY_EDITOR
            slashFrames = new Sprite[5];
            for (int i = 0; i < 5; i++)
            {
                string p = $"Assets/Sprites/VFX/Slash_Pixel/slash_{i:D2}.png";
                slashFrames[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(p);
            }
#endif
        }

        /// <summary>
        /// Воспроизводит pixel-art дугу взмаха в указанной позиции и направлении.
        /// </summary>
        public void PlaySlash(Vector3 position, AttackDirection direction, float angle = 0f, bool flipX = false)
        {
            EnsureInitialized();

            transform.position = position;

            float zRotation = 0f;

            if (tiltAngle > 0.1f)
            {
                switch (direction)
                {
                    case AttackDirection.UpRight:   zRotation = tiltAngle; break;
                    case AttackDirection.DownRight: zRotation = -tiltAngle; break;
                    case AttackDirection.UpLeft:    zRotation = -tiltAngle; break;
                    case AttackDirection.DownLeft:  zRotation = tiltAngle; break;
                    case AttackDirection.Up:        zRotation = tiltAngle * 2f; break;
                    case AttackDirection.Down:      zRotation = -tiltAngle * 2f; break;
                    default: zRotation = 0f; break;
                }
            }

            _sr.flipX = flipX;
            _sr.flipY = false;
            transform.rotation = Quaternion.Euler(0f, 0f, flipX ? -zRotation : zRotation);

            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
            }

            _activeRoutine = StartCoroutine(AnimateSlashRoutine());
        }

        private IEnumerator AnimateSlashRoutine()
        {
            if (slashFrames == null || slashFrames.Length == 0)
            {
                yield break;
            }

            _sr.enabled = true;
            int tailStartIndex = Mathf.Max(0, slashFrames.Length - Mathf.Max(1, tailFramesCount));

            for (int i = 0; i < slashFrames.Length; i++)
            {
                if (slashFrames[i] != null)
                {
                    _sr.sprite = slashFrames[i];
                }

                transform.localScale = baseScale;

                Color frameColor = (overrideTailFramesColor && i >= tailStartIndex) ? tailFramesColor : slashColor;
                if (i == slashFrames.Length - 1)
                {
                    frameColor.a *= (overrideTailFramesColor ? 0.7f : 0.5f);
                }
                _sr.color = frameColor;

                yield return new WaitForSeconds(frameDuration);
            }

            _sr.enabled = false;
            _activeRoutine = null;
        }

        public void StopSlash()
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }
            if (_sr != null) _sr.enabled = false;
        }

        private void OnDisable()
        {
            StopSlash();
        }
    }
}
