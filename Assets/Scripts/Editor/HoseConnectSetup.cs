using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// HoseCoupling의 연결 지점(Water/Body/Body), PlugPoint, HoseRoot를 자동으로 연결한다.
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Setup Water Connect Point
/// 실행 결과는 씬에 "수정됨" 상태로 남으므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class HoseConnectSetup
{
    private const string DoneKey = "VRTest.HoseConnectSetup.Done.v1";

    [InitializeOnLoadMethod]
    private static void AutoRunOnce()
    {
        if (EditorPrefs.GetBool(DoneKey, false))
            return;

        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (Run())
                EditorPrefs.SetBool(DoneKey, true);
        };
    }

    [MenuItem("Tools/Hose/Setup Water Connect Point")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        // 끝 커플링(이름 HoseCoupling)만 대상. 시작 커플링(HoseCouplingStart)은 HoseStartCouplingSetup이 담당
        HoseCoupling coupling = null;
        foreach (HoseCoupling c in Object.FindObjectsByType<HoseCoupling>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.name == "HoseCoupling")
                coupling = c;
        }
        if (coupling == null)
        {
            Debug.LogWarning("[HoseConnectSetup] 씬에서 HoseCoupling을 찾지 못했습니다.");
            return false;
        }

        Transform connectPoint = FindConnectPoint();
        if (connectPoint == null)
        {
            Debug.LogWarning("[HoseConnectSetup] 'Water' 아래에서 트리거 콜라이더가 있는 'Body'를 찾지 못했습니다.");
            return false;
        }

        SerializedObject so = new SerializedObject(coupling);
        so.FindProperty("_connectPoint").objectReferenceValue = connectPoint;
        so.FindProperty("_plugPoint").objectReferenceValue = coupling.transform.Find("PlugPoint");
        if (so.FindProperty("_hoseRoot").objectReferenceValue == null)
            so.FindProperty("_hoseRoot").objectReferenceValue = coupling.transform.parent;
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(coupling.gameObject.scene);
        Selection.activeGameObject = coupling.gameObject;
        Debug.Log($"[HoseConnectSetup] HoseCoupling 연결 지점 = '{GetPath(connectPoint)}'. Ctrl+S로 씬을 저장하세요.", coupling);
        return true;
    }

    // Water 아래의 Body 중 트리거 콜라이더가 있는 것 (Water/Body/Body)
    private static Transform FindConnectPoint()
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != "Body" || t.root.name != "Water")
                continue;
            Collider col = t.GetComponent<Collider>();
            if (col != null && col.isTrigger)
                return t;
        }
        return null;
    }

    private static string GetPath(Transform t)
    {
        return t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;
    }
}
