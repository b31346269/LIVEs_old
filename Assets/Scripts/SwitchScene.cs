using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Cysharp.Threading.Tasks;


[RequireComponent(typeof(Button))]
public class SwitchScene : MonoBehaviour
{
    [System.Serializable]
    public class DisplayNameEvent : UnityEvent<string> {}

    [SerializeField]
    private string sceneName;

    public DisplayNameEvent onDisplayNameChanged = new DisplayNameEvent();

    void OnEnable()
    {
        GetComponent<Button>().onClick.AddListener(OnButtonClick);
    }

    void OnDisable()
    {
        GetComponent<Button>().onClick.RemoveListener(OnButtonClick);
    }

    void OnButtonClick()
    {
        Debug.Log($"Switch Scene to : {sceneName}");
        string targetScene = sceneName;
#if UNITY_ANDROID
        if (sceneName == "EfficientDet UVC" || sceneName == "EfficientDet PhoneCamera")
            {
                if (sceneName == "EfficientDet UVC")
                    GlobalVar.useUVC = true;
                else if (sceneName == "EfficientDet PhoneCamera")
                    GlobalVar.useUVC = false;
                targetScene = "EfficientDet_android";
            }
#elif UNITY_STANDALONE_WIN
        if (targetScene == "Detect")
        {
            targetScene = "EfficientDet_windows";
        }
#elif UNITY_IOS                  
        throw new System.NotImplementedException("iOS is not supported yet.");
        //if (sceneName == "EfficientDet UVC")
        //{
        //    GlobalVar.useUVC = true;
        //}
        //else if (sceneName == "EfficientDet PhoneCamera")
        //{
        //    GlobalVar.useUVC = false;
        //}
        //targetScene = "EfficientDet_ios";
#else
        Debug.LogError("Unsupported platform");
#endif
        SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
    }
}
