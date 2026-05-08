using TMPro;
using UnityEngine;


public class ConnectStatus : MonoBehaviour
{
    [SerializeField]
    private TextMeshProUGUI Host_IP;

    [SerializeField]
    private TextMeshProUGUI Host_Port;

    [SerializeField]
    private TextMeshProUGUI Host_Connect;

    private void OnEnable()
    {
        Host_IP.text = "Host IP: " + GlobalVar.host_Ip;
        Host_Port.text = "Host Port: " + GlobalVar.host_Port;
        Host_Connect.text = "Host Connect: connecting...";

        GlobalVar.OnHostIpChanged += UpdateIpText;
        GlobalVar.OnHostPortChanged += UpdatePortText;
        GlobalVar.OnConnectStatusChanged += UpdateStatusText;
    }

    private void OnDisable()
    {
        GlobalVar.OnHostIpChanged -= UpdateIpText;
        GlobalVar.OnHostPortChanged -= UpdatePortText;
    }

    private void UpdateIpText(string newIp)
    {
        Host_IP.text = "Host IP: " + newIp;
    }

    private void UpdatePortText(int newPort)
    {
        Host_Port.text = "Host Port: " + newPort;
    }

    private void UpdateStatusText(string newStatus)
    {
        if (newStatus == "Host Connect: Connecting...")
        {
            Host_Connect.color = GlobalVar.proccessColor;
        }
        else if (newStatus == "Host Connect: Opened.")
        {
            Host_Connect.color = GlobalVar.operateColor;
        }
        else if (newStatus == "Host Connect: Closing...")
        {
            Host_Connect.color = GlobalVar.errorColor;
        }
        else if (newStatus == "Host Connect: Closed.")
        {
            Host_Connect.color = GlobalVar.idleColor;
        }
        else if (newStatus == "Host Connect: Reconnecting...")
        {
            Host_Connect.color = GlobalVar.proccessColor;
        }
        else if (newStatus == "Host Connect: Not Initialize...")
        {
            Host_Connect.color = GlobalVar.errorColor;
        }
        else
        {
            Host_Connect.color = GlobalVar.disableColor;
        }
        Host_Connect.text = newStatus;
    }
}
