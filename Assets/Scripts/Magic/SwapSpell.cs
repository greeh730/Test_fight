// Assets/Scripts/Magic/SwapSpell.cs
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using Combat;
using Combat.Audio;
using Combat.Common;
using Combat.Player;

namespace Magic
{
    /// <summary>
    /// Заклинание категории Мобильность: "Обмен местами" (комбинация R R Q).
    /// Меняет игрока местами с самым дальним живым противником.
    /// </summary>
    [DisallowMultipleComponent]
    public class SwapSpell : BaseMagicSpell
    {
        [Header("--- Настройки заклинания Обмен ---")]
        [Tooltip("Максимальная дальность поиска цели (<= 0 без ограничения)")]
        [SerializeField] private float maxSwapRange = 60f;

        [Tooltip("Разрешить обмен с манекенами, если на сцене нет живых врагов")]
        [SerializeField] private bool allowDummyFallback = true;

        [Tooltip("Длительность дезориентации цели после обмена (отменяет активный удар врага)")]
        [SerializeField] private float enemyDisorientDuration = 0.45f;

        [Tooltip("Кратковременная неуязвимость игрока сразу после телепортации")]
        [SerializeField] private float swapInvulnerabilityDuration = 0.25f;

        [Tooltip("Цвет золотого эффекта обмена")]
        [SerializeField] private Color swapEffectColor = new Color(1.0f, 0.82f, 0.2f, 1f);

        private static Sprite cachedSwapIcon;
        private Coroutine _invulnRoutine;

        private void Reset()
        {
            ApplySwapDefaults();
        }

        protected virtual void Awake()
        {
            ApplySwapDefaults();
        }

        private void ApplySwapDefaults()
        {
            spellName = "Обмен местами";
            category = MagicCategory.Mobility;
            comboSequence = new MagicRuneKey[] { MagicRuneKey.R, MagicRuneKey.R, MagicRuneKey.Q };
            borderColor = MagicCategoryUtility.GetCardBorderColor(MagicCategory.Mobility);
            arrowColor = MagicCategoryUtility.GetCardAccentColor(MagicCategory.Mobility);
            fillColor = MagicCategoryUtility.GetCardFillColor(MagicCategory.Mobility);
            EnsureSwapIcon();
        }

        private void EnsureSwapIcon()
        {
            if (spellIcon != null) return;

            if (cachedSwapIcon == null)
            {
                cachedSwapIcon = CreateSwapArrowsSprite();
            }
            spellIcon = cachedSwapIcon;
        }

        public ICombatEntity2D FindFarthestTarget()
        {
            ICombatEntity2D farthestEnemy = null;
            float maxEnemyDist = -1f;
            Vector3 playerPos = transform.position;

            var enemies = FindObjectsByType<EnemyAIController2D>();
            for (int i = 0; i < enemies.Length; i++)
            {
                var enemy = enemies[i];
                if (enemy == null || !enemy.gameObject.activeInHierarchy || enemy.IsDead) continue;

                float dist = Vector2.Distance(playerPos, enemy.transform.position);
                if (maxSwapRange > 0f && dist > maxSwapRange) continue;

                if (dist > maxEnemyDist)
                {
                    maxEnemyDist = dist;
                    farthestEnemy = enemy;
                }
            }

            if (farthestEnemy != null)
            {
                return farthestEnemy;
            }

            if (allowDummyFallback)
            {
                ICombatEntity2D farthestDummy = null;
                float maxDummyDist = -1f;

                var dummies = FindObjectsByType<CombatDummy2D>();
                for (int i = 0; i < dummies.Length; i++)
                {
                    var dummy = dummies[i];
                    if (dummy == null || !dummy.gameObject.activeInHierarchy || dummy.IsDead) continue;

                    float dist = Vector2.Distance(playerPos, dummy.transform.position);
                    if (maxSwapRange > 0f && dist > maxSwapRange) continue;

                    if (dist > maxDummyDist)
                    {
                        maxDummyDist = dist;
                        farthestDummy = dummy;
                    }
                }

                return farthestDummy;
            }

            return null;
        }

        public override bool CanCastNow(out string failReason)
        {
            if (FindFarthestTarget() == null)
            {
                failReason = "Нет целей для обмена!";
                return false;
            }

            failReason = null;
            return true;
        }

        protected override void OnCastSuccess()
        {
            CastSwapWithFarthestEnemy();
        }

        protected override void OnCastFailure(string reason)
        {
            Vector3 center = GetBodyCenter(gameObject);
            SpawnSwapRing(center, new Color(1f, 0.25f, 0.25f, 1f), 0.7f);
            CombatFloatingText.Spawn(center + Vector3.up * 1.1f, "Сбой обмена!", new Color(1f, 0.35f, 0.35f, 1f), 0.9f);
        }

        [ContextMenu("Тестовый обмен с самым дальним врагом (Cast Swap)")]
        public void CastSwapWithFarthestEnemy()
        {
            ICombatEntity2D target = FindFarthestTarget();
            if (target == null)
            {
                CombatFloatingText.Spawn(transform.position + Vector3.up * 1.4f, "Нет целей для обмена!", swapEffectColor, 0.9f);
                return;
            }

            Vector3 oldPlayerPos = transform.position;
            Vector3 oldEnemyPos = target.transform.position;

            Collider2D playerCol = GetComponent<Collider2D>();
            Collider2D enemyCol = target.gameObject.GetComponent<Collider2D>();

            float playerFootOffset = (playerCol != null) ? (oldPlayerPos.y - playerCol.bounds.min.y) : 0f;
            float enemyFootOffset = (enemyCol != null) ? (oldEnemyPos.y - enemyCol.bounds.min.y) : 0f;

            float playerGroundY = (playerCol != null) ? playerCol.bounds.min.y : oldPlayerPos.y;
            float enemyGroundY = (enemyCol != null) ? enemyCol.bounds.min.y : oldEnemyPos.y;

            Vector3 newPlayerPos = new Vector3(oldEnemyPos.x, enemyGroundY + playerFootOffset + 0.05f, oldPlayerPos.z);
            Vector3 newEnemyPos = new Vector3(oldPlayerPos.x, playerGroundY + enemyFootOffset + 0.05f, oldEnemyPos.z);

            Rigidbody2D playerRb = GetComponent<Rigidbody2D>();
            if (playerRb != null)
            {
                playerRb.linearVelocity = Vector2.zero;
                playerRb.position = new Vector2(newPlayerPos.x, newPlayerPos.y);
            }
            transform.position = newPlayerPos;

            Rigidbody2D enemyRb = target.Rigidbody;
            if (enemyRb != null)
            {
                enemyRb.linearVelocity = Vector2.zero;
                enemyRb.position = new Vector2(newEnemyPos.x, newEnemyPos.y);
            }
            target.transform.position = newEnemyPos;

            var navAgent = target.gameObject.GetComponent<NavMeshAgent>();
            if (navAgent != null && navAgent.enabled && navAgent.isOnNavMesh)
            {
                navAgent.Warp(newEnemyPos);
            }

            Physics2D.SyncTransforms();

            target.Disorient(enemyDisorientDuration);

            var pc = GetComponent<PlayerController2D>();
            if (pc != null)
            {
                float dirToSwapped = newEnemyPos.x - newPlayerPos.x;
                if (Mathf.Abs(dirToSwapped) > 0.01f)
                {
                    pc.SetFacing(Mathf.Sign(dirToSwapped));
                }
            }

            if (swapInvulnerabilityDuration > 0f)
            {
                if (_invulnRoutine != null) StopCoroutine(_invulnRoutine);
                _invulnRoutine = StartCoroutine(GrantBriefInvulnerability(swapInvulnerabilityDuration));
            }

            if (SoundManager.Instance != null)
            {
                SoundManager.Instance.PlaySmoke(0.65f);
            }

            Vector3 vfxStart = GetBodyCenter(gameObject);
            Vector3 vfxEnd = GetBodyCenter(target.gameObject);
            Vector3 portalPosA = oldPlayerPos + Vector3.up * 0.5f;
            Vector3 portalPosB = oldEnemyPos + Vector3.up * 0.5f;
            MagicMirrorShatterEffect.SpawnShatter(portalPosA, new Color(1f, 0.84f, 0.38f, 1f), new Color(0.76f, 0.42f, 1f, 1f), 1.35f, 0.48f, 130);
            MagicMirrorShatterEffect.SpawnShatter(portalPosB, new Color(0.76f, 0.42f, 1f, 1f), new Color(1f, 0.84f, 0.38f, 1f), 1.35f, 0.48f, 130);
            MagicFeedbackVfx.SpawnDynamicLightFlash(portalPosA, new Color(1f, 0.72f, 0.32f, 1f), 4.8f, 1.8f, 0.26f);
            MagicFeedbackVfx.SpawnDynamicLightFlash(portalPosB, new Color(0.85f, 0.38f, 1f, 1f), 4.8f, 1.8f, 0.26f);
            MagicFeedbackVfx.SpawnBurstParticles(portalPosA, swapEffectColor, 14, 2.0f, 5.5f, 0.36f, 0.13f, 131);
            MagicFeedbackVfx.SpawnBurstParticles(portalPosB, swapEffectColor, 14, 2.0f, 5.5f, 0.36f, 0.13f, 131);
            SpawnSwapRing(portalPosA, swapEffectColor, 1.0f);
            SpawnSwapRing(portalPosB, swapEffectColor, 1.0f);
            SpawnSwapArc(vfxStart, vfxEnd, swapEffectColor);

            CombatFloatingText.Spawn(newPlayerPos + Vector3.up * 1.4f, "ОБМЕН!", swapEffectColor, 1.0f);
            Debug.Log($"<color=#FFD028>[Обмен местами]</color> Игрок обменялся позициями с <b>{target.gameObject.name}</b> (дистанция: {Vector2.Distance(oldPlayerPos, oldEnemyPos):F1}м).");
        }

        private IEnumerator GrantBriefInvulnerability(float duration)
        {
            var health = GetComponent<PlayerHealth2D>();
            if (health == null) yield break;

            bool prevInvuln = health.IsInvulnerable;
            health.SetInvulnerable(true);
            yield return new WaitForSeconds(duration);

            if (health != null)
            {
                health.SetInvulnerable(prevInvuln);
            }
            _invulnRoutine = null;
        }

        private static Vector3 GetBodyCenter(GameObject go)
        {
            if (go == null) return Vector3.zero;
            var col = go.GetComponent<Collider2D>();
            return col != null ? col.bounds.center : go.transform.position;
        }

        private static void SpawnSwapRing(Vector3 position, Color color, float maxScale)
        {
            var go = new GameObject("SwapTeleportRing");
            go.transform.position = position;
            var vfx = go.AddComponent<SwapTeleportVfx>();
            vfx.InitRing(color, maxScale, 0.32f);
        }

        private static void SpawnSwapArc(Vector3 start, Vector3 end, Color color)
        {
            var go = new GameObject("SwapTeleportArc");
            var vfx = go.AddComponent<SwapTeleportVfx>();
            vfx.InitArc(start, end, color, 0.35f);
        }

        private static Sprite CreateSwapArrowsSprite()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            System.Action<Vector2, Vector2, float> drawSeg = (p0, p1, thickness) =>
            {
                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(p0.x, p1.x) - thickness - 2), 0, size - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(p0.x, p1.x) + thickness + 2), 0, size - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(p0.y, p1.y) - thickness - 2), 0, size - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(p0.y, p1.y) + thickness + 2), 0, size - 1);

                Vector2 d = p1 - p0;
                float lenSq = d.sqrMagnitude;
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - p0, d) / lenSq) : 0f;
                        float dist = Vector2.Distance(p, p0 + t * d);
                        if (dist <= thickness)
                        {
                            float a = Mathf.Clamp01((thickness - dist) / Mathf.Max(0.6f, thickness * 0.45f));
                            Color cur = tex.GetPixel(x, y);
                            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Max(cur.a, a)));
                        }
                    }
                }
            };

            drawSeg(new Vector2(12f, 42f), new Vector2(52f, 42f), 3.4f);
            drawSeg(new Vector2(52f, 42f), new Vector2(40f, 52f), 3.4f);
            drawSeg(new Vector2(52f, 42f), new Vector2(40f, 32f), 3.4f);

            drawSeg(new Vector2(52f, 22f), new Vector2(12f, 22f), 3.4f);
            drawSeg(new Vector2(12f, 22f), new Vector2(24f, 32f), 3.4f);
            drawSeg(new Vector2(12f, 22f), new Vector2(24f, 12f), 3.4f);

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            category = MagicCategory.Mobility;
            if (comboSequence == null || comboSequence.Length == 0)
            {
                comboSequence = new MagicRuneKey[] { MagicRuneKey.R, MagicRuneKey.R, MagicRuneKey.Q };
            }
            EnsureSwapIcon();
        }
    }

    internal class SwapTeleportVfx : MonoBehaviour
    {
        private bool _isArc;
        private float _duration = 0.32f;
        private float _elapsed;
        private float _maxScale = 1f;
        private Color _color;
        private SpriteRenderer _sr;
        private LineRenderer _lr;
        private MaterialPropertyBlock _arcMpb;

        private static Sprite _ringSprite;

        public void InitRing(Color color, float maxScale, float duration)
        {
            _isArc = false;
            _color = color;
            _maxScale = maxScale;
            _duration = Mathf.Max(0.05f, duration);

            _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sprite = GetRingSprite();
            _sr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            _sr.color = color;
            _sr.sortingOrder = 55;
            transform.localScale = Vector3.one * 0.25f;
        }

        public void InitArc(Vector3 start, Vector3 end, Color color, float duration)
        {
            _isArc = true;
            _color = color;
            _duration = Mathf.Max(0.05f, duration);

            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.useWorldSpace = true;
            _lr.sortingOrder = 54;
            _lr.startWidth = 0.22f;
            _lr.endWidth = 0.22f;
            _lr.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            _lr.startColor = color;
            _lr.endColor = new Color(0.75f, 0.25f, 1f, color.a);
            _arcMpb = new MaterialPropertyBlock();
            _arcMpb.SetColor("_CoreColor", Color.white);
            _arcMpb.SetColor("_EdgeColor", color);
            _arcMpb.SetFloat("_Tension", 0.90f);
            _arcMpb.SetFloat("_PulsePos", 0.5f);
            _arcMpb.SetFloat("_UnscaledTime", Time.time);
            _lr.SetPropertyBlock(_arcMpb);

            const int segments = 16;
            _lr.positionCount = segments;
            float dist = Vector3.Distance(start, end);
            float arcHeight = Mathf.Clamp(dist * 0.18f, 0.4f, 2.2f);
            for (int i = 0; i < segments; i++)
            {
                float t = i / (float)(segments - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                p.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
                _lr.SetPosition(i, p);
            }
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);

            if (!_isArc && _sr != null)
            {
                float s = Mathf.Lerp(0.25f, _maxScale * 1.6f, t);
                transform.localScale = new Vector3(s, s, 1f);
                Color c = _color;
                c.a = Mathf.Lerp(0.95f, 0f, t);
                _sr.color = c;
            }
            else if (_isArc && _lr != null)
            {
                Color c = _color;
                c.a = Mathf.Lerp(0.9f, 0f, t);
                _lr.startColor = c;
                _lr.endColor = c;
                _lr.startWidth = Mathf.Lerp(0.24f, 0.02f, t);
                _lr.endWidth = _lr.startWidth;
                if (_arcMpb != null)
                {
                    _arcMpb.SetFloat("_PulsePos", t);
                    _arcMpb.SetFloat("_UnscaledTime", Time.time);
                    _lr.SetPropertyBlock(_arcMpb);
                }
            }

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }

        private static Sprite GetRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;

            const int res = 64;
            Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            Vector2 center = new Vector2(res * 0.5f, res * 0.5f);
            float outer = res * 0.46f;
            float inner = res * 0.31f;

            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    float a = 0f;
                    if (d <= outer && d >= inner)
                    {
                        float mid = (outer + inner) * 0.5f;
                        float halfW = (outer - inner) * 0.5f;
                        a = Mathf.Clamp01(1f - Mathf.Abs(d - mid) / halfW);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0f, 0f, res, res), new Vector2(0.5f, 0.5f), 64f);
            return _ringSprite;
        }
    }
}
