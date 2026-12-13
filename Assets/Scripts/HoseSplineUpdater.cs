using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

public class HoseSplineUpdater : MonoBehaviour
{
    [SerializeField] private SplineContainer _container;
    
    [SerializeField] private List<Transform> _points = new List<Transform>();

    // 컴포넌트를 처음 붙이거나 Reset할 때 같은 오브젝트의 SplineContainer를 자동으로 연결
    private void Reset()
    {
        _container = GetComponent<SplineContainer>();
    }

    private void Awake()
    {
        if (_container == null)
            _container = GetComponent<SplineContainer>();
    }

   
    public void SetPoints(List<Transform> points)
    {
        _points = points;
    }
    
    private void LateUpdate()
    {
        if (_container == null || _points == null || _points.Count < 2)
            return;

        Spline spline = _container.Spline;

        for (int i = 0; i < _points.Count; i++)
        {
            if (_points[i] == null)
                continue;
            
            Vector3 localPosition = transform.InverseTransformPoint(_points[i].position);
            BezierKnot knot = new BezierKnot(localPosition);

            if (i < spline.Count)
                spline[i] = knot;                              // 이미 있는 점은 위치만 덮어쓰기
            else
                spline.Add(knot, TangentMode.AutoSmooth);      // 부족한 점은 추가 (곡선이 부드럽게 이어지도록)
        }

        // 따라갈 대상이 줄었으면 남는 점 제거
        while (spline.Count > _points.Count)
            spline.RemoveAt(spline.Count - 1);
    }
}
