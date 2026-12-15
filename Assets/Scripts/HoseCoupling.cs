using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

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

    [Tooltip("연결된 커플링을 손으로 잡으면 연결이 풀린다")]
    [SerializeField] private bool _detachOnGrab = true;
    [Tooltip("떼어낸 뒤 이 시간(초) 동안은 다시 연결되지 않는다 (떼자마자 다시 붙는 것 방지)")]
    [SerializeField] private float _reconnectDelay = 0.5f;

    [Header("최대 거리 제한")]
    [Tooltip("반대쪽 끝이 연결돼 있는 동안, 들고 있는 물체(이 커플링 또는 연결된 Water)를 호스 길이 이상 멀리 못 가게 막는다")]
    [SerializeField] private bool _limitReach = true;
    [Tooltip("호스 반대쪽 끝 커플링. 비우면 같은 호스(Hose Root)의 다른 HoseCoupling을 자동으로 찾는다")]
    [SerializeField] private HoseCoupling _otherEnd;
    [Tooltip("최대 거리 (m). 0이면 호스 길이(시작할 때 마디 간격의 합) - Reach Margin을 쓴다")]
    [SerializeField] private float _maxReach = 0f;
    [Tooltip("호스 길이에서 이만큼(m) 덜 가게 한다. 호스가 중력으로 처지는 만큼 여유를 두어 마디가 늘어나지 않게 한다")]
    [SerializeField] private float _reachMargin = 0.3f;

    [Header("당김 한계 (비상용)")]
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
    /// <summary>시작할 때 잰 호스 길이 (m, 양쪽 커플링 사이 마디 간격의 합)</summary>
    public float HoseLength { get; private set; }
    /// <summary>반대쪽 끝에서 이 커플링까지 허용되는 최대 거리 (m)</summary>
    public float MaxReach => _maxReach > 0f ? _maxReach : Mathf.Max(0.1f, HoseLength - _reachMargin);

    private ReachLimiter _reachLimiter;
    private readonly HashSet<XRGrabInteractable> _limitedGrabs = new HashSet<XRGrabInteractable>();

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
        _reachLimiter = new ReachLimiter(this);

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

        // 호스 길이 = 마디 사이 간격의 합. Awake에서 재야 다른 커플링이 Start에서 연결되며 움직이기 전의 값이 된다
        HoseLength = 0f;
        foreach (ConfigurableJoint joint in _hoseJoints)
        {
            if (joint != null && joint.connectedBody != null)
                HoseLength += Vector3.Distance(joint.transform.position, joint.connectedBody.transform.position);
        }

        if (_otherEnd == null && _hoseRoot != null)
        {
            foreach (HoseCoupling coupling in _hoseRoot.GetComponentsInChildren<HoseCoupling>(true))
            {
                if (coupling != this)
                {
                    _otherEnd = coupling;
                    break;
                }
            }
        }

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

    // ───────────────────────── 최대 거리 제한 ─────────────────────────

    /// <summary>지금 손으로 이 호스 끝을 끌고 있는 물체: 연결 전엔 커플링 자신, 연결 후엔 연결된 물체(Water)</summary>
    private XRGrabInteractable HeldGrab => IsConnected ? _targetGrab : _grab;

    /// <summary>반대쪽 끝이 어딘가에 고정돼 있어서 거리 제한이 필요한지</summary>
    private bool ShouldLimitReach => _limitReach && _otherEnd != null && _otherEnd.IsConnected;

    private void Update()
    {
        // 잡혔을 때 Grab에 거리 제한을 등록한다.
        // (잡히기 전엔 XRI가 기본 Grab Transformer를 아직 안 넣었을 수 있다. 먼저 넣으면 기본 것이 빠지므로
        //  잡힌 뒤에 넣어서 기본 이동 계산 "다음"에 실행되게 한다)
        XRGrabInteractable held = HeldGrab;
        if (_limitReach && held != null && held.isSelected && _limitedGrabs.Add(held))
            held.AddSingleGrabTransformer(_reachLimiter);
    }

    /// <summary>
    /// 손이 옮기려는 목표 위치를 받아서, 이 커플링이 반대쪽 끝에서 MaxReach보다 멀어지지 않게 고친다.
    /// 손은 더 가도 물체는 호스 길이 끝에서 멈춘다 (호스 마디가 늘어나지 않음).
    /// </summary>
    private void ClampTargetPose(XRGrabInteractable grab, ref Pose targetPose)
    {
        if (!ShouldLimitReach || grab != HeldGrab)
            return;

        // 목표 자세일 때 이 커플링이 있을 위치
        Vector3 couplingPos;
        if (grab == _grab)
        {
            couplingPos = targetPose.position;
        }
        else
        {
            Transform held = grab.transform;
            Vector3 local = held.InverseTransformPoint(transform.position);
            couplingPos = targetPose.position + targetPose.rotation * Vector3.Scale(local, held.lossyScale);
        }

        Vector3 anchor = _otherEnd.transform.position;
        Vector3 offset = couplingPos - anchor;
        float max = MaxReach;
        if (offset.sqrMagnitude <= max * max)
            return;

        Vector3 limited = anchor + offset.normalized * max;
        targetPose.position += limited - couplingPos;
    }

    /// <summary>XRGrabInteractable의 이동 계산 마지막에 끼어들어 목표 위치를 제한한다.</summary>
    private class ReachLimiter : UnityEngine.XR.Interaction.Toolkit.Transformers.IXRGrabTransformer
    {
        private readonly HoseCoupling _owner;
        public ReachLimiter(HoseCoupling owner) => _owner = owner;

        public bool canProcess => _owner != null && _owner.isActiveAndEnabled;
        public void OnLink(XRGrabInteractable grabInteractable) { }
        public void OnGrab(XRGrabInteractable grabInteractable) { }
        public void OnGrabCountChanged(XRGrabInteractable grabInteractable, Pose targetPose, Vector3 localScale) { }
        public void OnUnlink(XRGrabInteractable grabInteractable) { }

        public void Process(XRGrabInteractable grabInteractable, XRInteractionUpdateOrder.UpdatePhase updatePhase,
            ref Pose targetPose, ref Vector3 localScale)
        {
            _owner.ClampTargetPose(grabInteractable, ref targetPose);
        }
    }



    private float _reconnectBlockedUntil;

    private void OnEnable()
    {
        _grab.selectEntered.AddListener(OnGrabbed);
        _grab.selectExited.AddListener(OnReleased);
    }

    private void OnDisable()
    {
        _grab.selectEntered.RemoveListener(OnGrabbed);
        _grab.selectExited.RemoveListener(OnReleased);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsConnected || _connectPoint == null || other.transform != _connectPoint)
            return;
        if (Time.time < _reconnectBlockedUntil)
            return;
        Connect();
    }

    /// <summary>연결된 커플링을 잡으면 떼어낸다.</summary>
    private void OnGrabbed(SelectEnterEventArgs args)
    {
        if (IsConnected && _detachOnGrab)
            Disconnect();
    }

    /// <summary>
    /// XRGrabInteractable은 잡을 때의 부모·Kinematic 상태를 기억했다가 놓을 때 되돌린다.
    /// 연결된 상태에서 잡아 떼어낸 경우 "연결 지점의 자식 + Kinematic"으로 되돌아가므로 원래대로 고친다.
    /// </summary>
    private void OnReleased(SelectExitEventArgs args)
    {
        if (IsConnected)
            return;
        if (transform.parent != _originalParent)
            transform.SetParent(_originalParent, true);
        _rb.isKinematic = false;
    }

    public void Connect()
    {
        if (IsConnected || _connectPoint == null)
            return;

        // 1. 손에서 뺀다 (Grab은 켜 둔 채로 두어 나중에 다시 잡아 뗄 수 있게 한다)
        if (_grab.isSelected && _grab.interactionManager != null)
        {
            _releaseBuffer.Clear();
            _releaseBuffer.AddRange(_grab.interactorsSelecting);
            foreach (IXRSelectInteractor interactor in _releaseBuffer)
                _grab.interactionManager.SelectExit(interactor, _grab);
        }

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
        _grab.enabled = true;   // 예전 방식(연결 시 Grab 끔)으로 저장된 상태가 있어도 다시 켠다

        IsConnected = false;
        _reconnectBlockedUntil = Time.time + _reconnectDelay;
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
