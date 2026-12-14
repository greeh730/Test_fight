using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Combat.Dialogue;

namespace Combat.Editor
{
    public static class DialogueUISetup
    {
        private const string PrefabPath = "Assets/Prefabs/UI/DialogueCanvas.prefab";

        [MenuItem("Combat/Setup Complete Dialogue UI")]
        [MenuItem("Tools/Сюжет/Создать стилизованное диалоговое окно")]
        public static DialogueUI SetupDialogueUI()
        {
            Canvas canvas = FindOrCreateDialogueCanvas();

            Transform existingUI = canvas.transform.Find("DialogueUI");
            if (existingUI != null)
            {
                Object.DestroyImmediate(existingUI.gameObject);
            }

            var uiGo = new GameObject("DialogueUI", typeof(RectTransform), typeof(CanvasGroup), typeof(DialogueUI));
            uiGo.transform.SetParent(canvas.transform, false);

            var dialogueUI = uiGo.GetComponent<DialogueUI>();
            var refs = DialogueUIBuilder.BuildHierarchy(uiGo.transform);
            dialogueUI.ApplyBuiltRefs(refs);
            dialogueUI.SetVisible(false, instant: true);

            DialogueManager mgr = Object.FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);
            if (mgr == null)
            {
                var mgrGo = new GameObject("[DialogueManager]");
                mgr = mgrGo.AddComponent<DialogueManager>();
                Undo.RegisterCreatedObjectUndo(mgrGo, "Create [DialogueManager]");
            }
            mgr.AssignUI(dialogueUI);
            EditorUtility.SetDirty(mgr);

            EnsurePrefabFolder();
            PrefabUtility.SaveAsPrefabAssetAndConnect(canvas.gameObject, PrefabPath, InteractionMode.AutomatedAction);

            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Selection.activeGameObject = uiGo;
            Debug.Log("<color=#FFD259>[DialogueUISetup]</color> Стилизованное UI диалоговое окно создано, сохранено в префаб и подключено к DialogueManager.");
            return dialogueUI;
        }

        private static Canvas FindOrCreateDialogueCanvas()
        {
            var existingGo = GameObject.Find("DialogueCanvas");
            if (existingGo != null)
            {
                var existingCanvas = existingGo.GetComponent<Canvas>();
                if (existingCanvas != null)
                {
                    existingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    existingCanvas.sortingOrder = 520;
                    return existingCanvas;
                }
            }

            Canvas created = DialogueUIBuilder.CreateDialogueCanvas("DialogueCanvas", 520);
            Undo.RegisterCreatedObjectUndo(created.gameObject, "Create DialogueCanvas");
            return created;
        }

        private static void EnsurePrefabFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            {
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            }
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs/UI"))
            {
                AssetDatabase.CreateFolder("Assets/Prefabs", "UI");
            }
        }
    }
}
