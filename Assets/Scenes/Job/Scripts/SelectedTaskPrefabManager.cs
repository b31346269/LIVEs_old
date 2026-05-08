using UnityEngine;
using UnityEngine.UI;
using TMPro;


public class SelectedTaskPrefabManager : MonoBehaviour
{
    [SerializeField]
    private TMP_Text task_Name;

    [SerializeField]
    private Button upButton;

    [SerializeField]
    private Button downButton;

    [SerializeField]
    private Button delButton;

    private int index;

    public void Initialize(string taskName, int idx)
    {
        task_Name.text = taskName;
        index = idx;
        upButton.onClick.RemoveAllListeners();
        upButton.onClick.AddListener(OnUpClicked);
        downButton.onClick.RemoveAllListeners();
        downButton.onClick.AddListener(OnDownClicked);
        delButton.onClick.RemoveAllListeners();
        delButton.onClick.AddListener(OnRemoveClicked);
    }

    private void OnUpClicked()
    {
        AddJobTaskManager.Instance.MoveUpTaskClick(index);
    }

    private void OnDownClicked()
    {
        AddJobTaskManager.Instance.MoveDownTaskClick(index);
    }

    private void OnRemoveClicked()
    {
        AddJobTaskManager.Instance.RemoveTaskClick(index);
    }
}
