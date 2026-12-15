using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// 호스 끝 연결구. 호스 양쪽 끝(소방차 쪽 시작점, Water 쪽 끝점)에 하나씩 쓴다.
///
/// [구조]
/// 1. 손으로 커플링을 잡고 끌고 간다. (XR Grab Interactable, Velocity Tracking → 호스가 따라옴)
/// 2. 커플링이 연결 지점(Connect Point의 트리거 박스)에 닿으면:
///    - 손에서 빠지고, 커플링은 더 이상 잡을 수 없게 된다 (Grab 끔)
///    - 연결 지점의 자식이 되어 그 물체와 한 몸으로 움직인다 (Kinematic)
/// 3. Water 쪽: 이제 손은 Water만 잡는다. Water를 들고 다니면 호스가 끌려온다.
///    소방차 쪽: 호스 시작점이 소방차에 고정된다.
///
/// XRI 소켓(XRSocketInteractor)은 쓰지 않는다. 연결 지점에 소켓이 있으면 시작할 때 꺼 둔다.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class HoseCoupling : MonoBehaviour
{
    [Tooltip("연결 지점. 트리거 콜라이더가 있어야 함 (예: Water/Body/Body, jarst_fire_truck/Connect)")]
    [SerializeField] private Transform _connectPoint;

    [Tooltip("(선택) 끼워질 위치와 방향. 비우면 Connect Point를 그대로 쓴다.\n" +
             "이 오브젝트의 +Z(파란 화살표)가 커플링이 '꽂히는 방향'이 된다 (호스는 반대쪽으로 나옴).")]
    [SerializeField] private Transform _connectAttach;

    [Tooltip("연결 지점에 꽂히는 커플링 쪽 끝. 연결되면 이 점이 연결 지점에 맞춰진다")]
    [SerializeField] private Transform _plugPoint;

    [Tooltip("호스 마디들이 들어 있는 오브젝트 (HosePhysics)")]
    [SerializeField] private Transform _hoseRoot;

    [Tooltip("시작하자마자 연결된 상태로 둔다")]
    [SerializeField] private bool _connectOnStart;

    [Header("당김 한계")]
    [Tooltip("호스 전체가 원래 길이보다 이만큼(m) 이상 늘어나면 끝까지 당겨진 것으로 본다.\n" +
             "손을 빨리 움직일 때 사슬이 늦게 따라오며 생기는 짧은 늘어남은 무시하도록 넉넉하게 잡는다.")]
    [SerializeField] private float _maxStretch = 1.5f;
    [Tooltip("그 상태가 이 시간(초) 이상 계속되면 들고 있는 손을 놓게 한다")]
    [SerializeField] private float _releaseDelay = 0.4f;

    [Header("연결 중 안정화")]
    [Tooltip("연결돼 있는 동안 호스 마디의 Linear Damping (흔들림을 빨리 멈추게)")]
    [SerializeField] private float _connectedLinearDamping = 1f;
    [Tooltip("연결돼 있는 동안 호스 마디의 Angular Damping")]
    [SerializeField] private float _connectedAngularDamping = 6f;
    [Tooltip("이 값보다 덜 움직이면 마디가 잠든다 (물리 계산을 멈춤). Unity 기본값은 0.005")]
    [SerializeField] private float _connectedSleepThreshold = 0.05f;

    [Header("이벤트")]
    public UnityEvent onConnected;
    public UnityEvent onDisconnected;

    public bool IsConnected { get; private set; }
    public Transform ConnectPoint => _connectPoint;
    /// <summary>호스 전체가 원래보다 늘어난 길이 (m)</summary>
    public float CurrentStretch => HoseStretch();

    private XRGrabInteractable _grab;
    private Rigidbody _rb;
    private Transform _originalParent;
    private XRGrabInteractable _targetGrab;   // 연결된 물체(Water)의 Grab. 소방차처럼 없으면 null
    private float _stretchTime;
    private readonly List<Collider> _hoseColliders = new List<Collider>();
    private readonly List<Collider> _targetColliders = new List<Collider>();
    private readonly List<ConfigurableJoint> _hoseJoints = new List<ConfigurableJoint>();
    private readonly List<IXRSelectInteractor> _releaseBuffer = new List<IXRSelectInteractor>();

    // 이 커플링에 붙은 관절 (끝점: 커플링 자신의 Joint / 시작점: 첫 마디의 Joint가 커플링에 연결됨)
    private readonly List<ConfigurableJoint> _attachedJoints = new List<ConfigurableJoint>();
    private readonly List<ConfigurableJointMotion> _savedMotions = new List<ConfigurableJointMotion>();
    // 연결 중에 바꾼 값을 연결 해제 시 되돌리기 위한 저장소
    private readonly List<Rigidbody> _hoseBodies = new List<Rigidbody>();
    private readonly List<Vector3> _savedBodySettings = new List<Vector3>(); // (linear, angular, sleep)

    private void Awake()
    {
        _grab = GetComponent<XRGrabInteractable>();
        _rb = GetComponent<Rigidbody>();
        _originalParent = transform.parent;

        if (_hoseRoot != null)
        {
            _hoseColliders.AddRange(_hoseRoot.GetComponentsInChildren<Collider>(true));
            _hoseJoints.AddRange(_hoseRoot.GetComponentsInChildren<ConfigurableJoint>(true));
            foreach (Rigidbody body in _hoseRoot.GetComponentsInChildren<Rigidbody>(true))
            {
                if (body != _rb && body.GetComponent<HoseCoupling>() == null)
                    _hoseBodies.Add(body);
            }
        }
        foreach (Collider own in GetComponentsInChildren<Collider>(true))
        {
            if (!_hoseColliders.Contains(own))
                _hoseColliders.Add(own);
        }

        ConfigurableJoint ownJoint = GetComponent<ConfigurableJoint>();
        if (ownJoint != null)
            _attachedJoints.Add(ownJoint);
        foreach (ConfigurableJoint joint in _hoseJoints)
        {
            if (joint.connectedBody == _rb && !_attachedJoints.Contains(joint))
                _attachedJoints.Add(joint);
        }
        if (ownJoint != null && !_hoseJoints.Contains(ownJoint))
            _hoseJoints.Add(ownJoint);

        // 커플링과 호스 마디끼리는 충돌 무시 (끝부분에서 서로 밀어내며 떨리는 것 방지)
        foreach (Collider own in GetComponentsInChildren<Collider>(true))
        {
            foreach (Collider other in _hoseColliders)
            {
                if (other != own)
                    Physics.IgnoreCollision(own, other, true);
            }
        }

        // 연결 지점의 XRI 소켓은 이 방식과 충돌하므로 끈다
        if (_connectPoint != null)
        {
            XRSocketInteractor socket = _connectPoint.GetComponent<XRSocketInteractor>();
            if (socket != null && socket.enabled)
            {
                socket.enabled = false;
                Debug.Log($"[HoseCoupling] '{_connectPoint.name}'의 XR Socket Interactor를 껐습니다 (HoseCoupling이 직접 연결함).", this);
            }
        }
    }

    private void Start()
    {
        _restGaps = new float[_hoseJoints.Count];
        for (int i = 0; i < _hoseJoints.Count; i++)
            _restGaps[i] = JointGap(_hoseJoints[i]);

        if (_connectOnStart)
            Connect();
    }

    // ───────────────────────── 연결 ─────────────────────────

    private void OnTriggerEnter(Collider other)
    {
        if (!IsConnected && _connectPoint != null && other.transform == _connectPoint)
            Connect();
    }

    /// <summary>연결 지점에 끼운다.</summary>
    public void Connect()
    {
        if (IsConnected || _connectPoint == null)
            return;

        // 1. 손에서 빼고 더 이상 못 잡게 한다 (Grab을 끄면 XRI가 선택을 모두 해제함)
        _grab.enabled = false;

        // 2. 연결 지점에 맞춰 붙이고, 그 자식으로 만들어 연결된 물체와 같이 움직이게 한다
        //    보간(Interpolate)이 켜져 있으면 부모를 따라가야 할 위치를 매 프레임 이전 물리 위치로 덮어써서
        //    연결 지점에서 밀리거나 늦게 따라온다 → 연결 중에는 끈다
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
        _rb.isKinematic = true;
        _savedInterpolation = _rb.interpolation;
        _rb.interpolation = RigidbodyInterpolation.None;
        Transform attach = AttachTarget;
        SnapPlugTo(attach);
        transform.SetParent(attach, true);
        _connectedLocalPos = transform.localPosition;
        _connectedLocalRot = transform.localRotation;
        _rb.position = transform.position;   // 물리 쪽 위치도 즉시 맞춤 (다음 물리 계산까지 기다리지 않게)
        _rb.rotation = transform.rotation;

        // 3. 호스와 연결된 물체가 서로 밀어내지 않게 충돌을 끈다
        Rigidbody targetBody = _connectPoint.GetComponentInParent<Rigidbody>();
        Transform targetRoot = targetBody != null ? targetBody.transform : _connectPoint.root;
        _targetGrab = targetRoot.GetComponent<XRGrabInteractable>();
        _targetColliders.Clear();
        _targetColliders.AddRange(targetRoot.GetComponentsInChildren<Collider>(true));
        SetIgnoreWithTarget(true);

        // 4. 흔들림 방지
        SetConnectedStability(true);

        IsConnected = true;
        _stretchTime = 0f;
        onConnected?.Invoke();
        Debug.Log($"[HoseCoupling] '{name}' → '{targetRoot.name}'에 연결됨", this);
    }

    /// <summary>연결을 풀고 다시 손으로 잡을 수 있게 한다.</summary>
    public void Disconnect()
    {
        if (!IsConnected)
            return;

        SetIgnoreWithTarget(false);
        SetConnectedStability(false);
        transform.SetParent(_originalParent, true);
        _rb.isKinematic = false;
        _rb.interpolation = _savedInterpolation;
        _grab.enabled = true;

        IsConnected = false;
        _targetGrab = null;
        onDisconnected?.Invoke();
        Debug.Log($"[HoseCoupling] '{name}' 연결 해제됨", this);
    }

    /// <summary>
    /// 연결되면 커플링은 Kinematic으로 고정돼 움직이지 않는다.
    /// - 커플링 관절에 회전 제한이 있으면 붙은 마디가 계속 그 제한에 끌려가며 사슬 전체가 꿈틀거린다.
    ///   → 커플링 관절의 회전을 자유롭게 (실제 호스 연결구처럼 돌아가는 스위블)
    /// - 감쇠를 높이고, 거의 멈추면 잠들게 해서 흔들림이 계속 남지 않게 한다.
    /// </summary>
    private void SetConnectedStability(bool connected)
    {
        if (connected)
        {
            _savedMotions.Clear();
            foreach (ConfigurableJoint joint in _attachedJoints)
            {
                _savedMotions.Add(joint.angularXMotion);
                _savedMotions.Add(joint.angularYMotion);
                _savedMotions.Add(joint.angularZMotion);
                joint.angularXMotion = ConfigurableJointMotion.Free;
                joint.angularYMotion = ConfigurableJointMotion.Free;
                joint.angularZMotion = ConfigurableJointMotion.Free;
            }

            _savedBodySettings.Clear();
            foreach (Rigidbody body in _hoseBodies)
            {
                _savedBodySettings.Add(new Vector3(body.linearDamping, body.angularDamping, body.sleepThreshold));
                body.linearDamping = Mathf.Max(body.linearDamping, _connectedLinearDamping);
                body.angularDamping = Mathf.Max(body.angularDamping, _connectedAngularDamping);
                body.sleepThreshold = Mathf.Max(body.sleepThreshold, _connectedSleepThreshold);
            }
            return;
        }

        if (_savedMotions.Count == _attachedJoints.Count * 3)
        {
            for (int i = 0; i < _attachedJoints.Count; i++)
            {
                _attachedJoints[i].angularXMotion = _savedMotions[i * 3];
                _attachedJoints[i].angularYMotion = _savedMotions[i * 3 + 1];
                _attachedJoints[i].angularZMotion = _savedMotions[i * 3 + 2];
            }
        }

        if (_savedBodySettings.Count == _hoseBodies.Count)
        {
            for (int i = 0; i < _hoseBodies.Count; i++)
            {
                Rigidbody body = _hoseBodies[i];
                if (body == null)
                    continue;
                body.linearDamping = _savedBodySettings[i].x;
                body.angularDamping = _savedBodySettings[i].y;
                body.sleepThreshold = _savedBodySettings[i].z;
            }
        }
    }

    private Transform AttachTarget => _connectAttach != null ? _connectAttach : _connectPoint;

    private RigidbodyInterpolation _savedInterpolation = RigidbodyInterpolation.Interpolate;
    private Vector3 _connectedLocalPos;
    private Quaternion _connectedLocalRot;

    /// <summary>
    /// 연결 중에는 연결 지점 기준 위치를 매 프레임 고정한다.
    /// 호스 관절이 Kinematic 커플링을 미세하게 밀어 위치가 어긋나는 일이 없게 한다.
    /// </summary>
    private void LateUpdate()
    {
        if (!IsConnected)
            return;
        if (transform.localPosition != _connectedLocalPos || transform.localRotation != _connectedLocalRot)
            transform.SetLocalPositionAndRotation(_connectedLocalPos, _connectedLocalRot);
    }

#if UNITY_EDITOR
    // ───────────────────────── 위치 맞추기 (에디터) ─────────────────────────

    /// <summary>
    /// 연결 지점에 Attach가 없으면 만든다. 만든 HoseAttach를 움직이고 돌려서 꽂히는 위치·방향을 맞춘다.
    /// (+Z 파란 화살표 = 꽂히는 방향, 호스는 반대쪽으로 나옴)
    /// </summary>
    [ContextMenu("Create Connect Attach")]
    private void CreateConnectAttach()
    {
        if (_connectPoint == null)
        {
            Debug.LogError("[HoseCoupling] Connect Point를 먼저 지정하세요.", this);
            return;
        }
        if (_connectAttach != null)
        {
            UnityEditor.Selection.activeTransform = _connectAttach;
            return;
        }

        GameObject go = new GameObject("HoseAttach");
        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Create Connect Attach");
        go.transform.SetParent(_connectPoint, false);
        UnityEditor.Undo.RecordObject(this, "Create Connect Attach");
        _connectAttach = go.transform;
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.Selection.activeTransform = go.transform;
        Debug.Log("[HoseCoupling] HoseAttach를 만들었습니다. 위치/회전을 조정한 뒤 'Preview Connected Pose'로 확인하세요.", go);
    }

    /// <summary>Play 전에 연결됐을 때의 위치로 커플링을 옮겨 본다 (Ctrl+Z로 되돌림).</summary>
    [ContextMenu("Preview Connected Pose")]
    private void PreviewConnectedPose()
    {
        if (AttachTarget == null)
        {
            Debug.LogError("[HoseCoupling] Connect Point를 먼저 지정하세요.", this);
            return;
        }
        UnityEditor.Undo.RecordObject(transform, "Preview Connected Pose");
        SnapPlugTo(AttachTarget);
        Debug.Log("[HoseCoupling] 연결 위치로 옮겼습니다. 확인 후 Ctrl+Z로 되돌리세요.", this);
    }

    private void OnDrawGizmosSelected()
    {
        Transform target = AttachTarget;
        if (target == null)
            return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(target.position, 0.02f);
        Gizmos.color = Color.blue;
        Gizmos.DrawLine(target.position, target.position + target.forward * 0.15f);   // 꽂히는 방향
        if (_plugPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_plugPoint.position, 0.02f);
            Gizmos.DrawLine(_plugPoint.position, _plugPoint.position + _plugPoint.forward * 0.1f);
        }
    }
#endif

    private void SnapPlugTo(Transform target)
    {
        if (_plugPoint == null)
        {
            transform.SetPositionAndRotation(target.position, target.rotation);
            return;
        }

        // PlugPoint의 방향이 target 방향과 같아지도록 회전한 뒤, PlugPoint 위치를 target에 맞춤
        //  (PlugPoint가 손자 오브젝트여도 맞도록 커플링 기준 상대 회전을 직접 계산)
        Quaternion plugRelative = Quaternion.Inverse(transform.rotation) * _plugPoint.rotation;
        transform.rotation = target.rotation * Quaternion.Inverse(plugRelative);
        transform.position += target.position - _plugPoint.position;
    }

    private void SetIgnoreWithTarget(bool ignore)
    {
        foreach (Collider target in _targetColliders)
        {
            if (target == null || target.isTrigger)
                continue;
            foreach (Collider hose in _hoseColliders)
            {
                if (hose != null)
                    Physics.IgnoreCollision(hose, target, ignore);
            }
        }
    }

    // ───────────────────────── 당김 한계 ─────────────────────────

    /// <summary>
    /// 호스 길이 이상으로 끌고 가면 관절이 벌어진다.
    /// 그때 들고 있는 손(커플링 또는 연결된 Water)을 놓게 해서 호스가 끊어지지 않게 한다.
    /// </summary>
    private void FixedUpdate()
    {
        XRGrabInteractable held = IsConnected ? _targetGrab : _grab;
        if (held == null || !held.isSelected)
        {
            _stretchTime = 0f;
            return;
        }

        float stretch = HoseStretch();
        if (stretch <= _maxStretch)
        {
            _stretchTime = 0f;
            return;
        }

        _stretchTime += Time.fixedDeltaTime;
        if (_stretchTime < _releaseDelay)
            return;
        _stretchTime = 0f;

        _releaseBuffer.Clear();
        _releaseBuffer.AddRange(held.interactorsSelecting);
        foreach (IXRSelectInteractor interactor in _releaseBuffer)
            held.interactionManager.SelectExit(interactor, held);

        Debug.Log($"[HoseCoupling] 호스가 끝까지 당겨져서 '{held.name}'을(를) 손에서 놓쳤습니다 (늘어남 {stretch:0.00}m)", this);
    }

    // 시작할 때 각 관절의 간격을 기준값으로 저장 (평소 간격은 0이 아닐 수 있으므로 "늘어난 양"만 잰다)
    private float[] _restGaps;

    /// <summary>호스 전체가 원래보다 늘어난 길이 (m) = 각 관절이 기준보다 벌어진 양의 합</summary>
    private float HoseStretch()
    {
        if (_restGaps == null)
            return 0f;

        float sum = 0f;
        for (int i = 0; i < _hoseJoints.Count; i++)
            sum += Mathf.Max(0f, JointGap(_hoseJoints[i]) - _restGaps[i]);
        return sum;
    }

    private static float JointGap(ConfigurableJoint joint)
    {
        if (joint == null || joint.connectedBody == null)
            return 0f;
        Vector3 a = joint.transform.TransformPoint(joint.anchor);
        Vector3 b = joint.connectedBody.transform.TransformPoint(joint.connectedAnchor);
        return Vector3.Distance(a, b);
    }
}
