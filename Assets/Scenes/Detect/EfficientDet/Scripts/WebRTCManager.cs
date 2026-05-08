using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using TextureSource;
using Unity.WebRTC;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(VirtualTextureSource))]
public class WebRTCManager : MonoBehaviour
{
    [Header("連線設定")]
    [Tooltip("Python 信令伺服器 IP 位址")]
    public string signalingServerIP = "127.0.0.1";

    [Tooltip("Python 信令伺服器埠號")]
    public int signalingServerPort = 8765;

    [Tooltip("顯示處理後視訊的 RawImage")]
    public UnityEngine.UI.RawImage displayImage;

    [Tooltip("視訊解析度寬度")]
    public int videoWidth = 1280;

    [Tooltip("視訊解析度高度")]
    public int videoHeight = 720;

    [Header("除錯資訊")]
    [Tooltip("顯示狀態訊息的 UI Text")]
    public UnityEngine.UI.Text statusText;

    [Tooltip("是否在 Console 顯示詳細日誌")]
    public bool verboseLogging = true;

    // WebRTC 相關
    private RTCPeerConnection peerConnection;
    private MediaStream sendStream;
    private VideoStreamTrack videoTrack;

    // 視訊相關
    private RenderTexture sendRenderTexture;
    public RawImage localVideoDisplay;

    // 信令相關
    private TcpClient signalingClient;
    private NetworkStream signalingStream;
    private bool isConnected = false;

    // ICE 收集狀態
    private bool iceGatheringComplete = false;

    // 狀態
    private string connectionStatus = "未連線";
    private bool isStreaming = false;

    void Start()
    {
        sendRenderTexture = new RenderTexture(videoWidth, videoHeight, 0, RenderTextureFormat.BGRA32);
        sendRenderTexture.Create();

        Log($"已創建 RenderTexture: {sendRenderTexture.width}x{sendRenderTexture.height}, 格式: {sendRenderTexture.format}");

        if (TryGetComponent(out VirtualTextureSource source))
        {
            source.OnTexture.AddListener(invoke_webCam);
            Log("已註冊 VirtualTextureSource 回調");
        }

        Log("VideoProcessorClient 已啟動");
        StartCoroutine(ConnectAndStream());
    }

    private void invoke_webCam(Texture texture)
    {
        if (texture != null && sendRenderTexture != null)
        {
            localVideoDisplay.texture = texture;
            Graphics.Blit(texture, sendRenderTexture);

        }
    }

    IEnumerator ConnectAndStream()
    {
        yield return StartCoroutine(ConnectToSignalingServer());

        if (!isConnected)
        {
            LogError("無法連線到信令伺服器");
            yield break;
        }

        SetupWebRTC();
        yield return StartCoroutine(CreateAndSendOffer());
        yield return StartCoroutine(WaitForAnswer());
    }

    IEnumerator ConnectToSignalingServer()
    {
        Log($"正在連線到信令伺服器 {signalingServerIP}:{signalingServerPort}...");
        UpdateStatus("連線中...");

        bool connectComplete = false;
        Exception connectException = null;

        ThreadPool.QueueUserWorkItem(async _ =>
        {
            try
            {
                signalingClient = new TcpClient();
                signalingClient.ReceiveTimeout = 60000; // 60 秒超時
                signalingClient.SendTimeout = 60000;

                await signalingClient.ConnectAsync(signalingServerIP, signalingServerPort);
                signalingStream = signalingClient.GetStream();
                isConnected = true;
            }
            catch (Exception e)
            {
                connectException = e;
                isConnected = false;
            }
            finally
            {
                connectComplete = true;
            }
        });

        while (!connectComplete)
        {
            yield return null;
        }

        if (isConnected)
        {
            Log("已連線到信令伺服器");
            UpdateStatus("已連線到信令伺服器");
        }
        else if (connectException != null)
        {
            LogError($"連線失敗: {connectException.Message}");
        }
    }

    void SetupWebRTC()
    {
        Log("設定 WebRTC 連線...");

        RTCConfiguration config = default;
        config.iceServers = new RTCIceServer[]
        {
            new RTCIceServer { urls = new string[] { "stun:stun.l.google.com:19302" } }
        };

        peerConnection = new RTCPeerConnection(ref config);

        peerConnection.OnIceCandidate = candidate =>
        {
            Log($"ICE Candidate: {candidate.Candidate}");
        };

        peerConnection.OnIceGatheringStateChange = state =>
        {
            Log($"ICE 收集狀態: {state}");

            if (state == RTCIceGatheringState.Complete)
            {
                iceGatheringComplete = true;
                Log("✅ ICE 收集已完成");
            }
        };

        peerConnection.OnIceConnectionChange = state =>
        {
            Log($"ICE 連線狀態: {state}");
            UpdateStatus($"ICE 狀態: {state}");

            if (state == RTCIceConnectionState.Connected)
            {
                Log("✅ ICE 連線已建立！");
            }
            else if (state == RTCIceConnectionState.Failed)
            {
                LogError("❌ ICE 連線失敗");
            }
        };

        peerConnection.OnConnectionStateChange = state =>
        {
            Log($"連線狀態: {state}");
            UpdateStatus($"連線狀態: {state}");

            if (state == RTCPeerConnectionState.Connected)
            {
                Log("WebRTC 連線已建立！");
            }
        };

        peerConnection.OnTrack = e =>
        {
            Log($"接收到軌道: {e.Track.Kind}");
            Log($"軌道 ID: {e.Track.Id}");
            Log($"軌道 ReadyState: {e.Track.ReadyState}");
            Log($"軌道 Enabled: {e.Track.Enabled}");

            if (e.Track is VideoStreamTrack videoTrack)
            {
                videoTrack.OnVideoReceived += OnVideoReceived;
                Log("開始接收處理後的視訊");
                Log($"接收軌道解析度準備就緒");
            }
        };

        sendStream = new MediaStream();
        videoTrack = new VideoStreamTrack(sendRenderTexture);
        sendStream.AddTrack(videoTrack);

        foreach (var track in sendStream.GetTracks())
        {
            peerConnection.AddTrack(track, sendStream);
            Log($"已添加視訊軌道: {track.Kind}");
            StartCoroutine(WebRTC.Update());
        }
        // 添加這行
        isStreaming = true;
        Log("已啟用視訊串流");
    }

    IEnumerator CreateAndSendOffer()
    {
        Log("創建 Offer...");
        UpdateStatus("創建 Offer...");

        // 重置 ICE 收集標誌
        iceGatheringComplete = false;

        var offerOp = peerConnection.CreateOffer();
        yield return offerOp;

        if (offerOp.IsError)
        {
            LogError($"創建 Offer 失敗: {offerOp.Error.message}");
            yield break;
        }

        var offer = offerOp.Desc;
        var setLocalOp = peerConnection.SetLocalDescription(ref offer);
        Log($"LocalDescription:{setLocalOp}");
        yield return setLocalOp;

        if (setLocalOp.IsError)
        {
            LogError($"設定本地描述失敗: {setLocalOp.Error.message}");
            yield break;
        }

        // ⭐ 等待 ICE 收集完成
        Log("等待 ICE 收集完成...");
        float iceTimeout = 5f;
        float iceElapsed = 0f;

        while (!iceGatheringComplete && iceElapsed < iceTimeout)
        {
            iceElapsed += Time.deltaTime;
            yield return null;
        }

        if (iceGatheringComplete)
        {
            Log($"ICE 收集完成（耗時 {iceElapsed:F2} 秒）");
        }
        else
        {
            Log($"ICE 收集超時（等待了 {iceTimeout} 秒），繼續發送...");
        }

        // 取得包含所有 ICE Candidates 的 SDP
        var finalOffer = peerConnection.LocalDescription;
        Log($"finalOffer:{finalOffer}");
        Log("Offer 已創建，正在發送...");

        bool sendComplete = false;
        Exception sendException = null;

        ThreadPool.QueueUserWorkItem(async _ =>
        {
            try
            {
                string sdp = finalOffer.sdp;
                string message = $"{{\"type\":\"offer\",\"sdp\":\"{EscapeJson(sdp)}\"}}";
                byte[] data = Encoding.UTF8.GetBytes(message);

                Log($"[發送] Offer 大小: {data.Length} bytes");

                byte[] length = BitConverter.GetBytes(data.Length);
                if (BitConverter.IsLittleEndian)
                    Array.Reverse(length);

                await signalingStream.WriteAsync(length, 0, 4);
                await signalingStream.WriteAsync(data, 0, data.Length);
                await signalingStream.FlushAsync();

                Log("[發送] Offer 已發送");
            }
            catch (Exception e)
            {
                sendException = e;
            }
            finally
            {
                sendComplete = true;
            }
        });

        while (!sendComplete)
        {
            yield return null;
        }

        if (sendException != null)
        {
            LogError($"發送失敗: {sendException.Message}");
        }
    }

    IEnumerator WaitForAnswer()
    {
        Log("等待 Answer...");
        UpdateStatus("等待 Answer...");

        bool answerReceived = false;
        RTCSessionDescription answer = default;
        bool receiveComplete = false;
        Exception receiveException = null;
        string receivedMessage = null;

        // 使用 ThreadPool 進行異步接收
        ThreadPool.QueueUserWorkItem(async _ =>
        {
            try
            {
                Log("[接收] 開始接收 Answer...");

                // 確保連線仍然有效
                if (signalingStream == null || !signalingStream.CanRead)
                {
                    throw new Exception("信令串流無效或無法讀取");
                }

                // 讀取長度（4 bytes）
                byte[] lengthBuffer = new byte[4];
                int bytesRead = 0;

                Log("[接收] 開始讀取長度...");
                while (bytesRead < 4)
                {
                    int read = await signalingStream.ReadAsync(lengthBuffer, bytesRead, 4 - bytesRead);
                    if (read == 0)
                    {
                        throw new Exception("連線已關閉");
                    }
                    bytesRead += read;
                }

                if (BitConverter.IsLittleEndian)
                    Array.Reverse(lengthBuffer);
                int messageLength = BitConverter.ToInt32(lengthBuffer, 0);

                Log($"[接收] Answer 大小: {messageLength} bytes");

                if (messageLength <= 0 || messageLength > 100000)
                {
                    throw new Exception($"無效的訊息長度: {messageLength}");
                }

                // 讀取訊息
                byte[] messageBuffer = new byte[messageLength];
                int totalRead = 0;

                Log("[接收] 開始讀取訊息內容...");
                while (totalRead < messageLength)
                {
                    int read = await signalingStream.ReadAsync(messageBuffer, totalRead, messageLength - totalRead);
                    if (read == 0)
                    {
                        throw new Exception("連線在讀取訊息時關閉");
                    }
                    totalRead += read;

                    if (totalRead % 1000 == 0 || totalRead == messageLength)
                    {
                        Log($"[接收] 已讀取 {totalRead}/{messageLength} bytes");
                    }
                }

                string message = Encoding.UTF8.GetString(messageBuffer);
                receivedMessage = message;

                Log($"[接收] 完整訊息: {message.Substring(0, Math.Min(200, message.Length))}...");

                // 解析 Answer - 支持有空格和沒有空格的 JSON
                bool isAnswer = message.Contains("\"type\":\"answer\"") ||
                               message.Contains("\"type\": \"answer\"");

                if (isAnswer)
                {
                    Log("[解析] 開始解析 Answer...");

                    int sdpStart = message.IndexOf("\"sdp\":\"");
                    if (sdpStart == -1)
                        sdpStart = message.IndexOf("\"sdp\": \"");

                    if (sdpStart != -1)
                    {
                        sdpStart += (message[sdpStart + 5] == ':') ? 7 : 8; // 跳過 "sdp":" 或 "sdp": "
                        int sdpEnd = message.LastIndexOf("\"");

                        if (sdpEnd > sdpStart)
                        {
                            string sdp = message.Substring(sdpStart, sdpEnd - sdpStart);
                            sdp = sdp.Trim();
                            sdp = sdp.Trim('"');
                            sdp = UnescapeJson(sdp);

                            answer.type = RTCSdpType.Answer;
                            answer.sdp = sdp;
                            answerReceived = true;
                            Log($"sdp內容:\n{sdp}");
                            Log($"[解析] Answer 解析成功，SDP 長度: {sdp.Length}");
                        }
                        else
                        {
                            throw new Exception($"無法解析 SDP (sdpStart={sdpStart}, sdpEnd={sdpEnd})");
                        }
                    }
                    else
                    {
                        throw new Exception("找不到 sdp 欄位");
                    }
                }
                else
                {
                    throw new Exception($"收到的不是 Answer: {message.Substring(0, Math.Min(100, message.Length))}");
                }
            }
            catch (Exception e)
            {
                receiveException = e;
                Log($"[接收] 發生錯誤: {e.Message}");
                Log($"[接收] 錯誤堆疊: {e.StackTrace}");
            }
            finally
            {
                receiveComplete = true;
                Log("[接收] 接收流程完成");
            }
        });

        // 等待接收完成（最多 60 秒）
        float timeout = 60f;
        float elapsed = 0f;

        while (!receiveComplete && elapsed < timeout)
        {
            elapsed += Time.deltaTime;

            // 每秒輸出等待狀態
            if (Mathf.FloorToInt(elapsed) != Mathf.FloorToInt(elapsed - Time.deltaTime))
            {
                Log($"[等待] 已等待 {Mathf.FloorToInt(elapsed)} 秒...");
            }

            yield return null;
        }

        if (!answerReceived)
        {
            if (receiveException != null)
            {
                LogError($"接收失敗: {receiveException.Message}");
                LogError($"詳細: {receiveException.ToString()}");
            }
            else if (!receiveComplete)
            {
                LogError($"接收超時（等待了 {timeout} 秒）");
            }
            else
            {
                LogError("未能接收到 Answer");
                if (!string.IsNullOrEmpty(receivedMessage))
                {
                    LogError($"收到的訊息: {receivedMessage.Substring(0, Math.Min(500, receivedMessage.Length))}");
                }
            }
            yield break;
        }

        Log("Answer 已接收，設定遠端描述...");

        // 設定遠端描述
        var setRemoteOp = peerConnection.SetRemoteDescription(ref answer);
        yield return setRemoteOp;

        if (setRemoteOp.IsError)
        {
            LogError($"設定遠端描述失敗: {setRemoteOp.Error.message}");
            yield break;
        }

        Log("✅ Answer 已設定，WebRTC 連線建立中...");
        UpdateStatus("WebRTC 連線建立中...");
    }

    void OnVideoReceived(Texture texture)
    {
        Debug.Log($"OnVideoReceived called! Texture: {texture?.width}x{texture?.height}");
        if (displayImage != null)
        {
            displayImage.texture = texture;
        }
    }

    void UpdateStatus(string status)
    {
        connectionStatus = status;
        if (statusText != null)
        {
            statusText.text = status;
        }
    }

    void Log(string message)
    {
        if (verboseLogging)
        {
            Debug.Log($"[VideoProcessor] {message}");
        }
    }

    void LogError(string message)
    {
        Debug.LogError($"[VideoProcessor] {message}");
        UpdateStatus($"錯誤: {message}");
    }

    string EscapeJson(string str)
    {
        return str.Replace("\\", "\\\\")
                  .Replace("\"", "\\\"")
                  .Replace("\n", "\\n")
                  .Replace("\r", "\\r");
    }

    string UnescapeJson(string str)
    {
        return str.Replace("\\n", "\n")
                  .Replace("\\r", "\r")
                  .Replace("\\\"", "\"")
                  .Replace("\\\\", "\\");
    }

    void OnDestroy()
    {
        Log("清理資源...");

        if (videoTrack != null)
        {
            videoTrack.Dispose();
            videoTrack = null;
        }

        if (sendStream != null)
        {
            sendStream.Dispose();
            sendStream = null;
        }

        if (peerConnection != null)
        {
            peerConnection.Close();
            peerConnection.Dispose();
            peerConnection = null;
        }

        if (signalingStream != null)
        {
            signalingStream.Close();
            signalingStream.Dispose();
        }

        if (signalingClient != null)
        {
            signalingClient.Close();
            signalingClient.Dispose();
        }

        if (sendRenderTexture != null)
        {
            sendRenderTexture.Release();
            Destroy(sendRenderTexture);
        }

        Log("資源清理完成");
    }

    void OnApplicationQuit()
    {
        OnDestroy();
    }

    void OnGUI()
    {
        if (statusText == null)
        {
            GUILayout.BeginArea(new Rect(10, 10, 300, 100));
            GUILayout.Label($"狀態: {connectionStatus}");
            GUILayout.EndArea();
        }
    }
}