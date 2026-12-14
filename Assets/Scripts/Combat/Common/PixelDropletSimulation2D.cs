using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Common
{
    /// <summary>
    /// Общая физическая симуляция и пул пиксельных капель/субстанции (кровь игрока, чёрная субстанция врагов):
    /// вылет дугой от направления удара, отскок от стен, приземление на пол и сохранение на полу.
    /// </summary>
    public class PixelDropletSimulation2D
    {
        [Serializable]
        public struct Settings
        {
            public Material material;
            public Color baseColor;
            public Color brightColor;
            public string sortingLayerName;
            public int sortingOrder;

            public int minDroplets;
            public int maxDroplets;
            public float referenceDamage;
            public int dropletsAtReferenceDamage;

            public Vector2 airSizeRange;
            public Vector2 landedWidthRange;
            public Vector2 landedHeightRange;

            public float gravity;
            public Vector2 horizontalSpeedRange;
            public Vector2 verticalSpeedRange;
            public float verticalSpreadBias;

            public LayerMask solidLayers;
            public int maxActiveDroplets;
            public bool snapToPixelGrid;
            public float pixelGridPPU;
        }

        private class Droplet
        {
            public GameObject go;
            public Transform tr;
            public SpriteRenderer sr;
            public Vector2 pos;
            public Vector2 vel;
            public bool landed;
            public Vector3 landedScale;
        }

        private readonly List<Droplet> _droplets = new List<Droplet>(128);
        private readonly RaycastHit2D[] _hitBuffer = new RaycastHit2D[8];
        private ContactFilter2D _contactFilter;
        private Transform _poolRoot;
        private int _nextRecycleIndex;
        private readonly string _poolName;
        private readonly string _dropletName;

        private static Sprite s_PixelSprite;

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _droplets.Count; i++)
                {
                    if (_droplets[i].go != null && _droplets[i].go.activeSelf) count++;
                }
                return count;
            }
        }

        public PixelDropletSimulation2D(string poolName, string dropletName, LayerMask solidLayers)
        {
            _poolName = poolName;
            _dropletName = dropletName;
            EnsurePixelSprite();
            UpdateFilter(solidLayers);
        }

        public void UpdateFilter(LayerMask solidLayers)
        {
            _contactFilter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = solidLayers & ~(1 << 2)
            };
        }

        private static void EnsurePixelSprite()
        {
            if (s_PixelSprite != null) return;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color w = Color.white;
            tex.SetPixels(new[] { w, w, w, w });
            tex.Apply();
            s_PixelSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        }

        private void EnsurePoolRoot()
        {
            if (_poolRoot != null) return;
            var rootGo = new GameObject(_poolName);
            _poolRoot = rootGo.transform;
        }

        public void SpawnBurst(Vector2 spawnCenter, float damage, float dirX, in Settings s)
        {
            if (!Application.isPlaying) return;
            EnsurePixelSprite();
            EnsurePoolRoot();
            UpdateFilter(s.solidLayers);

            float ratio = Mathf.Max(0.25f, damage / Mathf.Max(1f, s.referenceDamage));
            int count = Mathf.Clamp(
                Mathf.RoundToInt(s.dropletsAtReferenceDamage * Mathf.Pow(ratio, 0.72f)),
                s.minDroplets,
                s.maxDroplets);

            float safeDirX = Mathf.Abs(dirX) > 0.05f ? Mathf.Sign(dirX) : -1f;
            float speedBoost = Mathf.Lerp(1.0f, 1.35f, Mathf.Clamp01((damage - 10f) / 40f));

            for (int i = 0; i < count; i++)
            {
                Vector2 offset = new Vector2(UnityEngine.Random.Range(-0.08f, 0.08f), UnityEngine.Random.Range(-0.18f, 0.22f));
                float hSpeed = UnityEngine.Random.Range(s.horizontalSpeedRange.x, s.horizontalSpeedRange.y) * speedBoost;
                float vSpeed = UnityEngine.Random.Range(s.verticalSpeedRange.x, s.verticalSpeedRange.y) * speedBoost;

                float lateral = safeDirX * hSpeed * UnityEngine.Random.Range(0.65f, 1.25f);
                float vertical = vSpeed + s.verticalSpreadBias * hSpeed;

                SpawnDroplet(spawnCenter + offset, new Vector2(lateral, vertical), s);
            }
        }

        public void SpawnRadialExplosion(Vector2 center, int count, float minSpeed, float maxSpeed, in Settings s)
        {
            if (!Application.isPlaying || count <= 0) return;
            EnsurePixelSprite();
            EnsurePoolRoot();
            UpdateFilter(s.solidLayers);

            for (int i = 0; i < count; i++)
            {
                // Distribute angles evenly across all directions with jitter (-20..200 deg)
                float baseT = (i + UnityEngine.Random.value) / count;
                float angleDeg = Mathf.Lerp(-20f, 200f, baseT) + UnityEngine.Random.Range(-10f, 10f);
                float rad = angleDeg * Mathf.Deg2Rad;

                float speed = UnityEngine.Random.Range(minSpeed, maxSpeed);
                Vector2 vel = new Vector2(Mathf.Cos(rad) * speed, Mathf.Sin(rad) * speed + UnityEngine.Random.Range(0.8f, 2.6f));
                Vector2 offset = new Vector2(UnityEngine.Random.Range(-0.22f, 0.22f), UnityEngine.Random.Range(-0.35f, 0.35f));

                SpawnDroplet(center + offset, vel, s);
            }
        }

        private void SpawnDroplet(Vector2 startPos, Vector2 velocity, in Settings s)
        {
            Droplet d = AcquireDroplet(s);
            d.pos = startPos;
            d.vel = velocity;
            d.landed = false;

            float airSize = UnityEngine.Random.Range(s.airSizeRange.x, s.airSizeRange.y);
            d.tr.localScale = new Vector3(airSize, airSize, 1f);
            d.landedScale = new Vector3(
                UnityEngine.Random.Range(s.landedWidthRange.x, s.landedWidthRange.y),
                UnityEngine.Random.Range(s.landedHeightRange.x, s.landedHeightRange.y),
                1f);

            if (s.material != null && d.sr.sharedMaterial != s.material)
            {
                d.sr.sharedMaterial = s.material;
            }
            if (!string.IsNullOrEmpty(s.sortingLayerName)) d.sr.sortingLayerName = s.sortingLayerName;
            d.sr.sortingOrder = s.sortingOrder;

            d.sr.color = Color.Lerp(s.baseColor, s.brightColor, UnityEngine.Random.value);
            d.tr.position = ApplyPixelSnap(startPos, s.snapToPixelGrid, s.pixelGridPPU);
            d.go.SetActive(true);
        }

        private Droplet AcquireDroplet(in Settings s)
        {
            int cap = Mathf.Max(16, s.maxActiveDroplets);
            if (_droplets.Count < cap)
            {
                var go = new GameObject(_dropletName);
                go.transform.SetParent(_poolRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = s_PixelSprite;
                if (s.material != null) sr.sharedMaterial = s.material;
                if (!string.IsNullOrEmpty(s.sortingLayerName)) sr.sortingLayerName = s.sortingLayerName;
                sr.sortingOrder = s.sortingOrder;

                var d = new Droplet { go = go, tr = go.transform, sr = sr };
                _droplets.Add(d);
                return d;
            }

            Droplet recycled = _droplets[_nextRecycleIndex];
            _nextRecycleIndex = (_nextRecycleIndex + 1) % _droplets.Count;
            return recycled;
        }

        public void Tick(float dt, in Settings s)
        {
            if (_droplets.Count == 0 || dt <= 0f) return;
            float clampedDt = Mathf.Min(dt, 0.033f);

            for (int i = 0; i < _droplets.Count; i++)
            {
                Droplet d = _droplets[i];
                if (d.landed || !d.go.activeSelf) continue;

                d.vel.y += s.gravity * clampedDt;
                Vector2 step = d.vel * clampedDt;
                float dist = step.magnitude;

                if (dist > 0.0001f)
                {
                    int hitCount = Physics2D.Raycast(d.pos, step / dist, _contactFilter, _hitBuffer, dist + 0.02f);
                    RaycastHit2D bestHit = default;
                    bool foundHit = false;
                    float bestDist = float.MaxValue;

                    for (int h = 0; h < hitCount; h++)
                    {
                        var candidate = _hitBuffer[h];
                        if (candidate.collider == null || ShouldIgnoreCollider(candidate.collider)) continue;

                        if (candidate.distance < bestDist)
                        {
                            bestDist = candidate.distance;
                            bestHit = candidate;
                            foundHit = true;
                        }
                    }

                    if (foundHit)
                    {
                        if (bestHit.normal.y > 0.55f)
                        {
                            d.pos = bestHit.point + new Vector2(0f, d.landedScale.y * 0.45f);
                            d.vel = Vector2.zero;
                            d.landed = true;
                            d.tr.localScale = d.landedScale;
                            d.tr.position = ApplyPixelSnap(d.pos, s.snapToPixelGrid, s.pixelGridPPU);
                            continue;
                        }

                        if (Mathf.Abs(bestHit.normal.x) > 0.5f)
                        {
                            d.pos = bestHit.point + bestHit.normal * 0.015f;
                            d.vel.x = -d.vel.x * 0.25f;
                            d.vel.y *= 0.65f;
                            d.tr.position = ApplyPixelSnap(d.pos, s.snapToPixelGrid, s.pixelGridPPU);
                            continue;
                        }

                        d.pos = bestHit.point + bestHit.normal * 0.015f;
                        d.vel.y = -Mathf.Abs(d.vel.y) * 0.2f;
                        d.tr.position = ApplyPixelSnap(d.pos, s.snapToPixelGrid, s.pixelGridPPU);
                        continue;
                    }
                }

                d.pos += step;
                d.tr.position = ApplyPixelSnap(d.pos, s.snapToPixelGrid, s.pixelGridPPU);
            }
        }

        private static bool ShouldIgnoreCollider(Collider2D col)
        {
            if (col.isTrigger) return true;
            if (col.GetComponentInParent<Combat.Player.PlayerHealth2D>() != null) return true;
            if (col.GetComponentInParent<Combat.EnemyAIController2D>() != null) return true;
            if (col.GetComponentInParent<Combat.CombatDummy2D>() != null) return true;
            return false;
        }

        private static Vector3 ApplyPixelSnap(Vector2 p, bool snap, float ppu)
        {
            if (!snap || ppu <= 0.5f) return new Vector3(p.x, p.y, 0f);
            return new Vector3(Mathf.Round(p.x * ppu) / ppu, Mathf.Round(p.y * ppu) / ppu, 0f);
        }

        public void Clear()
        {
            for (int i = 0; i < _droplets.Count; i++)
            {
                _droplets[i].landed = false;
                if (_droplets[i].go != null) _droplets[i].go.SetActive(false);
            }
        }

        public void Dispose()
        {
            if (_poolRoot != null)
            {
                UnityEngine.Object.Destroy(_poolRoot.gameObject);
                _poolRoot = null;
            }
            _droplets.Clear();
        }
    }
}
