using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ParticleController : MonoBehaviour
{
    [SerializeField] private XRGrabInteractable _grabInteractable;
    [SerializeField] private InputActionReference _inputAction;
    [SerializeField] private ParticleSystem _particleSystem;

    private bool _isTriggered;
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
        
        _grabInteractable.hoverEntered.AddListener(TestHoverEnter);
        _grabInteractable.hoverExited.AddListener(TestHoverExit);
        _grabInteractable.selectEntered.AddListener(TestSelectEnter);
        _grabInteractable.selectExited.AddListener(TestSelectExit);
    }

    private void UnbindInputEvents()
    {
        _inputAction.action.performed -= OnPlay;
        _inputAction.action.canceled -= OnStop;
        
        _grabInteractable.hoverEntered.RemoveListener(TestHoverEnter);
        _grabInteractable.hoverExited.RemoveListener(TestHoverExit);
        _grabInteractable.selectEntered.RemoveListener(TestSelectEnter);
        _grabInteractable.selectExited.RemoveListener(TestSelectExit);
    }
    private void TestHoverEnter(HoverEnterEventArgs args)
    {

    }

    private void TestHoverExit(HoverExitEventArgs args)
    {

    }

    private void TestSelectEnter(SelectEnterEventArgs args)
    {

        _isTriggered =  true;
    }

    private void TestSelectExit(SelectExitEventArgs args)
    {
        _isTriggered = false;
        _particleSystem.Stop();
    }
    
    
    private void OnPlay(InputAction.CallbackContext context)
    {
        if (!_isTriggered) return;
        _particleSystem.Play();
    }
    private void OnStop(InputAction.CallbackContext context)
    {
        _particleSystem.Stop();
    }
}
