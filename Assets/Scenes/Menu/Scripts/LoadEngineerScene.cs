using UnityEngine;
using UnityEngine.SceneManagement;


public class LoadEngineerScene : MonoBehaviour
{
    [SerializeField]
    public string EngineerScene;

    [SerializeField] 
    private bool showEngineer = true;

    void Start()
    {
        if (showEngineer)
            SceneManager.LoadScene(EngineerScene, LoadSceneMode.Additive);
    }
}
