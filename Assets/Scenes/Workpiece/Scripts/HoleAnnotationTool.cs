using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TensorFlowLite;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Newtonsoft.Json; // <-- 請記得引用 Newtonsoft.Json

// --- 新增的 JSON 結構 ---

// 用於 hole_detail 和 hole_detail_convert
[System.Serializable]
public class HoleInfoCoordinate
{
    public List<float> middle;
    public List<float> left_top;
    public List<float> right_bottom;
}

[System.Serializable]
public class HoleInfo
{
    public string tag;
    public List<float> xywh;
    public float width;
    public float height;
    public string status;
    public HoleInfoCoordinate coordinate;
}

// 用於 length_detail
[System.Serializable]
public class LengthVector
{
    public string to;
    public int cover;
    public List<float> vector;
}

// 用於 length_relationship
[System.Serializable]
public class RelationshipLengthInfo
{
    public string to;
    public int cover;
    public List<float> vector;
}

[System.Serializable]
public class LengthRelationship
{
    public string from;
    public float angle;
    public float ratio;
    public RelationshipLengthInfo length_1;
    public RelationshipLengthInfo length_2;
    public int cover_gap;
}


// 最外層的完整資料結構
[System.Serializable]
public class FullWorkpieceData
{
    public int id;
    public string name;
    public List<int> shape;
    public int holes;
    public string editor;
    public string create_time;
    public string last_edit_time;
    public object hashtag; // object 才能設為 null
    public List<object> real_image;
    public int width;
    public int height;
    public int depth;
    public Dictionary<string, HoleInfo> hole_detail;
    public Dictionary<string, HoleInfo> hole_detail_convert;
    public Dictionary<string, List<LengthVector>> length_detail;
    public Dictionary<string, List<LengthRelationship>> length_relationship;
    public object boundary_detail; // object 才能設為 null
}


public enum OperatingMode { None, ImageLoaded, Viewing, Editing, Numbering, Cropping }
[System.Serializable] public class HoleAnnotation { public int id; public string label; public float x; public float y; public float width; public float height; }
[System.Serializable] public class HoleAnnotationList { public List<HoleAnnotation> annotations = new List<HoleAnnotation>(); }
[System.Serializable]
public class HoleDetail
{
    public int id;
    public string label;
    public float center_x; // 中心點 X (正規化 0-1)
    public float center_y; // 中心點 Y (正規化 0-1, 從上到下)
    public float width;    // 寬度 (正規化 0-1)
    public float height;   // 高度 (正規化 0-1)
}

[System.Serializable]
public class DataPayload
{
    public string workpiece_name;
    public string image_base64;
    public List<HoleDetail> hole_detail;
}

public class HoleAnnotationTool : MonoBehaviour
{
    [Header("UI Components")]
    public RawImage imageDisplay;
    public AspectRatioFitter aspectFitter;
    public Text noticeText;
    public Button checkButton;

    [Header("Mode Buttons")]
    public Button EditModeButton;
    public Button NumberingModeButton;
    public Button DeleteAllMarkersButton;
    public Button DeleteAllNumbersButton;
    public Button SendToServerButton;

    [Header("Cropping UI")]
    public Button CropModeButton;
    public Button ConfirmCropButton;
    public Button ResetCropButton;

    [Header("4-Point Cropping UI")]
    public RectTransform cropAreaVisual;
    public RectTransform topLeftHandle;
    public RectTransform topRightHandle;
    public RectTransform bottomLeftHandle;
    public RectTransform bottomRightHandle;
    private RectTransform currentlyDraggedHandle;

    [Header("Marker Prefab")]
    public GameObject markerPrefab;

    [Header("AI Model Settings (from EfficientDet)")]
    public EfficientDet.Options options = default;
    public TextAsset labelMapAsset;
    [Range(0f, 1f)]
    public float scoreThreshold = 0.5f;

    [Header("Enter Name and Note")]
    [SerializeField] private GameObject inputWindowPanel; // 整個輸入視窗的 Panel
    [SerializeField] private TMP_InputField nameInputField; // 姓名的輸入欄位
    [SerializeField] private TMP_InputField noteInputField; // 備註的輸入欄位

    [Header("Find Workpiece")]
    public Button Searchbutton;
    [SerializeField] private TMP_InputField workpieceName;


    private TFLiteDetector detector;
    private OperatingMode currentMode;
    private int currentNumberingIndex = 1;
    private Texture2D currentTexture;
    private List<GameObject> allMarkers = new List<GameObject>();
    private List<HoleAnnotation> annotations = new List<HoleAnnotation>();
    private RectTransform markerParent;
    private MarkerBehaviour currentlySelectedMarker;
    private GameObject currentDrawingMarker;
    private Vector2 manualDrawStartPosition;
    private Vector2 dragOffset;

    void Start()
    {
        markerParent = imageDisplay.rectTransform;
        if (cropAreaVisual != null) cropAreaVisual.pivot = new Vector2(0, 0);

        EditModeButton.onClick.AddListener(OnClickEditModeButton);
        NumberingModeButton.onClick.AddListener(OnClickNumberingModeButton);
        DeleteAllMarkersButton.onClick.AddListener(OnClickDeleteAllMarkersButton);
        DeleteAllNumbersButton.onClick.AddListener(OnClickDeleteAllNumbersButton);
        checkButton.onClick.AddListener(ConfirmImage);
        SendToServerButton.onClick.AddListener(SendDataToSQLite);

        CropModeButton.onClick.AddListener(OnClickCropModeButton);
        ConfirmCropButton.onClick.AddListener(ApplyCrop);
        ResetCropButton.onClick.AddListener(ResetCropHandles);
        Searchbutton.onClick.AddListener(DisplayWorkpieceData);
        ResetToolState();

        if (labelMapAsset != null) { if (Application.isEditor) { options.delegateType = TfLiteDelegateType.XNNPACK; } detector = new TFLiteDetector(options, labelMapAsset, scoreThreshold); } else { Debug.LogError("AI 標籤 (Label Map Asset) 未指派！請在 Inspector 中設定。"); }
        SetMode(OperatingMode.None);
        if (inputWindowPanel != null)
        {
            inputWindowPanel.SetActive(false);
        }
    }
    public bool LoadImageFromPath(string path)
    {

        if (imageDisplay == null)
        {
            Debug.LogError("尚未指定 RawImage 元件！");
            return false;
        }

        // 1. 檢查檔案是否存在
        if (!File.Exists(path))
        {
            Debug.LogError("檔案不存在於路徑: " + path);
            return false;
        }

        // 2. 讀取檔案的所有位元組
        byte[] imageBytes = File.ReadAllBytes(path);

        // 3. 建立一個新的 Texture2D (尺寸不重要，LoadImage 會自動調整)
        Texture2D originalTexture = NativeGallery.LoadImageAtPath(path, -1, false);
        if (originalTexture == null) { SetMode(OperatingMode.None); return false; }

        var properties = NativeGallery.GetImageProperties(path);
        Texture2D processedTexture = TextureUtils.RotateTexture(originalTexture, properties.orientation);
        Destroy(originalTexture);
        imageDisplay.color = Color.white;

        if (currentTexture != null) Destroy(currentTexture);
        currentTexture = processedTexture;
        imageDisplay.texture = currentTexture;
        return true;
    }
    public void DisplayWorkpieceData()
    {
        string name = workpieceName.text;
        Workpiece data = DatabaseManager.Instance.FindWorkpiece(name);
        if (data == null)
        {
            Debug.LogError("傳入的 WorkpieceData 為空！");
            return;
        }

        // 1. 先重置當前工具狀態，清空所有舊資料
        ResetToolState();

        // 2. 根據資料中的路徑載入圖片
        LoadImageFromPath(data.ImagePath);

        // 3. 解析 HoleInfoJson 字串
        // 【注意】因為我們改了 JSON 格式，所以從舊資料庫讀取的功能可能會出錯
        // 這裡暫時保留舊的讀取邏輯，但若要讀取新格式，需要寫新的解析方法
        if (!string.IsNullOrEmpty(data.HolesInfo))
        {
            try
            {
                HoleAnnotationList annotationList = JsonUtility.FromJson<HoleAnnotationList>(data.HolesInfo);

                if (annotationList != null && annotationList.annotations != null)
                {
                    Debug.Log($"成功解析 JSON，找到 {annotationList.annotations.Count} 個標註。");

                    // 4. 遍歷所有標註資訊，重新建立標記框
                    foreach (var annotation in annotationList.annotations)
                    {
                        float convertedPosY = 1 - annotation.y;

                        Vector2 position = new Vector2(annotation.x, convertedPosY);
                        Vector2 size = new Vector2(annotation.width, annotation.height);

                        InstantiateMarker(position, size);
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"解析舊格式 JSON 失敗，這可能是新格式的資料。錯誤: {e.Message}");
                // 在此處可以添加解析新格式 JSON 的邏輯
            }
        }

        // 5. (可選) 將工件名稱和備註也顯示在對應的輸入框中
        if (nameInputField != null)
        {
            nameInputField.text = data.Name;
        }
        if (noteInputField != null)
        {
            noteInputField.text = data.Note;
        }

        // 6. 將模式切換到檢視模式
        SetMode(OperatingMode.Viewing);
        noticeText.text = $"已載入工件: {data.Name}";
    }

    public void OpenWindow()
    {

        if (inputWindowPanel != null)
        {
            noticeText.text = "請輸入工建相關資料";
            TMP_Text noteTextDisplay = noteInputField.textComponent;
            noteTextDisplay.textWrappingMode = TextWrappingModes.Normal;
            inputWindowPanel.SetActive(true);
        }
    }
    public void CloseWindow()
    {
        if (inputWindowPanel != null)
        {
            nameInputField.text = "";
            noteInputField.text = "";
            inputWindowPanel.SetActive(false);
        }
    }

    public void SubmitData()
    {
        string inputName = nameInputField.text;
        string inputNote = noteInputField.text;

        Debug.Log("姓名: " + inputName);
        Debug.Log("備註: " + inputNote);

        if (string.IsNullOrEmpty(inputName))
        {
            noticeText.text = "Name欄位是空的";
            Debug.LogWarning("姓名欄位是空的！");
            return;
        }

        nameInputField.text = inputName;
        noteInputField.text = inputNote;

        if (inputWindowPanel != null)
        {
            noticeText.text = "暫時儲存相關資料";
            inputWindowPanel.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        detector?.Dispose();
        if (currentTexture != null) Destroy(currentTexture);
    }

    void Update()
    {
        if (currentMode == OperatingMode.Cropping)
        {
            HandleFourPointCrop();
        }
        else if (currentMode == OperatingMode.Editing)
        {
            HandleManualDrawing();
        }
        else
        {
            Vector2 pointerPosition = Vector2.zero;
            bool pointerPressedThisFrame = false;

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                pointerPosition = Mouse.current.position.ReadValue();
                pointerPressedThisFrame = true;
            }
            else if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                pointerPosition = Touchscreen.current.primaryTouch.position.ReadValue();
                pointerPressedThisFrame = true;
            }

            if (pointerPressedThisFrame)
            {
                PointerEventData pointerData = new PointerEventData(EventSystem.current) { position = pointerPosition };
                List<RaycastResult> results = new List<RaycastResult>();
                EventSystem.current.RaycastAll(pointerData, results);
                if (results.Count > 0 && results[0].gameObject == imageDisplay.gameObject)
                {
                    if (currentMode == OperatingMode.None || currentMode == OperatingMode.ImageLoaded)
                        PickImage();
                }
            }
        }
    }

    public void PickImage()
    {

        NativeGallery.GetImageFromGallery((path) =>
        {
            if (string.IsNullOrEmpty(path)) return;
            OnClickDeleteAllMarkersButton();
            Texture2D originalTexture = NativeGallery.LoadImageAtPath(path, -1, false);
            if (originalTexture == null) { SetMode(OperatingMode.None); return; }

            var properties = NativeGallery.GetImageProperties(path);
            Texture2D processedTexture = TextureUtils.RotateTexture(originalTexture, properties.orientation);
            Destroy(originalTexture);

            if (processedTexture.height > processedTexture.width)
            {
                Texture2D rotatedTexture = TextureUtils.Rotate90DegreesCCW(processedTexture);
                Destroy(processedTexture);
                processedTexture = rotatedTexture;
            }

            if (currentTexture != null) Destroy(currentTexture);
            currentTexture = processedTexture;
            imageDisplay.texture = currentTexture;

            if (aspectFitter != null)
            {
                aspectFitter.enabled = true;
                aspectFitter.aspectRatio = (float)currentTexture.width / (float)currentTexture.height;
            }

            SetMode(OperatingMode.ImageLoaded);
        }, "選擇一張圖片");
    }

    public void ConfirmImage()
    {
        if (currentTexture == null || detector == null) { noticeText.text = "圖片或 AI 模型尚未準備好"; return; }
        int modelWidth = detector.InputWidth;
        int modelHeight = detector.InputHeight;
        RenderTexture detectionRT = RenderTexture.GetTemporary(modelWidth, modelHeight, 0, RenderTextureFormat.Default);
        Graphics.Blit(currentTexture, detectionRT, imageDisplay.uvRect.size, imageDisplay.uvRect.position);
        List<DetectionResult> results = detector.Detect(detectionRT);
        RenderTexture.ReleaseTemporary(detectionRT);
        int holeCount = 0;
        foreach (var result in results) { if (result.Label == "hole") { InstantiateMarker(result.Bbox.position, result.Bbox.size); holeCount++; } }
        noticeText.text = $"偵測到 {holeCount} 個孔洞 (hole)。";
        SetMode(OperatingMode.Viewing);
    }

    void SetMode(OperatingMode newMode)
    {
        if (newMode != OperatingMode.Cropping)
        {
            SetCropControlsActive(false);
        }

        if (currentlySelectedMarker != null)
        {
            currentlySelectedMarker.SetActionButtonActive(false);
            currentlySelectedMarker = null;
        }

        currentMode = newMode;

        checkButton.gameObject.SetActive(currentMode == OperatingMode.ImageLoaded);
        CropModeButton.gameObject.SetActive(currentMode == OperatingMode.ImageLoaded);
        EditModeButton.gameObject.SetActive(currentMode == OperatingMode.Viewing || currentMode == OperatingMode.Numbering);
        NumberingModeButton.gameObject.SetActive(currentMode == OperatingMode.Viewing || currentMode == OperatingMode.Editing);
        DeleteAllMarkersButton.gameObject.SetActive(currentMode == OperatingMode.Editing);
        DeleteAllNumbersButton.gameObject.SetActive(currentMode == OperatingMode.Numbering);
        ConfirmCropButton.gameObject.SetActive(currentMode == OperatingMode.Cropping);
        ResetCropButton.gameObject.SetActive(currentMode == OperatingMode.Cropping);
        SendToServerButton.gameObject.SetActive(currentMode == OperatingMode.Viewing || currentMode == OperatingMode.Numbering || currentMode == OperatingMode.Editing);

        switch (currentMode)
        {
            case OperatingMode.None:
                noticeText.text = "請點擊畫面載入圖片";
                break;
            case OperatingMode.ImageLoaded:
                noticeText.text = "圖片已載入，請確認或進行裁切";
                break;
            case OperatingMode.Viewing:
                noticeText.text = "檢視模式，請選擇操作";
                UpdateMarkersForViewingMode();
                break;
            case OperatingMode.Editing:
                noticeText.text = "編輯模式：可新增、拖曳、刪除標記框";
                UpdateMarkersForEditingMode();
                break;
            case OperatingMode.Numbering:
                noticeText.text = "編號模式：請點擊標記框右上角的按鈕進行編號";
                currentNumberingIndex = 1;
                foreach (var markerGO in allMarkers) { markerGO.GetComponent<MarkerBehaviour>().SetActionButtonText(""); }
                UpdateMarkersForNumberingMode();
                break;
            case OperatingMode.Cropping:
                noticeText.text = "裁切模式：請拖曳角落控制點以調整範圍";
                UpdateMarkersForViewingMode();
                SetCropControlsActive(true);
                StartCoroutine(ResetHandlesAfterFrame());
                break;
        }
    }

    #region Cropping Logic
    private System.Collections.IEnumerator ResetHandlesAfterFrame()
    {
        yield return new WaitForEndOfFrame();
        ResetCropHandles();
    }

    private void SetCropControlsActive(bool isActive)
    {
        if (cropAreaVisual != null) cropAreaVisual.gameObject.SetActive(isActive);
        if (topLeftHandle != null) topLeftHandle.gameObject.SetActive(isActive);
        if (topRightHandle != null) topRightHandle.gameObject.SetActive(isActive);
        if (bottomLeftHandle != null) bottomLeftHandle.gameObject.SetActive(isActive);
        if (bottomRightHandle != null) bottomRightHandle.gameObject.SetActive(isActive);
    }

    private void ResetCropHandles()
    {
        if (imageDisplay.texture == null || topLeftHandle == null) return;

        Vector3[] imageCorners = new Vector3[4];
        imageDisplay.rectTransform.GetWorldCorners(imageCorners);

        topLeftHandle.position = imageCorners[1];
        topRightHandle.position = imageCorners[2];
        bottomRightHandle.position = imageCorners[3];
        bottomLeftHandle.position = imageCorners[0];

        UpdateCropVisuals();
    }

    void HandleFourPointCrop()
    {
        Vector2 pointerPosition = Vector2.zero;
        bool isPointerPressed = false;
        bool isPointerHeld = false;
        bool isPointerReleased = false;

        if (Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.leftButton.wasReleasedThisFrame))
        {
            pointerPosition = Mouse.current.position.ReadValue();
            isPointerPressed = Mouse.current.leftButton.wasPressedThisFrame;
            isPointerHeld = Mouse.current.leftButton.isPressed;
            isPointerReleased = Mouse.current.leftButton.wasReleasedThisFrame;
        }
        else if (Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;
            if (touch.press.isPressed || touch.press.wasReleasedThisFrame)
            {
                pointerPosition = touch.position.ReadValue();
                isPointerPressed = touch.press.wasPressedThisFrame;
                isPointerHeld = touch.press.isPressed;
                isPointerReleased = touch.press.wasReleasedThisFrame;
            }
        }

        Camera cam = imageDisplay.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : imageDisplay.canvas.worldCamera;
        var handleParent = (RectTransform)topLeftHandle.parent;

        if (isPointerPressed)
        {
            RectTransform[] handles = { topLeftHandle, topRightHandle, bottomLeftHandle, bottomRightHandle };
            currentlyDraggedHandle = null;

            foreach (var handle in handles)
            {
                if (handle != null && RectTransformUtility.RectangleContainsScreenPoint(handle, pointerPosition, cam))
                {
                    currentlyDraggedHandle = handle;
                    break;
                }
            }

            if (currentlyDraggedHandle != null)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(handleParent, pointerPosition, cam, out Vector2 localMousePos))
                {
                    dragOffset = currentlyDraggedHandle.anchoredPosition - localMousePos;
                }
            }
        }
        else if (isPointerHeld && currentlyDraggedHandle != null)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(handleParent, pointerPosition, cam, out Vector2 localMousePos))
            {
                currentlyDraggedHandle.anchoredPosition = localMousePos + dragOffset;
                UpdateCropVisuals();
            }
        }
        else if (isPointerReleased && currentlyDraggedHandle != null)
        {
            currentlyDraggedHandle = null;
        }
    }

    void UpdateCropVisuals()
    {
        if (topLeftHandle == null || topRightHandle == null || bottomLeftHandle == null || bottomRightHandle == null || cropAreaVisual == null) return;
        Vector2 tlPos = topLeftHandle.anchoredPosition;
        Vector2 trPos = topRightHandle.anchoredPosition;
        Vector2 blPos = bottomLeftHandle.anchoredPosition;
        Vector2 brPos = bottomRightHandle.anchoredPosition;
        if (currentlyDraggedHandle == topLeftHandle) { bottomLeftHandle.anchoredPosition = new Vector2(tlPos.x, brPos.y); topRightHandle.anchoredPosition = new Vector2(brPos.x, tlPos.y); } else if (currentlyDraggedHandle == bottomRightHandle) { topRightHandle.anchoredPosition = new Vector2(brPos.x, tlPos.y); bottomLeftHandle.anchoredPosition = new Vector2(tlPos.x, brPos.y); } else if (currentlyDraggedHandle == topRightHandle) { topLeftHandle.anchoredPosition = new Vector2(blPos.x, trPos.y); bottomRightHandle.anchoredPosition = new Vector2(trPos.x, blPos.y); } else if (currentlyDraggedHandle == bottomLeftHandle) { topLeftHandle.anchoredPosition = new Vector2(blPos.x, trPos.y); bottomRightHandle.anchoredPosition = new Vector2(trPos.x, blPos.y); }
        Vector2 final_bl = bottomLeftHandle.anchoredPosition;
        Vector2 final_tr = topRightHandle.anchoredPosition;
        cropAreaVisual.anchoredPosition = final_bl;
        cropAreaVisual.sizeDelta = final_tr - final_bl;
    }

    void ApplyCrop()
    {
        if (currentTexture == null) return;
        Vector3[] imageCorners = new Vector3[4];
        imageDisplay.rectTransform.GetWorldCorners(imageCorners);
        Vector3 img_bl_world = imageCorners[0];
        Vector3 img_tr_world = imageCorners[2];
        float img_width_world = img_tr_world.x - img_bl_world.x;
        float img_height_world = img_tr_world.y - img_bl_world.y;
        if (img_width_world <= 0 || img_height_world <= 0) return;
        Vector3 bl_handle_world = bottomLeftHandle.position;
        Vector3 tr_handle_world = topRightHandle.position;
        float normX = (bl_handle_world.x - img_bl_world.x) / img_width_world;
        float normY = (bl_handle_world.y - img_bl_world.y) / img_height_world;
        float normW = (tr_handle_world.x - bl_handle_world.x) / img_width_world;
        float normH = (tr_handle_world.y - bl_handle_world.y) / img_height_world;
        int texX = (int)(normX * currentTexture.width);
        int texY = (int)(normY * currentTexture.height);
        int texW = (int)(normW * currentTexture.width);
        int texH = (int)(normH * currentTexture.height);
        if (texW <= 0 || texH <= 0) return;
        Texture2D croppedTexture = new Texture2D(texW, texH, currentTexture.format, false);
        RenderTexture rt = RenderTexture.GetTemporary(texW, texH);
        Graphics.Blit(currentTexture, rt, new Vector2(normW, normH), new Vector2(normX, normY));
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        croppedTexture.ReadPixels(new Rect(0, 0, texW, texH), 0, 0);
        croppedTexture.Apply();
        byte[] bytes = croppedTexture.EncodeToPNG();
        string path = Path.Combine(Application.persistentDataPath, "cropped_image.png");
        File.WriteAllBytes(path, bytes);
        Debug.Log($"裁切後的圖片已儲存至: {path}");
        noticeText.text = "圖片已裁切並儲存";
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        Destroy(currentTexture);
        currentTexture = croppedTexture;
        if (imageDisplay != null) imageDisplay.texture = currentTexture;
        if (aspectFitter != null) aspectFitter.aspectRatio = (float)currentTexture.width / (float)currentTexture.height;
        OnClickDeleteAllMarkersButton();
        SetMode(OperatingMode.ImageLoaded);
    }
    #endregion

    #region Marker Handling and Mode Logics

    public void OnClickCropModeButton() => SetMode(OperatingMode.Cropping);
    public void OnClickEditModeButton() => SetMode(OperatingMode.Editing);
    public void OnClickNumberingModeButton() => SetMode(OperatingMode.Numbering);

    public void OnClickDeleteAllMarkersButton() { foreach (var marker in allMarkers) { Destroy(marker); } allMarkers.Clear(); annotations.Clear(); currentlySelectedMarker = null; currentNumberingIndex = 1; if (currentMode == OperatingMode.Editing || currentMode == OperatingMode.None) noticeText.text = "所有標記框已清除"; }
    public void OnClickDeleteAllNumbersButton() { foreach (var markerGO in allMarkers) { markerGO.GetComponent<MarkerBehaviour>().SetActionButtonText(""); } currentNumberingIndex = 1; noticeText.text = "所有編號已清除，請重新編號"; }

    void UpdateMarkersForViewingMode() { foreach (var markerGO in allMarkers) { var behaviour = markerGO.GetComponent<MarkerBehaviour>(); behaviour.SetDraggable(false); behaviour.SetActionButtonActive(false); } }
    void UpdateMarkersForEditingMode() { foreach (var markerGO in allMarkers) { var behaviour = markerGO.GetComponent<MarkerBehaviour>(); behaviour.SetDraggable(true); behaviour.SetActionButtonActive(false); } }

    void UpdateMarkersForNumberingMode()
    {
        foreach (var markerGO in allMarkers)
        {
            var behaviour = markerGO.GetComponent<MarkerBehaviour>();
            behaviour.SetDraggable(false);
            Button btn = behaviour.GetActionButton();
            if (btn != null)
            {
                behaviour.SetActionButtonActive(true);
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => NumberingAction(behaviour));
            }
        }
    }

    public void DeleteMarker(GameObject markerToDelete) { if (allMarkers.Contains(markerToDelete)) { allMarkers.Remove(markerToDelete); Destroy(markerToDelete); if (currentlySelectedMarker != null && currentlySelectedMarker.gameObject == markerToDelete) { currentlySelectedMarker = null; } } }

    public void OnMarkerClicked(MarkerBehaviour marker)
    {
        if (currentMode == OperatingMode.Numbering) return;

        if (currentMode == OperatingMode.Editing)
        {
            if (currentlySelectedMarker != null && currentlySelectedMarker != marker)
            {
                currentlySelectedMarker.SetActionButtonActive(false);
            }
            currentlySelectedMarker = marker;
            Button btn = currentlySelectedMarker.GetActionButton();
            if (btn != null)
            {
                currentlySelectedMarker.SetActionButtonText("X");
                currentlySelectedMarker.SetActionButtonActive(true);
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() => DeleteMarker(currentlySelectedMarker.gameObject));
            }
        }
    }

    private void NumberingAction(MarkerBehaviour marker)
    {
        if (currentMode == OperatingMode.Numbering)
        {
            var textComponent = marker.GetActionButton()?.GetComponentInChildren<TMP_Text>();
            if (textComponent != null && string.IsNullOrEmpty(textComponent.text))
            {
                marker.SetActionButtonText(currentNumberingIndex.ToString());
                currentNumberingIndex++;
            }
        }
    }

    #endregion

    #region Drawing and Instantiation

    void HandleManualDrawing()
    {
        Vector2 pointerPosition = Vector2.zero;
        bool isPointerPressed = false;
        bool isPointerHeld = false;
        bool isPointerReleased = false;

        if (Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.leftButton.wasReleasedThisFrame))
        {
            pointerPosition = Mouse.current.position.ReadValue();
            isPointerPressed = Mouse.current.leftButton.wasPressedThisFrame;
            isPointerHeld = Mouse.current.leftButton.isPressed;
            isPointerReleased = Mouse.current.leftButton.wasReleasedThisFrame;
        }
        else if (Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;
            if (touch.press.isPressed || touch.press.wasReleasedThisFrame)
            {
                pointerPosition = touch.position.ReadValue();
                isPointerPressed = touch.press.wasPressedThisFrame;
                isPointerHeld = touch.press.isPressed;
                isPointerReleased = touch.press.wasReleasedThisFrame;
            }
        }

        Camera cam = imageDisplay.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : imageDisplay.canvas.worldCamera;
        Rect imageRect = markerParent.rect;

        if (isPointerPressed)
        {
            PointerEventData pointerData = new PointerEventData(EventSystem.current) { position = pointerPosition };
            List<RaycastResult> results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);
            if (results.Any(r => r.gameObject.GetComponentInParent<MarkerBehaviour>() != null || r.gameObject.GetComponent<Button>() != null || r.gameObject.GetComponentInParent<Button>() != null))
            {
                return;
            }
            if (currentlySelectedMarker != null)
            {
                currentlySelectedMarker.SetActionButtonActive(false);
                currentlySelectedMarker = null;
            }
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(markerParent, pointerPosition, cam, out Vector2 localStartPos))
            {
                if (!imageRect.Contains(localStartPos)) { return; }
                currentDrawingMarker = Instantiate(markerPrefab, markerParent, false);
                var behaviour = currentDrawingMarker.GetComponent<MarkerBehaviour>();
                if (behaviour != null) behaviour.enabled = false;
                var rt = currentDrawingMarker.GetComponent<RectTransform>();
                rt.pivot = new Vector2(0, 0);
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = localStartPos;
                manualDrawStartPosition = localStartPos;
                rt.sizeDelta = Vector2.zero;
            }
        }
        else if (isPointerHeld && currentDrawingMarker != null)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(markerParent, pointerPosition, cam, out Vector2 currentLocal))
            {
                var rt = currentDrawingMarker.GetComponent<RectTransform>();
                float minX = Mathf.Min(manualDrawStartPosition.x, currentLocal.x);
                float minY = Mathf.Min(manualDrawStartPosition.y, currentLocal.y);
                float w = Mathf.Abs(currentLocal.x - manualDrawStartPosition.x);
                float h = Mathf.Abs(currentLocal.y - manualDrawStartPosition.y);
                rt.anchoredPosition = new Vector2(minX, minY);
                rt.sizeDelta = new Vector2(w, h);
            }
        }
        else if (isPointerReleased && currentDrawingMarker != null)
        {
            var rt = currentDrawingMarker.GetComponent<RectTransform>();
            if (rt.sizeDelta.x < 10f || rt.sizeDelta.y < 10f)
            {
                Destroy(currentDrawingMarker);
            }
            else
            {
                Rect parentRect = markerParent.rect;
                Vector2 finalPos = rt.anchoredPosition;
                Vector2 finalSize = rt.sizeDelta;
                float newAnchorMinX = (finalPos.x - parentRect.x) / parentRect.width;
                float newAnchorMinY = (finalPos.y - parentRect.y) / parentRect.height;
                float newAnchorMaxX = (finalPos.x + finalSize.x - parentRect.x) / parentRect.width;
                float newAnchorMaxY = (finalPos.y + finalSize.y - parentRect.y) / parentRect.height;
                rt.anchorMin = new Vector2(newAnchorMinX, newAnchorMinY);
                rt.anchorMax = new Vector2(newAnchorMaxX, newAnchorMaxY);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = Vector2.zero;
                var behaviour = currentDrawingMarker.GetComponent<MarkerBehaviour>();
                if (behaviour != null)
                {
                    behaviour.enabled = true;
                    behaviour.Initialize(this, rt);
                    behaviour.SetDraggable(true);
                }
                if (currentlySelectedMarker != null) { currentlySelectedMarker.SetActionButtonActive(false); }
                allMarkers.Add(currentDrawingMarker);
                SetMode(OperatingMode.Editing);
                OnMarkerClicked(behaviour);
            }
            currentDrawingMarker = null;
        }
    }

    GameObject InstantiateMarker(Vector2 normalizedPosition, Vector2 normalizedSize)
    {
        float bottomY = normalizedPosition.y - normalizedSize.y;
        GameObject markerGO = Instantiate(markerPrefab, markerParent, false);
        var rt = markerGO.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(normalizedPosition.x, bottomY);
        rt.anchorMax = new Vector2(normalizedPosition.x + normalizedSize.x, normalizedPosition.y);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var behaviour = markerGO.GetComponent<MarkerBehaviour>();
        if (behaviour != null)
        {
            behaviour.Initialize(this, rt);
            behaviour.SetActionButtonActive(false);
            behaviour.SetDraggable(false);
        }
        allMarkers.Add(markerGO);
        return markerGO;
    }

    public void SaveJson()
    {
        // 呼叫我們新的核心函式來產生完整的 JSON
        string json = GenerateFullJson();

        if (string.IsNullOrEmpty(json))
        {
            noticeText.text = "產生 JSON 失敗，請確認有標註孔洞";
            Debug.LogError("SaveJson: GenerateFullJson returned null or empty.");
            return;
        }

        // 檔名可以加上工件名稱
        string fileName = !string.IsNullOrEmpty(nameInputField.text)
            ? $"{nameInputField.text}.json"
            : "hole_annotations_full.json";

        string path = Path.Combine(Application.persistentDataPath, fileName);
        File.WriteAllText(path, json);

        noticeText.text = $"完整 JSON 已儲存 ({allMarkers.Count} 筆資料)";
        Debug.Log($"Full JSON saved to: {path}");
    }
    #endregion

    public void SendDataToSQLite()
    {
        // 步驟 1: 基本檢查
        if (currentTexture == null)
        {
            noticeText.text = "沒有圖片可以儲存";
            Debug.LogError("SendDataToSQLite: currentTexture is null.");
            return;
        }

        // 步驟 2: 準備傳給 DatabaseManager 的資料

        // 2.1 儲存圖片並取得「檔案路徑」
        string imagePath = "";
        try
        {
            string imageFileName = $"workpiece_{System.DateTime.Now:yyyyMMdd_HHmmss}.png";
            imagePath = Path.Combine(Application.persistentDataPath, imageFileName);
            File.WriteAllBytes(imagePath, currentTexture.EncodeToPNG());
            Debug.Log($"圖片已儲存至: {imagePath}");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"儲存圖片失敗: {e.Message}");
            noticeText.text = "儲存圖片失敗!";
            return;
        }

        // 2.2 準備其他參數
        string workpieceName = nameInputField.text;
        int holesCount = allMarkers.Count;
        string editorName = GlobalVar.userName; // 或是任何您想記錄的編輯者名稱
        string note = noteInputField.text;

        // 2.3 產生包含完整幾何關係的 JSON 字串
        string fullWorkpieceJson = GenerateFullJson();
        if (string.IsNullOrEmpty(fullWorkpieceJson))
        {
            noticeText.text = "產生 JSON 資料失敗!";
            return;
        }
        fullWorkpieceJson.Replace('[', ' ').Replace(']', ' ');
        Debug.Log($"Generated Full JSON: {fullWorkpieceJson}");
        // 步驟 3: 使用 DatabaseManager.Instance 呼叫 AddWorkpiece 函式
        try
        {
            bool success = DatabaseManager.Instance.AddWorkpiece(
               workpieceName,
               holesCount,
               imagePath,      // <-- 傳入正確的檔案路徑
               fullWorkpieceJson,  // <-- 傳入新的、完整的 JSON
               note
           );

            if (success)
            {
                Debug.Log($"工件 '{workpieceName}' 成功寫入資料庫！");
                noticeText.text = "工件資料已儲存成功！";
                ResetToolState();
            }
            else
            {
                Debug.LogWarning($"工件 '{workpieceName}' 已存在於資料庫，無法新增。");
                noticeText.text = "儲存失敗：工件名稱已存在";
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"寫入資料庫時發生錯誤: {e.Message}");
            noticeText.text = "資料庫寫入失敗!";
        }
    }

    private string GenerateHolesInfoJson()
    {
        List<HoleAnnotation> currentAnnotations = new List<HoleAnnotation>();
        var sortedMarkers = new List<GameObject>();
        var numberedMarkers = new Dictionary<int, GameObject>();
        var unnumberedMarkers = new List<GameObject>();

        foreach (var markerGO in allMarkers)
        {
            var behaviour = markerGO.GetComponent<MarkerBehaviour>();
            string numText = "";
            var textComponent = behaviour.GetActionButton()?.GetComponentInChildren<TMP_Text>();
            if (textComponent != null) numText = textComponent.text;

            if (!string.IsNullOrEmpty(numText) && int.TryParse(numText, out int id))
            {
                if (!numberedMarkers.ContainsKey(id)) numberedMarkers.Add(id, markerGO);
            }
            else
            {
                unnumberedMarkers.Add(markerGO);
            }
        }

        sortedMarkers.AddRange(numberedMarkers.OrderBy(kvp => kvp.Key).Select(kvp => kvp.Value));
        sortedMarkers.AddRange(unnumberedMarkers);

        int nextUnnumberedId = (numberedMarkers.Count > 0 ? numberedMarkers.Keys.Max() : 0) + 1;
        foreach (var markerGO in sortedMarkers)
        {
            var rt = markerGO.GetComponent<RectTransform>();
            var behaviour = markerGO.GetComponent<MarkerBehaviour>();
            float nx = rt.anchorMin.x;
            float ny_from_top = 1 - rt.anchorMax.y;
            float nw = rt.anchorMax.x - rt.anchorMin.x;
            float nh = rt.anchorMax.y - rt.anchorMin.y;

            string numText = "";
            var textComponent = behaviour.GetActionButton()?.GetComponentInChildren<TMP_Text>();
            if (textComponent != null) numText = textComponent.text;
            int.TryParse(numText, out int holeNumber);

            int finalId = (holeNumber > 0) ? holeNumber : nextUnnumberedId++;
            currentAnnotations.Add(new HoleAnnotation { id = finalId, label = "hole", x = nx, y = ny_from_top, width = nw, height = nh });
        }

        var wrapper = new HoleAnnotationList { annotations = currentAnnotations };
        return JsonUtility.ToJson(wrapper, true);
    }

    // --- 新增的核心 JSON 產生函式 ---
    private string GenerateFullJson()
    {
        if (allMarkers.Count < 1 || currentTexture == null)
        {
            Debug.LogWarning("GenerateFullJson: Not enough markers or no texture to generate full JSON.");
            return null;
        }

        // --- 1. 取得排序好的孔洞標註 ---
        List<HoleAnnotation> currentAnnotations = new List<HoleAnnotation>();
        var sortedMarkers = new List<GameObject>();
        var numberedMarkers = new Dictionary<int, GameObject>();
        var unnumberedMarkers = new List<GameObject>();

        foreach (var markerGO in allMarkers)
        {
            var behaviour = markerGO.GetComponent<MarkerBehaviour>();
            string numText = "";
            var textComponent = behaviour.GetActionButton()?.GetComponentInChildren<TMP_Text>();
            if (textComponent != null) numText = textComponent.text;

            if (!string.IsNullOrEmpty(numText) && int.TryParse(numText, out int id))
            {
                if (!numberedMarkers.ContainsKey(id)) numberedMarkers.Add(id, markerGO);
            }
            else
            {
                unnumberedMarkers.Add(markerGO);
            }
        }

        sortedMarkers.AddRange(numberedMarkers.OrderBy(kvp => kvp.Key).Select(kvp => kvp.Value));
        sortedMarkers.AddRange(unnumberedMarkers);

        int nextUnnumberedId = (numberedMarkers.Count > 0 ? numberedMarkers.Keys.Max() : 0) + 1;
        foreach (var markerGO in sortedMarkers)
        {
            var rt = markerGO.GetComponent<RectTransform>();
            var behaviour = markerGO.GetComponent<MarkerBehaviour>();
            float nx = rt.anchorMin.x;
            float ny_from_top = 1 - rt.anchorMax.y;
            float nw = rt.anchorMax.x - rt.anchorMin.x;
            float nh = rt.anchorMax.y - rt.anchorMin.y;

            string numText = "";
            var textComponent = behaviour.GetActionButton()?.GetComponentInChildren<TMP_Text>();
            if (textComponent != null) numText = textComponent.text;
            int.TryParse(numText, out int holeNumber);

            int finalId = (holeNumber > 0) ? holeNumber : nextUnnumberedId++;
            currentAnnotations.Add(new HoleAnnotation { id = finalId, label = "hole", x = nx, y = ny_from_top, width = nw, height = nh });
        }

        // --- 2. 填充 FullWorkpieceData 物件 ---
        int imgWidth = currentTexture.width;
        int imgHeight = currentTexture.height;

        var holeDetailDict = new Dictionary<string, HoleInfo>();
        var holeDetailConvertDict = new Dictionary<string, HoleInfo>();
        var holeCentersPixels = new Dictionary<string, Vector2>();

        for (int i = 0; i < currentAnnotations.Count; i++)
        {
            var anno = currentAnnotations[i];
            string key = ((char)('A' + i)).ToString();
            string tag = anno.id.ToString();

            float norm_cx = anno.x + anno.width / 2f;
            float norm_cy = anno.y + anno.height / 2f;
            float norm_ltx = anno.x;
            float norm_lty = anno.y;
            float norm_rbx = anno.x + anno.width;
            float norm_rby = anno.y + anno.height;

            holeDetailConvertDict[key] = new HoleInfo
            {
                tag = tag,
                xywh = new List<float> { norm_cx, norm_cy, anno.width, anno.height },
                width = anno.width,
                height = anno.height,
                status = "hole",
                coordinate = new HoleInfoCoordinate
                {
                    middle = new List<float> { norm_cx, norm_cy },
                    left_top = new List<float> { norm_ltx, norm_lty },
                    right_bottom = new List<float> { norm_rbx, norm_rby }
                }
            };

            float pix_cx = norm_cx * imgWidth;
            float pix_cy = norm_cy * imgHeight;
            float pix_w = anno.width * imgWidth;
            float pix_h = anno.height * imgHeight;
            float pix_ltx = norm_ltx * imgWidth;
            float pix_lty = norm_lty * imgHeight;
            float pix_rbx = norm_rbx * imgWidth;
            float pix_rby = norm_rby * imgHeight;

            holeDetailDict[key] = new HoleInfo
            {
                tag = tag,
                xywh = new List<float> { pix_cx, pix_cy, pix_w, pix_h },
                width = pix_w,
                height = pix_h,
                status = "hole",
                coordinate = new HoleInfoCoordinate
                {
                    middle = new List<float> { pix_cx, pix_cy },
                    left_top = new List<float> { pix_ltx, pix_lty },
                    right_bottom = new List<float> { pix_rbx, pix_rby }
                }
            };

            holeCentersPixels[tag] = new Vector2(pix_cx, pix_cy);
        }

        // --- 3. 計算 length_detail ---
        var lengthDetailDict = new Dictionary<string, List<LengthVector>>();
        var allTags = holeCentersPixels.Keys.ToList();

        foreach (var fromTag in allTags)
        {
            var vectors = new List<LengthVector>();
            foreach (var toTag in allTags)
            {
                if (fromTag == toTag) continue;

                Vector2 fromPos = holeCentersPixels[fromTag];
                Vector2 toPos = holeCentersPixels[toTag];
                Vector2 vector = toPos - fromPos;

                vectors.Add(new LengthVector
                {
                    to = toTag,
                    cover = int.Parse(toTag),
                    vector = new List<float> { vector.x, vector.y }
                });
            }
            lengthDetailDict[fromTag] = vectors;
        }

        // --- 4. 計算 length_relationship ---
        var lengthRelationshipDict = new Dictionary<string, List<LengthRelationship>>();

        foreach (var fromTag in allTags)
        {
            var relationships = new List<LengthRelationship>();
            var otherTags = allTags.Where(t => t != fromTag).ToList();

            for (int i = 0; i < otherTags.Count; i++)
            {
                for (int j = i + 1; j < otherTags.Count; j++)
                {
                    string tag1 = otherTags[i];
                    string tag2 = otherTags[j];

                    Vector2 fromPos = holeCentersPixels[fromTag];
                    Vector2 toPos1 = holeCentersPixels[tag1];
                    Vector2 toPos2 = holeCentersPixels[tag2];

                    Vector2 vec1 = toPos1 - fromPos;
                    Vector2 vec2 = toPos2 - fromPos;

                    Vector2 vec1_angle = vec1;
                    Vector2 vec2_angle = vec2;
                    vec1_angle.y *= -1;
                    vec2_angle.y *= -1;

                    float angle = Vector2.SignedAngle(vec1_angle, vec2_angle);
                    float ratio1_2 = vec1.magnitude / vec2.magnitude;
                    float ratio2_1 = vec2.magnitude / vec1.magnitude;

                    relationships.Add(new LengthRelationship
                    {
                        from = fromTag,
                        angle = angle,
                        ratio = ratio2_1,
                        length_1 = new RelationshipLengthInfo { to = tag2, cover = int.Parse(tag2), vector = new List<float> { vec2.x, vec2.y } },
                        length_2 = new RelationshipLengthInfo { to = tag1, cover = int.Parse(tag1), vector = new List<float> { vec1.x, vec1.y } },
                        cover_gap = int.Parse(tag2) - int.Parse(tag1)
                    });
                    relationships.Add(new LengthRelationship
                    {
                        from = fromTag,
                        angle = -angle,
                        ratio = ratio1_2,
                        length_1 = new RelationshipLengthInfo { to = tag1, cover = int.Parse(tag1), vector = new List<float> { vec1.x, vec1.y } },
                        length_2 = new RelationshipLengthInfo { to = tag2, cover = int.Parse(tag2), vector = new List<float> { vec2.x, vec2.y } },
                        cover_gap = int.Parse(tag1) - int.Parse(tag2)
                    });
                }
            }
            lengthRelationshipDict[fromTag] = relationships;
        }

        // --- 5. 組裝最終物件 ---
        var fullData = new FullWorkpieceData
        {
            id = 38,
            name = nameInputField.text,
            shape = new List<int> { imgHeight, imgWidth, 3 },
            holes = currentAnnotations.Count,
            editor = GlobalVar.userName,
            create_time = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff"),
            last_edit_time = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.ffffff"),
            hashtag = null,
            real_image = new List<object>(),
            width = imgWidth,
            height = imgHeight,
            depth = 3,
            hole_detail = holeDetailDict,
            hole_detail_convert = holeDetailConvertDict,
            length_detail = lengthDetailDict,
            length_relationship = lengthRelationshipDict,
            boundary_detail = null
        };

        // --- 6. 序列化為 JSON 字串 ---
        return JsonConvert.SerializeObject(fullData, Formatting.Indented);
    }

    public void ResetToolState()
    {
        OnClickDeleteAllMarkersButton();
        if (currentTexture != null)
        {
            Destroy(currentTexture);
            currentTexture = null;
        }
        imageDisplay.texture = null;
        if (aspectFitter != null)
        {
            aspectFitter.enabled = false;
        }
        if (nameInputField != null)
        {
            nameInputField.text = "";
        }
        if (noteInputField != null)
        {
            noteInputField.text = "";
        }
        SetMode(OperatingMode.None);
    }
}