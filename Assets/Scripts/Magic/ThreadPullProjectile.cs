// Assets/Scripts/Magic/ThreadPullProjectile.cs
using System;
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Common;
using Combat.Player;

namespace Magic
{
    /// <summary>
    /// Пронзающий снаряд-нить: летит по прямой, проходит сквозь всех врагов и манекенов в ряду,
    /// привязывая каждого из них светящейся нитью к игроку, и останавливается на стене или на пределе дистанции.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThreadPullProjectile : MonoBehaviour
    {
        private ThreadPullSpell _ownerSpell;
        private Transform _ownerTransform;
        private Collider2D _ownerCol;
        private Vector2 _direction = Vector2.right;
        private float _speed = 26f;
        private float _tagDamage = 6f;
        private float _maxDistance = 18f;
        private LayerMask _solidMask = ~0;

        private Vector2 _prevPos;
        private float _traveledDistance;
        private bool _isDisposing;
        private int _pierceCount;

        private readonly HashSet<GameObject> _hitEntities = new HashSet<GameObject>();

        private SpriteRenderer _needleSr;
        private LineRenderer _flightThread;
        private MaterialPropertyBlock _threadMpb;

        private static Sprite _needleSprite;

        public void Initialize(
            ThreadPullSpell ownerSpell,
            Transform ownerTransform,
            Vector2 direction,
            float speed,
            float tagDamage,
            float maxDistance,
            LayerMask solidMask)
        {
            _ownerSpell = ownerSpell;
            _ownerTransform = ownerTransform;
            _ownerCol = ownerTransform != null ? ownerTransform.GetComponent<Collider2D>() : null;
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            _speed = Mathf.Max(4f, speed);
            _tagDamage = Mathf.Max(0f, tagDamage);
            _maxDistance = Mathf.Max(2f, maxDistance);
            _solidMask = solidMask;

            _prevPos = new Vector2(transform.position.x, transform.position.y);
            _traveledDistance = 0f;
            _pierceCount = 0;

            EnsureAssets();
            BuildVisuals();

            float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
            UpdateFlightThread();
        }

        private void FixedUpdate()
        {
            if (_isDisposing) return;

            float step = _speed * Time.fixedDeltaTime;
            Vector2 nextPos = _prevPos + _direction * step;
            Vector2 delta = nextPos - _prevPos;
            float dist = delta.magnitude;

            if (dist > 0.0001f)
            {
                RaycastHit2D[] hits = Physics2D.RaycastAll(_prevPos, delta / dist, dist);
                if (hits != null && hits.Length > 0)
                {
                    Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    for (int i = 0; i < hits.Length; i++)
                    {
                        if (ProcessHit(hits[i]))
                        {
                            return;
                        }
                    }
                }
            }

            transform.position = new Vector3(nextPos.x, nextPos.y, 0f);
            _prevPos = nextPos;
            _traveledDistance += step;

            if (_traveledDistance >= _maxDistance)
            {
                DissolveNeedle(nextPos);
            }
        }

        private void Update()
        {
            if (_isDisposing) return;
            UpdateFlightThread();
        }

        private bool ProcessHit(RaycastHit2D hit)
        {
            Collider2D c = hit.collider;
            if (c == null) return false;
            if (_ownerTransform != null && (c.transform == _ownerTransform || c.transform.IsChildOf(_ownerTransform))) return false;
            if (c.GetComponentInParent<PlayerHealth2D>() != null) return false;

            var hurtbox = c.GetComponent<CombatHurtbox2D>();
            IHurtboxTarget2D target = c.GetComponent<IHurtboxTarget2D>() ?? c.GetComponentInParent<IHurtboxTarget2D>();

            if (c.isTrigger && hurtbox == null && target == null)
            {
                return false;
            }

            if (target != null)
            {
                ICombatEntity2D entity = c.GetComponentInParent<ICombatEntity2D>();
                if (entity == null || entity.IsDead || entity.gameObject == null) return false;
                if (_hitEntities.Contains(entity.gameObject)) return false;

                _hitEntities.Add(entity.gameObject);
                _pierceCount++;

                var tagAttack = new AttackConfig(
                    "Нить захвата",
                    CombatZone.Mid,
                    Vector2.zero,
                    new Vector2(0.5f, 0.4f),
                    0.01f, 0.04f, 0.04f,
                    _tagDamage,
                    new Vector2(0.4f, 0.2f),
                    new Color(0.98f, 0.91f, 0.72f, 1f),
                    false, false, 0f
                )
                {
                    attacker = _ownerTransform != null ? _ownerTransform.gameObject : null
                };

                target.TakeHit(tagAttack, CombatZone.Mid, hit.point, _direction);

                if (_ownerSpell != null)
                {
                    Collider2D entityCol = entity.gameObject.GetComponent<Collider2D>() ?? c;
                    _ownerSpell.AttachThreadToEntity(entity, entityCol, hit.point);
                }

                float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
                MagicFeedbackVfx.PlayThreadPierce(_pierceCount);
                MagicFeedbackVfx.SpawnDynamicLightFlash(hit.point, new Color(1.00f, 0.92f, 0.72f, 1f), 2.8f, 1.0f, 0.16f);
                MagicFeedbackVfx.SpawnBurstParticles(hit.point, new Color(0.98f, 0.91f, 0.72f, 0.90f), 4, 1.2f, 3.4f, 0.22f, 0.09f, 133);
                MagicFeedbackVfx.SpawnSlashStreak(hit.point, angle, new Color(1.00f, 0.96f, 0.82f, 0.90f), 1.45f, 0.10f, 0.12f, 134);

                // Пронзаем врага насквозь — летим дальше через весь ряд!
                return false;
            }

            if (!c.isTrigger && ((1 << c.gameObject.layer) & _solidMask.value) != 0)
            {
                if (c.GetComponent<LevelGeneration.EnemyBlockerBarrier2D>() != null) return false;
                DissolveNeedle(hit.point);
                return true;
            }

            return false;
        }

        private void DissolveNeedle(Vector2 pos)
        {
            if (_isDisposing) return;
            _isDisposing = true;

            MagicFeedbackVfx.SpawnBurstParticles(pos, new Color(0.98f, 0.91f, 0.72f, 0.88f), 4, 0.9f, 2.6f, 0.20f, 0.08f, 126);
            Destroy(gameObject);
        }

        private void UpdateFlightThread()
        {
            if (_flightThread == null) return;
            Vector3 start = _ownerCol != null
                ? _ownerCol.bounds.center
                : (_ownerTransform != null ? _ownerTransform.position + Vector3.up * 0.4f : transform.position);
            Vector3 end = transform.position;
            start.z = 0f;
            end.z = 0f;
            _flightThread.SetPosition(0, start);
            _flightThread.SetPosition(1, end);

            if (_threadMpb == null) _threadMpb = new MaterialPropertyBlock();
            _flightThread.GetPropertyBlock(_threadMpb);
            _threadMpb.SetColor("_CoreColor", new Color(1.00f, 0.98f, 0.92f, 1f));
            _threadMpb.SetColor("_EdgeColor", new Color(0.92f, 0.82f, 0.62f, 1f));
            _threadMpb.SetFloat("_Tension", 0.78f);
            _threadMpb.SetFloat("_PulsePos", -1f);
            _threadMpb.SetFloat("_UnscaledTime", Time.time);
            _flightThread.SetPropertyBlock(_threadMpb);
        }

        private void BuildVisuals()
        {
            _needleSr = gameObject.AddComponent<SpriteRenderer>();
            _needleSr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            _needleSr.sprite = _needleSprite;
            _needleSr.color = new Color(1.00f, 0.96f, 0.86f, 1f);
            _needleSr.sortingOrder = 116;

            var needleMpb = new MaterialPropertyBlock();
            needleMpb.SetFloat("_Emission", 1.35f);
            needleMpb.SetFloat("_CoreWhiteness", 0.10f);
            _needleSr.SetPropertyBlock(needleMpb);

            MagicFeedbackVfx.AttachPointLight2D(gameObject, new Color(1.00f, 0.92f, 0.72f, 1f), 2.4f, 0.75f, out _, out _);

            var lineObj = new GameObject("FlightThreadLine");
            lineObj.transform.SetParent(transform, false);
            _flightThread = lineObj.AddComponent<LineRenderer>();
            _flightThread.useWorldSpace = true;
            _flightThread.positionCount = 2;
            _flightThread.startWidth = 0.035f;
            _flightThread.endWidth = 0.055f;
            _flightThread.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            _flightThread.startColor = new Color(0.95f, 0.91f, 0.82f, 0.85f);
            _flightThread.endColor = new Color(1.00f, 0.95f, 0.78f, 0.96f);
            _flightThread.sortingOrder = 114;
            _flightThread.numCapVertices = 3;
            _flightThread.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _flightThread.receiveShadows = false;
            _threadMpb = new MaterialPropertyBlock();
        }

        private static void EnsureAssets()
        {
            if (_needleSprite == null) _needleSprite = CreateNeedleSprite();
        }

        private static Sprite CreateNeedleSprite()
        {
            const int w = 64;
            const int h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float cy = (h - 1) * 0.5f;

            Color ivoryHighlight = new Color(1.00f, 0.97f, 0.90f, 1f); // #FFF8E6
            Color ivoryBody = new Color(0.87f, 0.82f, 0.72f, 1f);      // #DDD0B8
            Color ivoryShadow = new Color(0.61f, 0.54f, 0.43f, 1f);    // #9C8A6D
            Color goldLight = new Color(0.87f, 0.73f, 0.45f, 1f);      // #DFBA72
            Color goldDark = new Color(0.62f, 0.46f, 0.23f, 1f);       // #9E763B

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dy = Mathf.Abs(y - cy);
                    Color col = Color.clear;

                    if (x >= 18 && x <= 60)
                    {
                        float halfW = x < 28
                            ? Mathf.Lerp(1.2f, 4.2f, (x - 18f) / 10f)
                            : Mathf.Lerp(4.2f, 0.2f, (x - 28f) / 32f);
                        if (dy <= halfW)
                        {
                            if (y > cy + 0.6f)
                            {
                                col = ivoryHighlight;
                            }
                            else if (y < cy - halfW * 0.45f)
                            {
                                col = ivoryShadow;
                            }
                            else
                            {
                                col = ivoryBody;
                            }
                        }
                    }
                    else if (x >= 4 && x < 18)
                    {
                        float ringDist = Vector2.Distance(new Vector2(x, y), new Vector2(10f, cy));
                        if (ringDist >= 2.1f && ringDist <= 4.6f)
                        {
                            col = (y >= cy) ? goldLight : goldDark;
                        }
                    }

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 48f);
        }
    }
}
