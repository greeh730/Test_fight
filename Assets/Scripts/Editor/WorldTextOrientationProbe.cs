// Assets/Scripts/Editor/WorldTextOrientationProbe.cs
using System.Text;
using Combat.Common;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверка ориентации мирового текста при перевёрнутой на 180° камере (переворот комнаты).
/// Запуск: меню Tools/Test_fight/Verify World Text Orientation,
/// либо батчем: Unity.exe -batchmode -quit -projectPath . -executeMethod WorldTextOrientationProbe.Run
/// </summary>
public static class WorldTextOrientationProbe
{
    private const float Epsilon = 0.999f;

    [MenuItem("Tools/Test_fight/Verify World Text Orientation")]
    public static void VerifyFromMenu()
    {
        bool ok = Run();
        EditorUtility.DisplayDialog("World Text Orientation", ok ? "PASS" : "FAIL — см. Console", "OK");
    }

    public static bool Run()
    {
        var camGo = new GameObject("Probe_Camera");
        var cam = camGo.AddComponent<Camera>();
        try
        {
            var log = new StringBuilder();
            bool allOk = true;

            float[] rolls = { 0f, 180f, 90f };

            foreach (float roll in rolls)
            {
                cam.transform.rotation = Quaternion.Euler(0f, 0f, roll);

                Quaternion aligned = CombatFloatingText.GetCameraAlignedRotation(cam.transform.eulerAngles.z);
                Vector3 textRight = aligned * Vector3.right;
                Vector3 textUp = aligned * Vector3.up;

                float dotRight = Vector3.Dot(textRight, cam.transform.right);
                float dotUp = Vector3.Dot(textUp, cam.transform.up);

                bool ok = dotRight > Epsilon && dotUp > Epsilon;
                allOk &= ok;
                log.AppendLine($"[roll {roll,6:F1}] right={dotRight:F3} up={dotUp:F3} => {(ok ? "READABLE" : "MIRRORED")}");
            }

            // Контрольная проверка: неисправленный TextMesh (rotation identity) обязан считаться зеркальным
            // при крене 180°, иначе тест ничего не проверяет.
            cam.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
            float brokenRight = Vector3.Dot(Vector3.right, cam.transform.right);
            float brokenUp = Vector3.Dot(Vector3.up, cam.transform.up);
            bool controlOk = brokenRight < -Epsilon && brokenUp < -Epsilon;
            allOk &= controlOk;
            log.AppendLine($"[control 180°] unrotated text right={brokenRight:F3} up={brokenUp:F3} => {(controlOk ? "MIRRORED (expected)" : "CONTROL FAILED")}");

            if (allOk) Debug.Log("[WorldTextOrientationProbe] PASS\n" + log);
            else Debug.LogError("[WorldTextOrientationProbe] FAIL\n" + log);

            return allOk;
        }
        finally
        {
            Object.DestroyImmediate(camGo);
        }
    }
}