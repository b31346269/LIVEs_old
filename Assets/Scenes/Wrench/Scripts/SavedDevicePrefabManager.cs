using Cysharp.Threading.Tasks;
using System;
using System.IO;
using System.Linq.Expressions;
using System.Net.Mail;
using System.Text.RegularExpressions;
using System.Threading;
using TMPro;
//using Unity.Android.Gradle.Manifest;
using Unity.VisualScripting.Antlr3.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BleApi;


public class SavedDevicePrefabManager : MonoBehaviour, IPointerClickHandler
{
    private byte wrench_ID;
    private string connect_ID;
    private string service_ID;
    private string characteristic_ID;
    private string wrench_name;
    private string wrench_address;
    
    public Action<string> OnClickedCallback;

    [SerializeField]
    private TextMeshProUGUI DeviceName;

    [SerializeField]
    private Button DBButton;

    public void Initialize(byte wrenchID, string connectID, string serviceID, string characteristicID, string wrenchName, string macAddress)
    {
        wrench_ID = wrenchID;
        connect_ID = connectID;
        service_ID = serviceID;
        characteristic_ID = characteristicID;
        wrench_name = wrenchName;
        wrench_address = macAddress;
        DBButton.onClick.AddListener(DBButtonClicked);
        DeviceName.text = wrench_name + "-" + wrench_address;
    }

    private void DBButtonClicked()
    {
        RemoveWrench().Forget();
    }

    public async UniTask RemoveWrench()
    {
        Warning.Instance.ActiveUIBlocker("Removing wrench...");
        CancellationTokenSource tokenSourceDisconnection = new CancellationTokenSource();
        tokenSourceDisconnection.CancelAfter(3000);
        try
        {
            await BluetoothManager.Instance.StopConnection(wrench_ID, connect_ID, service_ID, characteristic_ID, tokenSourceDisconnection.Token);
        }
        catch (OperationCanceledException)
        {
            Warning.Instance.ShowWarning("stop connection timeout, please reboot wrench");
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
            tokenSourceDisconnection.Dispose();
            Warning.Instance.InActiveUIBlocker();
        }

        bool success = DatabaseManager.Instance.RemoveWrench(wrench_address);
        if (success)
        {
            Destroy(gameObject);
        }
        WrenchManager.Instance.ClearWrenchDetail();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        OnClickedCallback?.Invoke(wrench_address);
    }
}