using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public class JobManager : MonoBehaviour
{
    public static JobManager Instance { get; private set; }

    [Header("Job main page UI elements")]
    [SerializeField]
    private Transform jobContentParent;
    
    [SerializeField]
    private GameObject JobDetails;

    [SerializeField]
    private GameObject TaskDetails;

    [SerializeField]
    private GameObject AddJobTask;

    [SerializeField]
    private Button GoTightenButton;

    [SerializeField]
    private Sprite TightenIcon;

    [SerializeField]
    private Sprite StopIcon;

    [SerializeField]
    private GameObject jobPrefab;

    [SerializeField]
    private GameObject taskPrefab;

    [SerializeField]
    private TMP_InputField[] floatInputFields;

    [SerializeField]
    private TMP_InputField[] intInputFields;


    [Header("Job detail UI elements")]
    [SerializeField]
    private TextMeshProUGUI JobName;

    [SerializeField]
    private TextMeshProUGUI JobCode;

    [SerializeField]
    private TextMeshProUGUI JobNote;

    [SerializeField]
    private TextMeshProUGUI JobUpdateTime;

    [SerializeField]
    private TextMeshProUGUI JobCreateTime;

    [SerializeField]
    private TextMeshProUGUI JobEditorName;


    [Header("Task detail UI elements")]
    [SerializeField]
    private TextMeshProUGUI TaskName;

    [SerializeField]
    private TextMeshProUGUI TaskCode;

    [SerializeField]
    private TextMeshProUGUI TaskNote;

    [SerializeField]
    private TextMeshProUGUI TaskUpdateTime;

    [SerializeField]
    private TextMeshProUGUI TaskCreateTime;

    [SerializeField]
    private TextMeshProUGUI TaskEditorName;

    [SerializeField]
    private TMP_Dropdown WrenchDropdown;

    [SerializeField]
    private TMP_InputField TorqueInputField;

    [SerializeField]
    private TMP_InputField AngleInputField;

    [SerializeField]
    private TMP_Dropdown ScrewDropdown;

    [SerializeField]
    private TMP_Dropdown UnitDropdown;

    private Image buttonImage;

    private void Awake()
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

    private void OnEnable()
    {
        foreach (var field in floatInputFields)
        {
            field.onValueChanged.AddListener((string _) => ValidateFloatInput(field));
        }
        foreach (var field in intInputFields)
        {
            field.onValueChanged.AddListener((string _) => ValidateFloatInput(field));
        }

        buttonImage = GoTightenButton.GetComponent<Image>();
        if (LockTaskScheduler.Instance.isTaskRunning)
        {
            ShowTaskDetail(LockTaskScheduler.Instance.currentTask.Name);
            buttonImage.sprite = StopIcon;
            buttonImage.color = GlobalVar.errorColor;
        }
        else
        {
            GoTightenButton.interactable = false;
            buttonImage.color = GlobalVar.idleColor;
        }

        UpdateJobList();
        WrenchDropdown.ClearOptions();
        List<Wrench> wrenches = DatabaseManager.Instance.GetAllWrenches();
        List<string> wrenchNames = new List<string>();
        foreach (var wrench in wrenches)
        {
            wrenchNames.Add(wrench.Name);
        }
        WrenchDropdown.AddOptions(wrenchNames);
        WrenchDropdown.value = 0;
        WrenchDropdown.RefreshShownValue();
    }

    public void GoTightenButtonClicked()
    {
        if (LockTaskScheduler.Instance.isTaskRunning)
        {
            StopTighten(); 
        }
        else
        {
            GoTighten();
        }
    }

    public async void GoTighten()
    {
        try
        {
            await RunTightenFlow();
            buttonImage.sprite = StopIcon;
            buttonImage.color = GlobalVar.errorColor;
            LockTaskScheduler.Instance.isTaskRunning = true;
        }
        catch (System.OperationCanceledException)
        {
            Warning.Instance.ShowWarning("Tightening process was cancelled by user.");
        }
        catch (System.Exception ex)
        {
            Warning.Instance.ShowWarning("Tightening process failed: " + ex.Message);
        }
        finally
        {
            ;
        }
    }

    private async UniTask RunTightenFlow()
    {
        Job job = DatabaseManager.Instance.FindJob(JobName.text);
        TaskIdListWrapper parsed = JsonUtility.FromJson<TaskIdListWrapper>(job.TaskList);
        List<int> taskIds = parsed.taskList;
        var TaskFlow = new List<LockTaskScheduler.UniTaskAction>();
        foreach (int id in taskIds)
        {
            Task task = DatabaseManager.Instance.FindTaskByID(id);
            Wrench wrench = DatabaseManager.Instance.FindWrench(task.WrenchName);
            bool connected = await WrenchManager.Instance.RefreshWrenchStatus(wrench);
            if (!connected)
            {
                throw new InvalidOperationException("wrench " + wrench.Name + " is not online.");
            }
            Debug.Log("Add a task to flow");
            TaskFlow.Add(() => LockTaskScheduler.Instance.GoTighten(job, task));
        }
        GlobalVar.latestJob = job.Name;
        LockTaskScheduler.Instance.StartLockTask(TaskFlow);
    }

    public void StopTighten()
    {
        LockTaskScheduler.Instance.StopLockTask();
        LockTaskScheduler.Instance.isTaskRunning = false;
        buttonImage.sprite = TightenIcon;
        buttonImage.color = GlobalVar.operateColor;
    }

    private void UpdateJobList()
    {
        if (jobContentParent == null || jobPrefab == null)
        {
            Debug.LogError("jobContentParent 或 jobPrefab 尚未在 Inspector 中設定！");
            return;
        }

        // Clear job list
        foreach (Transform child in jobContentParent)
        {
            Destroy(child.gameObject);
        }

        List<Job> jobs = DatabaseManager.Instance.GetAllJobs();

        foreach (var job in jobs)
        {
            GameObject newJobItem = Instantiate(jobPrefab, jobContentParent);
            JobPrefabManager jobController = newJobItem.GetComponent<JobPrefabManager>();
            if (jobController != null)
            {
                jobController.Initialize(job.Name);
                jobController.OnClickedCallback = ShowJobDetail;

                TaskIdListWrapper wrapper = JsonUtility.FromJson<TaskIdListWrapper>(job.TaskList);
                List<int> taskIds = wrapper.taskList;
                foreach (int id in taskIds)
                {
                    GameObject newTaskItem = Instantiate(taskPrefab);
                    TaskPrefabManager taskController = newTaskItem.GetComponent<TaskPrefabManager>();
                    Task task = DatabaseManager.Instance.FindTaskByID(id);
                    taskController.Initialize(task.Name);
                    taskController.OnClickedCallback = ShowTaskDetail;
                    newTaskItem.transform.SetParent(jobController.ChildrenPanelTransform, false);
                }
            }
        }
        JobDetails.SetActive(false);
        TaskDetails.SetActive(false);
    }

    private void ShowJobDetail(string jobName)
    {
        Job job = DatabaseManager.Instance.FindJob(jobName);
        JobName.text = job.Name;
        JobCode.text = job.Code;
        JobNote.text = job.Note;
        JobUpdateTime.text = job.UpdatedTime.ToString("yyyy-MM-dd HH:mm:ss");
        JobCreateTime.text = job.CreatedTime.ToString("yyyy-MM-dd HH:mm:ss");
        JobEditorName.text = job.Editor;
        if (TaskDetails.activeSelf == true)
        {
            TaskDetails.SetActive(false);
        }
        JobDetails.SetActive(true);
        GoTightenButton.interactable = true;
        if (LockTaskScheduler.Instance.isTaskRunning)
        {
            buttonImage.color = GlobalVar.errorColor;
        }
        else
        {
            buttonImage.color = GlobalVar.operateColor;
        }
    }

    private void ShowTaskDetail(string taskName)
    {
        Task task = DatabaseManager.Instance.FindTask(taskName);
        TaskName.text = task.Name;
        TaskCode.text = task.Code;
        TaskNote.text = task.Note;

        int wrenchIndex = WrenchDropdown.options.FindIndex(option => option.text == task.WrenchName);
        WrenchDropdown.value = wrenchIndex;
        WrenchDropdown.RefreshShownValue();
        TorqueInputField.text = task.Torque.ToString();
        ScrewDropdown.value = task.Screws - 1;

        Wrench wrench = DatabaseManager.Instance.FindWrench(task.WrenchName);
        string units = wrench.SupportedUnits;
        List<string> unitsList = new List<string>(units.Split(','));
        UnitDropdown.AddOptions(unitsList);
        int unitIndex = UnitDropdown.options.FindIndex(option => option.text == task.Units);
        UnitDropdown.value = unitIndex;
        UnitDropdown.RefreshShownValue();

        TaskEditorName.text = task.Editor;
        TaskUpdateTime.text = task.UpdatedTime.ToString("yyyy-MM-dd HH:mm:ss");
        TaskCreateTime.text = task.CreatedTime.ToString("yyyy-MM-dd HH:mm:ss");

        if (JobDetails.activeSelf == true)
        {
            JobDetails.SetActive(false);
        }
        TaskDetails.SetActive(true);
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

    public void ActiveJobTaskAddPanel()
    {
        AddJobTask.SetActive(true);
        CanvasGroup JobCanvasGroup = gameObject.GetComponent<CanvasGroup>();
        JobCanvasGroup.interactable = false;
        JobCanvasGroup.blocksRaycasts = false;
    }

    public void InActiveJobTaskAddPanel()
    {
        gameObject.SetActive(false);
        AddJobTask.SetActive(false);
        CanvasGroup JobCanvasGroup = gameObject.GetComponent<CanvasGroup>();
        JobCanvasGroup.interactable = true;
        JobCanvasGroup.blocksRaycasts = true;
        gameObject.SetActive(true);
    }
}


[System.Serializable]
public class LogNode
{
    public string Title;
    public List<LogNode> Children;
}