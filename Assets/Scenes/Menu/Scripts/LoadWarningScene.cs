using UnityEngine;
using UnityEngine.SceneManagement;


public class LoadWarningScene : MonoBehaviour
{
    [SerializeField]
    public string WarningScene;

    void Start()
    {
        SceneManager.LoadScene(WarningScene, LoadSceneMode.Additive);
    }
}
