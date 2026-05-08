using Cysharp.Threading.Tasks;
using System.IO;
using TMPro;
using UnityEngine;


public class Warning : MonoBehaviour
{
    public static Warning Instance { get; private set; }

    [SerializeField]
    private GameObject WarningBlocker;

    [SerializeField]
    private GameObject UIBlocker;

    private CanvasGroup WarningCanvasGroup;
    private TextMeshProUGUI WarningText;
    private CanvasGroup UIBlockCanvasGroup;
    private TextMeshProUGUI UIBlockText;

    private void Start()
    {
        WarningCanvasGroup = WarningBlocker.GetComponent<CanvasGroup>();
        WarningText = WarningBlocker.GetComponentInChildren<TextMeshProUGUI>();
        WarningBlocker.SetActive(false);
        UIBlockCanvasGroup = UIBlocker.GetComponent<CanvasGroup>();
        UIBlockText = UIBlocker.GetComponentInChildren<TextMeshProUGUI>();
        UIBlocker.SetActive(false);
    }
    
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

    public void ActiveUIBlocker(string Message)
    {
        CanvasGroup UIBlockerCanvasGroup = UIBlocker.GetComponent<CanvasGroup>();
        UIBlockText.text = Message;
        UIBlockerCanvasGroup.alpha = 1f;
        UIBlockerCanvasGroup.blocksRaycasts = true;
        UIBlockerCanvasGroup.interactable = true;
        UIBlocker.SetActive(true);
    }

    public void InActiveUIBlocker()
    {
        CanvasGroup UIBlockerCanvasGroup = UIBlocker.GetComponent<CanvasGroup>();
        UIBlockerCanvasGroup.alpha = 0f;
        UIBlockerCanvasGroup.blocksRaycasts = false;
        UIBlockerCanvasGroup.interactable = false;
        UIBlocker.SetActive(false);
    }

    public async void ShowWarning(string WarningMessage)
    {
        WarningText.text = WarningMessage;
        WarningCanvasGroup.alpha = 1f;
        WarningCanvasGroup.blocksRaycasts = true;
        WarningCanvasGroup.interactable = true;
        WarningBlocker.SetActive(true);
        await UniTask.Delay(2000);
        WarningCanvasGroup.alpha = 0f;
        WarningCanvasGroup.blocksRaycasts = false;
        WarningCanvasGroup.interactable = false;
        WarningBlocker.SetActive(false);
    }

    public async void ShowPlaceholderWarning(TMP_InputField InputField, string WarningMessage)
    {
        TMP_Text placeholderText = InputField.placeholder as TMP_Text;
        string originalText = placeholderText.text;
        placeholderText.text = WarningMessage;
        placeholderText.color = Color.red;
        await UniTask.Delay(3000);
        placeholderText.text = originalText;
        placeholderText.color = Color.gray;
    }
}
