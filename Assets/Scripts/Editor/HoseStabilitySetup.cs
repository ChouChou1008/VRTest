using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 호스 마디가 벌어져 보이는 문제를 줄이는 설정을 한 번에 적용한다.
/// 1. Physics Solver Type → Temporal Gauss Seidel (긴 관절 사슬에 강함)
/// 2. Fixed Timestep → 1/72초 (VR 화면 주기에 맞춰 물리를 더 자주 계산)
/// 3. HoseBuilder Solver Iterations → 20
/// 4. 마디 캡슐 MeshRenderer 끄기 (보이는 호스는 HoseVisual 튜브)
/// - 스크립트 컴파일 후 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Apply Hose Stability Settings
/// 씬 변경은 Ctrl+S로 저장해야 한다. (Project Settings는 자동 저장됨)
/// </summary>
public static class HoseStabilitySetup
{
    private const string DoneKey = "VRTest.HoseStabilitySetup.Done.v1";
    private const int SolverIterations = 20;
    private const float FixedTimestep = 1f / 72f;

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

    [MenuItem("Tools/Hose/Apply Hose Stability Settings")]
    private static void RunFromMenu()
    {
        Run();
    }

    private static bool Run()
    {
        // 1. Solver Type (Project Settings > Physics > Solver Type)
        Object[] dynamics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
        if (dynamics.Length > 0)
        {
            SerializedObject so = new SerializedObject(dynamics[0]);
            SerializedProperty solver = so.FindProperty("m_SolverType");
            if (solver != null)
            {
                solver.intValue = 1; // 0 = Projected Gauss Seidel, 1 = Temporal Gauss Seidel
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // 2. Fixed Timestep (Project Settings > Time)
        Object[] time = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset");
        if (time.Length > 0)
        {
            SerializedObject so = new SerializedObject(time[0]);
            SerializedProperty step = so.FindProperty("Fixed Timestep");
            if (step != null && step.propertyType == SerializedPropertyType.Float)
            {
                step.floatValue = FixedTimestep;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        Time.fixedDeltaTime = FixedTimestep;

        // 3, 4. HoseBuilder
        HoseBuilder builder = Object.FindFirstObjectByType<HoseBuilder>(FindObjectsInactive.Include);
        if (builder == null)
        {
            Debug.LogWarning("[HoseStabilitySetup] 씬에서 HoseBuilder를 찾지 못해 물리 설정만 적용했습니다.");
            return false;
        }

        Undo.SetCurrentGroupName("Hose Stability Settings");
        SerializedObject builderSo = new SerializedObject(builder);
        builderSo.FindProperty("_solverIterations").intValue = SolverIterations;
        builderSo.FindProperty("_hideSegmentMeshes").boolValue = true;
        builderSo.ApplyModifiedProperties();

        int hidden = 0;
        Transform generated = builder.transform.Find("Segments (Generated)");
        if (generated != null)
        {
            foreach (MeshRenderer r in generated.GetComponentsInChildren<MeshRenderer>(true))
            {
                Undo.RecordObject(r, "Hose Stability Settings");
                r.enabled = false;
                hidden++;
            }
        }

        EditorSceneManager.MarkSceneDirty(builder.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"[HoseStabilitySetup] Solver = Temporal Gauss Seidel, Fixed Timestep = {FixedTimestep:0.0000}s, " +
                  $"Solver Iterations = {SolverIterations}, 마디 캡슐 {hidden}개 숨김. Ctrl+S로 씬을 저장하세요.", builder);
        return true;
    }
}
