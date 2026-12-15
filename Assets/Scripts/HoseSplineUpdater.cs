using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// 호스 마디(Transform) 위치를 따라 튜브 메시를 그린다.
///
/// - 에디터(Play 전): 기존처럼 SplineContainer의 점만 맞춰 둔다 (SplineExtrude가 씬 뷰에 미리보기를 그림)
/// - Play 중: SplineExtrude를 끄고, 마디 위치로 튜브 메시를 직접 갱신한다.
///   SplineExtrude는 갱신할 때마다 곡선 길이·방향을 처음부터 다시 계산하고 메모리를 할당해서
///   호스를 잡고 움직이면 프레임이 크게 떨어진다. 직접 만들면 할당 없이 정점만 다시 쓴다.
/// </summary>
public class HoseSplineUpdater : MonoBehaviour
{
    [SerializeField] private SplineContainer _container;

    [SerializeField] private List<Transform> _points = new List<Transform>();

    [Header("튜브 (Play 중)")]
    [Tooltip("튜브 반지름. 0 이하이면 SplineExtrude의 Radius를 쓴다")]
    [SerializeField] private float _radius = 0f;
    [Tooltip("둘레 분할 수. 0 이하이면 SplineExtrude의 Sides를 쓴다")]
    [SerializeField] private int _sides = 0;
    [Tooltip("마디 하나를 몇 조각으로 나눠 부드럽게 그릴지")]
    [SerializeField, Range(1, 8)] private int _subdivisions = 3;
    [Tooltip("텍스처가 길이 방향으로 1번 반복되는 거리 (m)")]
    [SerializeField] private float _uvLength = 0.5f;

    private Mesh _mesh;
    private Vector3[] _vertices;
    private Vector3[] _normals;
    private Vector2[] _uvs;
    private Vector3[] _centers;      // 각 고리의 중심 (로컬)
    private Vector3[] _local;        // 마디 위치 (로컬)
    private Vector3[] _lastWorld;    // 지난 프레임의 마디 위치 (안 움직이면 갱신 생략)
    private bool _runtimeMesh;

    private const float MinMoveSqr = 0.0005f * 0.0005f; // 0.5mm

    // 컴포넌트를 처음 붙이거나 Reset할 때 같은 오브젝트의 SplineContainer를 자동으로 연결
    private void Reset()
    {
        _container = GetComponent<SplineContainer>();
    }

    private void Awake()
    {
        if (_container == null)
            _container = GetComponent<SplineContainer>();
    }

    private void Start()
    {
        _runtimeMesh = Application.isPlaying && SetupRuntimeMesh();
    }

    public void SetPoints(List<Transform> points)
    {
        _points = points;
        if (_runtimeMesh)
            _runtimeMesh = SetupRuntimeMesh();
    }

    private void LateUpdate()
    {
        if (_points == null || _points.Count < 2)
            return;

        if (_runtimeMesh)
        {
            UpdateTube();
            return;
        }

        UpdateSpline();
    }

    // ───────────────────────── Play 중: 직접 만든 튜브 ─────────────────────────

    private bool SetupRuntimeMesh()
    {
        MeshFilter filter = GetComponent<MeshFilter>();
        if (filter == null)
            return false;

        SplineExtrude extrude = GetComponent<SplineExtrude>();
        if (extrude != null)
        {
            if (_radius <= 0f) _radius = extrude.Radius;
            if (_sides <= 0) _sides = extrude.Sides;
            extrude.enabled = false;   // 더 이상 Splines로 메시를 만들지 않음
        }
        if (_radius <= 0f) _radius = 0.075f;
        _sides = Mathf.Max(3, _sides <= 0 ? 8 : _sides);

        int pointCount = _points.Count;
        int rings = (pointCount - 1) * _subdivisions + 1;
        int ringVerts = _sides + 1;   // 이음매에서 UV가 끊기지 않게 첫 정점을 한 번 더

        _vertices = new Vector3[rings * ringVerts];
        _normals = new Vector3[_vertices.Length];
        _uvs = new Vector2[_vertices.Length];
        _centers = new Vector3[rings];
        _local = new Vector3[pointCount];
        _lastWorld = new Vector3[pointCount];

        int[] triangles = new int[(rings - 1) * _sides * 6];
        int t = 0;
        for (int r = 0; r < rings - 1; r++)
        {
            for (int s = 0; s < _sides; s++)
            {
                int a = r * ringVerts + s;
                int b = a + 1;
                int c = a + ringVerts;
                int d = c + 1;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
        }

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "HoseTube (Runtime)", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
        }
        _mesh.Clear();
        _mesh.vertices = _vertices;
        _mesh.triangles = triangles;
        filter.sharedMesh = _mesh;

        for (int i = 0; i < pointCount; i++)
            _lastWorld[i] = new Vector3(float.NaN, 0f, 0f);   // 첫 프레임은 무조건 갱신
        return true;
    }

    private void UpdateTube()
    {
        int count = _points.Count;
        if (_local == null || _local.Length != count)
            return;

        // 1. 움직인 마디가 없으면 메시를 건드리지 않는다
        bool moved = false;
        for (int i = 0; i < count; i++)
        {
            if (_points[i] == null)
                continue;
            Vector3 world = _points[i].position;
            if (!moved && !((world - _lastWorld[i]).sqrMagnitude < MinMoveSqr))
                moved = true;
            _lastWorld[i] = world;
            _local[i] = transform.InverseTransformPoint(world);
        }
        if (!moved)
            return;

        // 2. 마디 사이를 Catmull-Rom 곡선으로 부드럽게 채운 고리 중심
        int ring = 0;
        for (int i = 0; i < count - 1; i++)
        {
            Vector3 p0 = _local[Mathf.Max(i - 1, 0)];
            Vector3 p1 = _local[i];
            Vector3 p2 = _local[i + 1];
            Vector3 p3 = _local[Mathf.Min(i + 2, count - 1)];
            for (int s = 0; s < _subdivisions; s++)
                _centers[ring++] = CatmullRom(p0, p1, p2, p3, (float)s / _subdivisions);
        }
        _centers[ring] = _local[count - 1];
        int rings = ring + 1;

        // 3. 고리마다 방향을 이어 가며(평행 이동) 정점 배치 → 튜브가 꼬이지 않음
        int ringVerts = _sides + 1;
        Vector3 prevTangent = (_centers[1] - _centers[0]).normalized;
        if (prevTangent == Vector3.zero) prevTangent = Vector3.forward;
        Vector3 normal = Vector3.Cross(prevTangent, Mathf.Abs(prevTangent.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
        float distance = 0f;

        for (int r = 0; r < rings; r++)
        {
            Vector3 tangent = r == 0 ? _centers[1] - _centers[0]
                            : r == rings - 1 ? _centers[r] - _centers[r - 1]
                            : _centers[r + 1] - _centers[r - 1];
            tangent = tangent.sqrMagnitude > 1e-12f ? tangent.normalized : prevTangent;

            normal = Quaternion.FromToRotation(prevTangent, tangent) * normal;
            normal = Vector3.ProjectOnPlane(normal, tangent).normalized;
            Vector3 binormal = Vector3.Cross(tangent, normal);
            prevTangent = tangent;

            if (r > 0)
                distance += Vector3.Distance(_centers[r], _centers[r - 1]);
            float v = distance / Mathf.Max(0.0001f, _uvLength);

            int baseIndex = r * ringVerts;
            for (int s = 0; s <= _sides; s++)
            {
                float angle = (float)s / _sides * Mathf.PI * 2f;
                Vector3 dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                _vertices[baseIndex + s] = _centers[r] + dir * _radius;
                _normals[baseIndex + s] = dir;
                _uvs[baseIndex + s] = new Vector2((float)s / _sides, v);
            }
        }

        _mesh.vertices = _vertices;
        _mesh.normals = _normals;
        _mesh.uv = _uvs;
        _mesh.RecalculateBounds();
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }

    private void OnDestroy()
    {
        if (_mesh != null)
            Destroy(_mesh);
    }

    // ───────────────────────── 에디터: Spline 점 맞추기 ─────────────────────────

    private void UpdateSpline()
    {
        if (_container == null)
            return;

        Spline spline = _container.Spline;

        for (int i = 0; i < _points.Count; i++)
        {
            if (_points[i] == null)
                continue;

            Vector3 localPosition = transform.InverseTransformPoint(_points[i].position);

            if (i < spline.Count && ((Vector3)spline[i].Position - localPosition).sqrMagnitude < MinMoveSqr)
                continue;

            BezierKnot knot = new BezierKnot(localPosition);

            if (i < spline.Count)
                spline[i] = knot;                              // 이미 있는 점은 위치만 덮어쓰기
            else
                spline.Add(knot, TangentMode.AutoSmooth);      // 부족한 점은 추가 (곡선이 부드럽게 이어지도록)
        }

        // 따라갈 대상이 줄었으면 남는 점 제거
        while (spline.Count > _points.Count)
            spline.RemoveAt(spline.Count - 1);
    }
}
