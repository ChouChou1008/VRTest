using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 물줄기가 뒤로 튀는 문제를 고치는 설정을 한 번에 적용한다.
/// 2단계: Water(물총)와 호스를 Equipment 레이어로 옮기고, 물 파티클이 Equipment와 충돌하지 않게 한다.
/// 3단계: 파티클 발사 원판을 노즐 구멍 크기로 줄이고, 발사 지점을 몸체 콜라이더 밖으로 뺀다.
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Fix Water Spray
/// 실행 결과는 씬에 "수정됨" 상태로 남으므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class WaterSprayFixSetup
{
    private const string DoneKey = "VRTest.WaterSprayFixSetup.Done.v2";
    private const float StretchVelocityScale = 0.01f; // 속도 25m/s → 늘림 0.25m
    private const float StretchLengthScale = 1f;
    private const string EquipmentLayerName = "Equipment";
    private const string SpawnPointName = "WaterSpawnPoint";

    private const float NozzleRadius = 0.03f;   // 발사 원판 반지름 (Shape Radius)
    private const float SpawnMargin = 0.03f;    // 몸체 콜라이더 앞면에서 띄울 거리 (Water 로컬 단위)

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

    [MenuItem("Tools/Hose/Fix Water Spray")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        int equipment = LayerMask.NameToLayer(EquipmentLayerName);
        if (equipment < 0)
        {
            Debug.LogWarning($"[WaterSprayFix] '{EquipmentLayerName}' 레이어가 없습니다. Tags and Layers에 추가한 뒤 메뉴로 다시 실행하세요.");
            return false;
        }

        GameObject water = FindRoot("Water");
        if (water == null)
        {
            Debug.LogWarning("[WaterSprayFix] 씬에서 'Water'를 찾지 못했습니다.");
            return false;
        }

        ParticleSystem spray = FindSpray(water.transform);
        if (spray == null)
        {
            Debug.LogWarning($"[WaterSprayFix] Water 아래에서 '{SpawnPointName}'의 Particle System을 찾지 못했습니다.");
            return false;
        }

        Undo.SetCurrentGroupName("Fix Water Spray");
        int group = Undo.GetCurrentGroup();

        // ── 2단계: 레이어 ──
        int changed = SetLayerRecursive(water.transform, equipment, spray.transform);
        HoseBuilder builder = Object.FindFirstObjectByType<HoseBuilder>(FindObjectsInactive.Include);
        Transform hoseSystem = builder != null ? builder.transform.parent : null;
        if (hoseSystem != null)
            changed += SetLayerRecursive(hoseSystem, equipment, null);

        // 손(Interactor)은 Default 레이어만 감지하도록 설정돼 있어서, Equipment도 감지하게 추가 (텔레포트 제외)
        int interactorMasks = AddLayerToHandInteractors(equipment);

        Undo.RecordObject(spray, "Fix Water Spray");
        ParticleSystem.CollisionModule collision = spray.collision;
        collision.collidesWith = collision.collidesWith & ~(1 << equipment);

        // ── 3단계: 발사 원판 크기 / 위치 ──
        ParticleSystem.ShapeModule shape = spray.shape;
        float oldRadius = shape.radius;
        shape.radius = NozzleRadius;
        shape.scale = Vector3.one;

        // Stretched Billboard는 물방울을 진행 방향의 "뒤쪽"으로 (속도 × Velocity Scale)만큼 늘려 그린다.
        // 속도 15~25m/s × 0.1 = 1.5~2.5m → 노즐에서 막 나온 물방울이 물총 뒤로 2m 넘게 그려져 뒤로 쏘는 것처럼 보였다.
        ParticleSystemRenderer sprayRenderer = spray.GetComponent<ParticleSystemRenderer>();
        string stretch = "변경 없음";
        if (sprayRenderer != null && sprayRenderer.renderMode == ParticleSystemRenderMode.Stretch)
        {
            Undo.RecordObject(sprayRenderer, "Fix Water Spray");
            float oldVelocity = sprayRenderer.velocityScale;
            float oldLength = sprayRenderer.lengthScale;
            sprayRenderer.velocityScale = Mathf.Min(sprayRenderer.velocityScale, StretchVelocityScale);
            sprayRenderer.lengthScale = Mathf.Min(sprayRenderer.lengthScale, StretchLengthScale);
            stretch = $"Velocity Scale {oldVelocity:0.###} → {sprayRenderer.velocityScale:0.###}, " +
                      $"Length Scale {oldLength:0.##} → {sprayRenderer.lengthScale:0.##}";
        }

        // 발사 지점을 Water 몸체 콜라이더 앞면보다 조금 앞으로 (파티클은 발사 지점의 +Z로 나간다)
        BoxCollider body = water.GetComponent<BoxCollider>();
        Transform spawn = spray.transform;
        string moved = "그대로";
        if (body != null && spawn.parent == water.transform)
        {
            Vector3 forward = spawn.localRotation * Vector3.forward; // Water 로컬에서 본 발사 방향
            int axis = MaxAxis(forward);
            float sign = Mathf.Sign(forward[axis]);
            float face = body.center[axis] + sign * body.size[axis] * 0.5f; // 발사 방향 쪽 콜라이더 면
            float target = face + sign * SpawnMargin;

            Vector3 p = spawn.localPosition;
            if ((p[axis] - target) * sign < 0f) // 콜라이더 면 + 여유보다 안쪽에 있으면 앞으로 뺀다
            {
                Undo.RecordObject(spawn, "Fix Water Spray");
                float before = p[axis];
                p[axis] = target;
                spawn.localPosition = p;
                moved = $"{"XYZ"[axis]} {before:0.###} → {target:0.###}";
            }
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(water.scene);
        Selection.activeGameObject = spawn.gameObject;

        Debug.Log($"[WaterSprayFix] 레이어 '{EquipmentLayerName}' 적용 {changed}개 (WaterSpawnPoint 제외), " +
                  $"손 Interactor 감지 레이어에 '{EquipmentLayerName}' 추가 {interactorMasks}곳, " +
                  $"파티클 Collides With에서 '{EquipmentLayerName}' 제외, " +
                  $"Shape Radius {oldRadius:0.###} → {NozzleRadius}, Shape Scale → (1,1,1), " +
                  $"WaterSpawnPoint 위치 {moved}, 물방울 늘림 {stretch}. Ctrl+S로 씬을 저장하세요.", spawn);
        return true;
    }

    /// <summary>
    /// XR Origin 아래 손 Interactor/Caster의 감지 레이어(m_PhysicsLayerMask, m_RaycastMask)에 layer를 추가한다.
    /// Default를 감지하던 것만 대상으로 하고, 텔레포트 관련은 건드리지 않는다.
    /// </summary>
    private static int AddLayerToHandInteractors(int layer)
    {
        int count = 0;
        int bit = 1 << layer;
        foreach (Transform root in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (root.parent != null || !root.name.StartsWith("XR Origin"))
                continue;

            foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().Name.Contains("Teleport") || mb.gameObject.name.Contains("Teleport"))
                    continue;

                SerializedObject so = new SerializedObject(mb);
                bool dirty = false;
                foreach (string propName in new[] { "m_PhysicsLayerMask", "m_RaycastMask" })
                {
                    SerializedProperty prop = so.FindProperty(propName);
                    if (prop == null || prop.propertyType != SerializedPropertyType.LayerMask)
                        continue;
                    if ((prop.intValue & 1) == 0 || (prop.intValue & bit) != 0)
                        continue; // Default를 안 보던 것은 제외, 이미 있으면 건너뜀
                    prop.intValue |= bit;
                    dirty = true;
                    count++;
                }
                if (dirty)
                    so.ApplyModifiedProperties();
            }
        }
        return count;
    }

    private static GameObject FindRoot(string name)
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.parent == null && t.name == name)
                return t.gameObject;
        }
        return null;
    }

    private static ParticleSystem FindSpray(Transform water)
    {
        foreach (ParticleSystem ps in water.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (ps.name.Trim() == SpawnPointName)
                return ps;
        }
        return null;
    }

    // except와 그 자식은 레이어를 바꾸지 않는다 (WaterSpawnPoint는 불 판정용 레이어 유지)
    private static int SetLayerRecursive(Transform t, int layer, Transform except)
    {
        if (t == except)
            return 0;

        int count = 0;
        if (t.gameObject.layer != layer)
        {
            Undo.RecordObject(t.gameObject, "Fix Water Spray");
            t.gameObject.layer = layer;
            count++;
        }
        foreach (Transform child in t)
            count += SetLayerRecursive(child, layer, except);
        return count;
    }

    private static int MaxAxis(Vector3 v)
    {
        Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return a.x >= a.y && a.x >= a.z ? 0 : (a.y >= a.z ? 1 : 2);
    }
}
