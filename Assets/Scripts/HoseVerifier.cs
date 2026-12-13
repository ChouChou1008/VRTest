using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// 호스 연결 동작을 자동으로 확인하는 테스트 (Play 모드 전용, 메뉴 Tools > Hose > Verify Hose로 실행).
/// 손 대신 커플링을 Velocity Tracking처럼 끌고 가서 연결해 보고, 결과를 [HoseVerify] 로그로 남긴다.
/// 씬에 저장되지 않는 임시 오브젝트로 붙고, 끝나면 Play 모드를 종료한다.
/// </summary>
public class HoseVerifier : MonoBehaviour
{
    private const float DragSpeed = 5f;          // 손으로 끄는 속도 (m/s)
    private const float StillSpeed = 0.05f;      // 이보다 느리면 "멈춤"으로 판정 (m/s)

    private readonly StringBuilder _report = new StringBuilder();
    private int _fail;

    private IEnumerator Start()
    {
        Log("검증 시작");
        HoseCoupling start = FindCoupling("HoseCouplingStart");
        HoseCoupling end = FindCoupling("HoseCoupling");
        if (start == null || end == null || start.ConnectPoint == null || end.ConnectPoint == null)
        {
            Check(false, "커플링 2개와 연결 지점이 모두 있어야 함 " +
                         $"(start={start != null}, end={end != null}, " +
                         $"startPoint={(start != null && start.ConnectPoint != null)}, endPoint={(end != null && end.ConnectPoint != null)})");
            yield return Finish();
            yield break;
        }

        HoseBuilder builder = FindFirstObjectByType<HoseBuilder>();
        List<Rigidbody> segments = new List<Rigidbody>();
        foreach (Rigidbody rb in builder.GetComponentsInChildren<Rigidbody>())
        {
            if (rb.GetComponent<HoseCoupling>() == null)
                segments.Add(rb);
        }
        Rigidbody water = end.ConnectPoint.GetComponentInParent<Rigidbody>();
        XRGrabInteractable waterGrab = water != null ? water.GetComponent<XRGrabInteractable>() : null;

        // 0. 시작 직후 호스가 자리 잡을 때까지
        yield return new WaitForSeconds(2f);
        Log($"마디 {segments.Count}개, 시작 후 2초 평균 속도 {AverageSpeed(segments):0.000} m/s, 늘어남 {end.CurrentStretch:0.00} m");

        // 1. 시작 커플링 → 소방차 Connect
        yield return Drag(start, 8f);
        Check(start.IsConnected, $"시작 커플링이 소방차 '{start.ConnectPoint.name}'에 연결됨");
        Check(start.IsConnected && !start.GetComponent<XRGrabInteractable>().enabled, "연결된 시작 커플링은 잡을 수 없음 (Grab 꺼짐)");

        // 2. 끝 커플링 → Water Body
        yield return Drag(end, 10f);
        Check(end.IsConnected, $"끝 커플링이 '{end.ConnectPoint.root.name}/{end.ConnectPoint.name}'에 연결됨");
        Check(end.IsConnected && !end.GetComponent<XRGrabInteractable>().enabled, "연결된 끝 커플링은 잡을 수 없음 (Grab 꺼짐) → 손은 Water만 잡음");
        Check(waterGrab != null && waterGrab.isActiveAndEnabled, "Water의 XR Grab Interactable이 활성 상태 (잡을 수 있음)");

        // 3. 양쪽 연결 후 가만히 두면 호스가 멈추는지 ("혼자 움직임" 확인)
        Vector3 waterBefore = water != null ? water.position : Vector3.zero;
        yield return new WaitForSeconds(3f);
        float speed = AverageSpeed(segments);
        int sleeping = CountSleeping(segments);
        Check(speed < StillSpeed, $"연결 3초 뒤 호스가 멈춤 (평균 속도 {speed:0.000} m/s, 잠든 마디 {sleeping}/{segments.Count})");
        if (water != null)
        {
            float drift = Vector3.Distance(waterBefore, water.position);
            Check(drift < 0.05f, $"가만히 둔 Water가 호스에 끌려가지 않음 (이동 {drift:0.000} m)");
        }
        Check(end.CurrentStretch < 1.5f, $"호스가 팽팽하지 않음 (늘어남 {end.CurrentStretch:0.00} m)");

        // 4. Water를 들고 2m 옮기기 (손으로 든 것처럼 Kinematic으로 이동)
        if (water != null)
        {
            Transform plug = end.transform.Find("PlugPoint");
            Vector3 dir = (start.transform.position - water.position);
            dir.y = 0f;
            Vector3 target = water.position + dir.normalized * 2f + Vector3.up * 1f;
            bool wasKinematic = water.isKinematic;
            water.isKinematic = true;
            Vector3 from = water.position;
            for (float t = 0f; t < 1f; t += Time.fixedDeltaTime / 1.5f)
            {
                water.MovePosition(Vector3.Lerp(from, target, t));
                yield return new WaitForFixedUpdate();
            }
            yield return new WaitForSeconds(2f);
            float plugGap = plug != null ? Vector3.Distance(plug.position, end.ConnectPoint.position) : 0f;
            Check(end.IsConnected && plugGap < 0.05f, $"Water를 옮겨도 커플링이 Body에 붙어 있음 (간격 {plugGap:0.000} m)");
            Check(end.CurrentStretch < 1.5f, $"Water를 옮긴 뒤 호스가 끊어지지 않음 (늘어남 {end.CurrentStretch:0.00} m)");
            speed = AverageSpeed(segments);
            Check(speed < StillSpeed * 2f, $"옮긴 뒤 2초 지나 호스가 다시 안정됨 (평균 속도 {speed:0.000} m/s)");
            water.isKinematic = wasKinematic;
        }

        yield return Finish();
    }

    /// <summary>손으로 잡고 끄는 것처럼(Velocity Tracking) 커플링을 연결 지점까지 끈다.</summary>
    private IEnumerator Drag(HoseCoupling coupling, float timeout)
    {
        Rigidbody rb = coupling.GetComponent<Rigidbody>();
        Transform plug = coupling.transform.Find("PlugPoint");
        float elapsed = 0f;
        while (!coupling.IsConnected && elapsed < timeout)
        {
            Collider trigger = coupling.ConnectPoint.GetComponent<Collider>();
            Vector3 goal = trigger != null ? trigger.bounds.center : coupling.ConnectPoint.position;
            Vector3 from = plug != null ? plug.position : rb.position;
            Vector3 flat = goal - from;
            flat.y = 0f;
            // 멀리 있을 때는 바닥 물건에 걸리지 않게 위로 들고 이동, 가까워지면 연결 지점으로
            if (flat.magnitude > 0.6f)
                goal += Vector3.up * 1f;

            Vector3 velocity = Vector3.ClampMagnitude((goal - from) / Time.fixedDeltaTime, DragSpeed);
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.zero;
            elapsed += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }
        Log($"'{coupling.name}' 끌기 {elapsed:0.0}초 → 연결 {(coupling.IsConnected ? "됨" : "안 됨")} " +
            $"(남은 거리 {Vector3.Distance(rb.position, coupling.ConnectPoint.position):0.00} m)");
    }

    private IEnumerator Finish()
    {
        string result = _fail == 0 ? "전체 통과" : $"실패 {_fail}개";
        Debug.Log($"[HoseVerify] ===== 결과: {result} =====\n{_report}");
        yield return new WaitForSeconds(0.5f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.ExitPlaymode();
#endif
    }

    private void Check(bool ok, string message)
    {
        if (!ok) _fail++;
        string line = $"{(ok ? "PASS" : "FAIL")}  {message}";
        _report.AppendLine(line);
        Debug.Log($"[HoseVerify] {line}");
    }

    private void Log(string message)
    {
        _report.AppendLine($"      {message}");
        Debug.Log($"[HoseVerify] {message}");
    }

    private static HoseCoupling FindCoupling(string name)
    {
        foreach (HoseCoupling c in FindObjectsByType<HoseCoupling>(FindObjectsSortMode.None))
        {
            if (c.name == name)
                return c;
        }
        return null;
    }

    private static float AverageSpeed(List<Rigidbody> bodies)
    {
        if (bodies.Count == 0) return 0f;
        float sum = 0f;
        foreach (Rigidbody rb in bodies)
            sum += rb.linearVelocity.magnitude;
        return sum / bodies.Count;
    }

    private static int CountSleeping(List<Rigidbody> bodies)
    {
        int n = 0;
        foreach (Rigidbody rb in bodies)
        {
            if (rb.IsSleeping()) n++;
        }
        return n;
    }
}
