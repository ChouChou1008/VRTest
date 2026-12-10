using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class Connect : MonoBehaviour
{
    [SerializeField] private XRSocketInteractor _interactor;

    private void OnEnable()
    {
        BindInputEvents();
    }

    private void OnDisable()
    {
        UnbindInputEvents();
    }

    private void BindInputEvents()
    {
        _interactor.hoverEntered.AddListener(TestHoverEnter);
        _interactor.hoverExited.AddListener(TestHoverExit);
        _interactor.selectEntered.AddListener(TestSelectEnter);
        _interactor.selectExited.AddListener(TestSelectExit);
    }

    private void UnbindInputEvents()
    {
        _interactor.hoverEntered.RemoveListener(TestHoverEnter);
        _interactor.hoverExited.RemoveListener(TestHoverExit);
        _interactor.selectEntered.RemoveListener(TestSelectEnter);
        _interactor.selectExited.RemoveListener(TestSelectExit);
    }

    private void TestHoverEnter(HoverEnterEventArgs args)
    {
        Debug.Log("Hover Entered: " +"HoverEntered" );
    }

    private void TestHoverExit(HoverExitEventArgs args)
    {
        Debug.Log("Hover Exited: "+"HoverExit");
    }

    private void TestSelectEnter(SelectEnterEventArgs args)
    {
        Debug.Log("Select Entered: "+"SelectEnter");
    }

    private void TestSelectExit(SelectExitEventArgs args)
    {
        Debug.Log("Select Exited: "+"SelectExit");
    }
}
