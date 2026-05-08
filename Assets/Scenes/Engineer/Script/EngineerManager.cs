using Serenegiant.UVC;
using UnityEngine;


public class EngineerManager : MonoBehaviour
{
    public static EngineerManager Instance;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
