using UnityEngine;
using UnityEngine.UI;
using TMPro;


public class AvailableTaskPrefabManager : MonoBehaviour
{
    [SerializeField]
    private TMP_Text task_Name;

    [SerializeField]
    private Button addButton;

    private Task task;

    public void Initialize(string taskName)
    {
        task_Name.text = taskName;
        addButton.onClick.RemoveAllListeners();
        addButton.onClick.AddListener(OnAddClicked);
        task = DatabaseManager.Instance.FindTask(taskName);
    }

    private void OnAddClicked()
    {
        AddJobTaskManager.Instance.AddTaskClick(task.Id, task.Name);
    }
}
