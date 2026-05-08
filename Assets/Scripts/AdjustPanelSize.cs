using UnityEngine;


public class AdjustPanelSize : MonoBehaviour
{
    [SerializeField]
    public GameObject MainPanel;

    [SerializeField]
    public GameObject UnadjustedPanel;

    [SerializeField]
    private int PanelWidthScale;

    [SerializeField]
    private int PanelHeightScale;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Adjust(UnadjustedPanel);
    }

    void Adjust(GameObject Panel)
    {
        RectTransform MainPanelRect = MainPanel.GetComponent<RectTransform>();
        RectTransform PanelRect = Panel.GetComponent<RectTransform>();
        float screenWidth = MainPanelRect.rect.width;
        float screenHeight = MainPanelRect.rect.height;

        // ScanDevicePanel is MainPanel 50% width and 60% Height.
        PanelRect.sizeDelta = new Vector2(screenWidth * PanelWidthScale / 100, screenHeight * PanelHeightScale / 100);

        // ScanDevicePanel's anchor is in the middle of the screen.
        PanelRect.anchorMin = new Vector2(0.5f, 0.5f);
        PanelRect.anchorMax = new Vector2(0.5f, 0.5f);
        PanelRect.pivot = new Vector2(0.5f, 0.5f);

        // Ensure ScanDevicePanel is in the middle.
        PanelRect.anchoredPosition = Vector2.zero;
    }
}
