using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public class HistoryManager : MonoBehaviour
{
    [Header("Filters")]
    [SerializeField]
    private TMP_InputField SearchInputField;

    [SerializeField]
    private TMP_Dropdown WrenchDropdown;

    [SerializeField]
    private TMP_Dropdown ModeDropdown;

    [SerializeField]
    private TMP_Dropdown ResultDropdown;

    [SerializeField]
    private TMP_Dropdown CWDropdown;

    [SerializeField]
    private Button SearchButton;

    [SerializeField]
    private Button ResetButton;

    [Header("ScrollViews")]
    [SerializeField]
    private ScrollRect HeaderScrollView;

    [SerializeField]
    private ScrollRect DataScrollView;

    [SerializeField]
    private Transform HeaderContent;

    [SerializeField]
    private Transform DataContent;

    [SerializeField]
    private GameObject HeaderPrefab;

    [SerializeField]
    private GameObject DataPrefab;

    [Header("Pages")]
    [SerializeField]
    private TextMeshProUGUI PageText;

    private List<string> headers;
    private int currentPage = 1;
    private int totalPages = 1;
    private List<Dictionary<string, string>> dataList;

    private void Start()
    {
        List<Wrench> wrenchList = DatabaseManager.Instance.GetAllWrenches();
        WrenchDropdown.ClearOptions();
        List<string> options = new List<string>();
        options.Add("ALL");
        foreach (var wrench in wrenchList)
        {
            options.Add(wrench.Name);
        }
        WrenchDropdown.AddOptions(options);

        foreach (Transform child in HeaderContent)
        {
            Destroy(child.gameObject);
        }
        
        HeaderScrollView.onValueChanged.AddListener(OnScrollChanged);
        DataScrollView.onValueChanged.AddListener(OnScrollChanged);

        headers = DatabaseManager.Instance.GetHeaderNames();
        foreach (string header in headers)
        {
            GameObject headerGO = Instantiate(HeaderPrefab, HeaderContent);
            headerGO.name = $"Header_{header}";

            var text = headerGO.GetComponentInChildren<TextMeshProUGUI>();
            text.text = header;
        }
        SearchButton.onClick.AddListener(OnSearchClicked);
        ResetButton.onClick.AddListener(OnResetClicked);
        PopulateData();
    }

    private void OnScrollChanged(Vector2 pos)
    {
        HeaderScrollView.onValueChanged.RemoveListener(OnScrollChanged);
        DataScrollView.onValueChanged.RemoveListener(OnScrollChanged);

        HeaderScrollView.horizontalNormalizedPosition = DataScrollView.horizontalNormalizedPosition;
        DataScrollView.horizontalNormalizedPosition = HeaderScrollView.horizontalNormalizedPosition;

        HeaderScrollView.onValueChanged.AddListener(OnScrollChanged);
        DataScrollView.onValueChanged.AddListener(OnScrollChanged);
    }

    private void PopulateData(string wrenchName = null, string mode = null, string result = null, bool? isCW = null, int page = 1)
    {
        foreach (Transform child in DataContent)
        {
            Destroy(child.gameObject);
        }
        int pageSize = GlobalVar.history_Page_Size;
        dataList = DatabaseManager.Instance.FindFilteredData(wrenchName, mode, result, isCW);
        if (dataList == null || dataList.Count == 0)
        {
            currentPage = 0;
            totalPages = 0;
            if (PageText != null)
            {
                PageText.text = $"{currentPage}/{totalPages}";
            }
            return;
        }

        totalPages = Mathf.CeilToInt(dataList.Count / (float)pageSize);
        currentPage = Mathf.Clamp(page, 1, totalPages);
        int startIndex = (currentPage - 1) * pageSize;
        int endIndex = Mathf.Min(startIndex + pageSize, dataList.Count);

        for (int i = startIndex; i < endIndex; i++)
        {
            var dataRow = dataList[i];
            GameObject row = Instantiate(DataPrefab, DataContent);
            for (int j = 0; j < headers.Count; j++)
            {
                string headerName = headers[j];
                Transform cell = row.transform.GetChild(j);
                var text = cell.GetComponent<TextMeshProUGUI>();
                text.text = dataRow.ContainsKey(headerName) ? dataRow[headerName] : "";
            }
        }
        if (PageText != null)
        {
            PageText.text = $"{currentPage}/{totalPages}";
        }
        DataScrollView.horizontalNormalizedPosition = 0f;
        DataScrollView.verticalNormalizedPosition = 1f;
    }

    private void OnSearchClicked()
    {
        currentPage = 1;
        string wrenchName = WrenchDropdown.options[WrenchDropdown.value].text;
        if (wrenchName == "ALL")
        {
            wrenchName = null;
        }

        string mode = ModeDropdown.options[ModeDropdown.value].text;
        if (mode == "ALL")
        {
            mode = null;
        }

        string result = ResultDropdown.options[ResultDropdown.value].text;
        if (result == "ALL")
        {
            result = null;
        }

        string cwText = CWDropdown.options[CWDropdown.value].text;

        bool? isCW = null;
        if (cwText == "CW")
        {
            isCW = true;
        }
        else if (cwText == "CCW")
        {
            isCW = false;
        }
        PopulateData(wrenchName, mode, result, isCW, currentPage);
    }

    private void OnResetClicked()
    {
        currentPage = 1;
        SearchInputField.text = "";
        WrenchDropdown.value = 0;
        ModeDropdown.value = 0;
        ResultDropdown.value = 0;
        CWDropdown.value = 0;
        PopulateData(null, null, null, null, currentPage);
    }

    public void NextPage()
    {
        if (currentPage < totalPages)
        {
            currentPage++;
            PopulateData(null, null, null, null, currentPage);
        }
    }

    public void PreviousPage()
    {
        if (currentPage > 1)
        {
            currentPage--;
            PopulateData(null, null, null, null, currentPage);
        }
    }
}
