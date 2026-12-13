using UnityEditor;
using UnityEngine;

/// <summary>
/// Play 모드로 들어가 HoseVerifier(자동 테스트)를 임시로 붙인다. 결과는 Console의 [HoseVerify] 로그.
/// - 시작 커플링 설정(HoseStartCouplingSetup)이 끝난 뒤 한 번 자동 실행된다.
/// - 다시 실행하려면 메뉴 Tools > Hose > Verify Hose (Play)
/// 테스트 오브젝트는 씬에 저장되지 않고, 테스트가 끝나면 Play 모드가 자동으로 꺼진다.
/// </summary>
[InitializeOnLoad]
public static class HoseVerifyRunner
{
    private const string AutoKey = "VRTest.HoseVerifyRunner.Auto.v2";
    private const string PendingKey = "VRTest.HoseVerifyRunner.Pending";

    static HoseVerifyRunner()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;

        if (EditorPrefs.GetBool(AutoKey, false))
            return;

        // 설정 스크립트(delayCall)가 먼저 끝나도록 두 번 미룬다
        EditorApplication.delayCall += () => EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !HoseStartCouplingSetup.IsDone)
                return;
            EditorPrefs.SetBool(AutoKey, true);
            Run();
        };
    }

    [MenuItem("Tools/Hose/Verify Hose (Play)")]
    private static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            AddVerifier();
            return;
        }
        SessionState.SetBool(PendingKey, true);
        Debug.Log("[HoseVerify] Play 모드로 들어가 호스 연결을 자동 확인합니다...");
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false))
            return;
        SessionState.SetBool(PendingKey, false);
        AddVerifier();
    }

    private static void AddVerifier()
    {
        GameObject go = new GameObject("HoseVerifier (Temp)") { hideFlags = HideFlags.DontSave };
        go.AddComponent<HoseVerifier>();
    }
}
