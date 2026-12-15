using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class ParticleController : MonoBehaviour
{
    [SerializeField] private XRGrabInteractable _grabInteractable;
    [SerializeField] private InputActionReference _inputAction;
    [SerializeField] private ParticleSystem _particleSystem;
    [SerializeField] private XRBaseInputInteractor rightController;
    
    [SerializeField] private HoseCoupling[] _requiredCouplings;

    private bool _isTriggered;
    private bool _isPressed;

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
        rightController = args.interactorObject as XRBaseInputInteractor;
    }

    private void TestSelectExit(SelectExitEventArgs args)
    {
        _isTriggered = false;
        rightController = null;
    }

    private void OnPlay(InputAction.CallbackContext context)
    {
        _isPressed = true;
    }

    private void OnStop(InputAction.CallbackContext context)
    {
        _isPressed = false;
    }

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
