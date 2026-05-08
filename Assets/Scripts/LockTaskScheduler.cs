using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;


public class LockTaskScheduler : MonoBehaviour
{
    public static LockTaskScheduler Instance { get; private set; }

    public delegate UniTask UniTaskAction();
    public bool isTaskRunning = false;
    public Task currentTask;
    private Coroutine currentProcessCoroutine;
    private CancellationTokenSource CancelTokenSource;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void StartLockTask(List<UniTaskAction> tasks)
    {
        if (currentProcessCoroutine != null)
        {
            StopCoroutine(currentProcessCoroutine);
            Debug.Log("Previous process stopped.");
        }
        Debug.Log("Starting new dynamic process...");
        CancelTokenSource = new CancellationTokenSource();
        currentProcessCoroutine = StartCoroutine(DynamicProcessFlowCoroutine(tasks));
    }

    public void StopLockTask()
    {
        if (CancelTokenSource != null && !CancelTokenSource.IsCancellationRequested)
        {
            CancelTokenSource.Cancel();
            CancelTokenSource = null;
        }

        if (currentProcessCoroutine != null)
        {
            StopCoroutine(currentProcessCoroutine);
            currentProcessCoroutine = null;
            Debug.Log("Dynamic process stopped.");
        }
    }

    private IEnumerator DynamicProcessFlowCoroutine(List<UniTaskAction> tasks)
    {
        foreach (var task in tasks)
        {
            yield return task().ToCoroutine();
            Debug.Log("The next task will begin in 3 seconds.");
            yield return new WaitForSeconds(3f);
        }
        currentProcessCoroutine = null;
        currentTask = null;
        JobManager.Instance.StopTighten();
    }

    public async UniTask GoTighten(Job job, Task task)
    {
        currentTask = task;

        Wrench wrench = DatabaseManager.Instance.FindWrench(task.WrenchName);

        string torqueStr = task.Torque.ToString();
        int dotIndex = torqueStr.IndexOf('.');
        int selectedFloat = (dotIndex >= 0) ? torqueStr.Length - dotIndex - 1 : 0;
        int targetTorque = (int)(task.Torque * Mathf.Pow(10, selectedFloat));

        int angle = (int)(Mathf.Floor(task.Angle * 100) / 100f * 10);

        //the windows platform use different bluetooth plugin function
        bool connected = BluetoothManager.Instance.AndroidCheckDeviceConnected(wrench.ConnectID);
        if (!connected)
        {
            bool reconnect = await WrenchManager.Instance.RefreshWrenchStatus(wrench);
            if (!reconnect)
            {
                Warning.Instance.ShowWarning("Wrench reconnect failed, please check the wrench and try again");
                return;
            }
        }
  
        CancellationTokenSource tokenLockCommand = new CancellationTokenSource();
        tokenLockCommand.CancelAfter(3000);
        try
        {
            await BluetoothManager.Instance.LockCommand(wrench.WrenchID, wrench.ConnectID, wrench.ServiceUUID, wrench.CharacteristicUUID, targetTorque, selectedFloat, angle, task.Screws, task.Units, task.LockMode, task.CW, task.NGGO, tokenLockCommand.Token);
            GlobalVar.latestTask = task.Name;
        }
        catch (OperationCanceledException)
        {
            Warning.Instance.ShowWarning("lock command timeout, please check the wrench");
        }
        catch (InvalidDataException ex)
        {
            Warning.Instance.ShowWarning(ex.Message);
        }
        catch (Exception ex)
        {
            Warning.Instance.ShowWarning("Unknown error¡G" + ex.Message);
        }
        finally
        {
            tokenLockCommand.Dispose();
        }
        for (int i = 0; i < task.Screws; i++)
        {
            await GetLockResult(wrench, job.Name, task.Name, false);
            await UniTask.Delay(500, cancellationToken: CancelTokenSource.Token);
        }
    }

    public async UniTask GetLockResult(Wrench wrench, string jobName, string taskName, bool reacquire)
    {
        if (reacquire)
        {
            CancelTokenSource = new CancellationTokenSource();
        }
        byte[] receiveData = new byte[0];
        await BluetoothManager.Instance.SubscribeStream(true, CancelTokenSource.Token, onDataReceived: data =>
        {
            receiveData = data;
        });
        await UniTask.Delay(200);
        BluetoothManager.Instance.ResponseMeasure(wrench.WrenchID, wrench.ConnectID, false, receiveData[4], receiveData[5], receiveData[17], receiveData[18]);
        await DataProcessUpload(wrench, receiveData, jobName, taskName, reacquire);
    }

    public async UniTask DataProcessUpload(Wrench wrench, byte[] data, string jobName, string taskName, bool reacquire)
    {
        //screw lock index
        int screwIndex = data[4];

        //unit & operation mode
        int unitCode = data[6] & 0x0F;
        int modeCode = (data[6] >> 4) & 0x0F;
        string unit_ = unitCode switch
        {
            0 => "N.m",
            1 => "in.lb",
            2 => "ft.lb",
            3 => "kg.cm",
            _ => "Unknown"
        };
        string mode_ = modeCode switch
        {
            0 => "Peak",
            3 => "Angle",
            4 => "ONESTEP",
            5 => "PAL",
            6 => "QC",
            7 => "QCT",
            _ => "Unknown"
        };

        //float point position, CW, result
        int floatPoint = data[7] & 0b00000111;
        bool is_CW = ((data[7] >> 3) & 0b00000001) == 0;
        int result = (data[7] >> 4) & 0b00001111;
        string result_ = result switch
        {
            0 => "Pass-NoLimit",
            1 => "NG-BelowLimit",
            2 => "Pass",
            3 => "NG-ExceedLimit",
            5 => "NG-AngleBelowLimit_PAL",
            _ => "Unknown"
        };

        //torque, target, angle
        byte torqueLowByte = data[8];
        byte torqueHighByte = data[9];
        byte targetLowByte = data[10];
        byte targetHighByte = data[11];
        byte angleLowByte = data[14];
        byte angleHighByte = data[15];
        float torque_ = 0;
        float angle_ = 0;
        float target_ = 0;

        if (mode_ == "Peak" || mode_ == "PAL" || mode_ == "QC" || mode_ == "QCT")
        {
            int torque = (torqueHighByte << 8) | torqueLowByte;
            torque_ = torque / Mathf.Pow(10, floatPoint);
            int target = (targetHighByte << 8) | targetLowByte;
            target_ = target / Mathf.Pow(10, floatPoint);
            int angle = (angleHighByte << 8) | angleLowByte;
            angle_ = angle / Mathf.Pow(10, 1);
        }
        else if (mode_ == "Angle" || mode_ == "ONESTEP")
        {
            int angle = (torqueHighByte << 8) | torqueLowByte;
            angle_ = angle / Mathf.Pow(10, 1);
            int target = (targetHighByte << 8) | targetLowByte;
            target_ = target / Mathf.Pow(10, 1);
        }
        else
        {
            Warning.Instance.ShowWarning("Unknown operation mode, cannot get torque and angle data");
            return;
        }

        //upper lower limit
        int upperLimit = data[12];
        float upperLimit_ = upperLimit / Mathf.Pow(10, 1);
        int lowerLimit = data[13];
        float lowerLimit_ = lowerLimit / Mathf.Pow(10, 1);

        //data wait to upload
        bool dataRemain = (data[16] == 0x01);

        DatabaseManager.Instance.AddData(wrench.Name, torque_, angle_, target_, mode_, unit_,  is_CW, result_, screwIndex, upperLimit_, lowerLimit_, jobName, taskName);
        //Immediately show the latest data on Engineer scene
        /*await UniTask.Delay(100);
        StringBuilder DataString = new StringBuilder();
        Data latestData = DatabaseManager.Instance.FindLatestData();
        DataString.AppendLine(
            $"Time: {latestData.OperationTime:yyyy-MM-dd HH:mm:ss} | " +
            $"Wrench: {latestData.WrenchName} | " +
            $"Torque: {latestData.Torque} {latestData.Unit} | " +
            $"Angle: {latestData.Angle} | " +
            $"Target: {latestData.Target} | " +
            $"Mode: {latestData.Mode} | " +
            $"Result: {latestData.Result} | " +
            $"Screw: {latestData.ScrewIndex} | " +
            $"Job: {latestData.JobName} | " +
            $"Task: {latestData.TaskName} | " +
            $"Operator: {latestData.Operator}"
        );
        GlobalVar.instant_Data = DataString.ToString();*/

        if (dataRemain)
        {
            await GetLockResult(wrench, jobName, taskName, reacquire);
        }
    }
}
