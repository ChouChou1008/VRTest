using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public class FireGameManager : MonoBehaviour
{
    [SerializeField] private List<FireState> _fireStates = new ();
    [SerializeField] private TMP_Text _countText;
    [SerializeField] private GameObject _clearPanel;
    [SerializeField] private string _countFormat = "Extinguished Count {0} / {1}";
    [SerializeField] private TextMeshProUGUI _clearUI;
    [SerializeField] private Timer _timer;
    
    public UnityEvent onClear;

    private int _extinguishedCount;
    private bool _isClear;

    public bool IsClear => _isClear;

    private void Awake()
    {
        if (_fireStates.Count == 0)
        {
            _fireStates.AddRange(FindObjectsByType<FireState>(FindObjectsSortMode.None));
        }

        if (_clearPanel != null)
        {
            _clearPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        BindEvents();
    }

    private void OnDisable()
    {
        UnBindEvents();
    }

    private void Start()
    {
        _extinguishedCount = 0;
        foreach (FireState fireState in _fireStates)
        {
            if (fireState != null && fireState.IsExtinguished)
            {
                _extinguishedCount++;
            }
        }
        UpdateCountText();
        CheckClear();
    }

    private void BindEvents()
    {
        foreach (FireState fireState in _fireStates)
        {
            if (fireState == null) continue;
            fireState.OnExtinguished += OnFireExtinguished;
        }
    }

    private void UnBindEvents()
    {
        foreach (FireState fireState in _fireStates)
        {
            if (fireState == null) continue;
            fireState.OnExtinguished -= OnFireExtinguished;
        }
    }

    private void OnFireExtinguished(FireState fireState)
    {
        _extinguishedCount++;
        UpdateCountText();
        CheckClear();
    }

    private void UpdateCountText()
    {
        if (_countText == null) return;
        _countText.text = string.Format(_countFormat, _extinguishedCount, _fireStates.Count);
    }

    private void CheckClear()
    {
        if (_isClear) return;
        if (_fireStates.Count == 0) return;
        if (_extinguishedCount < _fireStates.Count) return;

        _isClear = true;
        Debug.Log("게임 클리어");

        if (_clearPanel != null)
        {
            _clearPanel.SetActive(true);
            int minutes = Mathf.FloorToInt(_timer.inGameTime / 60);
            int seconds = Mathf.FloorToInt(_timer.inGameTime % 60);
            _clearUI.text = $" Total Time : {minutes:00}:{seconds:00}";
            Time.timeScale = 0f;
        }
        onClear?.Invoke();
    }
}
