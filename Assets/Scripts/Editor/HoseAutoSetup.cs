using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 열려 있는 씬에서 HoseSystem을 찾아 HoseBuilder를 설정하고 20마디 호스를 만든다.
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Build 20 Segment Hose
/// 실행 결과는 씬에 "수정됨" 상태로 남으므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class HoseAutoSetup
{
    private const string DoneKey = "VRTest.HoseAutoSetup.Done";
    private const int SegmentCount = 20;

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

    [MenuItem("Tools/Hose/Build 20 Segment Hose")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        // 마디 템플릿(Joint + CapsuleCollider가 있는 자식)을 가진 HosePhysics 찾기
        Transform physics = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t.name == "HosePhysics")
            .FirstOrDefault(t => FindTemplate(t) != null);

        if (physics == null)
        {
            Debug.LogWarning("[HoseAutoSetup] Segment(ConfigurableJoint + CapsuleCollider)를 가진 HosePhysics를 찾지 못했습니다.");
            return false;
        }

        Transform system = physics.parent;
        Transform anchorT = system != null ? system.Find("HoseAnchor") : null;
        Rigidbody anchor = anchorT != null ? anchorT.GetComponent<Rigidbody>() : null;
        if (anchor == null)
        {
            Debug.LogWarning("[HoseAutoSetup] HosePhysics 옆에 Rigidbody가 있는 HoseAnchor가 없습니다.", physics);
            return false;
        }

        Undo.SetCurrentGroupName("Build 20 Segment Hose");
        int group = Undo.GetCurrentGroup();

        ConfigurableJoint template = FindTemplate(physics);

        // 템플릿 외의 예전 수동 마디(Segment_02, 03 ...) 삭제
        foreach (ConfigurableJoint old in physics.GetComponentsInChildren<ConfigurableJoint>(true)
                     .Where(j => j != template && j.transform.parent == physics
                                 && j.GetComponent<HoseCoupling>() == null).ToArray())
        {
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        // HoseVisual + HoseSplineUpdater
        HoseSplineUpdater visual = null;
        Transform visualT = system.Find("HoseVisual");
        if (visualT != null)
        {
            visual = visualT.GetComponent<HoseSplineUpdater>();
            if (visual == null)
                visual = Undo.AddComponent<HoseSplineUpdater>(visualT.gameObject);
        }

        // HoseBuilder 설정
        HoseBuilder builder = physics.GetComponent<HoseBuilder>();
        if (builder == null)
            builder = Undo.AddComponent<HoseBuilder>(physics.gameObject);

        SerializedObject so = new SerializedObject(builder);
        so.FindProperty("_anchor").objectReferenceValue = anchor;
        so.FindProperty("_segmentTemplate").objectReferenceValue = template;
        so.FindProperty("_visual").objectReferenceValue = visual;
        so.FindProperty("_segmentCount").intValue = SegmentCount;
        so.ApplyModifiedProperties();

        builder.BuildHose();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(physics.gameObject.scene);
        Selection.activeGameObject = physics.gameObject;

        Debug.Log($"[HoseAutoSetup] '{system.name}/{physics.name}'에 {SegmentCount}마디 호스를 만들었습니다. " +
                  $"HoseVisual 연결: {(visual != null ? "OK" : "없음")}. Ctrl+S로 씬을 저장하세요.", physics);
        return true;
    }

    private static ConfigurableJoint FindTemplate(Transform physics)
    {
        // 직접 자식 중 Joint + CapsuleCollider를 가진 첫 마디 (이전 빌드로 숨겨진 것 포함)
        foreach (Transform child in physics)
        {
            ConfigurableJoint joint = child.GetComponent<ConfigurableJoint>();
            if (joint != null && child.GetComponent<CapsuleCollider>() != null
                && child.GetComponent<HoseCoupling>() == null)
                return joint;
        }
        return null;
    }
}
