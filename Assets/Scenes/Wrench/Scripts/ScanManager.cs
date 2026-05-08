using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;


public class ScanManager : MonoBehaviour
{
    public static ScanManager Instance { get; private set; }

    [SerializeField]
    private Transform scanDevicesContentParent;

    [SerializeField]
    private GameObject scanedDevicePrefab;

    [SerializeField]
    private TMP_InputField deviceFilterInputField;

    private string filterText = "";
    private HashSet<string> scannedDevices = new HashSet<string>();

    private void Awake()
    {
        
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            //Destroy(gameObject);
        }
    }

    // Destroy scanDevicesContentParent child objects and refresh the list
    public void RefreshScanContent()
    {
        foreach (Transform child in scanDevicesContentParent)
        {
            Destroy(child.gameObject);
        }
        
        //get filter text
        filterText = deviceFilterInputField.text.Trim();
        scannedDevices.Clear();
        BluetoothManager.Instance.StartScanDevices();
    }

    // This function will be called by Java class whenever a new device is found,
    // and delivers the new devices as a string data="MAC+NAME"
    // DO NOT CHANGE ITS NAME OR IT WILL NOT BE FOUND BY THE JAVA CLASS
    public void NewDeviceFound(string AddressName)
    {
        string macID = AddressName.Split("+")[0];
        string macAddress = macID.Split('-')[1].ToUpper();
        string deviceName = AddressName.Split("+")[1];

        if (scannedDevices.Contains(macAddress))
        {
            return;
        }
        else if (!deviceName.StartsWith(filterText, StringComparison.OrdinalIgnoreCase) && filterText != "")
        {
            return;
        }
        else
        {
            ;
        }
        Debug.Log("New BT device " + deviceName + " address is : " + macAddress);
        GameObject newDevice = Instantiate(scanedDevicePrefab, scanDevicesContentParent);
        newDevice.GetComponent<ScanedDevicePrefabManager>().Initialize(deviceName, macAddress, macID);
        scannedDevices.Add(macAddress);
    }
}
