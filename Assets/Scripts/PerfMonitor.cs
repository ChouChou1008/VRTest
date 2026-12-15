#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// Play 중 3초마다 "프레임 시간을 어디에 쓰는지"를 콘솔에 기록한다. (에디터 / Development Build 전용)
/// 끄려면 메뉴 Tools > Optimize > Toggle Perf Monitor.
/// - GPU 시간이 CPU보다 길면 → 그리는 양(해상도·그림자·파티클·Draw Call)이 원인
/// - Main Thread가 길면 → 아래 항목 중 큰 것이 원인
/// </summary>
public class PerfMonitor : MonoBehaviour
{
    public const string PrefKey = "VRTest.PerfMonitor.Enabled.v2";
    private const float Interval = 3f;

    private struct Entry
    {
        public string Label;
        public ProfilerRecorder Recorder;
        public double Sum;
        public double Max;
    }

    private readonly List<Entry> _times = new List<Entry>();
    private ProfilerRecorder _batches, _setPass, _drawCalls, _triangles, _gcAlloc;
    private readonly FrameTiming[] _timing = new FrameTiming[1];
    private double _gpuSum, _cpuMainSum, _cpuRenderSum, _frameSum, _frameMax;
    private int _gpuSamples;
    private int _frames;
    private float _timer;
    private int _report;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
#if UNITY_EDITOR
        if (!UnityEditor.EditorPrefs.GetBool(PrefKey, true))
            return;
#endif
        GameObject go = new GameObject("[PerfMonitor]");
        go.hideFlags = HideFlags.DontSave;
        DontDestroyOnLoad(go);
        go.AddComponent<PerfMonitor>();
    }

    private void OnEnable()
    {
        Add("에디터 자체 (EditorLoop)", ProfilerCategory.Internal, "EditorLoop");
        Add("스크립트 Update", ProfilerCategory.Scripts, "Update.ScriptRunBehaviourUpdate");
        Add("스크립트 LateUpdate", ProfilerCategory.Scripts, "PreLateUpdate.ScriptRunBehaviourLateUpdate");
        Add("스크립트 FixedUpdate", ProfilerCategory.Scripts, "FixedUpdate.ScriptRunBehaviourFixedUpdate");
        Add("물리 (PhysicsFixedUpdate)", ProfilerCategory.Physics, "FixedUpdate.PhysicsFixedUpdate");
        Add("파티클 시작", ProfilerCategory.Particles, "PreLateUpdate.ParticleSystemBeginUpdateAll");
        Add("파티클 끝", ProfilerCategory.Particles, "PostLateUpdate.ParticleSystemEndUpdateAll");
        Add("XR 입력/트래킹", ProfilerCategory.Internal, "EarlyUpdate.XRUpdate");
        Add("렌더링 준비 (Main)", ProfilerCategory.Render, "PostLateUpdate.FinishFrameRendering");
        Add("GPU 대기 (Present)", ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread");
        Add("렌더 스레드 대기", ProfilerCategory.Render, "Gfx.WaitForRenderThread");
        Add("XR 프레임 대기", ProfilerCategory.Internal, "XR.WaitForGPU");
        Add("GC", ProfilerCategory.Memory, "GC.Collect");

        _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        _drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        _gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
    }

    private void OnDisable()
    {
        foreach (Entry e in _times) e.Recorder.Dispose();
        _times.Clear();
        _batches.Dispose(); _setPass.Dispose(); _drawCalls.Dispose(); _triangles.Dispose(); _gcAlloc.Dispose();
    }

    private void Add(string label, ProfilerCategory category, string marker)
    {
        _times.Add(new Entry
        {
            Label = label,
            Recorder = ProfilerRecorder.StartNew(category, marker, 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame),
        });
    }

    private void Update()
    {
        double frameMs = Time.unscaledDeltaTime * 1000.0;
        _frameSum += frameMs;
        if (frameMs > _frameMax) _frameMax = frameMs;
        _frames++;

        for (int i = 0; i < _times.Count; i++)
        {
            Entry e = _times[i];
            if (!e.Recorder.Valid) continue;
            double ms = e.Recorder.LastValue / 1e6;
            e.Sum += ms;
            if (ms > e.Max) e.Max = ms;
            _times[i] = e;
        }

        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0)
        {
            _gpuSum += _timing[0].gpuFrameTime;
            _cpuMainSum += _timing[0].cpuMainThreadFrameTime;
            _cpuRenderSum += _timing[0].cpuRenderThreadFrameTime;
            _gpuSamples++;
        }

        _timer += Time.unscaledDeltaTime;
        if (_timer >= Interval)
            Report();
    }

    private void Report()
    {
        int n = Mathf.Max(1, _frames);
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"[PerfMonitor #{++_report}] 평균 {_frameSum / n:0.0}ms ({1000.0 / (_frameSum / n):0} fps), 최악 {_frameMax:0.0}ms");

        if (_gpuSamples > 0)
            sb.AppendLine($"  GPU {_gpuSum / _gpuSamples:0.0}ms | CPU Main {_cpuMainSum / _gpuSamples:0.0}ms | CPU Render {_cpuRenderSum / _gpuSamples:0.0}ms");
        else
            sb.AppendLine("  GPU 시간: 측정 불가 (Player Settings > Frame Timing Stats 확인)");

        _times.Sort((a, b) => b.Sum.CompareTo(a.Sum));
        for (int i = 0; i < _times.Count; i++)
        {
            Entry e = _times[i];
            if (e.Recorder.Valid && e.Sum > 0)
                sb.AppendLine($"  {e.Label,-24} 평균 {e.Sum / n:0.00}ms  최대 {e.Max:0.00}ms");
            e.Sum = 0; e.Max = 0;
            _times[i] = e;
        }

        sb.AppendLine($"  Batches {_batches.LastValue} | SetPass {_setPass.LastValue} | DrawCalls {_drawCalls.LastValue} | Tris {_triangles.LastValue / 1000}k | GC {_gcAlloc.LastValue / 1024}KB/frame");

        // 씬 상태
        int psCount = 0, particles = 0;
        foreach (ParticleSystem ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
        {
            if (!ps.isPlaying) continue;
            psCount++;
            particles += ps.particleCount;
        }
        int awake = 0, bodies = 0;
        foreach (Rigidbody rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
        {
            bodies++;
            if (!rb.IsSleeping() && !rb.isKinematic) awake++;
        }
        sb.Append($"  파티클 시스템 {psCount}개 재생 중 / 파티클 {particles}개 | Rigidbody {bodies}개 중 깨어 있음 {awake}개 | Fixed {Time.fixedDeltaTime * 1000f:0.0}ms");

        Debug.Log(sb.ToString(), this);

        _frameSum = _frameMax = 0;
        _gpuSum = _cpuMainSum = _cpuRenderSum = 0;
        _gpuSamples = 0;
        _frames = 0;
        _timer = 0f;
    }
}
#endif
