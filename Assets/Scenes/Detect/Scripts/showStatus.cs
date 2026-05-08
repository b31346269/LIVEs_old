using UnityEngine;


public class showStatus : MonoBehaviour
{
    [SerializeField] TMPro.TMP_Text selectedReceipt;
    [SerializeField] TMPro.TMP_Text statusText;
    
    private void OnEnable()
    {
        InvokeRepeating("UpdateStatusText", 0f, 1.5f);
    }

    private void UpdateStatusText()
    {
        string newStatus = GlobalVar.connectStatus;
        if (newStatus == "Host Connect: Connecting...")
        {
            statusText.color = Color.cyan;
        }
        else if (newStatus == "Host Connect: Opened.")
        {
            statusText.color = Color.green;
        }
        else if (newStatus == "Host Connect: Closing...")
        {
            statusText.color = Color.red;
        }
        else if (newStatus == "Host Connect: Closed.")
        {
            statusText.color = Color.red;
        }
        else if (newStatus == "Host Connect: Reconnecting...")
        {
            statusText.color = Color.blue;
        }
        else if (newStatus == "Host Connect: Not Initialize...")
        {
            statusText.color = Color.yellow;
        }
        else
        {
            statusText.color = Color.white;
        }
        statusText.text = newStatus;
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        //statusText.text = "Status: Ready";
        selectedReceipt.text = $"Selected receipt:  {DatabaseManager.Instance.FindWorkpieceWithID(DatabaseManager.Instance.GetSelectedWorkpieceID()).Name}";
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    void OnDisable()
    {
        CancelInvoke("UpdateStatusText");
    }
}
