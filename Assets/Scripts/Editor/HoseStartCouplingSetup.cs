using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 호스 시작점에도 HoseCoupling(HoseCouplingStart)을 만들고, jarst_fire_truck의 Connect에 연결할 수 있게 한다.
/// 1. 끝 커플링(HoseCoupling)을 복제해 HoseCouplingStart를 만든다 (Joint는 제거: 첫 마디의 Joint가 여기에 연결됨)
/// 2. jarst_fire_truck/Connect의 BoxCollider를 Trigger로 바꾸고, 꽂히는 방향(HoseAttach)을 만든다
/// 3. HoseBuilder의 Start Coupling으로 지정하고 호스를 다시 빌드한다
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Create Start Coupling (Truck)
/// 실행 결과는 씬에 "수정됨" 상태로 남으므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class HoseStartCouplingSetup
{
    private const string DoneKey = "VRTest.HoseStartCouplingSetup.Done.v2";
    private const string StartName = "HoseCouplingStart";
    private const string EndName = "HoseCoupling";
    private const string TruckRootPrefix = "jarst_fire_truck";
    private const string TruckConnectName = "Connect";
    private const string AttachName = "HoseAttach";

    public static bool IsDone => EditorPrefs.GetBool(DoneKey, false);

    [InitializeOnLoadMethod]
    private static void AutoRunOnce()
    {
        if (IsDone)
            return;

        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (Run())
                EditorPrefs.SetBool(DoneKey, true);
        };
    }

    [MenuItem("Tools/Hose/Create Start Coupling (Truck)")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        HoseBuilder builder = Object.FindFirstObjectByType<HoseBuilder>(FindObjectsInactive.Include);
        if (builder == null)
        {
            Debug.LogWarning("[HoseStartSetup] 씬에서 HoseBuilder를 찾지 못했습니다.");
            return false;
        }
        Transform physics = builder.transform;

        Transform end = physics.Find(EndName);
        if (end == null || end.GetComponent<HoseCoupling>() == null)
        {
            Debug.LogWarning($"[HoseStartSetup] HosePhysics 아래에 '{EndName}'이 없습니다. (Tools > Hose > Create Hose Coupling 먼저)");
            return false;
        }

        Transform connect = FindTruckConnect();
        if (connect == null)
        {
            Debug.LogWarning($"[HoseStartSetup] '{TruckRootPrefix}' 아래에서 '{TruckConnectName}'을 찾지 못했습니다.");
            return false;
        }

        Undo.SetCurrentGroupName("Create Start Coupling");
        int group = Undo.GetCurrentGroup();

        // 1. 시작 커플링 (끝 커플링 복제)
        Transform start = physics.Find(StartName);
        if (start == null)
        {
            GameObject clone = Object.Instantiate(end.gameObject, physics);
            Undo.RegisterCreatedObjectUndo(clone, "Create Start Coupling");
            clone.name = StartName;
            start = clone.transform;
        }
        ConfigurableJoint startJoint = start.GetComponent<ConfigurableJoint>();
        if (startJoint != null)
            Undo.DestroyObjectImmediate(startJoint); // 첫 마디의 Joint가 이 커플링에 연결되므로 자체 Joint 불필요

        // 2. 소방차 Connect: Trigger + 꽂히는 방향
        BoxCollider box = connect.GetComponent<BoxCollider>();
        if (box == null)
            box = Undo.AddComponent<BoxCollider>(connect.gameObject);
        Undo.RecordObject(box, "Create Start Coupling");
        box.isTrigger = true;
        Transform attach = connect.Find(AttachName);
        if (attach == null)
        {
            GameObject go = new GameObject(AttachName);
            Undo.RegisterCreatedObjectUndo(go, "Create Start Coupling");
            attach = go.transform;
            attach.SetParent(connect, false);
        }
        // Connect가 소방차의 어느 옆면에 있는지 보고, +Z가 소방차 안쪽(꽂히는 방향)을 향하게 → 호스는 바깥으로 나옴
        Transform truck = connect.root;
        Vector3 local = truck.InverseTransformPoint(connect.position);
        Vector3 inward = truck.TransformDirection(new Vector3(-Mathf.Sign(local.x), 0f, 0f));
        Undo.RecordObject(attach, "Create Start Coupling");
        attach.SetPositionAndRotation(connect.position, Quaternion.LookRotation(inward, Vector3.up));

        // Connect는 소방차 옆판(Cylinder_7 콜라이더)보다 안쪽에 있어서 바깥에서 닿을 수 없다.
        // → 트리거 박스(가로·세로 40cm, 깊이 60cm)를 바깥쪽으로 밀어 옆판 밖으로 튀어나오게 한다.
        Vector3 worldBoxSize = new Vector3(0.6f, 0.4f, 0.4f);           // x = 바깥 방향 깊이
        Vector3 worldCenter = connect.position - inward * 0.4f;           // Connect에서 바깥으로 0.1~0.7m
        Vector3 scale = connect.lossyScale;
        Vector3 localOut = connect.InverseTransformDirection(-inward);
        bool outIsX = Mathf.Abs(localOut.x) > 0.5f;
        box.size = new Vector3(
            (outIsX ? worldBoxSize.x : worldBoxSize.z) / Mathf.Abs(scale.x),
            worldBoxSize.y / Mathf.Abs(scale.y),
            (outIsX ? worldBoxSize.z : worldBoxSize.x) / Mathf.Abs(scale.z));
        box.center = connect.InverseTransformPoint(worldCenter);

        // 3. HoseCoupling 설정
        HoseCoupling coupling = start.GetComponent<HoseCoupling>();
        SerializedObject so = new SerializedObject(coupling);
        so.FindProperty("_connectPoint").objectReferenceValue = connect;
        so.FindProperty("_connectAttach").objectReferenceValue = attach;
        so.FindProperty("_plugPoint").objectReferenceValue = start.Find("PlugPoint");
        so.FindProperty("_hoseRoot").objectReferenceValue = physics;
        so.FindProperty("_connectOnStart").boolValue = false;
        so.ApplyModifiedProperties();

        // 4. HoseBuilder에 지정하고 다시 빌드 (첫 마디가 시작 커플링에 연결됨)
        SerializedObject builderSo = new SerializedObject(builder);
        builderSo.FindProperty("_startCoupling").objectReferenceValue = start.GetComponent<Rigidbody>();
        builderSo.ApplyModifiedProperties();
        bool built = builder.BuildHose();

        Undo.CollapseUndoOperations(group);
        if (!built)
        {
            Debug.LogError("[HoseStartSetup] 호스 빌드에 실패했습니다. 위 에러를 확인하세요.", builder);
            return false;
        }

        EditorSceneManager.MarkSceneDirty(physics.gameObject.scene);
        Selection.activeGameObject = start.gameObject;
        Debug.Log($"[HoseStartSetup] '{StartName}'을 만들고 첫 마디에 연결했습니다. 연결 지점 = '{truck.name}/{connect.name}' " +
                  $"(Trigger, 크기 {Vector3.Scale(box.size, connect.lossyScale)}), 꽂히는 방향 = {inward}. Ctrl+S로 씬을 저장하세요.", start);
        return true;
    }

    private static Transform FindTruckConnect()
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name == TruckConnectName && t.root.name.StartsWith(TruckRootPrefix))
                return t;
        }
        return null;
    }
}
