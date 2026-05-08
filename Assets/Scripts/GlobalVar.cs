using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using NUnit.Framework;


public static class GlobalVar
{
    public static string appVersion = "v1.2.0";
    public static string appName = "LIVEs";
    public static string companyName = "Eclatorq Tech.";
    public static List<int> TextureSize { get; set; } = new() { 1920, 848 };
    public static int detectNum = 16;
    private static int historyPageSize = 20;
    public static float scoreThreshold = 0.3f;
    public static bool useUVC = false;
    public static string userName = "Guest";
    public static string connectStatus = "Host Connect: connecting...";
    public static string instantData = "null";
    public static string latestJob = null;
    public static string latestTask = null;
    public static Color operateColor = new Color32(0, 138, 212, 255); // UI can operate - blue color - 008AD4
    public static Color idleColor = new Color32(255, 193, 7, 255); // idle - yellow color - FFC107
    public static Color errorColor = new Color32(244, 67, 54, 255); // error or fail - red color - F44336
    public static Color proccessColor = new Color32(0, 200, 83, 255); // processing - green color - 00C853
    public static Color disableColor = new Color32(189, 189, 189, 255); // disable - gray color - BDBDBD
    //public static int selectedWorkpieceID = -1;

#if UNITY_ANDROID
    private static string hostIp = "192.168.137.1";
    private static int hostPort = 8765;
#elif UNITY_STANDALONE_WIN
    private static string hostIp = "127.0.0.1";
    private static int hostPort = 8765;
#endif

    public static string host_Ip
    {
        get => hostIp;
        set
        {
            if (hostIp != value)
            {
                hostIp = value;
                OnHostIpChanged?.Invoke(hostIp);
            }
        }
    }
    public static event Action<string> OnHostIpChanged;

    public static int host_Port
    {
        get => hostPort;
        set
        {
            if (hostPort != value)
            {
                hostPort = value;
                OnHostPortChanged?.Invoke(hostPort);
            }
        }
    }
    public static event Action<int> OnHostPortChanged;

    public static string user_Name
    {
        get => userName;
        set
        {
            if (userName != value)
            {
                userName = value;
                OnUserNameChanged?.Invoke(userName);
            }
        }
    }
    public static event Action<string> OnUserNameChanged;

    public static string connect_Status
    {
        get => connectStatus;
        set
        {
            if (connectStatus != value)
            {
                connectStatus = value;
                OnConnectStatusChanged?.Invoke(connectStatus);
            }
        }
    }
    public static event Action<string> OnConnectStatusChanged;

    public static string instant_Data
    {
        get => instantData;
        set
        {
            if (instantData != value)
            {
                instantData = value;
                OnInstantDataChanged?.Invoke(instantData);
            }
        }
    }
    public static event Action<string> OnInstantDataChanged;

    public static int history_Page_Size
    {
        get => historyPageSize;
        set
        {
            if (historyPageSize != value)
            {
                historyPageSize = value;
                OnHistoryPageSizeChanged?.Invoke(historyPageSize);
            }
        }
    }
    public static event Action<int> OnHistoryPageSizeChanged;
}

[System.Serializable]
public class TaskIdListWrapper
{
    public List<int> taskList;
}
