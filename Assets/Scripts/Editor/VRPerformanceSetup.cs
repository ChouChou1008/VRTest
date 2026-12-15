using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>
/// VR 프레임 저하 대응 설정을 한 번에 적용한다. 메뉴: Tools > Optimize > ...
/// 1. PC_RPAsset / PC_Renderer : SSAO 끔, Opaque Texture 끔, 그림자 가볍게
/// 2. German Town 프리팹 : Static(배칭 + 가려짐 처리) 켜기
/// 3. German Town 작은 소품 : Mesh Collider → Box/Capsule, 물 파티클 충돌 레이어 줄이기
/// 4. 호스 : Solver Iterations 20 → 10, 튜브 재생성 30 → 15회/초
/// 씬 변경(3의 파티클, 4)은 열려 있는 씬에 적용되므로 Ctrl+S로 저장해야 한다.
/// </summary>
public static class VRPerformanceSetup
{
    private const string RPAssetPath = "Assets/Settings/PC_RPAsset.asset";
    private const string RendererPath = "Assets/Settings/PC_Renderer.asset";
    private const string TownPrefabFolder = "Assets/Imports/German Town Stylized/PREFABS";

    // 이보다 큰(가장 긴 변, m) 메시는 Mesh Collider를 유지 (건물·바닥판처럼 플레이어가 정확히 닿아야 하는 것)
    private const float KeepMeshColliderSize = 4f;

    private const int HoseSolverIterations = 10;
    private const float HoseRebuildFrequency = 15f;

    [MenuItem("Tools/Optimize/Apply All VR Performance Fixes (1-4)")]
    private static void ApplyAll()
    {
        StringBuilder log = new StringBuilder("[VRPerformance] 적용 결과\n");
        ApplyRenderSettings(log);
        ApplyTownPrefabs(log);
        ApplyParticleCollision(log);
        ApplyHose(log);
        AssetDatabase.SaveAssets();
        Debug.Log(log.Append("\n열려 있는 씬은 Ctrl+S로 저장하세요.").ToString());
    }

    // ───────────────────────── 1. 렌더링 ─────────────────────────

    [MenuItem("Tools/Optimize/1. Render Settings (PC_RPAsset)")]
    private static void ApplyRenderSettingsMenu() => LogOne(ApplyRenderSettings);

    private static void ApplyRenderSettings(StringBuilder log)
    {
        var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RPAssetPath);
        if (rp == null)
        {
            log.AppendLine($"1. {RPAssetPath}를 찾지 못함");
            return;
        }

        SerializedObject so = new SerializedObject(rp);
        SetInt(so, "m_RequireOpaqueTexture", 0);              // 화면 복사 끔 (열 왜곡 이펙트는 굴절 없이 보임)
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetInt(so, "m_ShadowCascadeCount", 1);
        SetFloat(so, "m_ShadowDistance", 30f);                 // 1단계에서는 거리를 줄여야 그림자가 덜 뭉개짐
        SetInt(so, "m_SoftShadowsSupported", 0);
        SetInt(so, "m_AdditionalLightShadowsSupported", 0);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rp);

        int ssao = 0;
        foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(RendererPath))
        {
            if (sub is ScriptableRendererFeature feature && feature.GetType().Name == "ScreenSpaceAmbientOcclusion" && feature.isActive)
            {
                feature.SetActive(false);
                EditorUtility.SetDirty(feature);
                ssao++;
            }
        }
        var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
        if (rendererData != null)
            EditorUtility.SetDirty(rendererData);

        log.AppendLine($"1. 렌더링: Opaque Texture 끔, 그림자 1024/1단계/30m, Soft·보조광 그림자 끔, SSAO {ssao}개 끔");
    }

    // ───────────────────────── 2, 3. German Town 프리팹 ─────────────────────────

    [MenuItem("Tools/Optimize/2+3. Town Prefabs (Static + Simple Colliders)")]
    private static void ApplyTownPrefabsMenu() => LogOne(ApplyTownPrefabs);

    private static void ApplyTownPrefabs(StringBuilder log)
    {
        const StaticEditorFlags flags = StaticEditorFlags.BatchingStatic
                                      | StaticEditorFlags.OccluderStatic
                                      | StaticEditorFlags.OccludeeStatic
                                      | StaticEditorFlags.ReflectionProbeStatic;

        int prefabs = 0, boxes = 0, capsules = 0, kept = 0;
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { TownPrefabFolder });
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                EditorUtility.DisplayProgressBar("Town Prefabs", path, (float)i / guids.Length);

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // 움직이는 물체(Rigidbody, 애니메이터)는 건드리지 않는다
                    if (root.GetComponentInChildren<Rigidbody>(true) != null || root.GetComponentInChildren<Animator>(true) != null)
                        continue;

                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);

                    bool isBuilding = path.Contains("/Buildings/");
                    bool isNature = path.Contains("/Nature/");
                    foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true))
                    {
                        Mesh mesh = mc.sharedMesh;
                        if (mesh == null || isBuilding || mc.isTrigger)
                        {
                            kept++;
                            continue;
                        }

                        Bounds b = mesh.bounds;
                        Vector3 worldSize = Vector3.Scale(b.size, Abs(mc.transform.lossyScale));
                        if (Mathf.Max(worldSize.x, worldSize.y, worldSize.z) > KeepMeshColliderSize)
                        {
                            kept++;
                            continue;
                        }

                        GameObject go = mc.gameObject;
                        PhysicsMaterial mat = mc.sharedMaterial;
                        Object.DestroyImmediate(mc, true);

                        if (isNature)
                        {
                            // 나무: 줄기 정도 굵기의 세로 캡슐 (넓은 잎 부분이 바닥까지 막지 않게)
                            CapsuleCollider cap = go.AddComponent<CapsuleCollider>();
                            cap.direction = 1;
                            cap.center = b.center;
                            cap.height = b.size.y;
                            cap.radius = Mathf.Max(0.05f, Mathf.Min(b.size.x, b.size.z) * 0.15f);
                            cap.sharedMaterial = mat;
                            capsules++;
                        }
                        else
                        {
                            BoxCollider box = go.AddComponent<BoxCollider>();
                            box.center = b.center;
                            box.size = b.size;
                            box.sharedMaterial = mat;
                            boxes++;
                        }
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    prefabs++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        log.AppendLine($"2. Static 적용 프리팹 {prefabs}개");
        log.AppendLine($"3. 콜라이더: Box {boxes}개, Capsule(나무) {capsules}개로 교체, Mesh Collider 유지 {kept}개 (건물·{KeepMeshColliderSize}m 초과)");
    }

    // ───────────────────────── 3. 파티클 충돌 레이어 ─────────────────────────

    [MenuItem("Tools/Optimize/3b. Particle Collision Layers (Open Scenes)")]
    private static void ApplyParticleCollisionMenu() => LogOne(ApplyParticleCollision);

    private static void ApplyParticleCollision(StringBuilder log)
    {
        // 물방울이 부딪힐 필요 없는 레이어 제외
        int exclude = 0;
        foreach (string layer in new[] { "TransparentFX", "Ignore Raycast", "UI", "Equipment" })
        {
            int idx = LayerMask.NameToLayer(layer);
            if (idx >= 0) exclude |= 1 << idx;
        }
        // 'Water' 레이어가 4번과 7번 두 개라 이름으로는 하나만 찾힘 → 번호로 둘 다 제외
        exclude |= (1 << 4) | (1 << 7);

        int changed = 0;
        foreach (ParticleSystem ps in FindInOpenScenes<ParticleSystem>())
        {
            var col = ps.collision;
            if (!col.enabled || col.type != ParticleSystemCollisionType.World)
                continue;

            Undo.RecordObject(ps, "Particle Collision Layers");
            col.collidesWith = col.collidesWith & ~exclude;
            col.maxCollisionShapes = Mathf.Min(col.maxCollisionShapes, 64);
            col.enableDynamicColliders = false;   // 움직이는 콜라이더(호스 마디·손 등)와는 충돌 계산 안 함
            EditorUtility.SetDirty(ps);
            MarkDirty(ps);
            changed++;
        }
        log.AppendLine($"3. 파티클 충돌: World 충돌 파티클 {changed}개 - UI/Water/Equipment 등 레이어 제외, 움직이는 콜라이더 제외, 최대 충돌 대상 64");
    }

    // ───────────────────────── 4. 호스 ─────────────────────────

    [MenuItem("Tools/Optimize/4. Hose (Open Scenes)")]
    private static void ApplyHoseMenu() => LogOne(ApplyHose);

    private static void ApplyHose(StringBuilder log)
    {
        int builders = 0, extrudes = 0;
        foreach (HoseBuilder builder in FindInOpenScenes<HoseBuilder>())
        {
            SerializedObject so = new SerializedObject(builder);
            so.FindProperty("_solverIterations").intValue = HoseSolverIterations;
            so.ApplyModifiedProperties();
            MarkDirty(builder);
            builders++;
        }
        foreach (SplineExtrude extrude in FindInOpenScenes<SplineExtrude>())
        {
            SerializedObject so = new SerializedObject(extrude);
            SerializedProperty freq = so.FindProperty("m_RebuildFrequency");
            if (freq != null && freq.intValue > HoseRebuildFrequency)
            {
                freq.intValue = (int)HoseRebuildFrequency;
                so.ApplyModifiedProperties();
                MarkDirty(extrude);
                extrudes++;
            }
        }
        log.AppendLine($"4. 호스: Solver Iterations {HoseSolverIterations} ({builders}개), 튜브 재생성 {HoseRebuildFrequency}회/초 ({extrudes}개)");
    }

    // ───────────────────────── 5. 해상도 / HDR ─────────────────────────

    [MenuItem("Tools/Optimize/5. Render Scale 0.8 + HDR Off (PC_RPAsset)")]
    private static void ApplyResolutionMenu()
    {
        var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RPAssetPath);
        if (rp == null)
        {
            Debug.LogError($"[VRPerformance] {RPAssetPath}를 찾지 못했습니다.");
            return;
        }
        Undo.RecordObject(rp, "Render Scale + HDR");
        rp.renderScale = 0.8f;        // 한쪽 눈 1824x1872 → 약 1459x1498 (픽셀 수 64%)
        rp.supportsHDR = false;       // 카메라 Post Processing을 안 쓰므로 HDR 버퍼가 필요 없음
        EditorUtility.SetDirty(rp);
        AssetDatabase.SaveAssets();
        Debug.Log("[VRPerformance] Render Scale 0.8, HDR 끔. 흐릿하면 0.9로 올리세요.");
    }

    // ───────────────────────── 6. 그래픽 API ─────────────────────────

    /// <summary>
    /// Windows 그래픽 API를 DirectX 11로 고정. Quest Link + 에디터 Play에서 DX12보다 CPU 부담이 적다.
    /// 적용하면 Unity가 에디터 재시작을 묻는다.
    /// </summary>
    [MenuItem("Tools/Optimize/6. Use DirectX 11 on Windows (restart)")]
    private static void UseDx11Menu()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        Debug.Log("[VRPerformance] Windows 그래픽 API = Direct3D11. 에디터를 재시작하세요.");
    }

    // ───────────────────────── 측정 ─────────────────────────

    [MenuItem("Tools/Optimize/Toggle Perf Monitor")]
    private static void TogglePerfMonitor()
    {
        bool on = !EditorPrefs.GetBool(PerfMonitor.PrefKey, true);
        EditorPrefs.SetBool(PerfMonitor.PrefKey, on);
        Debug.Log($"[VRPerformance] Perf Monitor {(on ? "켜짐" : "꺼짐")} (다음 Play부터 적용)");
    }

    // ───────────────────────── 공통 ─────────────────────────

    private static void LogOne(System.Action<StringBuilder> action)
    {
        StringBuilder log = new StringBuilder("[VRPerformance] ");
        action(log);
        AssetDatabase.SaveAssets();
        Debug.Log(log.ToString());
    }

    private static List<T> FindInOpenScenes<T>() where T : Component
    {
        List<T> result = new List<T>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
                result.AddRange(root.GetComponentsInChildren<T>(true));
        }
        return result;
    }

    private static void MarkDirty(Component c)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private static void SetInt(SerializedObject so, string name, int value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p == null) return;
        if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0;
        else p.intValue = value;
    }

    private static void SetFloat(SerializedObject so, string name, float value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.floatValue = value;
    }
}
