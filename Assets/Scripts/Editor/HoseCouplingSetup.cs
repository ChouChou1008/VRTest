using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// HosePhysics 아래에 HoseCoupling(호스 끝 연결구)을 만들고, 호스를 다시 빌드해서 마지막 마디에 연결한다.
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Create Hose Coupling
/// 실행 결과는 씬에 "수정됨" 상태로 남으므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class HoseCouplingSetup
{
    private const string DoneKey = "VRTest.HoseCouplingSetup.Done.v4";
    private const int SegmentCount = 40;
    private static readonly Vector3 BuildDirection = new Vector3(0.5f, 0f, 1f);
    private const string CouplingName = "HoseCoupling";
    private const string SocketLayerName = "WaterBody"; // Water/Body/Body 소켓과 같은 Interaction Layer
    private const string TemplatePrefabPath = "Assets/Segment_01.prefab";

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

    [MenuItem("Tools/Hose/Create Hose Coupling")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        HoseBuilder builder = Object.FindFirstObjectByType<HoseBuilder>(FindObjectsInactive.Include);
        if (builder == null)
        {
            Debug.LogWarning("[HoseCouplingSetup] 씬에서 HoseBuilder를 찾지 못했습니다.");
            return false;
        }

        Transform physics = builder.transform;

        Undo.SetCurrentGroupName("Create Hose Coupling");
        int group = Undo.GetCurrentGroup();

        // 1. 오브젝트 (없으면 원기둥으로 생성: 길이 0.2m, 지름 0.14m)
        Transform existing = physics.Find(CouplingName);
        GameObject coupling;
        if (existing != null)
        {
            coupling = existing.gameObject;
        }
        else
        {
            coupling = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // CapsuleCollider 포함
            Undo.RegisterCreatedObjectUndo(coupling, "Create Hose Coupling");
            coupling.name = CouplingName;
            coupling.transform.SetParent(physics, false);
            coupling.transform.localScale = new Vector3(0.14f, 0.1f, 0.14f);
        }

        // 2. Rigidbody
        Rigidbody rb = GetOrAdd<Rigidbody>(coupling);
        Undo.RecordObject(rb, "Create Hose Coupling");
        rb.mass = 1f;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 2f;
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        // 3. ConfigurableJoint: 뒤쪽 끝(로컬 -Y)을 마지막 마디에 연결 (나머지는 HoseBuilder가 설정)
        ConfigurableJoint joint = GetOrAdd<ConfigurableJoint>(coupling);
        Undo.RecordObject(joint, "Create Hose Coupling");
        joint.anchor = new Vector3(0f, -1f, 0f);

        // 4. PlugPoint: 소켓에 끼워질 앞쪽 끝. +Z(파란 화살표)가 커플링 바깥 방향을 향함
        Transform plug = coupling.transform.Find("PlugPoint");
        if (plug == null)
        {
            GameObject plugGo = new GameObject("PlugPoint");
            Undo.RegisterCreatedObjectUndo(plugGo, "Create Hose Coupling");
            plug = plugGo.transform;
            plug.SetParent(coupling.transform, false);
        }
        plug.localPosition = new Vector3(0f, 1f, 0f);
        plug.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        // 5. XR Grab Interactable
        XRGrabInteractable grab = GetOrAdd<XRGrabInteractable>(coupling);
        SerializedObject grabSo = new SerializedObject(grab);
        grabSo.FindProperty("m_MovementType").enumValueIndex = (int)XRBaseInteractable.MovementType.VelocityTracking;
        grabSo.FindProperty("m_ThrowOnDetach").boolValue = false;
        grabSo.FindProperty("m_UseDynamicAttach").boolValue = true; // 손은 잡은 위치 그대로, 소켓은 PlugPoint 기준
        grabSo.FindProperty("m_AttachTransform").objectReferenceValue = plug;
        int layerBits = InteractionLayerMask.GetMask(SocketLayerName);
        if (layerBits != 0)
            grabSo.FindProperty("m_InteractionLayers.m_Bits").intValue = layerBits;
        else
            Debug.LogWarning($"[HoseCouplingSetup] Interaction Layer '{SocketLayerName}'가 없어 레이어를 설정하지 않았습니다.");
        grabSo.ApplyModifiedProperties();

        // 6. HoseCoupling
        HoseCoupling hoseCoupling = GetOrAdd<HoseCoupling>(coupling);
        SerializedObject couplingSo = new SerializedObject(hoseCoupling);
        couplingSo.FindProperty("_hoseRoot").objectReferenceValue = physics;
        couplingSo.ApplyModifiedProperties();

        // 7. HoseBuilder의 Nozzle로 지정하고 호스를 다시 빌드 (마지막 마디에 연결, 튜브도 커플링까지 이어짐)
        SerializedObject builderSo = new SerializedObject(builder);
        builderSo.FindProperty("_nozzle").objectReferenceValue = rb;
        // 앵커 → 바닥 → Water 소켓까지 호스 경로가 약 17m라서 여유 있게 20m (0.5m × 40)
        if (builderSo.FindProperty("_segmentCount").intValue < SegmentCount)
            builderSo.FindProperty("_segmentCount").intValue = SegmentCount;
        // 곧게(+Z) 만들면 시작할 때 호스가 Water를 관통하므로 대각선으로 생성 (Water, Box, Car를 피하는 방향)
        builderSo.FindProperty("_direction").vector3Value = BuildDirection;

        // 씬의 원본 Segment가 없어졌으면 Assets/Segment_01.prefab을 템플릿으로 사용
        SerializedProperty templateProp = builderSo.FindProperty("_segmentTemplate");
        if (templateProp.objectReferenceValue == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePrefabPath);
            ConfigurableJoint prefabJoint = prefab != null ? prefab.GetComponent<ConfigurableJoint>() : null;
            if (prefabJoint == null)
            {
                Debug.LogError($"[HoseCouplingSetup] HoseBuilder의 Segment Template이 비어 있고 {TemplatePrefabPath}도 없습니다. " +
                               "Segment Template을 연결한 뒤 메뉴 Tools > Hose > Create Hose Coupling을 다시 실행하세요.", builder);
                builderSo.ApplyModifiedProperties();
                Undo.CollapseUndoOperations(group);
                return false;
            }
            templateProp.objectReferenceValue = prefabJoint;
        }
        builderSo.ApplyModifiedProperties();
        bool built = builder.BuildHose();

        Undo.CollapseUndoOperations(group);
        if (!built)
        {
            Debug.LogError("[HoseCouplingSetup] 호스 빌드에 실패해서 커플링이 연결되지 않았습니다. 위 에러를 확인하세요.", builder);
            return false;
        }
        EditorSceneManager.MarkSceneDirty(coupling.scene);
        Selection.activeGameObject = coupling;

        Debug.Log("[HoseCouplingSetup] HoseCoupling을 만들고 호스 끝에 연결했습니다. " +
                  $"Interaction Layer: {SocketLayerName}. Ctrl+S로 씬을 저장하세요.", coupling);
        return true;
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }
}
