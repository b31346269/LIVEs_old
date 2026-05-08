using TMPro;
using UnityEngine;


public class SettingHost : MonoBehaviour
{
    [SerializeField]
    private TMP_InputField hostIP_inp;
    
    [SerializeField]
    private TMP_InputField hostPort_inp;
    
    [SerializeField]
    private TMP_InputField confidence_inp;

    [SerializeField]
    private TMP_InputField pageSize_inp;

    //TODO 新增一個button讓程式自動檢測支援的Delegate Type，但仍然要讓使用者可以手動選擇

    void Start()
    {
        if (DatabaseManager.Instance != null)
        {
            Setting currentSetting = DatabaseManager.Instance.GetSetting();
            hostIP_inp.text = currentSetting.HostIP;
            hostPort_inp.text = currentSetting.HostPort.ToString();
            confidence_inp.text = currentSetting.Confidence.ToString();
            pageSize_inp.text = currentSetting.HistoryPageSize.ToString();
        }
        else
        {
            Debug.LogError("DatabaseManager 實例未找到，請檢查場景設定。");
        }
    }

    public void OnSaveButtonClick()
    {
        Debug.Log($"儲存設定: HostIP={hostIP_inp.text}, HostPort={hostPort_inp.text}, Confidence={confidence_inp.text}, HistoryPageSize={pageSize_inp.text}");
        if (DatabaseManager.Instance != null)
        {
            DatabaseManager.Instance.UpdateSetting(hostIP_inp.text, int.Parse(hostPort_inp.text), float.Parse(confidence_inp.text), int.Parse(pageSize_inp.text));
            Debug.Log("設定已成功儲存！");
        }   
        else
        {
            Debug.LogError("DatabaseManager 實例未找到。");
            return;
        }
        HostConnector.Instance.Reconnect_btn();
    }

    public void OnClearDataButtonClick()
    {
        DatabaseManager.Instance.RemoveAllData();
    }
}
