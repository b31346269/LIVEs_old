using Google.Protobuf;
using HoleDataModels_protobuf;
using StreamDetect;
using Newtonsoft.Json.Linq;
using Serenegiant;
using Serenegiant.UVC;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using TensorFlowLite;
using TextureSource;
using UnityEngine;
using WorkpieceJson = HolePushback.StandWorkpiece.WorkpieceJson;
using System.Threading;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using System.Linq; 
using HolePushback;
using UnityEngine.Networking;
using WmHoleDetail = HolePushback.StandWorkpiece.Hole;
using WmCoordinate = HolePushback.StandWorkpiece.Coord;

public class EfficientDetMain_android : MonoBehaviour
{
    [SerializeField] private EfficientDetHelper.Options options = default;
    [SerializeField] private GameObject frameContainer = null;
    [SerializeField] private GameObject[] openSettingObjects = null;
    [SerializeField] private GameObject arScreen = null;
    [SerializeField] private Text framePrefab = null;
    [SerializeField] private TextAsset labelMap = null;
    [SerializeField] private Text fpsText;                 
    [SerializeField] private Text detectedQuantityText;
    [SerializeField] private Text cameraTypeText;
    [SerializeField] private bool useDetect = true;
    
    [Header("Detection Area Settings")]
    [Tooltip("請將場景中的 DetectionArea (RectTransform) 拖曳到這裡")]
    [SerializeField] private RectTransform detectionArea;

    [Header("Debug")]
    [Tooltip("拖曳一個 RawImage 來顯示裁切結果")]
    [SerializeField] private RawImage cropDebugView;
    [Tooltip("如果裁切畫面位置上下顛倒，請勾選此項")]
    [SerializeField] private bool flipCropY = false;

    [Header("UI Settings")]
    [SerializeField] private Vector2 lineThickness = new Vector2(1.0f, 1.0f);
    private float boxBorderThickness = 8.0f;
    private bool usePushback = true;
    [SerializeField] private Text currentHoleIndexText; 

    private bool settingPanelOpen = false;
    private bool arScreenOpen = false;
    private int _detectNum = 0;
    private bool _useUVC = true; 

    private EfficientDetHelper efficientDet;
    private ResultStabilizer stabilizer;

    private class FrameUICache
    {
        public Text MainText;
        public RectTransform RectTrans;
        public Outline MainOutline;
        public Text TopLabelText;
        public RectTransform TopLabelRect;
        public Image[] Borders;
        public RectTransform[] BorderRects;
    }
    private FrameUICache[] _framePool;

    private string[] labels;
    [SerializeField] private VirtualTextureSource vts;
    private Stopwatch stopwatch = new Stopwatch();
    private float fps = 0;
    private bool showSingleHoleMode = false;
    private int currentHoleIndex = 0;
    
    private RenderTexture _croppedTexture;

    private class FrameInfo
    {
        public int index;
        public Vector2 anchoredPos;
        public Vector2 sizeDelta;
        public string labelText;
        public Color color;
    }
    private List<FrameInfo> allFramesInfo = new List<FrameInfo>(50);

    [Header("PushBackModel")]
    [SerializeField] private string standJsonPath = "7holes_Simple.json";
    [SerializeField] private double ratio_match_deviation = 0.4;
    [SerializeField] private double hole_match_deviation = 0.25;

    [Header("Stability Settings")]
    [Tooltip("當偵測到的孔洞少於此數量時，強制切換回純 AI 模式")]
    [SerializeField] private int minHolesForTracking = 3;

    private int _missingTrackFrames = 0;
    private const int MAX_MISSING_FRAMES_TOLERANCE = 15;
    private Dictionary<string, WmHoleDetail> _lastValidPushbackResult = null;

    private HolePushback.HolePushback pushBackModel = null;
    private Task<(Dictionary<string, WmHoleDetail> pushedBackDict, bool pushbackSuccess)> _recoveryTask = null;
    private bool _isRecovering = false;
    
    // 確保影像處理不會塞車的輕量級鎖
    private bool _isDetecting = false;

    private void Awake()
    {
        stabilizer = new ResultStabilizer();
    }

    private async void Start()
    {
        await initVar();
        lineThickness = new Vector2(1.0f, 1.0f);
        if (detectionArea == null)
        {
            var obj = GameObject.Find("DetectionArea");
            if (obj != null) detectionArea = obj.GetComponent<RectTransform>();
        }

        if (detectionArea != null)
        {
            var img = detectionArea.GetComponent<Image>();
            if (img == null) img = detectionArea.gameObject.AddComponent<Image>();
            img.color = new Color(0, 0, 0, 0);
            img.raycastTarget = false;

            var outline = detectionArea.GetComponent<Outline>();
            if (outline == null) outline = detectionArea.gameObject.AddComponent<Outline>();
            
            outline.useGraphicAlpha = false;
            outline.effectColor = new Color(1f, 0f, 0f, 1f); 
            outline.effectDistance = new Vector2(1, -1); 
            
            detectionArea.gameObject.SetActive(true);
        }

        if (usePushback)
        {
            TryInitPushBackModelLocal();
        }

        efficientDet = new EfficientDetHelper(options);
        if (_useUVC)
        {
            vts.enabled = false;
            frameContainer.GetComponent<RawImage>().enabled = true;
            frameContainer.GetComponent<AspectRatioFitter>().enabled = false;
            cameraTypeText.text = "相機種類: USB Camera";

            if (UVC_Handler.Instance != null)
            {
                addFrameContainer();
                UVC_Handler.Instance.stopPreview();
                UVC_Handler.Instance.startPreview();
            }
        }
        else
        {
            vts.enabled = true;
            frameContainer.GetComponent<RawImage>().enabled = false;
            frameContainer.GetComponent<AspectRatioFitter>().enabled = true;
            frameContainer.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            frameContainer.GetComponent<AspectRatioFitter>().aspectRatio = 1.0f;

            if (TryGetComponent(out VirtualTextureSource source))
            {
                source.OnTexture.AddListener(invoke_PhoneCamera);
            }
            cameraTypeText.text = "相機種類: Phone Camera";
        }

        InitializeFramePool();

        if(labelMap != null)
            labels = labelMap.text.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
    }

    private void InitializeFramePool()
    {
        foreach (Transform child in frameContainer.transform) Destroy(child.gameObject);
        _framePool = new FrameUICache[_detectNum];
        
        for (int i = 0; i < _detectNum; i++)
        {
            Text frameObj = Instantiate(framePrefab, Vector3.zero, Quaternion.identity, frameContainer.transform);
            frameObj.transform.localPosition = Vector3.zero;
            frameObj.gameObject.SetActive(false);

            var outline = frameObj.GetComponent<Outline>();
            if (outline == null) outline = frameObj.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = lineThickness;

            GameObject labelObj = new GameObject("TopLabel");
            labelObj.transform.SetParent(frameObj.transform, false);
            Text topLabel = labelObj.AddComponent<Text>();
            topLabel.font = frameObj.font;
            topLabel.fontSize = frameObj.fontSize;
            topLabel.fontStyle = frameObj.fontStyle;
            topLabel.alignment = TextAnchor.LowerCenter;
            topLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            topLabel.verticalOverflow = VerticalWrapMode.Overflow;
            
            var lblOutline = labelObj.AddComponent<Outline>();
            lblOutline.effectColor = Color.black;
            lblOutline.effectDistance = new Vector2(1, -1);

            Image[] borderImgs = new Image[4];
            RectTransform[] borderRects = new RectTransform[4];
            for (int b = 0; b < 4; b++)
            {
                GameObject borderObj = new GameObject($"Border_{b}");
                borderObj.transform.SetParent(frameObj.transform, false);
                Image borderImg = borderObj.AddComponent<Image>();
                borderImg.color = Color.green; 
                borderImg.raycastTarget = false; 
                
                borderImgs[b] = borderImg;
                borderRects[b] = borderObj.GetComponent<RectTransform>();
            }

            _framePool[i] = new FrameUICache
            {
                MainText = frameObj,
                RectTrans = frameObj.GetComponent<RectTransform>(),
                MainOutline = outline,
                TopLabelText = topLabel,
                TopLabelRect = labelObj.GetComponent<RectTransform>(),
                Borders = borderImgs,
                BorderRects = borderRects
            };
        }
    }

    private async Task<bool> initVar()
    {
        _detectNum = GlobalVar.detectNum;
        _useUVC = GlobalVar.useUVC;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        return true;
    }

    void Update()
    {
        if (_useUVC)
        {
            if (UVC_Handler.Instance == null || UVC_Handler.Instance.cameras.Count == 0) return;
            _ = invoke_GlassesCamera(UVC_Handler.Instance.cameras[0].previewTexture);
        }
        
        CheckRecoveryTask();
    }
    
    private void CheckRecoveryTask()
    {
        if (_recoveryTask != null && _recoveryTask.IsCompleted)
        {
            if (_recoveryTask.Status == TaskStatus.RanToCompletion)
            {
                var res = _recoveryTask.Result;
                if (res.pushbackSuccess)
                {
                    _missingTrackFrames = 0;
                    UpdateDisplayFromPushback(res.pushedBackDict);
                    _lastValidPushbackResult = res.pushedBackDict;
                }
            }
            _recoveryTask = null;
            _isRecovering = false;
        }
    }

    private void OnDestroy()
    {
        efficientDet?.Dispose();
        _recoveryTask = null;
        pushBackModel?.Dispose();
        if (_useUVC && UVC_Handler.Instance != null)
        {
            UVC_Handler.Instance.stopPreview();
        }
        if (_croppedTexture != null)
        {
            _croppedTexture.Release();
            Destroy(_croppedTexture);
        }
        Screen.sleepTimeout = SleepTimeout.SystemSetting;
    }

    public void OpenSettingPanel()
    {
        settingPanelOpen = !settingPanelOpen;
        openSettingObjects[0].SetActive(!settingPanelOpen);
        openSettingObjects[1].SetActive(settingPanelOpen);
    }

    public void showArScreen()
    {
        arScreenOpen = !arScreenOpen;
        arScreen.SetActive(arScreenOpen);
    }

    public void ToggleSingleHoleMode()
    {
        if (!showSingleHoleMode)
        {
            showSingleHoleMode = true;
            currentHoleIndex = 0;
            ApplySingleHoleDisplay();
        }
        else
        {
            if (allFramesInfo.Count > 0)
            {
                currentHoleIndex = (currentHoleIndex + 1) % allFramesInfo.Count;
                ApplySingleHoleDisplay();
            }
        }
    }

    public void DisableSingleHoleMode()
    {
        showSingleHoleMode = false;
        currentHoleIndex = 0;
        ApplyAllHolesDisplay();
    }

    private void RefreshDisplay()
    {
        if (showSingleHoleMode) ApplySingleHoleDisplay();
        else ApplyAllHolesDisplay();
    }
    
    private void ApplySingleHoleDisplay()
    {
        for (int i = 0; i < _detectNum; i++) _framePool[i].MainText.gameObject.SetActive(false);

        if (allFramesInfo.Count == 0)
        {
            if (currentHoleIndexText != null) currentHoleIndexText.text = "無偵測結果";
            return;
        }

        if (currentHoleIndex < allFramesInfo.Count)
        {
            FrameInfo info = allFramesInfo[currentHoleIndex];
            UpdateFrameUI(0, info); 
            
            if (currentHoleIndexText != null)
            {
                currentHoleIndexText.text = $"孔洞: {currentHoleIndex + 1}/{allFramesInfo.Count} - {info.labelText}";
            }
        }
        else
        {
            currentHoleIndex = 0;
            ApplySingleHoleDisplay();
        }
    }

    private void ApplyAllHolesDisplay()
    {
        for (int i = 0; i < _detectNum; i++) _framePool[i].MainText.gameObject.SetActive(false);

        int count = 0;
        foreach (var info in allFramesInfo)
        {
            if (count >= _detectNum) break;
            UpdateFrameUI(count, info);
            count++;
        }

        if (currentHoleIndexText != null)
        {
            currentHoleIndexText.text = $"全部顯示 ({allFramesInfo.Count})";
        }
    }

    private void UpdateFrameUI(int poolIndex, FrameInfo info)
    {
        FrameUICache cache = _framePool[poolIndex];

        cache.MainText.gameObject.SetActive(true);
        cache.RectTrans.anchoredPosition = info.anchoredPos;
        cache.RectTrans.sizeDelta = info.sizeDelta;
        cache.MainText.text = ""; 

        cache.TopLabelText.text = info.labelText;
        cache.TopLabelText.color = info.color;
        cache.TopLabelRect.anchorMin = new Vector2(0.5f, 1.0f);
        cache.TopLabelRect.anchorMax = new Vector2(0.5f, 1.0f);
        cache.TopLabelRect.pivot = new Vector2(0.5f, 0.0f);
        cache.TopLabelRect.anchoredPosition = new Vector2(0, 5);
        cache.TopLabelRect.sizeDelta = new Vector2(300, 50);

        float w = info.sizeDelta.x;
        float h = info.sizeDelta.y;
        float t = boxBorderThickness;

        for (int i = 0; i < 4; i++) cache.Borders[i].color = info.color;

        cache.BorderRects[0].anchorMin = new Vector2(0.5f, 1);
        cache.BorderRects[0].anchorMax = new Vector2(0.5f, 1);
        cache.BorderRects[0].pivot = new Vector2(0.5f, 1);
        cache.BorderRects[0].anchoredPosition = Vector2.zero;
        cache.BorderRects[0].sizeDelta = new Vector2(w, t);

        cache.BorderRects[1].anchorMin = new Vector2(0.5f, 0);
        cache.BorderRects[1].anchorMax = new Vector2(0.5f, 0);
        cache.BorderRects[1].pivot = new Vector2(0.5f, 0);
        cache.BorderRects[1].anchoredPosition = Vector2.zero;
        cache.BorderRects[1].sizeDelta = new Vector2(w, t);

        cache.BorderRects[2].anchorMin = new Vector2(0, 0.5f);
        cache.BorderRects[2].anchorMax = new Vector2(0, 0.5f);
        cache.BorderRects[2].pivot = new Vector2(0, 0.5f);
        cache.BorderRects[2].anchoredPosition = Vector2.zero;
        cache.BorderRects[2].sizeDelta = new Vector2(t, h);

        cache.BorderRects[3].anchorMin = new Vector2(1, 0.5f);
        cache.BorderRects[3].anchorMax = new Vector2(1, 0.5f);
        cache.BorderRects[3].pivot = new Vector2(1, 0.5f);
        cache.BorderRects[3].anchoredPosition = Vector2.zero;
        cache.BorderRects[3].sizeDelta = new Vector2(t, h);
    }

    private void addFrameContainer()
    {
        UVC_Handler.Instance.stopPreview();
        UVC_Handler.Instance.addRenderTarget(frameContainer);
    }
    
    private void UpdateDisplayFromPushback(Dictionary<string, WmHoleDetail> detectedHoles)
    {
        allFramesInfo.Clear();
        int i = 0;
        
        var sortedKeys = detectedHoles.Keys.OrderBy(k => k).ToList();
        foreach (var key in sortedKeys)
        {
            if (i >= _detectNum) break;

            WmHoleDetail detail = detectedHoles[key];
            string tag = detail.Tag ?? key;
            
            Color frameColor = Color.green;

            Vector2 pos = new Vector2((float)detail.Xywh[0], (float)detail.Xywh[1]);
            Vector2 size = new Vector2((float)detail.Xywh[2], (float)detail.Xywh[3]);
            FrameInfo info = new FrameInfo
            {
                index = i,
                anchoredPos = pos,
                sizeDelta = size,
                labelText = $"{tag}",
                color = frameColor
            };

            allFramesInfo.Add(info);
            i++;
        }
        RefreshDisplay();
    }
    
    private Rect GetNormalizedROI(Texture source)
    {
        if (detectionArea == null || frameContainer == null || source == null) return new Rect(0, 0, 1, 1);

        RectTransform videoFrame = frameContainer.GetComponent<RectTransform>();
        Vector3[] corners = new Vector3[4];
        detectionArea.GetWorldCorners(corners);
        Vector3 localBL = videoFrame.InverseTransformPoint(corners[0]);
        Vector3 localTR = videoFrame.InverseTransformPoint(corners[2]);

        Vector2 size = videoFrame.rect.size;
        if (size.x <= 0 || size.y <= 0) return new Rect(0, 0, 1, 1);

        float xMin = (localBL.x / size.x) + 0.5f;
        float yMin = (localBL.y / size.y) + 0.5f;
        float xMax = (localTR.x / size.x) + 0.5f;
        float yMax = (localTR.y / size.y) + 0.5f;

        float widthUV = xMax - xMin;
        float heightUV = yMax - yMin;
        
        float pixelW = widthUV * source.width;
        float pixelH = heightUV * source.height;
        float maxPixel = Mathf.Max(pixelW, pixelH);
        
        float newWidthUV = maxPixel / source.width;
        float newHeightUV = maxPixel / source.height;
        float centerX = xMin + widthUV * 0.5f;
        float centerY = yMin + heightUV * 0.5f;
        
        return new Rect(centerX - newWidthUV * 0.5f, centerY - newHeightUV * 0.5f, newWidthUV, newHeightUV);
    }
    
    private Texture CropTexture(Texture source, Rect roi)
    {
        if (roi.width < 0.01f || roi.height < 0.01f) return source;

        if (_croppedTexture == null || _croppedTexture.width != 512 || _croppedTexture.height != 512)
        {
            if (_croppedTexture != null) _croppedTexture.Release();
            _croppedTexture = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32);
        }

        RenderTexture oldActive = RenderTexture.active;
        RenderTexture.active = _croppedTexture;
        GL.Clear(true, true, Color.black); 
        
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, 512, 0, 512);
        
        Rect destRect = flipCropY ?
            new Rect(0, 512, 512, -512) : new Rect(0, 0, 512, 512);
        Graphics.DrawTexture(destRect, source, roi, 0, 0, 0, 0);
        
        GL.PopMatrix();
        RenderTexture.active = oldActive;
        
        if (cropDebugView != null) cropDebugView.texture = _croppedTexture;
        
        return _croppedTexture;
    }

    private async Task<bool> invoke_GlassesCamera(Texture texture)
    {
        if (texture == null || _isDetecting) return false;
        _isDetecting = true;

        try 
        {
            Rect roi = GetNormalizedROI(texture); 
            Texture inputTexture = (detectionArea != null) ? CropTexture(texture, roi) : texture;

            stopwatch.Restart();
            if (useDetect) efficientDet.Run(inputTexture);
            stopwatch.Stop();

            float elapsedTime = stopwatch.ElapsedMilliseconds / 1000.0f;
            fps = (elapsedTime > 0f) ? 1.0f / elapsedTime : 0f;
            if (fpsText != null) fpsText.text = $"FPS: {fps:F2}";

            ProcessDetectionResults(texture, roi, efficientDet.GetResults());
        }
        finally 
        {
            _isDetecting = false;
        }
        return true;
    }

    private void invoke_PhoneCamera(Texture texture)
    {
        if (_isDetecting) return;
        _isDetecting = true;

        try
        {
            Rect roi = GetNormalizedROI(texture);
            Texture inputTexture = (detectionArea != null) ? CropTexture(texture, roi) : texture;

            stopwatch.Restart();
            if (useDetect) efficientDet.Run(inputTexture);
            stopwatch.Stop();

            float elapsedTime = stopwatch.ElapsedMilliseconds / 1000.0f;
            fps = (elapsedTime > 0f) ? 1.0f / elapsedTime : 0f;
            if (fpsText != null) fpsText.text = $"FPS: {fps:F2}";

            ProcessDetectionResults(texture, roi, efficientDet.GetResults());
        }
        catch (Exception ex)
        {
            Debug.LogError(ex);
        }
        finally
        {
            _isDetecting = false;
        }
    }

    private void ProcessDetectionResults(Texture texture, Rect roi, EfficientDetHelper.Result[] rawResults)
    {
        List<EfficientDetHelper.Result> adjustedResults = new List<EfficientDetHelper.Result>(rawResults.Length);

        for(int i=0; i<rawResults.Length; i++)
        {
            var r = rawResults[i];
            if (r.score < 0.45f || r.rect.width < 0.005f || r.rect.height < 0.005f) continue;
            
            Rect globalRect = r.rect;

            if (detectionArea != null)
            {
                float gx = roi.x + r.rect.x * roi.width;
                float gy = roi.y + r.rect.y * roi.height;
                float gw = r.rect.width * roi.width;
                float gh = r.rect.height * roi.height;
                globalRect = new Rect(gx, gy, gw, gh);
            }
            adjustedResults.Add(new EfficientDetHelper.Result(r.classID, r.score, globalRect));
        }

        stabilizer.UpdateResults(adjustedResults, out List<EfficientDetHelper.Result> smoothedResults);
        if (detectedQuantityText != null) detectedQuantityText.text = $"Detected: {smoothedResults.Count}";

        ProcessFinalDisplay(texture, smoothedResults);
    }

    private void ProcessFinalDisplay(Texture texture, List<EfficientDetHelper.Result> results)
    {
        Vector2 containerSize = (frameContainer.transform as RectTransform).rect.size;

        float aspect = (float)texture.width / texture.height;
        float containerAspect = containerSize.x / containerSize.y;

        Vector2 scale;
        Vector2 offset = Vector2.zero;

        if (aspect > containerAspect)
        {
            float scaleFactor = containerSize.x / texture.width;
            scale = scaleFactor * Vector2.one;
            float scaledImageHeight = texture.height * scaleFactor;
            offset.y = (containerSize.y - scaledImageHeight) * 0.5f;
        }
        else
        {
            float scaleFactor = containerSize.y / texture.height;
            scale = scaleFactor * Vector2.one;
            float scaledImageWidth = texture.width * scaleFactor;
            offset.x = (containerSize.x - scaledImageWidth) * 0.5f;
        }

        if (usePushback)
        {
            RunLocalPushback(results, texture, containerSize, scale, offset);
        }
        else
        {
            allFramesInfo.Clear();
            int upTo = Mathf.Min(_detectNum, results.Count);
            for (int i = 0; i < upTo; i++)
            {
                AddFrameInfoFromRawResult(i, results[i], texture, containerSize, scale, offset);
            }
            RefreshDisplay();
        }
    }

    private void RunLocalPushback(
        List<EfficientDetHelper.Result> results,
        Texture texture,
        Vector2 containerSize,
        Vector2 scale,
        Vector2 offset)
    {
        var detectedDict = BuildDetectedDictFromResults(results, texture, containerSize, scale, offset);

        if (pushBackModel != null)
        {
            bool trackingOk = false;

            if (results.Count >= minHolesForTracking || (pushBackModel.IsTracking && !_isRecovering))
            {
                var (pushedBackDict, success) = pushBackModel.Pushback(detectedDict, Time.deltaTime);
                if (success)
                {
                    UpdateDisplayFromPushback(pushedBackDict);
                    _lastValidPushbackResult = pushedBackDict; 
                    _missingTrackFrames = 0; 
                    trackingOk = true;
                }
            }

            if (!trackingOk)
            {
                _missingTrackFrames++;

                if (_missingTrackFrames < MAX_MISSING_FRAMES_TOLERANCE && _lastValidPushbackResult != null)
                {
                    UpdateDisplayFromPushback(_lastValidPushbackResult);
                    if (!_isRecovering && results.Count >= 3) StartRecoveryTask(detectedDict);
                }
                else
                {
                    if (pushBackModel.IsTracking) 
                    {
                        pushBackModel.ResetTracking();
                    }
                    
                    if (!_isRecovering && results.Count >= 3) StartRecoveryTask(detectedDict);
                    
                    allFramesInfo.Clear();
                    RefreshDisplay();
                }
            }
        }
    }

    private void AddFrameInfoFromRawResult(int index, EfficientDetHelper.Result result, Texture texture, Vector2 containerSize, Vector2 scale, Vector2 offset)
    {
        Vector2 pos = new Vector2(result.rect.x * texture.width, result.rect.y * texture.height);
        Vector2 size = new Vector2(result.rect.width * texture.width, result.rect.height * texture.height);

        Vector2 anchoredPos = pos * scale + offset - containerSize * 0.5f;
        Vector2 sizeDelta = size * scale;

        FrameInfo info = new FrameInfo
        {
            index = index,
            anchoredPos = anchoredPos,
            sizeDelta = sizeDelta,
            labelText = $"{GetLabelName(result.classID)}:{(int)(result.score * 100)}%",
            color = Color.green 
        };

        allFramesInfo.Add(info);
    }
    
    private void StartRecoveryTask(Dictionary<string, WmHoleDetail> detectedDict)
    {
        if (_isRecovering) return;
        _isRecovering = true;
        
        var dataCopy = CloneDictionary(detectedDict);

        _recoveryTask = System.Threading.Tasks.Task.Run(() =>
        {
            try 
            {
                return pushBackModel.ForceGlobalSearch(dataCopy);
            }
            catch(Exception ex)
            {
                Debug.LogError($"Recovery Error: {ex.Message}");
                return (new Dictionary<string, WmHoleDetail>(), false);
            }
        });
    }

    private Dictionary<string, WmHoleDetail> CloneDictionary(Dictionary<string, WmHoleDetail> original)
    {
        var dict = new Dictionary<string, WmHoleDetail>(original.Count);

        foreach(var kv in original)
        {
            var val = kv.Value;

            dict[kv.Key] = new WmHoleDetail
            {
                Tag = val.Tag,
                Width = val.Width,
                Height = val.Height,
                Status = val.Status,
                Xywh = new List<double>(val.Xywh),
                Coordinate = new WmCoordinate {
                    Middle = new List<double>(val.Coordinate.Middle)
                }
            };
        }
        return dict;
    }

    private Dictionary<string, WmHoleDetail> BuildDetectedDictFromResults(
        IEnumerable<EfficientDetHelper.Result> results,
        Texture texture,
        Vector2 containerSize,
        Vector2 scale,
        Vector2 offset)
    {
        var dict = new Dictionary<string, WmHoleDetail>();
        int outIndex = 0;

        foreach (var det in results)
        {
            Vector2 posPx = new Vector2(det.rect.x * texture.width, det.rect.y * texture.height);
            Vector2 sizePx = new Vector2(det.rect.width * texture.width, det.rect.height * texture.height);
            
            float sideLength = (sizePx.x + sizePx.y) * 0.5f;
            sizePx = new Vector2(sideLength, sideLength);

            Vector2 anchoredPos = posPx * scale + offset - containerSize * 0.5f;
            Vector2 sizeDelta = sizePx * scale;

            var hd = new WmHoleDetail
            {
                Tag = "0", 
                Width = sizeDelta.x,
                Height = sizeDelta.y,
                Status = "hole",
                Xywh = new List<double> { anchoredPos.x, anchoredPos.y, sizeDelta.x, sizeDelta.y },
                Coordinate = new WmCoordinate
                {
                    LeftTop = new List<double> { anchoredPos.x - sizeDelta.x / 2.0, anchoredPos.y - sizeDelta.y / 2.0 },
                    RightBottom = new List<double> { anchoredPos.x + sizeDelta.x / 2.0, anchoredPos.y + sizeDelta.y / 2.0 },
                    Middle = new List<double> { anchoredPos.x, anchoredPos.y }
                }
            };
            string key = ((char)('a' + outIndex)).ToString();
            dict[key] = hd;
            outIndex++;
        }
        return dict;
    }

    private string GetLabelName(int id)
    {
        if (labels == null || labels.Length == 0) return "?";
        if (id < 0 || id >= labels.Length) return "?"; 
        return labels[id];
    }

    private void TryInitPushBackModelLocal()
    {
        try
        {
            var pushbackConfig = new HolePushback.PushbackConfig
            {
                RatioMatchDeviation = (float)ratio_match_deviation,
                HoleMatchDeviationFactor = (float)hole_match_deviation,
                MaxTryCount = 3000,
                AngleMatchTolerance = 15.0f, 
                TrackingMaxErrorSq = 12000.0f 
            };
            string fileName = string.IsNullOrEmpty(standJsonPath) ? "7holes_Simple.json" : Path.GetFileName(standJsonPath);
            string saPath = Path.Combine(Application.streamingAssetsPath, fileName);
            string jsonText = null;

            try
            {
                if (saPath.Contains("://"))
                {
                    var req = UnityWebRequest.Get(saPath);
                    var op = req.SendWebRequest();
                    int startMs = Environment.TickCount;
                    while (!op.isDone && (Environment.TickCount - startMs) < 2000) Thread.Sleep(1);

                    if (req.result == UnityWebRequest.Result.Success) jsonText = req.downloadHandler.text;
                    req.Dispose();
                }
                else
                {
                    if (File.Exists(saPath)) jsonText = File.ReadAllText(saPath, Encoding.UTF8);
                }
            }
            catch (Exception e) { Debug.LogWarning($"讀取 StreamingAssets 失敗：{e.Message}"); }

            StandWorkpiece stand = null;
            if (!string.IsNullOrEmpty(jsonText)) stand = LoadStandWorkpiece(jsonText);

            if (stand != null)
            {
                pushBackModel = new HolePushback.HolePushback(pushbackConfig, stand);
            }
        }
        catch (Exception e) { Debug.LogError($"初始化 PushBackModel 失敗：{e.Message}"); }
    }

    static StandWorkpiece LoadStandWorkpiece(string jsonText)
    {
        try
        {
            var token = JToken.Parse(jsonText);
            if (token is JArray arr)
            {
                var obj = (JObject)arr[0];
                return new StandWorkpiece(obj.ToObject<WorkpieceJson>());
            }
            else if (token is JObject obj)
            {
                return new StandWorkpiece(obj);
            }
            
            return null;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"解析 JSON 失敗：{e.Message}");
            return null;
        }
    }
}