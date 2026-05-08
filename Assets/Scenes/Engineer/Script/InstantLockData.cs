using TMPro;
using UnityEngine;


public class InstantLockData : MonoBehaviour
{
    [SerializeField]
    private TextMeshProUGUI Instant_Lock_Data;

    private void OnEnable()
    {
        GlobalVar.OnInstantDataChanged += UpdateText;
        UpdateText(GlobalVar.instant_Data);
    }

    private void UpdateText(string Data)
    {
        if (Instant_Lock_Data != null)
        {
            Instant_Lock_Data.text = Data;
        }
    }
}
