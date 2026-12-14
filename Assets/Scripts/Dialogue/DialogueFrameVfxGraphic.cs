using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.Dialogue
{
    /// <summary>
    /// Пиксельный процедурный VFX-слой поверх/вокруг рамки диалога:
    /// - DarkArche: падающие вниз частицы дыма + периодические фиолетовые молнии по обводке;
    /// - RobertAnomaly: "лагающие" (~10.5 Гц) переливающиеся нити из 4 цветов Архе (золотой, зелёный, фиолетовый, красный), обвивающие рамку;
    /// - Dungeon: без лишних эффектов (чистая каменная кладка).
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(CanvasRenderer))]
    public class DialogueFrameVfxGraphic : MaskableGraphic
    {
        private struct SmokePuff
        {
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Lifetime;
            public float StartSize;
            public float SwayPhase;
            public float Shade;
        }

        private struct LightningArc
        {
            public List<Vector2> Points;
            public float Age;
            public float Duration;
        }

        [SerializeField] private DialogueFrameStyle frameStyle = DialogueFrameStyle.Dungeon;
        [SerializeField] private bool isCompactPlate = false;
        [SerializeField] private float pixelSize = 3f;

        [Header("--- Dark Arche Smoke & Lightning ---")]
        [SerializeField] private int smokePoolSize = 36;
        [SerializeField] private Vector2 lightningIntervalRange = new Vector2(1.4f, 2.8f);
        [SerializeField] private Color smokeOuterColor = new Color(0.05f, 0.02f, 0.12f, 0.92f);
        [SerializeField] private Color smokeCoreColor = new Color(0.48f, 0.19f, 0.82f, 0.86f);
        [SerializeField] private Color lightningGlowColor = new Color(0.55f, 0.18f, 0.94f, 0.48f);
        [SerializeField] private Color lightningCoreColor = new Color(0.92f, 0.80f, 1.0f, 0.95f);

        [Header("--- Robert Anomaly Threads (4 Arche Colors) ---")]
        [SerializeField] private Color robertGold = new Color(0.92f, 0.72f, 0.24f, 1f);
        [SerializeField] private Color robertGreen = new Color(0.26f, 0.80f, 0.46f, 1f);
        [SerializeField] private Color robertViolet = new Color(0.62f, 0.34f, 0.96f, 1f);
        [SerializeField] private Color robertRed = new Color(0.88f, 0.26f, 0.34f, 1f);
        [SerializeField, Range(0.2f, 1f)] private float threadBrightnessAlpha = 0.88f;
        [SerializeField, Range(0.4f, 3.5f)] private float threadEmission = 1.65f;
        [SerializeField, Range(4f, 22f)] private float threadHaloWidth = 12f;
        [SerializeField, Range(0.05f, 0.9f)] private float threadHaloAlpha = 0.42f;
        [SerializeField] private float glitchQuantizeFps = 10.5f;

        [Header("--- Shader ---")]
        [SerializeField] private Shader vfxShader;

        private Material _runtimeMaterial;
        private static readonly int EmissionId = Shader.PropertyToID("_Emission");

        private readonly List<SmokePuff> _smoke = new List<SmokePuff>(32);
        private readonly List<LightningArc> _arcs = new List<LightningArc>(4);
        private float _lightningTimer = 0.4f;
        private float _unscaledTime;
        private int _rngState = 1337;

        public DialogueFrameStyle FrameStyle => frameStyle;

        public void Configure(bool compact, float pxSize = 3f, Shader explicitShader = null)
        {
            isCompactPlate = compact;
            pixelSize = Mathf.Max(1f, pxSize);
            smokePoolSize = compact ? 12 : 36;
            if (explicitShader != null) vfxShader = explicitShader;
            EnsureMaterial();
            SyncMaterial();
            SetVerticesDirty();
        }

        public override Material materialForRendering
        {
            get
            {
                EnsureMaterial();
                if (_runtimeMaterial == null) return base.materialForRendering;
                return GetModifiedMaterial(_runtimeMaterial);
            }
        }

        private void EnsureMaterial()
        {
            if (vfxShader == null)
            {
                vfxShader = Shader.Find("UI/DialogueVfx");
#if UNITY_EDITOR
                if (vfxShader == null)
                {
                    vfxShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/UI/UIDialogueVfx.shader");
                }
#endif
            }
            if (vfxShader == null) return;

            if (_runtimeMaterial == null || _runtimeMaterial.shader != vfxShader)
            {
                if (_runtimeMaterial != null)
                {
                    if (Application.isPlaying) Destroy(_runtimeMaterial);
                    else DestroyImmediate(_runtimeMaterial);
                }

                _runtimeMaterial = new Material(vfxShader)
                {
                    name = "DialogueVfx_RuntimeMat",
                    hideFlags = HideFlags.DontSave
                };
                SetMaterialDirty();
            }
        }

        private void SyncMaterial()
        {
            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(EmissionId, threadEmission);
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(_runtimeMaterial);
                else DestroyImmediate(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            EnsureMaterial();
            SyncMaterial();
            SetVerticesDirty();
        }
#endif

        public void SetTheme(DialogueFrameStyle style)
        {
            if (frameStyle == style && _smoke.Count > 0) return;
            frameStyle = style;

            if (style == DialogueFrameStyle.DarkArche)
            {
                SeedInitialSmoke();
                TriggerLightningBurst();
            }
            else
            {
                _smoke.Clear();
                _arcs.Clear();
            }

            SetVerticesDirty();
        }

        public void TriggerLightningBurst()
        {
            if (frameStyle != DialogueFrameStyle.DarkArche) return;
            Rect r = GetPixelAdjustedRect();
            if (r.width < 12f || r.height < 12f) return;

            SpawnLightningArc(r);
            _lightningTimer = NextRange(lightningIntervalRange.x, lightningIntervalRange.y);
            SetVerticesDirty();
        }

        public void StepSimulation(float dt, float unscaledTime)
        {
            _unscaledTime = unscaledTime;

            if (frameStyle == DialogueFrameStyle.Dungeon)
            {
                return;
            }

            if (frameStyle == DialogueFrameStyle.DarkArche)
            {
                Rect r = GetPixelAdjustedRect();
                if (r.width < 12f || r.height < 12f) return;

                if (_smoke.Count == 0) SeedInitialSmoke();

                int targetCount = Mathf.Max(4, smokePoolSize);
                while (_smoke.Count < targetCount)
                {
                    _smoke.Add(CreateSmokePuff(r, randomAge: false));
                }

                for (int i = 0; i < _smoke.Count; i++)
                {
                    SmokePuff p = _smoke[i];
                    p.Age += dt;
                    if (p.Age >= p.Lifetime)
                    {
                        _smoke[i] = CreateSmokePuff(r, randomAge: false);
                        continue;
                    }

                    float sway = Mathf.Sin(_unscaledTime * 3.2f + p.SwayPhase) * 10f;
                    p.Pos.x += (p.Vel.x + sway) * dt;
                    p.Pos.y += p.Vel.y * dt;
                    _smoke[i] = p;
                }

                _lightningTimer -= dt;
                if (_lightningTimer <= 0f)
                {
                    SpawnLightningArc(r);
                    _lightningTimer = NextRange(lightningIntervalRange.x, lightningIntervalRange.y);
                }

                for (int i = _arcs.Count - 1; i >= 0; i--)
                {
                    LightningArc arc = _arcs[i];
                    arc.Age += dt;
                    if (arc.Age >= arc.Duration)
                    {
                        _arcs.RemoveAt(i);
                    }
                    else
                    {
                        _arcs[i] = arc;
                    }
                }

                SetVerticesDirty();
            }
            else if (frameStyle == DialogueFrameStyle.RobertAnomaly)
            {
                SetVerticesDirty();
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            EnsureMaterial();
            SyncMaterial();
            if (frameStyle == DialogueFrameStyle.DarkArche && _smoke.Count == 0)
            {
                SeedInitialSmoke();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (frameStyle == DialogueFrameStyle.Dungeon) return;

            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 4f || rect.height <= 4f) return;

            SyncMaterial();
            float p = Mathf.Max(1f, pixelSize);
            Color mul = color;

            if (frameStyle == DialogueFrameStyle.DarkArche)
            {
                if (_smoke.Count == 0) SeedInitialSmoke();
                DrawDarkArcheSmoke(vh, p, mul);
                DrawLightningArcs(vh, p, mul);
            }
            else if (frameStyle == DialogueFrameStyle.RobertAnomaly)
            {
                DrawRobertAnomalyThreads(vh, rect, p, mul);
            }
        }

        private void SeedInitialSmoke()
        {
            _smoke.Clear();
            Rect r = GetPixelAdjustedRect();
            if (r.width < 12f || r.height < 12f) return;

            int count = Mathf.Max(4, smokePoolSize);
            for (int i = 0; i < count; i++)
            {
                _smoke.Add(CreateSmokePuff(r, randomAge: true));
            }
        }

        private SmokePuff CreateSmokePuff(Rect r, bool randomAge)
        {
            bool sideSpawn = NextFloat() < 0.24f;
            float x, y;
            if (sideSpawn)
            {
                bool rightSide = NextFloat() > 0.5f;
                x = rightSide ? r.xMax + NextRange(-4f, 6f) : r.xMin + NextRange(-6f, 4f);
                y = NextRange(r.yMin, r.yMin + r.height * 0.55f);
            }
            else
            {
                x = NextRange(r.xMin + 8f, r.xMax - 8f);
                y = r.yMin + NextRange(-3f, 8f);
            }

            float lifetime = NextRange(0.95f, 1.85f);
            float age = randomAge ? NextRange(0.12f, lifetime * 0.78f) : 0f;
            float vy = -NextRange(isCompactPlate ? 18f : 26f, isCompactPlate ? 34f : 52f);
            float vx = NextRange(-6f, 6f);

            var puff = new SmokePuff
            {
                Pos = new Vector2(x + vx * age, y + vy * age),
                Vel = new Vector2(vx, vy),
                Age = age,
                Lifetime = lifetime,
                StartSize = isCompactPlate ? NextRange(7f, 11f) : NextRange(10f, 15f),
                SwayPhase = NextRange(0f, Mathf.PI * 2f),
                Shade = NextFloat()
            };
            return puff;
        }

        private void SpawnLightningArc(Rect r)
        {
            if (_arcs.Count >= 3) _arcs.RemoveAt(0);

            int side = NextInt(0, 4); // 0=top, 1=right, 2=bottom, 3=left
            if (isCompactPlate && side == 2) side = 0;

            float span = isCompactPlate ? Mathf.Min(r.width * 0.6f, 90f) : NextRange(110f, 220f);
            Vector2 start, dir, normal;

            if (side == 0)
            {
                float x0 = NextRange(r.xMin + 14f, Mathf.Max(r.xMin + 20f, r.xMax - span - 14f));
                start = new Vector2(x0, r.yMax + NextRange(-3f, 5f));
                dir = Vector2.right;
                normal = Vector2.up;
            }
            else if (side == 2)
            {
                float x0 = NextRange(r.xMin + 14f, Mathf.Max(r.xMin + 20f, r.xMax - span - 14f));
                start = new Vector2(x0, r.yMin + NextRange(-5f, 3f));
                dir = Vector2.right;
                normal = Vector2.down;
            }
            else if (side == 1)
            {
                float y0 = NextRange(r.yMin + 10f, Mathf.Max(r.yMin + 16f, r.yMax - Mathf.Min(span, r.height * 0.7f)));
                span = Mathf.Min(span, r.height * 0.75f);
                start = new Vector2(r.xMax + NextRange(-3f, 5f), y0);
                dir = Vector2.up;
                normal = Vector2.right;
            }
            else
            {
                float y0 = NextRange(r.yMin + 10f, Mathf.Max(r.yMin + 16f, r.yMax - Mathf.Min(span, r.height * 0.7f)));
                span = Mathf.Min(span, r.height * 0.75f);
                start = new Vector2(r.xMin + NextRange(-5f, 3f), y0);
                dir = Vector2.up;
                normal = Vector2.left;
            }

            int segs = isCompactPlate ? 6 : 11;
            var pts = new List<Vector2>(segs + 1);
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float env = Mathf.Sin(t * Mathf.PI);
                float jag = (i == 0 || i == segs) ? 0f : NextRange(-10f, 10f) * env;
                Vector2 pt = start + dir * (span * t) + normal * jag;
                pts.Add(Snap(pt, pixelSize));
            }

            _arcs.Add(new LightningArc
            {
                Points = pts,
                Age = 0f,
                Duration = NextRange(0.15f, 0.24f)
            });
        }

        private void DrawDarkArcheSmoke(VertexHelper vh, float p, Color mul)
        {
            for (int i = 0; i < _smoke.Count; i++)
            {
                SmokePuff puff = _smoke[i];
                float t = Mathf.Clamp01(puff.Age / Mathf.Max(0.05f, puff.Lifetime));
                float fade = (1f - t) * Mathf.SmoothStep(0f, 0.16f, t);
                if (fade <= 0.02f) continue;

                float sz = Mathf.Max(p, Mathf.Round(Mathf.Lerp(puff.StartSize, p, t) / p) * p);
                Vector2 pos = Snap(puff.Pos, p);

                Color outer = smokeOuterColor;
                outer.a *= fade * mul.a;
                AddPixelRect(vh, pos - Vector2.one * (sz * 0.5f), new Vector2(sz, sz), outer);

                if (sz >= p * 2f)
                {
                    Color core = Color.Lerp(smokeOuterColor, smokeCoreColor, puff.Shade);
                    core.a *= fade * mul.a;
                    float innerSz = Mathf.Max(p, sz - p * 2f);
                    AddPixelRect(vh, pos - Vector2.one * (innerSz * 0.5f), new Vector2(innerSz, innerSz), core);
                }
            }
        }

        private void DrawLightningArcs(VertexHelper vh, float p, Color mul)
        {
            for (int a = 0; a < _arcs.Count; a++)
            {
                LightningArc arc = _arcs[a];
                if (arc.Points == null || arc.Points.Count < 2) continue;

                float t = Mathf.Clamp01(arc.Age / Mathf.Max(0.05f, arc.Duration));
                float flicker = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f)) * (1f - t * 0.65f);
                if (flicker <= 0.03f) continue;

                Color glow = lightningGlowColor;
                glow.a *= flicker * mul.a;

                Color core = lightningCoreColor;
                core.a *= flicker * mul.a;

                for (int i = 0; i < arc.Points.Count - 1; i++)
                {
                    DrawPixelSegment(vh, arc.Points[i], arc.Points[i + 1], p * 3.0f, glow, 1.35f, additive: true);
                    DrawPixelSegment(vh, arc.Points[i], arc.Points[i + 1], p, core, 1.35f, additive: false);
                }
            }
        }

        private void DrawRobertAnomalyThreads(VertexHelper vh, Rect rect, float p, Color mul)
        {
            float qTime = Mathf.Floor(_unscaledTime * Mathf.Max(2f, glitchQuantizeFps)) / Mathf.Max(2f, glitchQuantizeFps);
            float qSeed = Mathf.Floor(qTime * 12f);

            int threadCount = isCompactPlate ? 2 : 3;
            int samples = isCompactPlate ? 44 : 96;
            float waveAmp = isCompactPlate ? p * 1.1f : p * 2.1f;
            float outwardBias = isCompactPlate ? p * 0.8f : p * 0.5f;
            float haloW = isCompactPlate ? threadHaloWidth * 0.72f : threadHaloWidth;

            for (int tr = 0; tr < threadCount; tr++)
            {
                float dirSign = (tr % 2 == 0) ? 1f : -1f;
                float speed = 0.22f + tr * 0.08f;
                float wraps = isCompactPlate ? (6f + tr * 2f) : (10f + tr * 3f);
                float phase = tr * 2.15f;

                Vector2 prevPt = Vector2.zero;
                Color prevCol = Color.white;
                for (int i = 0; i <= samples; i++)
                {
                    float u = (float)i / samples;
                    GetPerimeterPoint(rect, u, out Vector2 basePt, out Vector2 outwardNormal);

                    float wave = Mathf.Sin(u * Mathf.PI * 2f * wraps + phase + qTime * 5.2f * dirSign) * waveAmp;
                    float glitchOffset = 0f;
                    float gHash = Hash21(i * 0.37f + tr * 19.1f, qSeed);
                    if (gHash > 0.90f)
                    {
                        glitchOffset = (gHash > 0.95f ? 2f : -1.5f) * p;
                    }

                    Vector2 pt = Snap(basePt + outwardNormal * (wave + glitchOffset + outwardBias), p);
                    float paletteT = u * 2.2f + tr * 0.28f + qTime * speed * dirSign;
                    Color col = EvaluateRobertPalette(paletteT);

                    if (i > 0)
                    {
                        // 1. Мягкий светящийся ореол эмиссии (чисто аддитивный)
                        Color haloCol = col;
                        haloCol.a = threadHaloAlpha * mul.a;
                        DrawGlowingHaloSegment(vh, prevPt, pt, haloW, prevCol, haloCol, 1.05f);

                        // 2. Тонкая тёмная подложка для читаемости переплетения
                        Color backing = new Color(0.02f, 0.015f, 0.04f, 0.36f * mul.a);
                        DrawPixelSegment(vh, prevPt + new Vector2(p * 0.5f, -p * 0.5f), pt + new Vector2(p * 0.5f, -p * 0.5f), p * 1.25f, backing, 1f, additive: false);

                        // 3. Яркая светящаяся сердцевина нити
                        Color coreCol = Color.Lerp(col, Color.white, 0.34f);
                        coreCol.a = threadBrightnessAlpha * mul.a;
                        DrawPixelSegment(vh, prevPt, pt, p, coreCol, 1.25f, additive: true);

                        // 4. Редкие светящиеся пиксели-искры вокруг аномальных узлов
                        if (gHash > 0.94f)
                        {
                            Vector2 sparkPos = Snap(pt + outwardNormal * p * 2.5f, p);
                            Color sparkHalo = new Color(col.r, col.g, col.b, threadHaloAlpha * 0.9f * mul.a);
                            AddPixelRect(vh, sparkPos - Vector2.one * p, new Vector2(p * 3f, p * 3f), sparkHalo, 1.2f, additive: true);
                            AddPixelRect(vh, sparkPos, new Vector2(p, p), new Color(coreCol.r, coreCol.g, coreCol.b, 0.92f * mul.a), 1.4f, additive: true);
                        }
                    }

                    prevPt = pt;
                    prevCol = new Color(col.r, col.g, col.b, threadHaloAlpha * mul.a);
                }
            }
        }

        private static void GetPerimeterPoint(Rect r, float u, out Vector2 point, out Vector2 outwardNormal)
        {
            float w = Mathf.Max(1f, r.width);
            float h = Mathf.Max(1f, r.height);
            float perim = 2f * (w + h);
            float dist = Mathf.Repeat(u, 1f) * perim;

            if (dist < w)
            {
                point = new Vector2(r.xMin + dist, r.yMax);
                outwardNormal = Vector2.up;
            }
            else if (dist < w + h)
            {
                point = new Vector2(r.xMax, r.yMax - (dist - w));
                outwardNormal = Vector2.right;
            }
            else if (dist < 2f * w + h)
            {
                point = new Vector2(r.xMax - (dist - (w + h)), r.yMin);
                outwardNormal = Vector2.down;
            }
            else
            {
                point = new Vector2(r.xMin, r.yMin + (dist - (2f * w + h)));
                outwardNormal = Vector2.left;
            }
        }

        private Color EvaluateRobertPalette(float t)
        {
            float f = Mathf.Repeat(t, 1f) * 4f;
            if (f < 1f) return Color.Lerp(robertGold, robertGreen, f);
            if (f < 2f) return Color.Lerp(robertGreen, robertViolet, f - 1f);
            if (f < 3f) return Color.Lerp(robertViolet, robertRed, f - 2f);
            return Color.Lerp(robertRed, robertGold, f - 3f);
        }

        private static Vector2 Snap(Vector2 v, float p)
        {
            return new Vector2(Mathf.Round(v.x / p) * p, Mathf.Round(v.y / p) * p);
        }

        private static void AddPixelRect(VertexHelper vh, Vector2 min, Vector2 size, Color col, float boost = 1f, bool additive = false)
        {
            Vector4 uv = new Vector4(boost, additive ? 1f : 0f, 0f, 0f);
            int idx = vh.currentVertCount;
            vh.AddVert(new Vector2(min.x, min.y), col, uv);
            vh.AddVert(new Vector2(min.x, min.y + size.y), col, uv);
            vh.AddVert(new Vector2(min.x + size.x, min.y + size.y), col, uv);
            vh.AddVert(new Vector2(min.x + size.x, min.y), col, uv);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void DrawPixelSegment(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color col, float boost = 1f, bool additive = false)
        {
            Vector2 delta = b - a;
            float len = delta.magnitude;
            if (len < 0.01f) return;

            Vector4 uv = new Vector4(boost, additive ? 1f : 0f, 0f, 0f);
            Vector2 n = new Vector2(-delta.y, delta.x) / len * (thickness * 0.5f);
            int idx = vh.currentVertCount;
            vh.AddVert(a + n, col, uv);
            vh.AddVert(b + n, col, uv);
            vh.AddVert(b - n, col, uv);
            vh.AddVert(a - n, col, uv);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void DrawGlowingHaloSegment(VertexHelper vh, Vector2 a, Vector2 b, float haloWidth, Color colA, Color colB, float boost)
        {
            Vector2 delta = b - a;
            float len = delta.magnitude;
            if (len < 0.01f) return;

            Vector4 uv = new Vector4(boost, 1f, 0f, 0f);
            Vector2 n = new Vector2(-delta.y, delta.x) / len * (haloWidth * 0.5f);
            Color zeroA = new Color(colA.r, colA.g, colA.b, 0f);
            Color zeroB = new Color(colB.r, colB.g, colB.b, 0f);

            int idx = vh.currentVertCount;
            vh.AddVert(a + n, zeroA, uv);
            vh.AddVert(a, colA, uv);
            vh.AddVert(a - n, zeroA, uv);
            vh.AddVert(b + n, zeroB, uv);
            vh.AddVert(b, colB, uv);
            vh.AddVert(b - n, zeroB, uv);

            // Верхняя половина ореола
            vh.AddTriangle(idx, idx + 3, idx + 4);
            vh.AddTriangle(idx, idx + 4, idx + 1);
            // Нижняя половина ореола
            vh.AddTriangle(idx + 1, idx + 4, idx + 5);
            vh.AddTriangle(idx + 1, idx + 5, idx + 2);
        }

        private float NextFloat()
        {
            _rngState = (_rngState * 1103515245 + 12345) & 0x7fffffff;
            return _rngState / 2147483647f;
        }

        private float NextRange(float min, float max) => Mathf.Lerp(min, max, NextFloat());
        private int NextInt(int minInclusive, int maxExclusive) => minInclusive + Mathf.FloorToInt(NextFloat() * (maxExclusive - minInclusive - 0.0001f));

        private static float Hash21(float x, float y)
        {
            float v = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453123f;
            return v - Mathf.Floor(v);
        }
    }
}
