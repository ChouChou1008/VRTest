using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    [SerializeField] private GameObject _count;
    [SerializeField] private GameObject _StartButton;
    [SerializeField] private GameObject _locomotion;
    [SerializeField] private GameObject _rightController;
    [SerializeField] private GameObject _rightControllerTeleport;
    [SerializeField] private GameObject _Timer;

    [SerializeField] private GameObject _Image;

    public bool _isStart;
    private void Start()
    {
        _StartButton.SetActive(true);
        _locomotion.SetActive(false);
        _rightController.SetActive(false);
        _rightControllerTeleport.SetActive(false);
        _Image.SetActive(false);
        _count.SetActive(false);
        _Timer.SetActive(false);
    }

    public void GameStart()
    {
        Debug.Log("GameStart");
        _StartButton.SetActive(false);
        _locomotion.SetActive(true);
        _rightControllerTeleport.SetActive(true);
        _count.SetActive(true);
        _Timer.SetActive(true);
        _Image.SetActive(false);
        _isStart =  true;
    }

    public void Setting()
    {
        _Image.SetActive(true);
    }

    public void ExitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
    Application.Quit();
#endif
    }
}
