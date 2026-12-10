using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class ButtonColor : MonoBehaviour
{
    [SerializeField] private XRSimpleInteractable _interactable;
    [SerializeField] private ParticleSystem _particleSystem;
    [SerializeField] private Renderer _renderer;
    [SerializeField] private Color _unClickColor =  Color.yellow;
    [SerializeField] private Color _ClickColor = Color.blue;
    [SerializeField] private Color _originColor = Color.white;
    [SerializeField] private float _size = 20f;
    
    private void OnEnable()
    {
        BindInputEvents();
    }

    private void OnDisable()
    {
        UnBindInputEvents();
    }

    private void BindInputEvents()
    {
        _interactable.hoverEntered.AddListener(OnClick);
        _interactable.hoverExited.AddListener(UnClick);
        _interactable.selectEntered.AddListener(OnSelect);
        _interactable.selectExited.AddListener(OnDeselect);
    }

    private void UnBindInputEvents()
    {
        _interactable.hoverEntered.RemoveListener(OnClick);
        _interactable.hoverExited.RemoveListener(UnClick);
        _interactable.selectEntered.RemoveListener(OnSelect);
        _interactable.selectExited.RemoveListener(OnDeselect);
    }

    private void OnClick(HoverEnterEventArgs args)
    {
        _renderer.material.color = _unClickColor;
    }

    private void UnClick(HoverExitEventArgs args)
    {
        _renderer.material.color = _ClickColor;
    }

    private void OnSelect(SelectEnterEventArgs args)
    {
        Debug.Log("2");
        _particleSystem.emissionRate += _size;
        _renderer.material.color = _originColor;
    }

    private void OnDeselect(SelectExitEventArgs args)
    {
        _renderer.material.color = _originColor;
    }
}
