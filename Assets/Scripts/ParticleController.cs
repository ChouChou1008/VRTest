using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ParticleController : MonoBehaviour
{
    [SerializeField] private XRGrabInteractable _grabInteractable;
    [SerializeField] private InputActionReference _inputAction;
    [SerializeField] private ParticleSystem _particleSystem;
    [SerializeField] private XRBaseController rightController;

    [Tooltip("모두 연결돼 있어야 물을 쏠 수 있는 커플링 (HoseCoupling, HoseCouplingStart).\n" +
             "비워 두면 씬의 모든 HoseCoupling을 자동으로 찾는다.")]
    [SerializeField] private HoseCoupling[] _requiredCouplings;

    private bool _isTriggered;   // Water를 손에 들고 있는지
    private bool _isPressed;     // 발사 버튼을 누르고 있는지

    /// <summary>호스 양쪽 끝(소방차 쪽, Water 쪽)이 모두 연결돼 있는지</summary>
    public bool IsHoseConnected
    {
        get
        {
            if (_requiredCouplings == null || _requiredCouplings.Length == 0)
                return false;
            foreach (HoseCoupling coupling in _requiredCouplings)
            {
                if (coupling == null || !coupling.IsConnected)
                    return false;
            }
            return true;
        }
    }

    private bool CanSpray => _isTriggered && _isPressed && IsHoseConnected;

    private void Awake()
    {
        if (_requiredCouplings == null || _requiredCouplings.Length == 0)
            _requiredCouplings = FindObjectsByType<HoseCoupling>(FindObjectsInactive.Include, FindObjectsSortMode.None);
    }

    private void OnEnable()
    {
        _inputAction.action.Enable();
        BindInputEvents();
    }

    private void OnDisable()
    {
        _inputAction.action.Disable();
        UnbindInputEvents();
    }

    private void BindInputEvents()
    {
        _inputAction.action.performed += OnPlay;
        _inputAction.action.canceled += OnStop;

        _grabInteractable.selectEntered.AddListener(TestSelectEnter);
        _grabInteractable.selectExited.AddListener(TestSelectExit);
    }

    private void UnbindInputEvents()
    {
        _inputAction.action.performed -= OnPlay;
        _inputAction.action.canceled -= OnStop;

        _grabInteractable.selectEntered.RemoveListener(TestSelectEnter);
        _grabInteractable.selectExited.RemoveListener(TestSelectExit);
    }

    private void TestSelectEnter(SelectEnterEventArgs args)
    {
        _isTriggered = true;
    }

    private void TestSelectExit(SelectExitEventArgs args)
    {
        _isTriggered = false;
    }

    private void OnPlay(InputAction.CallbackContext context)
    {
        _isPressed = true;
    }

    private void OnStop(InputAction.CallbackContext context)
    {
        _isPressed = false;
    }

    /// <summary>
    /// 상태를 매 프레임 확인해서 물을 켜고 끈다.
    /// 버튼을 누른 채 연결이 완료되면 바로 나가고, 쏘는 중에 연결이 풀리거나 손을 놓으면 멈춘다.
    /// </summary>
    private void Update()
    {
        bool spray = CanSpray;
        if (spray && !_particleSystem.isPlaying)
        {
            _particleSystem.Play();
            VibrateRight(0.5f, 0.2f);
        }
        else if (!spray && _particleSystem.isPlaying)
            _particleSystem.Stop();
    }
    private void VibrateRight(float amplitude, float duration)
    {
        if (rightController != null)
        {
            rightController.SendHapticImpulse(amplitude, duration);
        }
    }
}
