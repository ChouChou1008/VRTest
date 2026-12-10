using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class Grab : MonoBehaviour
{
    [SerializeField] private XRGrabInteractable _grab;

    public bool IsClick { get; set; }
    
    private void OnEnable()
    {
        BingInputEvent();
    }
    private void OnDisable()
    {
        UnBingInputEvent();
    }
    

    private void BingInputEvent()
    {
        _grab.hoverExited.AddListener(OnClick);
        _grab.selectExited.AddListener(OnClickExit);
    }
    private void UnBingInputEvent()
    {
        _grab.hoverExited.RemoveListener(OnClick);
        _grab.selectExited.RemoveListener(OnClickExit);
    }

    private void OnClick(HoverExitEventArgs args)
    {
        Debug.Log("OnClick");
        IsClick = true;
    }
    private void OnClickExit(SelectExitEventArgs args)
    {
        IsClick = false;
        Debug.Log("OnClickExit");
    }
}
