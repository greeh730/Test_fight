using UnityEngine;
using UnityEngine.UI;

namespace Combat.Dialogue
{
    public enum DialogueGlyphKind
    {
        Diamond = 0,
        DiamondChevron = 1
    }

    /// <summary>
    /// Чёткая процедурная UI-иконка (ромб для плашки имени или ромб со стрелкой-шевроном для продолжения),
    /// не зависящая от наличия Unicode-символов в шрифте.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(CanvasRenderer))]
    public class DialogueGlyphGraphic : MaskableGraphic
    {
        [SerializeField] private DialogueGlyphKind glyphKind = DialogueGlyphKind.Diamond;
        [SerializeField] private Color shadowColor = new Color(0f, 0f, 0f, 0.85f);
        [SerializeField] private Vector2 shadowOffset = new Vector2(1.5f, -1.5f);

        public DialogueGlyphKind GlyphKind
        {
            get => glyphKind;
            set
            {
                if (glyphKind == value) return;
                glyphKind = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 1f || rect.height <= 1f) return;

            Color mainCol = color;
            Color dropCol = new Color(shadowColor.r, shadowColor.g, shadowColor.b, shadowColor.a * mainCol.a);

            if (glyphKind == DialogueGlyphKind.Diamond)
            {
                float r = Mathf.Min(rect.width, rect.height) * 0.48f;
                if (dropCol.a > 0.001f) AddDiamond(vh, rect.center + shadowOffset, r, dropCol);
                AddDiamond(vh, rect.center, r, mainCol);
            }
            else
            {
                float h = rect.height * 0.44f;
                float diamondR = Mathf.Min(h * 0.62f, rect.width * 0.18f);
                Vector2 diamondCenter = new Vector2(rect.xMin + diamondR + 4f, rect.center.y);

                Vector2 tip = new Vector2(rect.xMax - 4f, rect.center.y);
                Vector2 topBack = new Vector2(tip.x - h * 0.95f, rect.center.y + h * 0.82f);
                Vector2 botBack = new Vector2(tip.x - h * 0.95f, rect.center.y - h * 0.82f);
                Vector2 innerNotch = new Vector2(tip.x - h * 0.48f, rect.center.y);

                if (dropCol.a > 0.001f)
                {
                    AddDiamond(vh, diamondCenter + shadowOffset, diamondR, dropCol);
                    AddChevron(vh, topBack + shadowOffset, tip + shadowOffset, botBack + shadowOffset, innerNotch + shadowOffset, dropCol);
                }

                AddDiamond(vh, diamondCenter, diamondR, mainCol);
                AddChevron(vh, topBack, tip, botBack, innerNotch, mainCol);
            }
        }

        private static void AddDiamond(VertexHelper vh, Vector2 center, float radius, Color col)
        {
            int idx = vh.currentVertCount;
            vh.AddVert(center + new Vector2(0f, radius), col, Vector2.zero);
            vh.AddVert(center + new Vector2(-radius, 0f), col, Vector2.zero);
            vh.AddVert(center + new Vector2(0f, -radius), col, Vector2.zero);
            vh.AddVert(center + new Vector2(radius, 0f), col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }

        private static void AddChevron(VertexHelper vh, Vector2 topBack, Vector2 tip, Vector2 botBack, Vector2 notch, Color col)
        {
            int idx = vh.currentVertCount;
            vh.AddVert(topBack, col, Vector2.zero);
            vh.AddVert(tip, col, Vector2.zero);
            vh.AddVert(botBack, col, Vector2.zero);
            vh.AddVert(notch, col, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 3);
            vh.AddTriangle(idx + 3, idx + 1, idx + 2);
        }
    }
}
