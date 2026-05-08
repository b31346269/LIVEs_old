using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;


public class TaskPrefabManager : MonoBehaviour, IPointerClickHandler
{
    [SerializeField]
    private TextMeshProUGUI TaskName;

    public Action<string> OnClickedCallback;
    private string task_name;

    public void Initialize(string taskName)
    {
        task_name = taskName;
        TaskName.text = task_name;
        if (TaskName == null)
        {
            TaskName = this.gameObject.AddComponent<TextMeshProUGUI>();
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        OnClickedCallback?.Invoke(task_name);
    }
}