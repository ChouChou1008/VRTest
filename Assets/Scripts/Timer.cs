using TMPro;
using UnityEngine;

public class Timer : MonoBehaviour
{
    [SerializeField] private float _timer = 120f;
    [SerializeField] private TextMeshProUGUI _timerText;
    [SerializeField] private GameManager _gameManager;
    [SerializeField] private GameObject _overUI;
    private float _time;
    
    private float _inGameTime;
    public float inGameTime=> _inGameTime;

    private bool _gameOver;
    public bool IsOverGame
    {
        get { return _gameOver; }
    } 
    

    private void Start()
    {
        _time =  _timer;
        DisPlay(_time);
    }

    private void Update()
    {
        if(_gameOver) return;
        if(!_gameManager._isStart) return;
        
        if (_time <= 0f)
        {
            _time = 0f;
            _gameOver = true;
            _overUI.SetActive(true);
            Time.timeScale = 0f;
        }
        _time -= Time.deltaTime;
        _inGameTime += Time.deltaTime;
        DisPlay(_time);

        
    }
    
    private void DisPlay(float time)
    {
        int minutes = Mathf.FloorToInt(time / 60);
        int seconds = Mathf.FloorToInt(time % 60);
        _timerText.text = $" {minutes:00}:{seconds:00}";
    }
}
