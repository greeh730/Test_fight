using UnityEngine;
using UnityEngine.UI;

namespace Combat.Tutorial
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MouseGestureGraphic : MaskableGraphic
    {
        private static readonly Color32 Ink = new Color32(32, 28, 41, 255);
        private static readonly Color32 Shell = new Color32(248, 242, 220, 255);
        private static readonly Vector2[] Directions = { Vector2.right, Vector2.up, Vector2.down };
        private static readonly Color32[] Trails =
        {
            new Color32(255, 211, 51, 255), new Color32(255, 85, 78, 255), new Color32(72, 163, 255, 255)
        };
        // Rounded mouse silhouette in icon-local coordinates, clockwise from the cord.
        private static readonly Vector2[] Outline =
        {
            new Vector2(0, 16), new Vector2(6, 15), new Vector2(10, 11), new Vector2(11, 6),
            new Vector2(11, -8), new Vector2(9, -13), new Vector2(5, -16), new Vector2(0, -17),
            new Vector2(-5, -16), new Vector2(-9, -13), new Vector2(-11, -8), new Vector2(-11, 6),
            new Vector2(-10, 11), new Vector2(-6, 15)
        };
        private static readonly Vector2[] LeftButton =
        {
            new Vector2(-1, 14), new Vector2(-1, 2), new Vector2(-9, 2),
            new Vector2(-9, 8), new Vector2(-7, 12), new Vector2(-4, 14)
        };
        private float time;
        private static readonly Vector2[] RightButton = System.Array.ConvertAll(LeftButton, p => new Vector2(-p.x, p.y));
        public bool focusLesson;
        public float facing = 1f;

        public void SetTime(float value)
        {
            time = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (focusLesson)
            {
                float phase = Mathf.Repeat(time, 3.6f);
                float pull = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 1.35f, phase));
                float angle = Mathf.Sin(Mathf.InverseLerp(1.35f, 2.8f, phase) * Mathf.PI * 2) * 0.55f;
                Vector2 aim = new Vector2(facing * Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 mouse = -aim * (20f * pull);
                bool right = phase >= 0.3f && phase < 3.25f;
                bool strike = phase >= 2.8f && right;
                Stroke(mesh, mouse + Vector2.up * 15, mouse + new Vector2(2, 24), 2, Shell);
                Fill(mesh, mouse, Outline, 1.1f, Shell);
                Fill(mesh, mouse, Outline, 1f, Ink);
                Fill(mesh, mouse, LeftButton, 1f, strike ? Color.red : Shell);
                Fill(mesh, mouse, RightButton, 1f, right ? Color.red : Shell);
                if (pull > 0 && right)
                {
                    Vector2 tip = aim * (17 + 32 * pull);
                    Color tint = strike ? Color.red : Color.white;
                    Stroke(mesh, mouse + aim * 14, tip, strike ? 4 : 2, tint);
                    Vector2 wing = Vector2.Perpendicular(aim) * 5;
                    Stroke(mesh, tip, tip - aim * 8 + wing, 2, tint);
                    Stroke(mesh, tip, tip - aim * 8 - wing, 2, tint);
                }
                return;
            }
            const float duration = 1.8f;
            int index = Mathf.FloorToInt(time / duration) % Directions.Length;
            float t = Mathf.Repeat(time, duration);
            Vector2 direction = Directions[index];
            float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 1.13f, t));
            float reset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.40f, 1.75f, t));
            Vector2 position = direction * Mathf.Lerp(-18f, 18f, travel) * (1f - reset);
            // Return to a common resting point before starting the next gesture.
            if (t < 0.25f) position *= Mathf.SmoothStep(0f, 1f, t / 0.25f);
            bool held = t >= 0.29f && t < 1.32f;
            Vector2 side = new Vector2(-direction.y, direction.x);
            if (travel > 0f && t < 1.4f)
            {
                Color trail = Trails[index];
                trail.a = 1f - Mathf.InverseLerp(1.18f, 1.4f, t);
                int start = mesh.currentVertCount;
                mesh.AddVert(-18f * direction, new Color(trail.r, trail.g, trail.b, trail.a * 0.25f), Vector2.zero);
                mesh.AddVert(position + side * 6f, trail, Vector2.zero);
                mesh.AddVert(position - side * 6f, trail, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
            }
            Stroke(mesh, position + Vector2.up * 15f, position + new Vector2(3, 22), 3f, Shell);
            Stroke(mesh, position + new Vector2(3, 22), position + new Vector2(1, 26), 3f, Shell);
            Fill(mesh, position, Outline, 1.09f, Ink);
            Fill(mesh, position, Outline, 1f, Shell);
            Fill(mesh, position, Outline, 0.87f, Ink);
            Fill(mesh, position, LeftButton, 1f, held ? Trails[index] : Shell);
            Stroke(mesh, position + new Vector2(1, 1), position + new Vector2(9, 1), 1.3f, Shell);
            Stroke(mesh, position + new Vector2(0, 1), position + new Vector2(0, 14), 1.3f, Shell);
        }

        private static void Fill(VertexHelper mesh, Vector2 origin, Vector2[] points, float scale, Color32 tint)
        {
            int start = mesh.currentVertCount;
            foreach (Vector2 point in points) mesh.AddVert(origin + point * scale, tint, Vector2.zero);
            for (int i = 1; i < points.Length - 1; i++) mesh.AddTriangle(start, start + i, start + i + 1);
        }

        private static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 tint)
        {
            Vector2 normal = Vector2.Perpendicular((b - a).normalized) * (width * 0.5f);
            int start = mesh.currentVertCount;
            mesh.AddVert(a + normal, tint, Vector2.zero);
            mesh.AddVert(b + normal, tint, Vector2.zero);
            mesh.AddVert(b - normal, tint, Vector2.zero);
            mesh.AddVert(a - normal, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
