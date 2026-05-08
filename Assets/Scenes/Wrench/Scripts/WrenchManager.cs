using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
//using UnityEditor.Hardware;


public class WrenchInfo
{
    public float MinTorque { get; set; }
    public float MaxTorque { get; set; }
    public byte WrenchID { get; set; }
    public List<string> SupportedUnits { get; set; }
}

public class WrenchManager : MonoBehaviour
{
    public static WrenchManager Instance { get; private set; }

    [SerializeField]
    private Transform WrenchesScrollView;

    [SerializeField]
    private GameObject ScanPanel;

    [SerializeField]
    private GameObject SavedDevicePrefab;

    [SerializeField]
    private Image WrenchImage;

    [SerializeField]
    private TextMeshProUGUI WrenchName;

    [SerializeField]
    private TextMeshProUGUI MaxTorque;

    [SerializeField]
    private TextMeshProUGUI MinTorque;

    [SerializeField]
    private Toggle Angle;

    [SerializeField]
    private Toggle QC;

    [SerializeField]
    private Toggle QCt;

    [SerializeField]
    private Toggle PAL;

    [SerializeField]
    private Toggle TorqueCurve;

    [SerializeField]
    private TextMeshProUGUI Unis;

    [SerializeField]
    private Button ReconnectButton;

    [SerializeField]
    private Button GoTightenButton;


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
        GoTightenButton.onClick.AddListener(GoTightenButtonClicked);
        RefreshWrenchContent();
    }

    private void GoTightenButtonClicked()
    {
        SceneManager.LoadScene("Job", LoadSceneMode.Single);
    }

    private async void ReconnectButtonClicked(Wrench wrench)
    {
        GoTightenButton.image.color = GlobalVar.proccessColor;
        bool reconnect = await ReconnectWrench(wrench);
        if (!reconnect)
        {
            GoTightenButton.image.color = GlobalVar.errorColor;
            Warning.Instance.ShowWarning("wrench: " + wrench.Name + " can't be connected!");
        }
        else
        {
            ShowWrenchDetail(wrench.ConnectID);
        }
    }

    private void ShowWrenchDetail(string macAddress)
    {
        Wrench wrench = DatabaseManager.Instance.FindWrench(macAddress);
        WrenchName.text = wrench.Name;
        MaxTorque.text = wrench.MaxTorque.ToString("F2") ?? "N/A";
        MinTorque.text = wrench.MinTorque.ToString("F2") ?? "N/A";
        Angle.isOn = wrench.Angle;
        QC.isOn = wrench.QC;
        QCt.isOn = wrench.QCt;
        PAL.isOn = wrench.PAL;
        TorqueCurve.isOn = wrench.TorqueCurve;
        Unis.text = wrench.SupportedUnits;

#if UNITY_ANDROID
        bool connected = BluetoothManager.Instance.AndroidCheckDeviceConnected(wrench.ConnectID);
#elif UNITY_STANDALONE_WIN
        //bool connected = await RefreshWrenchStatus(wrench);
        bool connected = false;
#elif UNITY_IOS
#else
#endif
        if (connected)
        {
            GoTightenButton.interactable = true;
            GoTightenButton.image.color = GlobalVar.operateColor;
            ReconnectButton.interactable = false;
            ReconnectButton.image.color = GlobalVar.disableColor;
        }
        else
        {
            GoTightenButton.interactable = false;
            GoTightenButton.image.color = GlobalVar.idleColor;
            ReconnectButton.interactable = true;
            ReconnectButton.image.color = GlobalVar.operateColor;
            ReconnectButton.onClick.AddListener(() => ReconnectButtonClicked(wrench));
        }
    }

    public void RefreshWrenchContent()
    {
        List<Wrench> wrenches = DatabaseManager.Instance.GetAllWrenches();
        foreach (Transform child in WrenchesScrollView)
        {
            Destroy(child.gameObject);
        }

        foreach (var wrench in wrenches)
        {
            GameObject item = Instantiate(SavedDevicePrefab, WrenchesScrollView);
            item.GetComponent<SavedDevicePrefabManager>().Initialize(wrench.WrenchID, wrench.ConnectID, wrench.ServiceUUID, wrench.CharacteristicUUID, wrench.Name, wrench.MacAddress);
            item.GetComponent<SavedDevicePrefabManager>().OnClickedCallback = ShowWrenchDetail;
        }
    }

    public void ClearWrenchDetail()
    {
        WrenchName.text = "";
        MaxTorque.text = "";
        MinTorque.text = "";
        Angle.isOn = false;
        QC.isOn = false;
        QCt.isOn = false;
        PAL.isOn = false;
        TorqueCurve.isOn = false;
        Unis.text = "";
    }

    public void ActiveScanPanel()
    {
        ScanPanel.SetActive(true);
        CanvasGroup WrenchCanvasGroup = gameObject.GetComponent<CanvasGroup>();
        WrenchCanvasGroup.interactable = false;
        WrenchCanvasGroup.blocksRaycasts = false;
    }

    public void InActiveScanPanel()
    {
        gameObject.SetActive(false);
        ScanPanel.SetActive(false);
        CanvasGroup WrenchCanvasGroup = gameObject.GetComponent<CanvasGroup>();
        WrenchCanvasGroup.interactable = true;
        WrenchCanvasGroup.blocksRaycasts = true;
        gameObject.SetActive(true);
    }

    public async UniTask<bool> RefreshWrenchStatus(Wrench wrench)
    {
        await BluetoothManager.Instance.QuickScan();
        bool connected = false;
        CancellationTokenSource tokenSourceConnection = new CancellationTokenSource();
        tokenSourceConnection.CancelAfter(1500);
        try
        {
            connected = await BluetoothManager.Instance.CheckDeviceStatus(wrench.WrenchID, wrench.ConnectID, wrench.ServiceUUID, wrench.CharacteristicUUID, tokenSourceConnection.Token);
        }
        catch (OperationCanceledException)
        {
            Warning.Instance.ShowWarning("wrench: " + wrench.Name + " connect check timeout");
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
        }
        return connected;
    }

    public async UniTask<bool> ReconnectWrench(Wrench wrench)
    {
        WrenchInfo wrenchInfo = null;
        CancellationTokenSource tokenSourceConnection = new CancellationTokenSource();
        tokenSourceConnection.CancelAfter(3000);
        try
        {
            var (serviceID, characteristicID) = await BluetoothManager.Instance.SearchUUIDs(wrench.ConnectID);
            wrenchInfo = await BluetoothManager.Instance.StartConnection(wrench.Name, wrench.WrenchID, wrench.ConnectID, wrench.ServiceUUID, wrench.CharacteristicUUID, tokenSourceConnection.Token);
        }
        catch (OperationCanceledException)
        {
            Warning.Instance.ShowWarning("wrench: " + wrench.Name + " connect check timeout");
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
        }
        if (wrenchInfo != null)
        {
            return true;
        }
        else
        {
            //BluetoothManager.Instance.QuitWrench(wrench.ConnectID);
            return false;
        }
    }
}
