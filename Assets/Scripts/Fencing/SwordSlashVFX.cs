// Assets/Scripts/Fencing/SwordSlashVFX.cs
using System.Collections;
using UnityEngine;
using Combat.VFX;

namespace Fencing
{
    /// <summary>
    /// Pixel-art визуальный эффект взмаха меча (Удар 1..3 из Assets/VFX/Удары).
    /// Поддерживает 3 вида дуг по зонам атаки (Mid, High, Low) или поочерёдный цикл,
    /// накладывается поверх персонажей ярким unlit-материалом.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class SwordSlashVFX : MonoBehaviour
    {
        [Header("--- Спрайты взмаха ---")]
        [Tooltip("Кадры по умолчанию / резервные (Удар 1)")]
        [SerializeField] private Sprite[] slashFrames;

        [Tooltip("Средний удар (Удар 1 — Right/Left/Center)")]
        [SerializeField] private Sprite[] midSlashFrames;

        [Tooltip("Верхний удар (Удар 2 — UpRight/UpLeft/Up)")]
        [SerializeField] private Sprite[] highSlashFrames;

        [Tooltip("Нижний удар (Удар 3 — DownRight/DownLeft/Down)")]
        [SerializeField] private Sprite[] lowSlashFrames;

        [Header("--- Тайминги анимации ---")]
        [Tooltip("Длительность каждого кадра анимации в секундах")]
        [Range(0.01f, 0.15f)]
        [SerializeField] private float frameDuration = 0.036f;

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

        [Tooltip("Базовый масштаб спрайта эффекта (при PPU=50 размер 75x19 равен 1.50x0.38 м — точно под хитбокс)")]
        [SerializeField] private Vector3 baseScale = Vector3.one;

        [Tooltip("Если включено — поочерёдно меняет Удар 1 -> Удар 2 -> Удар 3 независимо от сектора")]
        [SerializeField] private bool cycleSlashVariants = false;

        [SerializeField] private Vector2 highSlashOffset = Vector2.zero;
        [SerializeField] private Vector2 lowSlashOffset = Vector2.zero;

        [Tooltip("Угол наклона для атак вверх/вниз в градусах (0 = строго горизонтально под хитбокс)")]
        [SerializeField] private float tiltAngle = 0f;

        [Tooltip("Сортировочный слой для отображения поверх персонажей")]
        [SerializeField] private int sortingOrder = 25;

        private static Material _unlitSpriteMat;

        private SpriteRenderer _sr;
        private Coroutine _activeRoutine;
        private int _cycleIndex;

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

            if (_unlitSpriteMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (s == null) s = Shader.Find("Sprites/Default");
                if (s != null) _unlitSpriteMat = new Material(s);
            }
            if (_unlitSpriteMat != null)
            {
                _sr.sharedMaterial = _unlitSpriteMat;
            }

            _sr.sortingOrder = sortingOrder;

            LoadDefaultFramesIfMissing();

            if (_activeRoutine == null && Application.isPlaying)
            {
                _sr.enabled = false;
            }
        }

        private void LoadDefaultFramesIfMissing()
        {
            AttackVfxCatalog catalog = AttackVfxCatalog.Load();
            if (catalog != null)
            {
                if (!HasValidSprites(midSlashFrames) && HasValidSprites(catalog.slash1Frames))
                    midSlashFrames = catalog.slash1Frames;
                if (!HasValidSprites(highSlashFrames) && HasValidSprites(catalog.slash2Frames))
                    highSlashFrames = catalog.slash2Frames;
                if (!HasValidSprites(lowSlashFrames) && HasValidSprites(catalog.slash3Frames))
                    lowSlashFrames = catalog.slash3Frames;
            }

#if UNITY_EDITOR
            if (!HasValidSprites(midSlashFrames))
                midSlashFrames = LoadEditorSequence("Удар середина", 5);
            if (!HasValidSprites(highSlashFrames))
                highSlashFrames = LoadEditorSequence("Удар верх", 5);
            if (!HasValidSprites(lowSlashFrames))
                lowSlashFrames = LoadEditorSequence("Удар низ", 5);
#endif

            if (!HasValidSprites(slashFrames) && HasValidSprites(midSlashFrames))
            {
                slashFrames = midSlashFrames;
            }
        }

        private static bool HasValidSprites(Sprite[] frames)
        {
            return frames != null && frames.Length > 0 && frames[0] != null;
        }

#if UNITY_EDITOR
        private static Sprite[] LoadEditorSequence(string folder, int count)
        {
            var result = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                string p = $"Assets/VFX/Удары 2/{folder}/{i + 1}.png";
                result[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(p);
            }
            return result;
        }
#endif

        /// <summary>
        /// Воспроизводит pixel-art дугу взмаха в указанной позиции и направлении.
        /// </summary>
        public void PlaySlash(Vector3 position, AttackDirection direction, float angle = 0f, bool flipX = false)
        {
            EnsureInitialized();

            bool isHigh = false;
            bool isLow = false;
            Sprite[] selectedFrames = SelectFramesForAttack(direction, out isHigh, out isLow);

            Vector3 finalPos = position;
            if (isHigh) finalPos += (Vector3)highSlashOffset;
            else if (isLow) finalPos += (Vector3)lowSlashOffset;
            transform.position = finalPos;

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

            bool effectiveFlipX = flipX;
            _sr.flipX = effectiveFlipX;
            _sr.flipY = false;
            transform.rotation = Quaternion.Euler(0f, 0f, effectiveFlipX ? -zRotation : zRotation);

            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
            }

            _activeRoutine = StartCoroutine(AnimateSlashRoutine(selectedFrames));
        }

        private Sprite[] SelectFramesForAttack(AttackDirection direction, out bool isHigh, out bool isLow)
        {
            isHigh = false;
            isLow = false;

            if (cycleSlashVariants)
            {
                int variant = _cycleIndex % 3;
                _cycleIndex++;
                if (variant == 1 && HasValidSprites(highSlashFrames)) { isHigh = true; return highSlashFrames; }
                if (variant == 2 && HasValidSprites(lowSlashFrames)) { isLow = true; return lowSlashFrames; }
                if (HasValidSprites(midSlashFrames)) return midSlashFrames;
            }

            switch (direction)
            {
                case AttackDirection.Up:
                case AttackDirection.UpRight:
                case AttackDirection.UpLeft:
                    isHigh = true;
                    if (HasValidSprites(highSlashFrames)) return highSlashFrames;
                    break;

                case AttackDirection.Down:
                case AttackDirection.DownRight:
                case AttackDirection.DownLeft:
                    isLow = true;
                    if (HasValidSprites(lowSlashFrames)) return lowSlashFrames;
                    break;

                default:
                    if (HasValidSprites(midSlashFrames)) return midSlashFrames;
                    break;
            }

            return HasValidSprites(midSlashFrames) ? midSlashFrames : slashFrames;
        }

        private IEnumerator AnimateSlashRoutine(Sprite[] frames)
        {
            if (frames == null || frames.Length == 0)
            {
                yield break;
            }

            _sr.enabled = true;
            int tailStartIndex = Mathf.Max(0, frames.Length - Mathf.Max(1, tailFramesCount));

            for (int i = 0; i < frames.Length; i++)
            {
                if (frames[i] != null)
                {
                    _sr.sprite = frames[i];
                }

                transform.localScale = baseScale;

                Color frameColor = (overrideTailFramesColor && i >= tailStartIndex) ? tailFramesColor : slashColor;
                if (i == frames.Length - 1)
                {
                    frameColor.a *= (overrideTailFramesColor ? 0.70f : 0.65f);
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
