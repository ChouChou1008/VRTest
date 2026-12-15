using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 템플릿 마디(Segment_01)를 복제해서 HoseAnchor부터 이어지는 물리 사슬을 만든다.
/// HosePhysics 오브젝트에 붙이고, Inspector에서 컴포넌트 이름 오른쪽의 ⋮ 메뉴 →
/// "Build Hose"를 누르면 에디터(Play 전)에서 마디가 생성되어 씬에 저장된다.
/// </summary>
public class HoseBuilder : MonoBehaviour
{
    [Header("연결 대상")]
    [Tooltip("소방차 쪽 고정점 (Is Kinematic Rigidbody)")]
    [SerializeField] private Rigidbody _anchor;

    [Tooltip("복제할 마디. CapsuleCollider + Rigidbody + ConfigurableJoint가 있어야 함 (예: Segment_01)")]
    [SerializeField] private ConfigurableJoint _segmentTemplate;

    [Tooltip("튜브를 그리는 HoseVisual의 HoseSplineUpdater")]
    [SerializeField] private HoseSplineUpdater _visual;

    [Tooltip("(선택) 호스 끝에 붙일 노즐. ConfigurableJoint가 있으면 마지막 마디에 연결된다")]
    [SerializeField] private Rigidbody _nozzle;

    [Tooltip("(선택) 호스 시작점 커플링. 지정하면 첫 마디가 Anchor 대신 이것에 연결된다.\n" +
             "커플링의 로컬 -Y 끝이 첫 마디와 맞닿고, +Y 끝(PlugPoint)이 소방차 쪽을 향한다.")]
    [SerializeField] private Rigidbody _startCoupling;

    [Header("모양")]
    [SerializeField, Range(2, 60)] private int _segmentCount = 20;

    [Tooltip("호스가 뻗어 나갈 방향 (HosePhysics 기준 로컬 방향)")]
    [SerializeField] private Vector3 _direction = Vector3.forward;

    [Header("물리")]
    [SerializeField] private float _segmentMass = 0.5f;
    [SerializeField] private float _linearDamping = 0.2f;
    [SerializeField] private float _angularDamping = 2f;
    [Tooltip("관절 하나가 휠 수 있는 최대 각도")]
    [SerializeField, Range(5f, 90f)] private float _bendLimit = 25f;
    [Tooltip("관절 하나가 비틀릴 수 있는 최대 각도")]
    [SerializeField, Range(0f, 45f)] private float _twistLimit = 10f;
    [Tooltip("관절 계산 반복 횟수. 마디가 많을수록 높여야 덜 늘어난다")]
    [SerializeField, Range(6, 30)] private int _solverIterations = 20;

    [Header("떨림 방지 (실행 시 기존 마디에도 적용)")]
    [Tooltip("관절 내부 마찰. 이웃 마디끼리 서로 다르게 도는 것을 억제해 호스가 혼자 꿈틀거리지 않게 한다.\n" +
             "높을수록 뻣뻣하고 둔하게 움직인다 (0 = 기존처럼 마찰 없음)")]
    [SerializeField, Range(0f, 0.5f)] private float _jointFriction = 0.05f;
    [Tooltip("이동 감쇠 최소값. 위의 Linear Damping이 이보다 작으면 이 값을 쓴다")]
    [SerializeField, Range(0f, 5f)] private float _minLinearDamping = 1f;
    [Tooltip("회전 감쇠 최소값. 위의 Angular Damping이 이보다 작으면 이 값을 쓴다")]
    [SerializeField, Range(0f, 20f)] private float _minAngularDamping = 5f;
    [Tooltip("이 값보다 덜 움직이면 마디가 잠들어서(정지) 미세한 떨림이 남지 않는다")]
    [SerializeField, Range(0.005f, 0.2f)] private float _sleepThreshold = 0.03f;
    [Tooltip("바닥이나 다른 마디에 파묻혔을 때 튕겨 나오는 최대 속도 (작을수록 튀지 않음)")]
    [SerializeField, Range(0.1f, 10f)] private float _maxDepenetrationVelocity = 1f;
    [Tooltip("앞뒤로 이 개수 안에 있는 마디끼리는 충돌을 무시한다. 휘어질 때 가까운 마디끼리 밀어내며 떠는 것 방지")]
    [SerializeField, Range(1, 5)] private int _ignoreNeighborCollision = 2;
    [Tooltip("바닥과의 마찰. 높으면 바닥에 놓인 호스가 미끄러지지 않고 멈춘다")]
    [SerializeField, Range(0f, 1f)] private float _groundFriction = 0.8f;

    [Header("보이기")]
    [Tooltip("마디 캡슐을 숨긴다. 캡슐은 물리용 뼈대이고, 보이는 호스는 HoseVisual 튜브가 그린다.\n" +
             "캡슐이 보이면 관절이 조금만 벌어져도 틈이 그대로 보인다.")]
    [SerializeField] private bool _hideSegmentMeshes = true;

    [SerializeField, HideInInspector] private Transform _generatedRoot;

    private const string GeneratedRootName = "Segments (Generated)";

    // solverIterations 등은 씬에 저장되지 않을 수 있어서 실행 시 다시 적용
    // (이미 만들어진 마디에도 떨림 방지 설정이 들어가도록 Rebuild 없이 여기서 적용)
    private void Awake()
    {
        if (_generatedRoot == null)
            return;

        Rigidbody[] bodies = _generatedRoot.GetComponentsInChildren<Rigidbody>();
        foreach (Rigidbody rb in bodies)
            ConfigureRigidbody(rb);

        foreach (ConfigurableJoint joint in _generatedRoot.GetComponentsInChildren<ConfigurableJoint>())
            ApplyJointFriction(joint);
        if (_nozzle != null && _nozzle.TryGetComponent(out ConfigurableJoint nozzleJoint))
            ApplyJointFriction(nozzleJoint);

        // 바닥 마찰
        PhysicsMaterial material = new PhysicsMaterial("HoseSegment (Runtime)")
        {
            dynamicFriction = _groundFriction,
            staticFriction = _groundFriction,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Maximum,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };

        // 가까운 마디끼리 충돌 무시 (마디 순서 = 자식 순서)
        List<Collider> colliders = new List<Collider>(bodies.Length);
        foreach (Rigidbody rb in bodies)
        {
            Collider col = rb.GetComponent<Collider>();
            colliders.Add(col);
            if (col != null)
                col.sharedMaterial = material;
        }
        for (int i = 0; i < colliders.Count; i++)
        {
            for (int j = i + 1; j <= i + _ignoreNeighborCollision && j < colliders.Count; j++)
            {
                if (colliders[i] != null && colliders[j] != null)
                    Physics.IgnoreCollision(colliders[i], colliders[j], true);
            }
        }
    }

    /// <summary>
    /// 관절 내부 마찰: 목표 회전으로 당기는 스프링은 0이고 회전 속도만 감쇠한다.
    /// 중력으로 처지는 모양은 그대로 두고, 이웃 마디 사이의 진동만 죽인다.
    /// </summary>
    private void ApplyJointFriction(ConfigurableJoint joint)
    {
        joint.rotationDriveMode = RotationDriveMode.Slerp;
        joint.slerpDrive = new JointDrive
        {
            positionSpring = 0f,
            positionDamper = _jointFriction,
            maximumForce = float.MaxValue,
        };
    }

#if UNITY_EDITOR
    [ContextMenu("Build Hose")]
    private void BuildHoseMenu()
    {
        BuildHose();
    }

    /// <summary>호스를 다시 만든다. 성공하면 true.</summary>
    public bool BuildHose()
    {
        if (_anchor == null || _segmentTemplate == null)
        {
            Debug.LogError("[HoseBuilder] Anchor와 Segment Template을 먼저 연결하세요.", this);
            return false;
        }

        CapsuleCollider capsule = _segmentTemplate.GetComponent<CapsuleCollider>();
        if (capsule == null || capsule.direction != 1)
        {
            Debug.LogError("[HoseBuilder] Segment Template에 Y축 방향(Direction = Y-Axis) CapsuleCollider가 필요합니다.", this);
            return false;
        }

        Undo.SetCurrentGroupName("Build Hose");
        int undoGroup = Undo.GetCurrentGroup();

        ClearGenerated();

        // 생성된 마디를 담을 빈 오브젝트 (다시 빌드할 때 이것만 지우면 됨)
        GameObject root = new GameObject(GeneratedRootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Hose");
        root.transform.SetParent(transform, false);
        Undo.RecordObject(this, "Build Hose");
        _generatedRoot = root.transform;

        // 템플릿 캡슐의 실제 길이(월드)와 앞쪽 끝(로컬) 계산
        float scaleY = _segmentTemplate.transform.lossyScale.y;
        float segmentLength = capsule.height * scaleY;
        Vector3 frontTipLocal = capsule.center + Vector3.down * (capsule.height * 0.5f);

        Vector3 dir = transform.TransformDirection(_direction).normalized;
        if (dir == Vector3.zero) dir = transform.forward;
        Quaternion rotation = Quaternion.FromToRotation(Vector3.up, dir); // 캡슐의 +Y가 진행 방향을 향하게

        List<Transform> points = new List<Transform> { _anchor.transform };
        Rigidbody prev = _anchor;
        Vector3 start = _anchor.transform.position;

        if (_startCoupling != null)
        {
            // 시작 커플링: +Y(PlugPoint)가 호스 반대쪽(소방차 쪽), -Y 끝이 첫 마디의 앞쪽 끝과 맞닿게 배치
            Transform sc = _startCoupling.transform;
            Undo.RecordObject(sc, "Build Hose");
            sc.rotation = Quaternion.FromToRotation(Vector3.up, -dir);
            sc.position = start - (sc.TransformPoint(Vector3.down) - sc.position);
            points[0] = sc;
            prev = _startCoupling;
        }

        for (int i = 0; i < _segmentCount; i++)
        {
            Vector3 position = start + dir * (segmentLength * (i + 0.5f));

            GameObject seg = Instantiate(_segmentTemplate.gameObject, position, rotation, root.transform);
            Undo.RegisterCreatedObjectUndo(seg, "Build Hose");
            seg.name = $"Segment_{i + 1:00}";
            seg.SetActive(true);
            seg.transform.localScale = _segmentTemplate.transform.localScale;

            Rigidbody rb = seg.GetComponent<Rigidbody>();
            ConfigureRigidbody(rb);

            MeshRenderer meshRenderer = seg.GetComponent<MeshRenderer>();
            if (meshRenderer != null)
                meshRenderer.enabled = !_hideSegmentMeshes;

            ConfigurableJoint joint = seg.GetComponent<ConfigurableJoint>();
            ConfigureJoint(joint, frontTipLocal);
            joint.connectedBody = prev;   // 위치를 먼저 잡은 뒤에 연결

            points.Add(seg.transform);
            prev = rb;
        }

        if (_nozzle != null)
        {
            Undo.RecordObject(_nozzle.transform, "Build Hose");
            Vector3 hoseEnd = start + dir * (segmentLength * _segmentCount);
            _nozzle.transform.rotation = rotation;

            ConfigurableJoint nozzleJoint = _nozzle.GetComponent<ConfigurableJoint>();
            if (nozzleJoint != null)
            {
                // 노즐의 Joint Anchor(뒤쪽 끝)가 마지막 마디의 끝에 맞닿도록 배치
                _nozzle.transform.position = hoseEnd - _nozzle.transform.TransformVector(nozzleJoint.anchor);

                Undo.RecordObject(nozzleJoint, "Build Hose");
                ConfigureJoint(nozzleJoint, nozzleJoint.anchor);
                nozzleJoint.connectedBody = prev;
            }
            else
            {
                _nozzle.transform.position = hoseEnd;
            }
            points.Add(_nozzle.transform);
        }

        // 씬에 있는 템플릿은 숨김 (원본은 보관만). 프리팹 에셋이면 건드리지 않음
        if (!EditorUtility.IsPersistent(_segmentTemplate) && _segmentTemplate.transform.parent != root.transform)
        {
            Undo.RecordObject(_segmentTemplate.gameObject, "Build Hose");
            _segmentTemplate.gameObject.SetActive(false);
        }

        if (_visual != null)
        {
            Undo.RecordObject(_visual, "Build Hose");
            _visual.SetPoints(points);
            EditorUtility.SetDirty(_visual);
        }

        EditorUtility.SetDirty(this);
        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log($"[HoseBuilder] 마디 {_segmentCount}개 생성 (마디 길이 {segmentLength:0.###}m, 전체 {segmentLength * _segmentCount:0.##}m)", this);
        return true;
    }

    [ContextMenu("Clear Hose")]
    private void ClearGenerated()
    {
        if (_generatedRoot == null)
            _generatedRoot = transform.Find(GeneratedRootName);
        if (_generatedRoot != null)
            Undo.DestroyObjectImmediate(_generatedRoot.gameObject);
        _generatedRoot = null;
    }
#endif

    private void ConfigureRigidbody(Rigidbody rb)
    {
        rb.mass = _segmentMass;
        rb.linearDamping = Mathf.Max(_linearDamping, _minLinearDamping);
        rb.angularDamping = Mathf.Max(_angularDamping, _minAngularDamping);
        rb.sleepThreshold = _sleepThreshold;
        rb.maxDepenetrationVelocity = _maxDepenetrationVelocity;
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.solverIterations = _solverIterations;
        rb.solverVelocityIterations = Mathf.Max(1, _solverIterations / 3);
    }

    private void ConfigureJoint(ConfigurableJoint joint, Vector3 frontTipLocal)
    {
        // 관절 위치 = 내 캡슐의 앞쪽 끝, 앞 마디 쪽 연결점은 자동 계산
        joint.anchor = frontTipLocal;
        joint.axis = Vector3.right;
        joint.secondaryAxis = Vector3.up;   // 관절 Y축 = 캡슐 길이 방향 → Angular Y가 비틀림
        joint.autoConfigureConnectedAnchor = true;
        joint.enableCollision = false;      // 바로 붙은 마디끼리는 충돌 무시

        // 위치는 고정 (늘어나거나 벌어지지 않게)
        joint.xMotion = ConfigurableJointMotion.Locked;
        joint.yMotion = ConfigurableJointMotion.Locked;
        joint.zMotion = ConfigurableJointMotion.Locked;

        // 회전은 제한적으로만 허용
        joint.angularXMotion = ConfigurableJointMotion.Limited;
        joint.angularYMotion = ConfigurableJointMotion.Limited;
        joint.angularZMotion = ConfigurableJointMotion.Limited;

        joint.lowAngularXLimit = new SoftJointLimit { limit = -_bendLimit };
        joint.highAngularXLimit = new SoftJointLimit { limit = _bendLimit };
        joint.angularYLimit = new SoftJointLimit { limit = _twistLimit };
        joint.angularZLimit = new SoftJointLimit { limit = _bendLimit };

        // 세게 당겨서 관절이 벌어지면 강제로 다시 붙임 (마디가 눈에 띄게 분리되는 것 방지)
        joint.projectionMode = JointProjectionMode.PositionAndRotation;
        joint.projectionDistance = 0.02f;
        joint.projectionAngle = 5f;

        ApplyJointFriction(joint);
    }
}
