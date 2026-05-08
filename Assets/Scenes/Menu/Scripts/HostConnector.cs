using Cysharp.Threading.Tasks;
using Google.Protobuf;
using NativeWebSocket;
using Newtonsoft.Json.Linq;
using StreamDetect;
using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;


public class HostConnector : MonoBehaviour
{
    public static HostConnector Instance { get; private set; }
    private WebSocket webSocket;
    public event Action<byte[]> OnMessageReceived;
    public event Action OnHostConnectorDestroy;

    private string host_IP = "127.0.0.1";
    private string host_Port = "1234";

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

    void Start()
    {
        CheckDBAndInitWebSocket().Forget();
    }

    private async UniTaskVoid CheckDBAndInitWebSocket()
    {
        await UniTask.Delay(500);
        while (DatabaseManager.Instance == null)
        {
            Debug.LogWarning("DatabaseManager 尚未初始化完成，等待 1 秒後重試...");
            await UniTask.Delay(1000);
        }

        Debug.Log("DatabaseManager 已準備就緒，開始初始化 WebSocket。");
        initwebsocket();
    }

    void Update()
    {
        webSocket?.DispatchMessageQueue();
    }

    private void OnDestroy()
    {
        CancelInvoke("CheckStatus");
        //CancelInvoke("Reconnect");

        webSocket?.Close();

        OnHostConnectorDestroy?.Invoke();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private async void initwebsocket()
    {
        if (webSocket != null && webSocket.State != WebSocketState.Closed)
        {
            CancelInvoke("CheckStatus");
            //CancelInvoke("Reconnect");
            await webSocket.Close();
        }
        Setting currentSetting = DatabaseManager.Instance.GetSetting();
        if (currentSetting != null)
        {
            host_IP = currentSetting.HostIP;
            host_Port = currentSetting.HostPort.ToString();
        }
        else
        {
            host_IP = GlobalVar.host_Ip;
            host_Port = GlobalVar.host_Port.ToString();
        }
        InvokeRepeating("CheckStatus", 1f, 1.5f);
        Debug.Log($"初始化 WebSocket 連線到: ws://{host_IP}:{host_Port}");
        webSocket = new WebSocket($"ws://{host_IP}:{host_Port}");
        webSocket.OnMessage += HandleMessageReceived;
        webSocket.OnOpen += HandleConnectionOpen;
        webSocket.OnError += HandleError;
        webSocket.OnClose += HandleConnectionClosed;
        Debug.Log("Connecting to WebSocket server...");
        await webSocket.Connect();
    }

    private void HandleConnectionOpen()
    {
        Debug.Log("WebSocket 連線成功！");
        setReceipt();
    }

    private void CheckStatus()
    {
        if (webSocket != null)
        {
            if (webSocket.State == WebSocketState.Connecting)
            {
                GlobalVar.connect_Status = "Host Connect: Connecting...";
            }
            else if (webSocket.State == WebSocketState.Open)
            {
                GlobalVar.connect_Status = "Host Connect: Opened.";
            }
            else if (webSocket.State == WebSocketState.Closing)
            {
                GlobalVar.connect_Status = "Host Connect: Closing...";
            }
            else if (webSocket.State == WebSocketState.Closed)
            {
                GlobalVar.connect_Status = "Host Connect: Closed.";
            }
            if (webSocket.State == WebSocketState.Closed)
            {
                Debug.Log($"WebSocket 連線已關閉，嘗試重新連線到 WebSocket 伺服器: ws://{host_IP}:{host_Port}...");
                GlobalVar.connect_Status = "Host Connect: Reconnecting...";
                initwebsocket();
                //Reconnect();
            }
        }
        else
        {
            GlobalVar.connect_Status = "Host Connect: 未初始化";
        }
    }

    private void HandleMessageReceived(byte[] messageBytes)
    {
        OnMessageReceived?.Invoke(messageBytes);
    }

    private void HandleError(string errorMessage)
    {
        Debug.LogError($"WebSocket 發生錯誤: {errorMessage}");
    }

    private void HandleConnectionClosed(WebSocketCloseCode closeCode)
    {
        Debug.Log($"closeCode:{closeCode}");
    }

    private  IEnumerable Reconnect()
    {
        Debug.Log("正在重新連線...");
        while (webSocket.State == WebSocketState.Closed || webSocket.State == WebSocketState.Connecting )
        {
            
            Debug.LogWarning("等待 2 秒後重試...");

            yield return new WaitForSeconds(2f);

            
        }
    }

    public void Reconnect_btn()
    {
        Debug.Log("Setting Config已變更，正在重新連線...");

        initwebsocket();
    }

    public void setReceipt()
    {
        //Debug.Log($"條件是否程式: {webSocket != null && webSocket.State == WebSocketState.Open && DatabaseManager.Instance != null}");
        if (webSocket != null && webSocket.State == WebSocketState.Open && DatabaseManager.Instance != null)
        {
            Workpiece workpiece = DatabaseManager.Instance.FindWorkpieceWithID(DatabaseManager.Instance.GetSelectedWorkpieceID());
            if (workpiece != null)
            {
                Debug.Log($"通知 Host 切換工件到 ID: {workpiece.Id}, Name: {workpiece.Name}");//@TODO Host那邊要log切換配方這個事件
                JObject receiptJsonData = JObject.Parse(workpiece.HolesInfo);
                string receiptData = receiptJsonData["hole_detail"].ToString();
                //string receiptData = workpiece.HolesInfo;
                Debug.Log($"工件的 ReceiptData: {receiptData}");
                StreamMessage streamDetect = new StreamMessage
                {
                    Type = MessageType.Init,
                    ReceiptData = new ReceiptData { ReceiptJsonData = receiptData }
                };

                webSocket.Send(streamDetect.ToByteArray());
                Debug.Log("已發送切換工件訊息給 Host。");
                
            }
            else
            {
                Debug.LogWarning("無法找到選定的工件，請確認資料庫中是否有該工件。");
            }
        }
        else
        {
            Debug.LogWarning("無法發送訊息，WebSocket尚未連線。");
        }
    }

    public async Task<bool> sendMessage(byte[] msg)
    {
        if (webSocket != null && webSocket.State == WebSocketState.Open)
        {
            await webSocket.Send(msg);
        }
        else
        {
            Debug.LogWarning("無法發送訊息，WebSocket尚未連線。");
        }
        return true;
    }
}