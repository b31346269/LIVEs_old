using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Unity.WebRTC;

public class WebRTCVideoClient : MonoBehaviour
{
    [Header("Server Settings")]
    [Tooltip("Python 服務器地址，本機使用 localhost，區網使用實際 IP")]
    public string serverHost = "localhost";
    public int serverPort = 8080;

    [Header("UI Components")]
    public RawImage receivedVideoDisplay;  // 顯示接收到的處理後影像
    public RawImage localVideoDisplay;     // (可選) 顯示本地攝像頭影像
    public Text statusText;

    [Header("WebCam Settings")]
    public int webcamWidth = 640;
    public int webcamHeight = 480;
    public int webcamFPS = 30;

    private RTCPeerConnection peerConnection;
    private WebCamTexture webCamTexture;
    private VideoStreamTrack videoTrack;
    private Texture receivedTexture;

    private bool isConnecting = false;

    private string ServerUrl => $"http://{serverHost}:{serverPort}/offer";

    void Start()
    {
        UpdateStatus("Starting WebRTC Client...");
        StartCoroutine(SetupConnection());
    }

    IEnumerator SetupConnection()
    {
        if (isConnecting)
        {
            Debug.LogWarning("Already connecting...");
            yield break;
        }

        isConnecting = true;
        UpdateStatus("Setting up connection...");

        // 1. 初始化攝像頭
        UpdateStatus("Initializing webcam...");
        yield return InitializeWebcam();

        if (webCamTexture == null || !webCamTexture.isPlaying)
        {
            UpdateStatus("Failed to initialize webcam");
            isConnecting = false;
            yield break;
        }

        // 2. 創建 PeerConnection
        UpdateStatus("Creating peer connection...");
        CreatePeerConnection();

        // 3. 創建並發送 Offer
        UpdateStatus("Creating offer...");
        yield return CreateAndSendOffer();

        isConnecting = false;
    }

    IEnumerator InitializeWebcam()
    {
        // 獲取可用的攝像頭
        WebCamDevice[] devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            Debug.LogError("No webcam found!");
            UpdateStatus("Error: No webcam found!");
            yield break;
        }

        Debug.Log($"Found {devices.Length} webcam(s)");
        for (int i = 0; i < devices.Length; i++)
        {
            Debug.Log($"Webcam {i}: {devices[i].name}");
        }

        // 使用第一個攝像頭
        webCamTexture = new WebCamTexture(devices[0].name, webcamWidth, webcamHeight, webcamFPS);
        webCamTexture.Play();

        // 等待攝像頭啟動
        float timeout = 5f;
        float elapsed = 0f;
        while (!webCamTexture.didUpdateThisFrame && elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (!webCamTexture.didUpdateThisFrame)
        {
            Debug.LogError("Webcam failed to start!");
            UpdateStatus("Error: Webcam failed to start!");
            yield break;
        }

        Debug.Log($"Webcam started: {webCamTexture.width}x{webCamTexture.height} @ {webCamTexture.requestedFPS}fps");

        // 可選：在 UI 上顯示本地攝像頭畫面
        if (localVideoDisplay != null)
        {
            localVideoDisplay.texture = webCamTexture;
        }

        UpdateStatus("Webcam initialized");
    }

    void CreatePeerConnection()
    {
        // 配置 ICE servers（與 Python 服務器一致）
        var configuration = new RTCConfiguration
        {
            iceServers = new RTCIceServer[]
            {
                new RTCIceServer { urls = new string[] { "stun:stun.l.google.com:19302" } },
                new RTCIceServer { urls = new string[] { "stun:stun1.l.google.com:19302" } }
            }
        };

        peerConnection = new RTCPeerConnection(ref configuration);

        // 創建視頻軌道
        videoTrack = new VideoStreamTrack(webCamTexture);

        // 添加軌道到 PeerConnection
        // 添加軌道時指定方向
        var sender = peerConnection.AddTrack(videoTrack);
        Debug.Log($"Added video track, sender: {sender != null}");
        // 確保可以接收視頻
        var transceivers = peerConnection.GetTransceivers();
        foreach (var transceiver in transceivers)
        {
            Debug.Log($"Transceiver - Direction: {transceiver.Direction}, CurrentDirection: {transceiver.CurrentDirection}");

            // 確保方向為 sendrecv
            if (transceiver.Receiver.Track.Kind == TrackKind.Video)
            {
                transceiver.Direction = RTCRtpTransceiverDirection.SendRecv;
                Debug.Log("Set video transceiver to SendRecv");
            }
        }
        //peerConnection.AddTrack(videoTrack);
        //Debug.Log("Added video track to peer connection");

        // 設置事件監聽器
        peerConnection.OnIceCandidate = candidate =>
        {
            Debug.Log($"ICE Candidate: {candidate.Candidate}");
        };

        peerConnection.OnIceConnectionChange = state =>
        {
            Debug.Log($"ICE Connection State: {state}");
            UpdateStatus($"ICE: {state}");
        };

        peerConnection.OnConnectionStateChange = state =>
        {
            Debug.Log($"Connection State: {state}");
            UpdateStatus($"Connection: {state}");

            if (state == RTCPeerConnectionState.Connected)
            {
                UpdateStatus("Connected! Receiving processed video...");
            }
            else if (state == RTCPeerConnectionState.Failed)
            {
                UpdateStatus("Connection failed!");
            }
        };

        peerConnection.OnTrack = e =>
        {
            Debug.Log($"Received track: {e.Track.Kind}");

            if (e.Track is VideoStreamTrack videoTrack)
            {
                Debug.Log("Setting up received video track");
                videoTrack.OnVideoReceived += OnVideoReceived;
            }
        };
    }
    private int receivedFrameCount = 0;
    private void OnVideoReceived(Texture texture)
    {
        Debug.Log($"OnVideoReceived called! Texture: {texture?.width}x{texture?.height}");
        receivedFrameCount++;

        if (receivedFrameCount <= 5 || receivedFrameCount % 30 == 0)
        {
            Debug.Log($"=== OnVideoReceived called! Frame {receivedFrameCount} ===");
        }

        if (texture == null)
        {
            Debug.LogError($"Frame {receivedFrameCount}: Received NULL texture!");
            return;
        }

        if (receivedFrameCount <= 5)
        {
            Debug.Log($"Frame {receivedFrameCount}: Texture {texture.width}x{texture.height}, Type: {texture.GetType().Name}");
        }

        if (receivedVideoDisplay != null)
        {
            receivedVideoDisplay.texture = texture;
            receivedTexture = texture;
        }
        else
        {
            Debug.LogError("receivedVideoDisplay is null!");
        }

        if (texture == null)
        {
            Debug.LogError("Received null texture!");
            return;
        }

        if (receivedVideoDisplay != null)
        {
            receivedVideoDisplay.texture = texture;
            receivedTexture = texture;
            Debug.Log($"Displaying received video: {texture.width}x{texture.height}");
        }
        else
        {
            Debug.LogError("receivedVideoDisplay is null!");
        }
    }

    IEnumerator CreateAndSendOffer()
    {
        // 創建 offer
        var offerOptions = new RTCOfferAnswerOptions
        {
            iceRestart = false
        };

        var offerOp = peerConnection.CreateOffer(ref offerOptions);
        yield return offerOp;

        if (offerOp.IsError)
        {
            Debug.LogError($"Create Offer Error: {offerOp.Error.message}");
            UpdateStatus($"Error creating offer: {offerOp.Error.message}");
            yield break;
        }

        var offer = offerOp.Desc;
        Debug.Log($"Created offer, SDP length: {offer.sdp.Length}");

        // 設置本地描述
        var setLocalOp = peerConnection.SetLocalDescription(ref offer);
        yield return setLocalOp;

        if (setLocalOp.IsError)
        {
            Debug.LogError($"Set Local Description Error: {setLocalOp.Error.message}");
            UpdateStatus($"Error setting local description");
            yield break;
        }

        Debug.Log("Local description set successfully");

        // 發送 offer 到服務器
        yield return SendOfferToServer(offer);
    }

    IEnumerator SendOfferToServer(RTCSessionDescription offer)
    {
        var offerData = new OfferData
        {
            sdp = offer.sdp,
            type = offer.type.ToString().ToLower()
        };

        string jsonData = JsonUtility.ToJson(offerData);
        Debug.Log($"Sending offer to {ServerUrl}");
        Debug.Log($"Offer type: {offerData.type}");

        byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonData);

        UnityWebRequest www = new UnityWebRequest(ServerUrl, "POST");
        www.uploadHandler = new UploadHandlerRaw(bodyRaw);
        www.downloadHandler = new DownloadHandlerBuffer();
        www.SetRequestHeader("Content-Type", "application/json");

        yield return www.SendWebRequest();

        if (www.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"Server request failed: {www.error}");
            Debug.LogError($"Response Code: {www.responseCode}");
            UpdateStatus($"Server error: {www.error}");
            www.Dispose();
            yield break;
        }

        Debug.Log($"Server response received: {www.downloadHandler.text}");

        // 解析回應
        bool parseSuccess = ParseAndSetAnswer(www.downloadHandler.text);
        www.Dispose();

        if (!parseSuccess)
        {
            yield break;
        }

        Debug.Log("Remote description set successfully!");
        UpdateStatus("Waiting for connection...");
    }

    bool ParseAndSetAnswer(string responseText)
    {
        OfferData answerData = null;

        // 嘗試解析 JSON
        try
        {
            answerData = JsonUtility.FromJson<OfferData>(responseText);
        }
        catch (Exception e)
        {
            Debug.LogError($"Error parsing server response: {e.Message}");
            UpdateStatus($"Error parsing response");
            return false;
        }

        if (answerData == null || string.IsNullOrEmpty(answerData.sdp))
        {
            Debug.LogError("Invalid answer data received");
            UpdateStatus("Invalid answer data");
            return false;
        }

        var answer = new RTCSessionDescription
        {
            type = RTCSdpType.Answer,
            sdp = answerData.sdp
        };

        Debug.Log($"Parsed answer, SDP length: {answer.sdp.Length}");

        // 設置遠端描述 - 這是同步操作
        StartCoroutine(SetRemoteDescriptionCoroutine(answer));

        return true;
    }

    IEnumerator SetRemoteDescriptionCoroutine(RTCSessionDescription answer)
    {
        var setRemoteOp = peerConnection.SetRemoteDescription(ref answer);
        yield return setRemoteOp;

        if (setRemoteOp.IsError)
        {
            Debug.LogError($"Set Remote Description Error: {setRemoteOp.Error.message}");
            UpdateStatus($"Error setting remote description");
        }
        else
        {
            Debug.Log("Remote description set successfully");
        }
    }

    private void UpdateStatus(string message)
    {
        Debug.Log($"Status: {message}");
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    void OnDestroy()
    {
        CleanupResources();
    }

    void OnApplicationQuit()
    {
        CleanupResources();
    }

    private void CleanupResources()
    {
        Debug.Log("Cleaning up WebRTC resources...");

        // 停止攝像頭
        if (webCamTexture != null && webCamTexture.isPlaying)
        {
            webCamTexture.Stop();
            Debug.Log("Webcam stopped");
        }

        // 釋放視頻軌道
        if (videoTrack != null)
        {
            videoTrack.Dispose();
            videoTrack = null;
            Debug.Log("Video track disposed");
        }

        // 關閉並釋放 PeerConnection
        if (peerConnection != null)
        {
            peerConnection.Close();
            peerConnection.Dispose();
            peerConnection = null;
            Debug.Log("Peer connection closed and disposed");
        }

        Debug.Log("WebRTC resources cleaned up");
    }

    // 公共方法，可以從 UI 按鈕調用
    public void Reconnect()
    {
        CleanupResources();
        StartCoroutine(SetupConnection());
    }
}

[Serializable]
public class OfferData
{
    public string sdp;
    public string type;
}