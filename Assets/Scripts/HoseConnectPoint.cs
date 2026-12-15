using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// 호스의 물 공급 쪽 끝(소방차에 꽂는 HoseCouplingStart)을 꽂을 수 있는 연결 지점. 예: 소화전의 Connect.
/// 트리거 콜라이더와 같은 오브젝트에 붙인다. 따로 등록할 필요 없이, 커플링이 트리거에 닿으면 연결된다.
/// </summary>
[DisallowMultipleComponent]
public class HoseConnectPoint : MonoBehaviour
{
    [Tooltip("(선택) 끼워질 위치와 방향. 비우면 자식 'HoseAttach', 그것도 없으면 이 오브젝트를 쓴다")]
    [SerializeField] private Transform _attach;

    [Tooltip("(선택) 연결되는 본체 (예: FireHydrant_Red). 연결 중에는 호스와 이 본체가 서로 부딪히지 않는다. 비우면 부모")]
    [SerializeField] private Transform _owner;

    public Transform Attach
    {
        get
        {
            if (_attach != null) return _attach;
            Transform child = transform.Find("HoseAttach");
            return child != null ? child : transform;
        }
    }

    public Transform Owner => _owner != null ? _owner : (transform.parent != null ? transform.parent : transform);

    private void Awake()
    {
        // XR 기본 소켓이 커플링을 먼저 붙잡으면 HoseCoupling이 연결을 모르게 되므로 끈다.
        if (TryGetComponent(out XRSocketInteractor socket))
            socket.enabled = false;
    }
}
