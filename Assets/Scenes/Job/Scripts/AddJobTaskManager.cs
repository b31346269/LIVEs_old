using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public class AddJobTaskManager : MonoBehaviour
{
    public static AddJobTaskManager Instance { get; private set; }

    [SerializeField]
    private GameObject AddJob;

    [SerializeField]
    private GameObject AddTask;

    [SerializeField]
    private GameObject AvaliableTaskPrefab;

    [SerializeField]
    private GameObject SelectedTaskPrefab;

    [SerializeField]
    private Button SwitchJobTaskButton;

    [Header("Job add page UI elements")]
    [SerializeField]
    private TMP_InputField JobName_Add;

    [SerializeField]
    private TMP_InputField JobCode_Add;

    [SerializeField]
    private TMP_InputField JobNote_Add;

    [SerializeField]
    private Transform AvailableTask_Content;

    [SerializeField]
    private Transform SelectedTask_Content;

    [SerializeField]
    private Button SaveNewJobButton;

    [Header("Task add page UI elements")]
    [SerializeField]
    private TMP_InputField TaskName_Add;

    [SerializeField]
    private TMP_InputField TaskCode_Add;

    [SerializeField]
    private TMP_InputField TaskNote_Add;

    [SerializeField]
    private TMP_Dropdown WrenchDropdown_Add;

    [SerializeField]
    private TMP_InputField TorqueInputField_Add;

    [SerializeField]
    private TMP_InputField AngleInputField_Add;

    [SerializeField]
    private TMP_InputField[] floatInputFields;

    [SerializeField]
    private TMP_InputField[] intInputFields;

    [SerializeField]
    private TMP_Dropdown ScrewDropdown_Add;

    [SerializeField]
    private TMP_Dropdown UnitDropdown_Add;

    [SerializeField]
    private TMP_Dropdown LockModeDropdown_Add;

    [SerializeField]
    private Toggle CWToggle_Add;

    [SerializeField]
    private Toggle NGGOToggle_Add;

    [SerializeField]
    private Button SaveNewTaskButton;

    private List<Task> tasks;
    private List<Wrench> wrenches;
    private List<string> wrenchNames = new List<string>();
    private static string preselectedWrench = null;

    [System.Serializable]
    public class SelectedTaskEntry { public int Id; public string Name; public SelectedTaskEntry(int id, string name) { Id = id; Name = name; } }
    private List<SelectedTaskEntry> selectedTasks = new List<SelectedTaskEntry>();


    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        foreach (var field in floatInputFields)
        {
            field.onValueChanged.AddListener((string _) => ValidateFloatInput(field));
        }
        foreach (var field in intInputFields)
        {
            field.onValueChanged.AddListener((string _) => ValidateIntInput(field));
        }
        JobName_Add.richText = true;
        JobNote_Add.richText = true;
        TaskName_Add.richText = true;
        TaskNote_Add.richText = true;
        TorqueInputField_Add.richText = true;
        AngleInputField_Add.richText = true;
        UpdateAvailableTask();
        UpdateAvailableWrench();
    }

    public void SwitchAddJobTask()
    {
        TextMeshProUGUI missionText = SwitchJobTaskButton.GetComponentInChildren<TextMeshProUGUI>();
        UpdateAvailableTask();
        UpdateAvailableWrench();
        if (missionText.text == "Job")
        {
            AddJob.SetActive(false);
            AddTask.SetActive(true);
            missionText.text = "Task";
        }
        else
        {
            AddJob.SetActive(true);
            AddTask.SetActive(false);
            missionText.text = "Job";
        }
    }

    private void UpdateAvailableTask()
    {
        foreach (Transform child in AvailableTask_Content)
        {
            Destroy(child.gameObject);
        }
        tasks = DatabaseManager.Instance.GetAllTasks();
        foreach (Task task in tasks)
        {
            GameObject newTaskItem = Instantiate(AvaliableTaskPrefab, AvailableTask_Content);
            AvailableTaskPrefabManager taskController = newTaskItem.GetComponent<AvailableTaskPrefabManager>();
            taskController.Initialize(task.Name);
        }
    }

    private void UpdateAvailableWrench()
    {
        wrenches = DatabaseManager.Instance.GetAllWrenches();
        WrenchDropdown_Add.onValueChanged.RemoveListener(OnWrenchSelectedAddPage);
        WrenchDropdown_Add.ClearOptions();
        wrenchNames.Clear();
        foreach (var wrench in wrenches)
        {
            wrenchNames.Add(wrench.Name);
        }
        WrenchDropdown_Add.AddOptions(wrenchNames);
        WrenchDropdown_Add.onValueChanged.AddListener(OnWrenchSelectedAddPage);
        int defaultIndex = 0;
        if (!string.IsNullOrEmpty(preselectedWrench))
        {
            int foundIndex = wrenchNames.IndexOf(preselectedWrench);
            if (foundIndex >= 0)
            {
                defaultIndex = foundIndex;
            }
            preselectedWrench = null;
        }

        if (wrenchNames.Count > 0)
        {
            WrenchDropdown_Add.value = defaultIndex;
            WrenchDropdown_Add.RefreshShownValue();
            OnWrenchSelectedAddPage(defaultIndex);
        }
    }

    private void RefreshSelectedTaskContent()
    {
        foreach (Transform item in SelectedTask_Content) Destroy(item.gameObject);

        for (int i = 0; i < selectedTasks.Count; i++)
        {
            GameObject newItem = Instantiate(SelectedTaskPrefab, SelectedTask_Content);
            SelectedTaskPrefabManager itemController = newItem.GetComponent<SelectedTaskPrefabManager>();
            itemController.Initialize(selectedTasks[i].Name, i);
        }
    }

    private void OnWrenchSelectedAddPage(int index)
    {
        UnitDropdown_Add.ClearOptions();
        Wrench wrench = wrenches[index];
        string units = wrench.SupportedUnits;
        List<string> unitsList = new List<string>(units.Split(','));
        UnitDropdown_Add.AddOptions(unitsList);
        if (unitsList.Count > 0)
        {
            UnitDropdown_Add.value = 0;
            UnitDropdown_Add.RefreshShownValue();
        }
    }

    private void ValidateFloatInput(TMP_InputField inputField)
    {
        string input = inputField.text;
        if (!Regex.IsMatch(input, @"^\d*\.?\d*$"))
        {
            inputField.text = Regex.Match(input, @"^\d*\.?\d*").Value;
        }
    }

    private void ValidateIntInput(TMP_InputField inputField)
    {
        string input = inputField.text;
        if (!Regex.IsMatch(input, @"^\d*$"))
        {
            inputField.text = Regex.Match(input, @"^\d*").Value;
        }
    }

    public void SaveAddJobButtonClicked()
    {
        string addJobName = JobName_Add.text;
        string addJobCode = JobCode_Add.text;
        string addJobNote = JobNote_Add.text;
        if (!string.IsNullOrEmpty(addJobName) && !DatabaseManager.Instance.ExistedJob(addJobName))
        {
            if (!string.IsNullOrEmpty(addJobCode) && !DatabaseManager.Instance.ExistedJob(addJobCode))
            {
                if (selectedTasks.Count == 0)
                {
                    Warning.Instance.ShowWarning("Please select at least one task for the job.");
                }
                else
                {
                    List<int> taskIds = new List<int>();
                    foreach (var t in selectedTasks)
                    {
                        taskIds.Add(t.Id);
                    }
                    TaskIdListWrapper wrapper = new TaskIdListWrapper { taskList = taskIds };
                    string taskListJson = JsonUtility.ToJson(wrapper);
                    DatabaseManager.Instance.AddJob(addJobName, addJobCode, addJobNote, taskListJson);
                    JobName_Add.text = "";
                    JobCode_Add.text = "";
                    JobNote_Add.text = "";
                    selectedTasks.Clear();
                    RefreshSelectedTaskContent();
                    return;
                }
            }
            else
            {
                JobCode_Add.text = "";
                Warning.Instance.ShowPlaceholderWarning(JobCode_Add, "Job Code is empty or existed");
            }
        }
        else
        {
            JobName_Add.text = "";
            Warning.Instance.ShowPlaceholderWarning(JobName_Add, "Job Name is empty or existed");
        }
    }

    public void SaveAddTaskButtonClicked()
    {
        string addTaskName = TaskName_Add.text;
        string addTaskCode = TaskCode_Add.text;
        string addTaskNote = TaskNote_Add.text;
        string selectedWrench = wrenches[WrenchDropdown_Add.value].Name;
        int selectedScrew = int.Parse(ScrewDropdown_Add.options[ScrewDropdown_Add.value].text);
        string selectedUnit = UnitDropdown_Add.options[UnitDropdown_Add.value].text;
        string selectedMode = LockModeDropdown_Add.options[LockModeDropdown_Add.value].text;
        bool cw = CWToggle_Add.isOn;
        bool nggo = NGGOToggle_Add.isOn;
        if (!string.IsNullOrEmpty(addTaskName) && !DatabaseManager.Instance.ExistedTask(addTaskName))
        {
            if (!string.IsNullOrEmpty(addTaskCode) && !DatabaseManager.Instance.ExistedTask(addTaskCode))
            {
                float torque = 0f;
                float angle = 0;
                if (string.IsNullOrEmpty(TorqueInputField_Add.text))
                {
                    TorqueInputField_Add.text = "";
                    Warning.Instance.ShowPlaceholderWarning(TorqueInputField_Add, "Torque Value is empty");
                }
                else if (string.IsNullOrEmpty(AngleInputField_Add.text))
                {
                    AngleInputField_Add.text = "";
                    Warning.Instance.ShowPlaceholderWarning(AngleInputField_Add, "Angle Value is empty");
                }
                else
                {
                    if (!float.TryParse(TorqueInputField_Add.text, out torque))
                    {
                        TorqueInputField_Add.text = "";
                        Warning.Instance.ShowPlaceholderWarning(TorqueInputField_Add, "Invalid Torque Value");
                    }
                    else if (!float.TryParse(AngleInputField_Add.text, out angle))
                    {
                        AngleInputField_Add.text = "";
                        Warning.Instance.ShowPlaceholderWarning(AngleInputField_Add, "Invalid Angle Value");
                    }
                    else
                    {
                        DatabaseManager.Instance.AddTask(addTaskName, addTaskCode, addTaskNote, selectedWrench, selectedScrew, torque, angle, selectedUnit, selectedMode, cw, nggo);
                        TaskName_Add.text = "";
                        TaskCode_Add.text = "";
                        TaskNote_Add.text = "";
                        WrenchDropdown_Add.value = 0;
                        TorqueInputField_Add.text = "";
                        AngleInputField_Add.text = "";
                        ScrewDropdown_Add.value = 0;
                        UnitDropdown_Add.value = 0;
                        LockModeDropdown_Add.value = 0;
                        return;
                    }
                }
            }
            else
            {
                TaskCode_Add.text = "";
                Warning.Instance.ShowPlaceholderWarning(TaskCode_Add, "Task Code is empty or existed");
            }        
        }
        else
        {
            TaskName_Add.text = "";
            Warning.Instance.ShowPlaceholderWarning(TaskName_Add, "Task Name is empty or existed");
        }
    }

    public void AddTaskClick(int ID, string name)
    {
        selectedTasks.Add(new SelectedTaskEntry(ID, name));
        RefreshSelectedTaskContent();
    }

    public void MoveUpTaskClick(int index)
    {
        if (index <= 0) return;
        var tmp = selectedTasks[index - 1];
        selectedTasks[index - 1] = selectedTasks[index];
        selectedTasks[index] = tmp;
        RefreshSelectedTaskContent();
    }

    public void MoveDownTaskClick(int index)
    {
        if (index >= selectedTasks.Count - 1) return;
        var tmp = selectedTasks[index + 1];
        selectedTasks[index + 1] = selectedTasks[index];
        selectedTasks[index] = tmp;
        RefreshSelectedTaskContent();
    }

    public void RemoveTaskClick(int index)
    {
        if (index < 0 || index >= selectedTasks.Count) return;
        selectedTasks.RemoveAt(index);
        RefreshSelectedTaskContent();
    }
}
