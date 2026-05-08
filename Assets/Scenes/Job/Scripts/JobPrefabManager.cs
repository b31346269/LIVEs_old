using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;


public class JobPrefabManager : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private TextMeshProUGUI JobName;
    [SerializeField] private GameObject childrenPanel;

    public Transform ChildrenPanelTransform => childrenPanel.transform;
    public Action<string> OnClickedCallback;
    private bool isExpanded = false;
    private string job_name;

    void Awake()
    {
        if (childrenPanel != null)
        {
            childrenPanel.SetActive(false);
        }
    }

    public void Toggle()
    {
        isExpanded = !isExpanded;
        StartCoroutine(ToggleRoutine());
    }

    private IEnumerator ToggleRoutine()
    {
        childrenPanel.SetActive(isExpanded);
        UpdateHeaderIcon();

        yield return new WaitForEndOfFrame();

        Transform parent = transform;
        while (parent != null)
        {

            var layoutGroup = parent.GetComponent<LayoutGroup>();

            if (layoutGroup != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(parent.GetComponent<RectTransform>());
            }

            parent = parent.parent;
        }
    }

    private void UpdateHeaderIcon()
    {
        if (JobName == null) return;
        string currentText = JobName.text;
        if (isExpanded)
        {
            if (currentText.StartsWith("►")) JobName.text = currentText.Replace('►', '▼');
        }
        else
        {
            if (currentText.StartsWith("▼")) JobName.text = currentText.Replace('▼', '►');
        }
    }

    public void Initialize(string jobName)
    {
        job_name = jobName;
        JobName.text = "► " + job_name;
        foreach (Transform child in childrenPanel.transform)
        {
            Destroy(child.gameObject);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Toggle();
        OnClickedCallback?.Invoke(job_name);
    }
}