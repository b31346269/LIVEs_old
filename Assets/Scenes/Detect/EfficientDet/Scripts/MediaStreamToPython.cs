using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq; // 確保可以使用 .First()
using System.Text;
using Unity.WebRTC;
using UnityEngine;
using UnityEngine.Networking; // **【新增】** 處理 HTTP 請求
using UnityEngine.UI;
// 確保使用正確的命名空間或直接使用 static
using static Unity.WebRTC.WebRTC;

public class MediaStreamToPython : MonoBehaviour
{
    [SerializeField] private Camera cam;
    [SerializeField] private RawImage RtImage;
    [Header("UI Reference")]
    [SerializeField] private Button callButton; // **【新增】** 用於啟動連線

    // **信令伺服器地址** (請確認 Python 伺服器運行在 127.0.0.1:8765)
    private const string SignalingUrl = "http://127.0.0.1:8765/offer";
    private RTCPeerConnection _thispc;
    private List<RTCRtpSender> pc1Senders;
    private MediaStream videoStream;
    private MediaStreamTrack track;
    private DelegateOnIceConnectionChange pc1OnIceConnectionChange;
    private DelegateOnIceCandidate pc1OnIceCandidate;
    private DelegateOnNegotiationNeeded pc1OnNegotiationNeeded;
    private StringBuilder trackInfos;
    private bool videoUpdateStarted;

    // --- 輔助類別：用於 JSON 序列化 ---
    [Serializable]
    public class SignalingData
    {
        public string sdp;
        public string type;
    }

    private void Awake()
    {
        
    }
    private void Start()
    {
        trackInfos = new StringBuilder();
        pc1Senders = new List<RTCRtpSender>();
        //callButton.interactable = true;

        pc1OnIceConnectionChange = state => { OnIceConnectionChange(_thispc, state); };
        pc1OnIceCandidate = candidate => { OnIceCandidate(_thispc, candidate); };
        pc1OnNegotiationNeeded = () => { StartCoroutine(PcOnNegotiationNeeded(_thispc)); };

        var codecName = WebRTCSettings.UseVideoCodec == null
            ? "Default"
            : $"{WebRTCSettings.UseVideoCodec.mimeType} {WebRTCSettings.UseVideoCodec.sdpFmtpLine}";
        //infoText.text = $"Currently selected video codec is {codecName}";
    }
    private void Update()
    {
    }
    private void OnDestroy()
    {

    }
    private static RTCConfiguration GetSelectedSdpSemantics()
    {
        RTCConfiguration config = default;
        config.iceServers = new[] { new RTCIceServer { urls = new[] { "stun:stun.l.google.com:19302" } } };
        return config;
    }

    private void OnIceConnectionChange(RTCPeerConnection pc, RTCIceConnectionState state)
    {
        switch (state)
        {
            case RTCIceConnectionState.New:
                Debug.Log($"{GetName(pc)} IceConnectionState: New");
                break;
            case RTCIceConnectionState.Checking:
                Debug.Log($"{GetName(pc)} IceConnectionState: Checking");
                break;
            case RTCIceConnectionState.Closed:
                Debug.Log($"{GetName(pc)} IceConnectionState: Closed");
                break;
            case RTCIceConnectionState.Completed:
                Debug.Log($"{GetName(pc)} IceConnectionState: Completed");
                break;
            case RTCIceConnectionState.Connected:
                Debug.Log($"{GetName(pc)} IceConnectionState: Connected");
                break;
            case RTCIceConnectionState.Disconnected:
                Debug.Log($"{GetName(pc)} IceConnectionState: Disconnected");
                break;
            case RTCIceConnectionState.Failed:
                Debug.Log($"{GetName(pc)} IceConnectionState: Failed");
                break;
            case RTCIceConnectionState.Max:
                Debug.Log($"{GetName(pc)} IceConnectionState: Max");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }
    }

    IEnumerator PcOnNegotiationNeeded(RTCPeerConnection pc)
    {
        Debug.Log($"{GetName(pc)} createOffer start");
        var op = pc.CreateOffer();
        yield return op;

        if (!op.IsError)
        {
            yield return StartCoroutine(OnCreateOfferSuccess(pc, op.Desc));
        }
        else
        {
            OnCreateSessionDescriptionError(op.Error);
        }
    }

    private void AddTracks()
    {
        pc1Senders.Add(_thispc.AddTrack(track));

        if (WebRTCSettings.UseVideoCodec != null)
        {
            var codecs = new[] { WebRTCSettings.UseVideoCodec };
            foreach (var transceiver in _thispc.GetTransceivers())
            {
                if (pc1Senders.Contains(transceiver.Sender))
                {
                    transceiver.SetCodecPreferences(codecs);
                }
            }
        }

        if (!videoUpdateStarted)
        {
            StartCoroutine(WebRTC.Update());
            videoUpdateStarted = true;
        }

        //addTracksButton.interactable = false;
        //removeTracksButton.interactable = true;
    }

    private void RemoveTracks()
    {
        foreach (var sender in pc1Senders)
        {
            _thispc.RemoveTrack(sender);
        }
        foreach (var transceiver in _thispc.GetTransceivers())
        {
            transceiver.Stop();
        }

        pc1Senders.Clear();
        //addTracksButton.interactable = true;
        //removeTracksButton.interactable = false;
        trackInfos.Clear();
        //infoText.text = "";
    }

    private void Call()
    {
        //callButton.interactable = false;
        Debug.Log("GetSelectedSdpSemantics");
        var configuration = GetSelectedSdpSemantics();
        _thispc = new RTCPeerConnection(ref configuration);
        Debug.Log("Created local peer connection object pc1");
        _thispc.OnIceCandidate = pc1OnIceCandidate;
        _thispc.OnIceConnectionChange = pc1OnIceConnectionChange;
        _thispc.OnNegotiationNeeded = pc1OnNegotiationNeeded;
        //_pc2 = new RTCPeerConnection(ref configuration);
        //Debug.Log("Created remote peer connection object pc2");
        //_pc2.OnIceCandidate = pc2OnIceCandidate;
        //_pc2.OnIceConnectionChange = pc2OnIceConnectionChange;
        //_pc2.OnTrack = pc2Ontrack;

        videoStream = cam.CaptureStream(WebRTCSettings.StreamSize.x, WebRTCSettings.StreamSize.y);
        track = videoStream.GetTracks().First();
        RtImage.texture = cam.targetTexture;
    }

    private void OnIceCandidate(RTCPeerConnection pc, RTCIceCandidate candidate)
    {
        GetOtherPc(pc).AddIceCandidate(candidate);
        Debug.Log($"{GetName(pc)} ICE candidate:\n {candidate.Candidate}");
    }

    private void OnTrack(RTCPeerConnection pc, RTCTrackEvent e)
    {
        trackInfos.Append($"{GetName(pc)} receives remote track:\r\n");
        trackInfos.Append($"Track kind: {e.Track.Kind}\r\n");
        trackInfos.Append($"Track id: {e.Track.Id}\r\n");
        //infoText.text = trackInfos.ToString();
    }

    private string GetName(RTCPeerConnection pc)
    {
        return _thispc.ToString();
    }

    private RTCPeerConnection GetOtherPc(RTCPeerConnection pc)
    {
        return _thispc;
    }

    private IEnumerator OnCreateOfferSuccess(RTCPeerConnection pc, RTCSessionDescription desc)
    {
        Debug.Log($"Offer from {GetName(pc)}\n{desc.sdp}");
        Debug.Log($"{GetName(pc)} setLocalDescription start");
        var op = pc.SetLocalDescription(ref desc);
        yield return op;

        if (!op.IsError)
        {
            OnSetLocalSuccess(pc);
        }
        else
        {
            var error = op.Error;
            OnSetSessionDescriptionError(ref error);
        }

        var otherPc = GetOtherPc(pc);
        Debug.Log($"{GetName(otherPc)} setRemoteDescription start");
        var op2 = otherPc.SetRemoteDescription(ref desc);
        yield return op2;
        if (!op2.IsError)
        {
            OnSetRemoteSuccess(otherPc);
        }
        else
        {
            var error = op2.Error;
            OnSetSessionDescriptionError(ref error);
        }

        Debug.Log($"{GetName(otherPc)} createAnswer start");
        // Since the 'remote' side has no media stream we need
        // to pass in the right constraints in order for it to
        // accept the incoming offer of audio and video.

        var op3 = otherPc.CreateAnswer();
        yield return op3;
        if (!op3.IsError)
        {
            yield return OnCreateAnswerSuccess(otherPc, op3.Desc);
        }
        else
        {
            OnCreateSessionDescriptionError(op3.Error);
        }
    }

    private void OnSetLocalSuccess(RTCPeerConnection pc)
    {
        Debug.Log($"{GetName(pc)} SetLocalDescription complete");
    }

    static void OnSetSessionDescriptionError(ref RTCError error)
    {
        Debug.LogError($"Error Detail Type: {error.message}");
    }

    private void OnSetRemoteSuccess(RTCPeerConnection pc)
    {
        Debug.Log($"{GetName(pc)} SetRemoteDescription complete");
    }

    IEnumerator OnCreateAnswerSuccess(RTCPeerConnection pc, RTCSessionDescription desc)
    {
        Debug.Log($"Answer from {GetName(pc)}:\n{desc.sdp}");
        Debug.Log($"{GetName(pc)} setLocalDescription start");
        var op = pc.SetLocalDescription(ref desc);
        yield return op;

        if (!op.IsError)
        {
            OnSetLocalSuccess(pc);
        }
        else
        {
            var error = op.Error;
            OnSetSessionDescriptionError(ref error);
        }

        var otherPc = GetOtherPc(pc);
        Debug.Log($"{GetName(otherPc)} setRemoteDescription start");

        var op2 = otherPc.SetRemoteDescription(ref desc);
        yield return op2;
        if (!op2.IsError)
        {
            OnSetRemoteSuccess(otherPc);
        }
        else
        {
            var error = op2.Error;
            OnSetSessionDescriptionError(ref error);
        }
    }

    private static void OnCreateSessionDescriptionError(RTCError error)
    {
        Debug.LogError($"Error Detail Type: {error.message}");
    }
}

static class WebRTCSettings
{
    public const int DefaultStreamWidth = 1280;
    public const int DefaultStreamHeight = 720;

    private static Vector2Int s_StreamSize = new Vector2Int(DefaultStreamWidth, DefaultStreamHeight);
    private static RTCRtpCodecCapability s_useVideoCodec = null;

    public static Vector2Int StreamSize
    {
        get { return s_StreamSize; }
        set { s_StreamSize = value; }
    }

    public static RTCRtpCodecCapability UseVideoCodec
    {
        get { return s_useVideoCodec; }
        set { s_useVideoCodec = value; }
    }
}