using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Mail;
using System.Text.RegularExpressions;
using System.Threading;
using TMPro;
using Unity.VisualScripting;
using Unity.VisualScripting.Antlr3.Runtime;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Windows;


public class ScanedDevicePrefabManager : MonoBehaviour
{
    private string device_address;
    private string device_name;
    private string connect_ID;

    [SerializeField]
    private TextMeshProUGUI DeviceName;

    [SerializeField]
    private Button DBButton;

    public void Initialize(string deviceName, string macAddress, string connectID)
    {
        device_name = deviceName;
        device_address = macAddress;
#if UNITY_ANDROID
        connect_ID = macAddress;
#elif UNITY_STANDALONE_WIN
        connect_ID = connectID;
#elif UNITY_IOS
#else
#endif
        DeviceName.text = deviceName + "-" + macAddress;
        DBButton.onClick.AddListener(DBButtonClicked);
    }

    private void DBButtonClicked()
    {
        AddNewWrench().Forget();
    }

    public async UniTask AddNewWrench()
    {
        Warning.Instance.ActiveUIBlocker("Registering wrench...");

        //transform device name ID number to hex
        Match match = Regex.Match(device_name, @"\d+");
        int IDnumber = int.Parse(match.Value);
        if (IDnumber < 0 || IDnumber > 255)
        {
            throw new ArgumentOutOfRangeException("Wrench ID Number out of byte range (0~255)");
        }
        byte device_ID = (byte)IDnumber;

        CancellationTokenSource tokenSourceConnection = new CancellationTokenSource();
        tokenSourceConnection.CancelAfter(3000);
        try
        {
            var (serviceID, characteristicID) = await BluetoothManager.Instance.SearchUUIDs(connect_ID);
            WrenchInfo wrenchInfo = await BluetoothManager.Instance.StartConnection(device_name, device_ID, connect_ID, serviceID, characteristicID, tokenSourceConnection.Token);
            Debug.Log("Now wrench add by default false on Angle, QC, QCt, PAL, TorqueCurve function");
            bool success = DatabaseManager.Instance.AddWrench(device_address, device_name, connect_ID, serviceID, characteristicID, wrenchInfo.WrenchID, wrenchInfo.MaxTorque, wrenchInfo.MinTorque, false, false, false, false, false, wrenchInfo.SupportedUnits);
            if (success)
            {
                Destroy(gameObject);
            }
        }
        catch (OperationCanceledException)
        {
            Warning.Instance.ShowWarning("start connection timeout, please reboot wrench");
        }
        catch (InvalidDataException ex)
        {
            Warning.Instance.ShowWarning(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            Warning.Instance.ShowWarning(ex.Message);
        }
        catch (Exception ex)
        {
            Warning.Instance.ShowWarning("Unknown error:" + ex.Message);
        }
        finally
        {
            tokenSourceConnection.Dispose();
            Warning.Instance.InActiveUIBlocker();
        }
    }
}