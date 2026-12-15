using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 꺼진 불 개수(왼쪽 위)와 클리어 문구(가운데)를 VR 카메라에 붙인 World Space UI로 만들고
/// FireGameManager에 연결한다. 메뉴: Tools > Game > Create Fire HUD
/// VR에서는 Screen Space UI가 헤드셋에 보이지 않아서 카메라 앞에 World Space Canvas를 둔다.
/// 실행 후 Ctrl+S로 씬을 저장해야 한다.
/// </summary>
public static class FireHudSetup
{
    private const string HudName = "FireHUD";
    private const string ManagerName = "FireGameManager";

    // 카메라 기준 위치 (m). 시야 왼쪽 위, 0.8m 앞
    private static readonly Vector3 CountPosition = new Vector3(-0.28f, 0.18f, 0.8f);
    private static readonly Vector3 ClearPosition = new Vector3(0f, 0.05f, 1.2f);
    private const float CanvasScale = 0.001f; // 1px = 1mm

    [MenuItem("Tools/Game/Create Fire HUD")]
    private static void Create()
    {
        Camera cam = FindXRCamera();
        if (cam == null)
        {
            Debug.LogError("[FireHudSetup] 활성화된 MainCamera를 찾지 못했습니다. (XR Origin의 Main Camera)");
            return;
        }

        Undo.SetCurrentGroupName("Create Fire HUD");
        int group = Undo.GetCurrentGroup();

        // 이전에 만든 HUD가 있으면 지우고 다시 만든다
        Transform old = cam.transform.Find(HudName);
        if (old != null)
        {
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        GameObject hud = new GameObject(HudName);
        Undo.RegisterCreatedObjectUndo(hud, "Create Fire HUD");
        hud.transform.SetParent(cam.transform, false);

        // 1. 꺼진 불 개수 (왼쪽 위)
        Canvas countCanvas = CreateCanvas("CountCanvas", hud.transform, CountPosition, new Vector2(420, 110));
        Image countBg = CreateImage("Background", countCanvas.transform, new Color(0f, 0f, 0f, 0.55f));
        TMP_Text countText = CreateText("CountText", countBg.transform, "FIRE  0 / 3", 64, new Color(1f, 0.75f, 0.2f));

        // 2. 클리어 (가운데)
        Canvas clearCanvas = CreateCanvas("ClearCanvas", hud.transform, ClearPosition, new Vector2(900, 260));
        Image clearBg = CreateImage("Background", clearCanvas.transform, new Color(0.05f, 0.25f, 0.45f, 0.85f));
        CreateText("ClearText", clearBg.transform, "MISSION CLEAR", 120, Color.white);
        clearCanvas.gameObject.SetActive(false);

        // 3. FireGameManager
        FireGameManager manager = Object.FindFirstObjectByType<FireGameManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            GameObject go = new GameObject(ManagerName);
            Undo.RegisterCreatedObjectUndo(go, "Create Fire HUD");
            manager = go.AddComponent<FireGameManager>();
        }

        SerializedObject so = new SerializedObject(manager);
        so.FindProperty("_countText").objectReferenceValue = countText;
        so.FindProperty("_clearPanel").objectReferenceValue = clearCanvas.gameObject;

        SerializedProperty fires = so.FindProperty("_fireStates");
        FireState[] found = Object.FindObjectsByType<FireState>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        fires.arraySize = found.Length;
        for (int i = 0; i < found.Length; i++)
        {
            fires.GetArrayElementAtIndex(i).objectReferenceValue = found[i];
        }
        so.ApplyModifiedProperties();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
        Selection.activeGameObject = manager.gameObject;
        Debug.Log($"[FireHudSetup] '{cam.name}' 아래에 HUD를 만들고 불 {found.Length}개를 FireGameManager에 연결했습니다. Ctrl+S로 씬을 저장하세요.", manager);
    }

    private static Camera FindXRCamera()
    {
        foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (cam.CompareTag("MainCamera") && cam.isActiveAndEnabled)
            {
                return cam;
            }
        }
        return null;
    }

    private static Canvas CreateCanvas(string name, Transform parent, Vector3 localPosition, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(parent, false);
        go.layer = LayerMask.NameToLayer("UI");

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 100;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.localPosition = localPosition;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * CanvasScale;
        return canvas;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text CreateText(string name, Transform parent, string text, float fontSize, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(20, 10);
        rect.offsetMax = new Vector2(-20, -10);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }
}
