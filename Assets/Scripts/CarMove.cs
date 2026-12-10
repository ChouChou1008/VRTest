using UnityEngine;

public class CarMove : MonoBehaviour
{
    [SerializeField] private Grab _sphere;
    [SerializeField] private Grab _sphere1;
    [SerializeField] private Grab _sphere2;
    [SerializeField] private Grab _sphere3;
    [SerializeField] private Grab _carBody;
    [SerializeField] private float _speed;
    
    private Rigidbody _rb;
    private bool _hasBody;
    private bool _carwheel1,_carwheel2, _carwheel3,_carwheel4;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }
    private void Update()
    {
        _hasBody = _carBody.IsClick;
        if (Check() && _hasBody)
        {
            Debug.Log("조합 완성");
            _rb.useGravity = true;
            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.right * _speed;
        }
    }

    private bool Check()
    {
        _carwheel1 = _sphere.IsClick;
        _carwheel2 = _sphere1.IsClick;
        _carwheel3 = _sphere2.IsClick;
        _carwheel4 = _sphere3.IsClick;
        

        if ((_carwheel1 && _carwheel2 && _carwheel3 && _carwheel4) != false)
        {
            return true;
        }
        return false;
    }
    
    
}
