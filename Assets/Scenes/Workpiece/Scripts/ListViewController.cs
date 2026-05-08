using System.Collections;
using System.Collections.Generic;
using System.IO;      // 用於檔案讀取 (File)
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MasterDetailController : MonoBehaviour
{
    [Header("UI Container Objects")]
    [SerializeField]
    private GameObject scrollViewsContainer;

    [Header("Master List (Left Side)")]
    [SerializeField]
    private GameObject workpieceButtonPrefab;

    [SerializeField]
    private Transform masterListContent;

    [Header("Detail View (Right Side)")]
    [SerializeField]
    private RawImage workpieceImage;

    [SerializeField]
    private TMP_Text textName;

    [SerializeField]
    private TMP_Text textCreateDate;

    [SerializeField]
    private TMP_Text textHoles;

    [SerializeField]
    private TMP_Text textDescription;

    [SerializeField]
    private GameObject StartDetect;

    private List<Workpiece> allWorkpieces = new List<Workpiece>();

    private int current_id;

    void Start()
    {
        RefreshData();
        // 清除右側的詳細資訊，顯示預設提示
        ClearDetailView();
    }

    public void SetReceiptIDAndInit()
    {
        DatabaseManager.Instance.SaveSelectedWorkpiece(current_id);
        Debug.Log("Selected Workpiece ID set to: " + DatabaseManager.Instance.GetSelectedWorkpieceID());
        HostConnector.Instance.setReceipt();
        SceneManager.LoadScene("Detect", LoadSceneMode.Single);
    }

    /// <summary>
    /// 這個函式由按鈕的 onClick 事件觸發，用來切換列表的顯示/隱藏
    /// </summary>
    public void ToggleScrollViewsVisibility()
    {
        if (scrollViewsContainer != null)
        {
            bool isCurrentlyVisible = scrollViewsContainer.activeSelf;
            scrollViewsContainer.SetActive(!isCurrentlyVisible);

            // 如果物件是從「隱藏」變為「顯示」，才執行刷新
            if (!isCurrentlyVisible)
            {
                Debug.Log("顯示資料列表，並刷新資料...");
                RefreshData(); // 呼叫刷新函式
            }
            else
            {
                Debug.Log("隱藏資料列表。");
            }
        }
        else
        {
            Debug.LogError("scrollViewsContainer 沒有在 Inspector 中被指派！");
        }
    }

    /// <summary>
    /// 刷新資料的核心函式：從資料庫獲取最新資料並更新整個UI
    /// </summary>
    public void RefreshData()
    {
        // 1. 防錯檢查：確認 DatabaseManager 是否已準備就緒
        if (DatabaseManager.Instance == null)
        {
            Debug.LogError("MasterDetailController 錯誤：DatabaseManager.Instance 為空！");
            ClearDetailView("資料庫連接失敗！");
            return;
        }

        // 2. 從資料庫抓取最新的資料
        allWorkpieces = DatabaseManager.Instance.GetAllWorkpieces();

        if (allWorkpieces != null)
        {
            Debug.Log($"從資料庫抓到 {allWorkpieces.Count} 筆工件資料。");

            // --- 【新增的詳細資料日誌】 ---
            // 遍歷列表中的每一個 Workpiece 物件
            foreach (Workpiece workpiece in allWorkpieces)
            {
                // 為了方便閱讀，將每個工件的詳細資料格式化成一個字串
                // (請確認您的 Workpiece class 中有 Id, Name, CreatedTime, Note 這些屬性)
                string workpieceDetails = $"--> ID: {workpiece.Id}, " +
                                          $"Name: {workpiece.Name}, " +
                                          $"Created: {workpiece.CreatedTime.ToString("yyyy-MM-dd HH:mm:ss")}, " +
                                          $"Note: '{workpiece.Note}'";

                // 在 Console 中印出詳細資料
                Debug.Log(workpieceDetails);
            }
            // --- 新增結束 ---
        }
        else
        {
            Debug.LogError("從資料庫返回的 allWorkpieces 列表為 null！");
            allWorkpieces = new List<Workpiece>();
        }

        // 3. 使用最新資料來更新UI列表
        PopulateMasterList();

        // 4. 更新右側提示文字
        if (allWorkpieces.Count == 0)
        {
            ClearDetailView("資料庫中沒有工件資料。");
        }
        else
        {
            // 如果有資料，但尚未選擇任何一項，顯示預設提示
            ClearDetailView();
        }
    }

    /// <summary>
    /// 根據 allWorkpieces 列表的內容，產生左側的按鈕列表
    /// </summary>
    void PopulateMasterList()
    {
        // 先清除所有舊的按鈕
        foreach (Transform child in masterListContent)
        {
            Destroy(child.gameObject);
        }

        //if (allWorkpieces == null || allWorkpieces.Count == 0) return;

        // 根據抓到的資料建立新的按鈕
        foreach (Workpiece workpiece in allWorkpieces)
        {
            GameObject buttonGO = Instantiate(workpieceButtonPrefab, masterListContent);

            TMP_Text buttonText = buttonGO.GetComponentInChildren<TMP_Text>();
            if (buttonText != null)
            {
                buttonText.text = workpiece.Name;
            }

            Button button = buttonGO.GetComponent<Button>();
            if (button != null)
            {
                Workpiece currentWorkpiece = workpiece;
                button.onClick.AddListener(() => {
                    OnWorkpieceSelected(currentWorkpiece);
                    current_id = currentWorkpiece.Id;
                    Debug.Log("Selected Workpiece ID set to: " + current_id);
                });
            }
        }
    }

    /// <summary>
    /// 當左側列表中的某個按鈕被點擊時，更新右側的詳細資訊
    /// </summary>
    public void OnWorkpieceSelected(Workpiece selectedWorkpiece)
    {
        if (selectedWorkpiece != null)
        {
            
            Debug.Log("Selected: " + selectedWorkpiece.Name);
            LoadImageFromPath(selectedWorkpiece.ImagePath);
            textName.text = "Workpiece Name: " + selectedWorkpiece.Name;
            textCreateDate.text = "Creat Date: " + selectedWorkpiece.CreatedTime.ToString("yyyy-MM-dd HH:mm:ss");
            textHoles.text = "Holes Count: " + selectedWorkpiece.HolesCounts.ToString(); 
            textDescription.text = "Note:" + selectedWorkpiece.Note;
            if (StartDetect != null)
            {
                StartDetect.SetActive(true);
            }
        }
    }
    public void LoadImageFromPath(string imagePath)
    {
        // --- 基本的防錯檢查 ---
        if (workpieceImage == null)
        {
            Debug.LogError("錯誤：尚未在 Inspector 中指派 'Display Image'！");
            return;
        }

        if (string.IsNullOrEmpty(imagePath))
        {
            Debug.LogError("錯誤：圖片路徑為空！");
            return;
        }

        // --- 核心邏輯 ---
        // 1. 檢查檔案是否存在
        if (File.Exists(imagePath))
        {
            try
            {
                // 2. 從路徑讀取檔案的所有位元組 (byte)
                byte[] imageBytes = File.ReadAllBytes(imagePath);

                // 3. 建立一個新的 Texture2D 物件 (初始大小不重要)
                // TextureFormat.RGB24 - 如果您確定圖片沒有透明度
                // TextureFormat.RGBA32 - 如果圖片可能有透明度
                Texture2D texture = new Texture2D(2, 2);

                // 4. 將讀取到的位元組載入到 Texture2D 中
                // LoadImage 會自動辨識 JPG 或 PNG 等格式，並調整紋理大小
                if (texture.LoadImage(imageBytes))
                {
                    // 5. 將建立好的 Texture2D 指派給 RawImage 的 texture 屬性
                    workpieceImage.texture = texture;

                    // (可選) 確保 RawImage 的顏色不是半透明的
                    workpieceImage.color = Color.white;

                    Debug.Log("圖片載入成功！路徑：" + imagePath);
                }
                else
                {
                    Debug.LogError("載入失敗：檔案數據可能不是有效的圖片格式。路徑：" + imagePath);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError($"讀取檔案時發生錯誤：{e.Message}。路徑：" + imagePath);
            }
        }
        else
        {
            Debug.LogError("載入失敗：檔案不存在於指定路徑！路徑：" + imagePath);
        }
    }

    /// <summary>
    /// 清除右側詳細資訊面板，可傳入自訂訊息
    /// </summary>
    void ClearDetailView(string customMessage = "")
    {
        textName.text = "Workpiece Name: -";
        textCreateDate.text = "Creat Date: -";
        //GlobalVar.selectedWorkpieceID =  -1;

        if (!string.IsNullOrEmpty(customMessage))
        {
            textDescription.text = customMessage;
        }
        else
        {
            textDescription.text = "Please select an item from the list on the left to view details.";
        }

        if (StartDetect != null)
        {
            StartDetect.SetActive(false);
        }
    }
}