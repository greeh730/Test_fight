// Assets/Scripts/Props/PropBreakFx.cs
using UnityEngine;
using Combat.Common;

namespace Combat.Props
{
    /// <summary>
    /// Общие утилиты разрушаемых пропов: авто-подгонка BoxCollider2D по спрайтам
    /// и лёгкие визуальные осколки без коллайдеров (не могут ранить/толкать игрока).
    /// </summary>
    internal static class PropBreakFx
    {
        /// <summary>Создаёт BoxCollider2D по общим границам дочерних SpriteRenderer.</summary>
        public static Collider2D CreateFittedCollider(GameObject owner)
        {
            if (owner == null) return null;

            var renderers = owner.GetComponentsInChildren<SpriteRenderer>(true);
            bool hasBounds = false;
            Bounds bounds = default;

            foreach (var r in renderers)
            {
                if (r == null || r.sprite == null) continue;
                if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                else bounds.Encapsulate(r.bounds);
            }

            if (!hasBounds) return null;

            var box = owner.AddComponent<BoxCollider2D>();
            Vector3 localSize = owner.transform.InverseTransformVector(bounds.size);
            Vector3 localCenter = owner.transform.InverseTransformPoint(bounds.center);
            box.size = new Vector2(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y));
            box.offset = new Vector2(localCenter.x, localCenter.y);
            return box;
        }

        /// <summary>Разлетающиеся осколки-квадратики. Только в play mode, без коллайдеров.</summary>
        public static void SpawnDebris(Vector3 center, Color color, int count, float spread)
        {
            if (!Application.isPlaying || count <= 0) return;

            Sprite sprite = CombatSprites.WhiteBox;

            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("PropDebris");
                go.transform.position = center + (Vector3)(Random.insideUnitCircle * spread);
                go.transform.localScale = Vector3.one * Random.Range(0.06f, 0.14f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.color = color;
                sr.sortingOrder = 40;

                var rb = go.AddComponent<Rigidbody2D>();
                rb.gravityScale = 3f;
                rb.linearVelocity = new Vector2(Random.Range(-2.5f, 2.5f), Random.Range(1.5f, 4f));
                rb.angularVelocity = Random.Range(-360f, 360f);

                Object.Destroy(go, Random.Range(1f, 1.6f));
            }
        }
    }
}
