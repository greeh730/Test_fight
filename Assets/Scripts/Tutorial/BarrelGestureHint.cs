using System.Collections.Generic;
using Combat.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.Tutorial
{
    [RequireComponent(typeof(BoxCollider2D))]
    [DisallowMultipleComponent]
    public sealed class BarrelGestureHint : MonoBehaviour
    {
        private readonly HashSet<Collider2D> contacts = new HashSet<Collider2D>();
        private PlayerController2D player;
        private Collider2D body;
        private Canvas canvas;
        private MouseGestureGraphic graphic;
        private float elapsed;

        private void OnTriggerEnter2D(Collider2D other)
        {
            var entering = other.GetComponentInParent<PlayerController2D>();
            if (entering == null || other.isTrigger) return;
            if (contacts.Count == 0)
            {
                player = entering;
                body = entering.GetComponent<Collider2D>();
                elapsed = 0f;
                if (canvas == null) CreateHint();
            }
            contacts.Add(other);
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (contacts.Remove(other) && contacts.Count == 0) Hide();
        }

        private void CreateHint()
        {
            var root = new GameObject("Подсказка ЛКМ", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            var icon = new GameObject("Жест", typeof(RectTransform), typeof(MouseGestureGraphic));
            icon.transform.SetParent(root.transform, false);
            graphic = icon.GetComponent<MouseGestureGraphic>();
            graphic.raycastTarget = false;
            graphic.rectTransform.sizeDelta = new Vector2(100f, 120f);
        }

        private void LateUpdate()
        {
            if (contacts.Count == 0) return;
            if (player == null || body == null || !body.isActiveAndEnabled)
            {
                Hide();
                return;
            }
            var cam = Camera.main;
            if (cam == null) { canvas.enabled = false; return; }
            Bounds bounds = body.bounds;
            Vector3 head = new Vector3(bounds.center.x, bounds.max.y, player.transform.position.z);
            Vector3 screen = cam.WorldToScreenPoint(head);
            canvas.enabled = screen.z > 0f;
            Vector2 anchor = new Vector2(screen.x / Screen.width, screen.y / Screen.height);
            graphic.rectTransform.anchorMin = graphic.rectTransform.anchorMax = anchor;
            graphic.rectTransform.anchoredPosition = Vector2.up * 66f;
            elapsed += Time.deltaTime;
            graphic.SetTime(elapsed);
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private void Hide()
        {
            contacts.Clear();
            if (canvas != null) canvas.enabled = false;
        }
    }
}
