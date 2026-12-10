using UnityEngine;

public class HoseController : MonoBehaviour
{
    [SerializeField] private LineRenderer _lineRenderer;
    [SerializeField] private Transform _hoseStart;
    [SerializeField] private Transform _hoseEnd;
    
    private void Update()
    {
         _lineRenderer.SetPosition(0, _hoseStart.position);
         _lineRenderer.SetPosition(1, _hoseEnd.position);
    }
}
