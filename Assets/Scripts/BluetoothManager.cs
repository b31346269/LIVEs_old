using Cysharp.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using NUnit.Framework.Interfaces;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using TMPro;
using Unity.VisualScripting;
using Unity.VisualScripting.Antlr3.Runtime;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.UI;
using static BleApi;
using static Google.Protobuf.Compiler.CodeGeneratorResponse.Types;
using static UnityEngine.UI.Image;


public class BluetoothManager : MonoBehaviour
{
    public static BluetoothManager Instance { get; private set; }

    private string filterText;

    private string Android_serviceID;
    private string Android_characteristicID;
    public Action<byte[]> OnAndroidDataReceivedAction;

    private static readonly HashSet<string> filterServiceUUIDs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "{0000FFF0-0000-1000-8000-00805F9B34FB}",  // TI2541 UART
        "{6E400001-B5A3-F393-E0A9-E50E24DCCA9E}",  // Nordic NUS
        "{0000A002-0000-1000-8000-00805F9B34FB}"   // ESP32 SPP
    };
    private static readonly HashSet<string> filterCharacteristicUUIDs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "{0000FFF5-0000-1000-8000-00805F9B34FB}",  // TI2541 UART
        //"{6E400002-B5A3-F393-E0A9-E50E24DCCA9E}",  // Nordic NUS RX #write
        "{6E400003-B5A3-F393-E0A9-E50E24DCCA9E}",  // Nordic NUS TX #read
        "{0000C304-0000-1000-8000-00805F9B34FB}",  // ESP32 SPP TX
        "{0000C305-0000-1000-8000-00805F9B34FB}"  // ESP32 SPP RX
    };

    private static readonly Dictionary<string, byte> unitToByte = new Dictionary<string, byte>
    {
        { "N.m",  0x00 },
        { "in.lb", 0x01 },
        { "ft.lb", 0x02 },
        { "kg.cm", 0x03 }
    };

    private static AndroidJavaClass unity3dbluetoothplugin;
    private static AndroidJavaObject BluetoothConnector;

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

    // Start is called before the first frame update
    void Start()
    {
        ReadLog("RuntimePlatform is : " + UnityEngine.Application.platform);
#if UNITY_ANDROID
        InitBluetooth();
        ReadLog("Android BT init fin");
#elif UNITY_STANDALONE_WIN
#elif UNITY_IOS
#else
#endif
    }

    // Creating an instance of the bluetooth class from the plugin 
    public void InitBluetooth()
    {
        // Check BT and location permissions
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.CoarseLocation)
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.FineLocation)
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission("android.permission.BLUETOOTH_ADMIN")
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission("android.permission.BLUETOOTH")
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission("android.permission.BLUETOOTH_SCAN")
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission("android.permission.BLUETOOTH_ADVERTISE")
            || !UnityEngine.Android.Permission.HasUserAuthorizedPermission("android.permission.BLUETOOTH_CONNECT"))
        {
            UnityEngine.Android.Permission.RequestUserPermissions(new string[] {
                        UnityEngine.Android.Permission.CoarseLocation,
                            UnityEngine.Android.Permission.FineLocation,
                            "android.permission.BLUETOOTH_ADMIN",
                            "android.permission.BLUETOOTH",
                            "android.permission.BLUETOOTH_SCAN",
                            "android.permission.BLUETOOTH_ADVERTISE",
                             "android.permission.BLUETOOTH_CONNECT"
                    });
        }
        unity3dbluetoothplugin = new AndroidJavaClass("com.example.unity3dbluetoothplugin.BluetoothConnector");
        BluetoothConnector = unity3dbluetoothplugin.CallStatic<AndroidJavaObject>("getInstance");
    }

    // Start device scan
    public void StartScanDevices()
    {
        StartScanTask(3f).Forget();
#if UNITY_ANDROID
        //string[] pairedDevices = BluetoothConnector.CallStatic<string[]>("GetPairedDevices");
#elif UNITY_STANDALONE_WIN
#elif UNITY_IOS
#else
#endif
    }

    // Async scan task
    private async UniTask StartScanTask(float duration)
    {
        List<Wrench> wrenches = DatabaseManager.Instance.GetAllWrenches(); //get all saved wrenches
#if UNITY_ANDROID
        BluetoothConnector.CallStatic("StartScanDevices", filterText);
        await UniTask.Delay(TimeSpan.FromSeconds(duration));
        BluetoothConnector.CallStatic("StopScanDevices");
#elif UNITY_STANDALONE_WIN
        ReadLog("BT start scan...");
        BleApi.StartDeviceScan();
        var scanStartTime = Time.time;
        while (Time.time - scanStartTime < duration)
        {
            BleApi.DeviceUpdate res = new BleApi.DeviceUpdate();
            BleApi.ScanStatus status = BleApi.PollDevice(ref res, false);
            if (status == BleApi.ScanStatus.AVAILABLE)
            {
                string macAddress = res.id.Split('-')[1].ToUpper();
                if (wrenches.Any(w => w.MacAddress == macAddress))
                {
                    /*ReadLog($"Bluetooth device {macAddress} already existed in database");*/
                }
                else
                {
                    string deviceName = "";
                    if (!string.IsNullOrEmpty(res.name) && !ContainsInvalidChars(res.name))
                    {
                        deviceName = res.name;
                    }
                    ScanManager.Instance.NewDeviceFound(res.id + "+" + deviceName);
                }
            }
            else if (status == BleApi.ScanStatus.FINISHED)
            {
                break;
            }
            await UniTask.Yield();
        }
        BleApi.StopDeviceScan();
        ReadLog("BT stop scan...");
#elif UNITY_IOS
#else 
#endif   
    }

    // Start BT connect using device MAC address "deviceAdd"
    public async UniTask<(string serviceUUID, string characteristicUUID)> SearchUUIDs(string deviceID)
    {
        /*ReadLog("searching UUIDs in " + deviceID);*/
        string serviceID = null;
        string characteristicID = null;
        Android_serviceID = null;
        Android_characteristicID = null;
#if UNITY_ANDROID
        BluetoothConnector.CallStatic("StartConnection", deviceID);
        while (Android_serviceID == null || Android_characteristicID == null)
        {
            await UniTask.Delay(10);
        }
        serviceID = Android_serviceID;
        characteristicID = Android_characteristicID;
#elif UNITY_STANDALONE_WIN
        await UniTask.Delay(20);
        BleApi.StartDeviceScan();
        await UniTask.Delay(20);
        BleApi.StopDeviceScan();
        await UniTask.Delay(20);

        try
        {
            List<BleApi.Service> services = new();
            List<BleApi.Characteristic> characteristics = new();
            BleApi.ScanStatus status;

            //Scan Services
            BleApi.ScanServices(deviceID);
                
            do
            {
                status = BleApi.PollService(out BleApi.Service res, false);
                if (status == BleApi.ScanStatus.AVAILABLE)
                {
                    /*ReadLog($"{res.uuid}"); */
                    services.Add(res);
                }
                else if (status == BleApi.ScanStatus.FINISHED)
                {
                    break;
                }
                await UniTask.Yield();
            } while (true);

            if (services.Count == 0)
            {
                throw new InvalidOperationException($"No services found on {deviceID}");
            }

            /*ReadLog($"scan device {macAddress} found {services.Count} services:");*/
            foreach (var service in services)
            {
                /*ReadLog($" - Service UUID: {service.uuid}");*/
                if (filterServiceUUIDs.Contains(service.uuid.ToUpper()))
                {
                    /*ReadLog($"find service : {service.uuid}");*/
                    serviceID = service.uuid;
                    break;
                }
            }

            if (serviceID == null)
            {
                throw new InvalidOperationException($"No services found by filterServiceUUIDs");
            }
            await UniTask.Delay(50);

            //Scan Characteristics
            BleApi.ScanCharacteristics(deviceID, serviceID);

            do
            {
                status = BleApi.PollCharacteristic(out BleApi.Characteristic res, false);
                if (status == BleApi.ScanStatus.AVAILABLE)
                {
                    /*ReadLog($"{res.uuid}");*/
                    characteristics.Add(res);
                }
                else if (status == BleApi.ScanStatus.FINISHED)
                {
                    break;
                }
                await UniTask.Yield();
            } while (true);

            if (characteristics.Count == 0)
            {
                throw new InvalidOperationException($"No characteristics found on {deviceID}");
            }

            /*ReadLog($"scan device {macAddress} found {characteristics.Count} characteristics:");*/
            foreach (var characteristic in characteristics)
            {
                /*ReadLog($" - Characteristic UUID: {characteristic.uuid}");*/
                if (filterCharacteristicUUIDs.Contains(characteristic.uuid.ToUpper()))
                {
                    /*ReadLog($"find characteristic : {characteristic.uuid}");*/
                    characteristicID = characteristic.uuid;
                    break;
                }
            }

            if (characteristicID == null)
            {
                throw new InvalidOperationException($"No services found by filterCharacteristicUUIDs");
            }
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            BleApiErrorMessageShow();
            throw;
        }
#elif UNITY_IOS
#else
#endif
        return (serviceID, characteristicID);
    }

    // Use wrenchID, deviceID, serviceID, characteristicID to connect wrench and get wrench info
    public async UniTask<WrenchInfo> StartConnection(string deviceName, byte wrenchID, string deviceID, string serviceID, string characteristicID, CancellationToken token)
    {
        byte[] PrePacket = new byte[]
        {
        0xA7, 0x0C, 0x02, 0x00, wrenchID,
        0x03, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00
        };
        byte[] Packet = CalculateCRC(PrePacket, 0, PrePacket.Length - 2, true);
        byte[] receiveData = new byte[0];
#if UNITY_ANDROID
        sbyte[] signedPacket = Packet.Select(b => (sbyte)b).ToArray();
        BluetoothConnector.CallStatic("SendCommand", deviceID, signedPacket);
        await SubscribeStream(true, token, onDataReceived: data =>
        {
            receiveData = data;
        });
#elif UNITY_STANDALONE_WIN
        BleApi.SubscribeCharacteristic(deviceID, serviceID, characteristicID, false);

        if (characteristicID != "{6E400003-B5A3-F393-E0A9-E50E24DCCA9E}")
        {
            await WriteToDevice(deviceID, serviceID, characteristicID, Packet);
        }
        else
        {
            await WriteToDevice(deviceID, serviceID, "{6E400002-B5A3-F393-E0A9-E50E24DCCA9E}", Packet);
        }

        await SubscribeStream(true, token, onDataReceived: data =>
        {
            receiveData = data;
        });
        if (receiveData[0] == 0xA7 && receiveData[2] == 0x01)
        {
            await SubscribeStream(true, token, onDataReceived: data =>
            {
                receiveData = data;
            });
        }
        else if (receiveData[0] != 0xA8 || receiveData[2] != 0x02)
        {
            ShowByteData(receiveData);
            throw new InvalidDataException("wrench online error");
        }
        else
        {
            ReadLog("Wrench Online Packet send success");
        }
#elif UNITY_IOS
#else
#endif
        int location_shift = 0;
        if (receiveData[0] == 0xA7 && receiveData[2] == 0x01)
        {
            location_shift = 0;
        }
        else if (receiveData[0] == 0xA8 && receiveData[2] == 0x02)
        {
            location_shift = 1;
        }
        else
        {
            Warning.Instance.ShowWarning("Wrench online packet error!");
        }
        float divisor = Mathf.Pow(10, receiveData[13 + location_shift]);
        float minTorque = ((receiveData[10 + location_shift] << 8) | receiveData[9 + location_shift]) / divisor;
        float maxTorque = ((receiveData[12 + location_shift] << 8) | receiveData[11 + location_shift]) / divisor;

        List<string> units = new List<string> { "N.m", "in.lb", "ft.lb", "kg.cm" };
        List<string> supportedUnits = new List<string>();

        for (int i = 0; i < units.Count; i++)
        {
            if ((receiveData[7 + location_shift] & (1 << i)) != 0)
            {
                supportedUnits.Add(units[i]);
            }
        }

        WrenchInfo wrenchInfo = new WrenchInfo
        {
            MinTorque = minTorque,
            MaxTorque = maxTorque,
            WrenchID = receiveData[3],
            SupportedUnits = supportedUnits
        };

        if (receiveData[14 + location_shift] == 0x01)
        {
            Wrench wrench = new Wrench
            {
                Name = deviceName,
                WrenchID = wrenchID,
                ConnectID = deviceID
            };
            await LockTaskScheduler.Instance.GetLockResult(wrench, GlobalVar.latestJob, GlobalVar.latestTask, true);
        }
        return wrenchInfo;
    }

    // Stop BT connetion
    public async UniTask StopConnection(byte wrenchID, string deviceID, string serviceID, string characteristicID, CancellationToken token)
    {
        byte[] PrePacket = new byte[]
        {
            0xA7, 0x08, 0x80, 0x00, wrenchID,
            0xFF, 0x00, 0x00
        };
        byte[] Packet = CalculateCRC(PrePacket, 0, PrePacket.Length - 2, true);
        byte[] receiveData = new byte[0];
#if UNITY_ANDROID
        sbyte[] signedPacket = Packet.Select(b => (sbyte)b).ToArray();
        BluetoothConnector.CallStatic("StopConnection", deviceID, signedPacket);
        await SubscribeStream(true, token, onDataReceived: data =>
        {
            //ShowByteData(data);
            receiveData = data;
        });
#elif UNITY_STANDALONE_WIN
        BleApi.SubscribeCharacteristic(deviceID, serviceID, characteristicID, false);

        if (characteristicID != "{6E400003-B5A3-F393-E0A9-E50E24DCCA9E}")
        {
            await WriteToDevice(deviceID, serviceID, characteristicID, Packet);
        }
        else
        {
            await WriteToDevice(deviceID, serviceID, "{6E400002-B5A3-F393-E0A9-E50E24DCCA9E}", Packet);
        }

        await SubscribeStream(true, token, onDataReceived: data =>
        {
            receiveData = data;
        });
#elif UNITY_IOS
#else
#endif
        if (receiveData[5] != 0xFF || receiveData[6] != 0x40)
        {
            //ShowByteData(receiveData);
            throw new InvalidDataException("wrench offline error");
        }
        else
        {
            ReadLog("Wrench Offline Packet send success");    
        }
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
        BleApi.Quit(deviceID);
#elif UNITY_IOS
#else
#endif
    }

    // Send lock command to wrench, need wrenchID, deviceID, serviceID, characteristicID, [operation mode], [Unit], [Flag], [Torque], [Angle], [float point], [upper], [downer], [screw num], [screw index], [LED], [Option@1]
    public async UniTask LockCommand(byte wrenchID, string deviceID, string serviceID, string characteristicID, int torque, int floatPoint, int angle, int screws, string unit, string mode, bool cw, bool nggo, CancellationToken token)
    {
        byte screwsByte = (byte)screws;
        byte floatByte = (byte)floatPoint;
        byte torqueHighByte = (byte)((torque >> 8) & 0xFF);
        byte torqueLowByte = (byte)(torque & 0xFF);
        byte OperationUnitByte = EncodeUnitMode(unit, mode);
        byte flag = 0x00;
        if (!cw)
        {
            flag |= (1 << 6);
        }
        if (nggo)
        {
            flag |= (1 << 2);
            flag |= (1 << 3);
            flag |= (1 << 5);
        }
        flag = 0x0D;
        byte[] PrePacket = new byte[]
        {
        0xA7, 0x14, 0x03, 0x00, wrenchID,
        OperationUnitByte, flag, torqueLowByte, torqueHighByte, 0x00, //[operation mode, Unit], [Flag], [Torque], [Torque], [Angle]
        0x00, floatByte, 0x64, 0x64, screwsByte, //[Angle], [float point], [upper], [downer], [screw num]
        0x00, 0x07, 0x00, 0x00, 0x00 //[screw index], [LED], #[Option@1]#, [CRC16], [CRC16]
        };
        byte[] Packet = CalculateCRC(PrePacket, 0, PrePacket.Length - 2, true);
        byte[] receiveData = new byte[0];
#if UNITY_ANDROID
        sbyte[] signedPacket = Packet.Select(b => (sbyte)b).ToArray();
        BluetoothConnector.CallStatic("SendCommand", deviceID, signedPacket);
        await SubscribeStream(true, token, onDataReceived: data =>
        {
            //ShowByteData(data);
            receiveData = data;
        });
#elif UNITY_STANDALONE_WIN
        BleApi.SubscribeCharacteristic(deviceID, serviceID, characteristicID, false);

        if (characteristicID != "{6E400003-B5A3-F393-E0A9-E50E24DCCA9E}")
        {
            await WriteToDevice(deviceID, serviceID, characteristicID, Packet);
        }
        else
        {
            await WriteToDevice(deviceID, serviceID, "{6E400002-B5A3-F393-E0A9-E50E24DCCA9E}", Packet);
        }

        await SubscribeStream(true, token, onDataReceived: data =>
        {
            ShowByteData(data);
            receiveData = data;
        });
#elif UNITY_IOS
#else
#endif
        if (receiveData[5] != 0x00)
        {
            //ShowByteData(receiveData);
            throw new InvalidDataException("wrench Lock Command error");
        }
        else
        {
            ReadLog("Lock Command Packet send success");
        }
    }

    // Async subscribe stream
    public async UniTask SubscribeStream(bool OnceSubscribe, CancellationToken token, Action<byte[]> onDataReceived)
    {
#if UNITY_ANDROID
        this.OnAndroidDataReceivedAction = (receivedBytes) => {
            onDataReceived?.Invoke(receivedBytes);
            if (OnceSubscribe)
            {
                this.OnAndroidDataReceivedAction = null;
            }
        };
        await UniTask.WaitUntil(() => token.IsCancellationRequested || (OnceSubscribe && OnAndroidDataReceivedAction == null), cancellationToken: token);
#elif UNITY_STANDALONE_WIN
        BleApi.BLEData res = new BleApi.BLEData();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            await UniTask.Delay(10, cancellationToken: token);
            if (BleApi.PollData(out res, false))
            {
                byte[] tempByte = new byte[res.size];
                Array.Copy(res.buf, tempByte, res.size);
                while (BleApi.PollData(out res, false)) { }
                if (OnceSubscribe)
                {
                    //ShowByteData(tempByte);
                    onDataReceived?.Invoke(tempByte);
                    break;
                }
            }
        }
#endif
    }

    // Async write byte to device
    public async UniTask WriteToDevice(string deviceID, string serviceID, string characteristicID, byte[] Packet)
    {
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
        await UniTask.Delay(10);
        await UniTask.RunOnThreadPool(() =>
        {
            BleApi.BLEData data = new BleApi.BLEData();
            data.buf = new byte[512];
            data.size = (short)Packet.Length;
            data.deviceId = deviceID;
            data.serviceUuid = serviceID;
            data.characteristicUuid = characteristicID;

            for (int i = 0; i < Packet.Length; i++)
                data.buf[i] = Packet[i];

            BleApi.SendData(in data, false);
            /*ReadLog($"{BitConverter.ToString(Packet)}");*/
        });
        while (BleApi.PollData(out _, false)) { }
#elif UNITY_IOS
#else
#endif
    }

    // Response wrench lock packet
    public void ResponseMeasure(byte wrenchID, string deviceID, bool reset, byte measure13, byte measure14, byte measureCRC1, byte measureCRC2)
    {
        byte resetByte = 0x00;
        if (reset)
        {
            resetByte = 0x80;
        }
        byte[] PrePacket = new byte[]
        {
            0xA8, 0x0C, 0x04, 0x00, wrenchID,
            resetByte, measure13, measure14, measureCRC1, measureCRC2, //[status], [measure packet-13], [measure packet-14], [measure packet-CRC16-1], [measure packet-CRC16-2]
            0x00, 0x00 //two CRC-16 packet
        };
        byte[] Packet = CalculateCRC(PrePacket, 0, PrePacket.Length - 2, true);
#if UNITY_ANDROID
        sbyte[] signedPacket = Packet.Select(b => (sbyte)b).ToArray();
        BluetoothConnector.CallStatic("SendCommand", deviceID, signedPacket);
#elif UNITY_STANDALONE_WIN
#elif UNITY_IOS
#else
#endif
    }

    // Check device connect status
    public async UniTask<bool> CheckDeviceStatus(byte wrenchID, string deviceID, string serviceID, string characteristicID, CancellationToken token)
    {
        byte[] PrePacket = new byte[]
        {
            0xA7, 0x08, 0x80, 0x00, wrenchID,
            0x00, 0x00, 0x00
        };
        byte[] Packet = CalculateCRC(PrePacket, 0, PrePacket.Length - 2, true);
        byte[] receiveData = new byte[0];
#if UNITY_ANDROID
        sbyte[] signedPacket = Packet.Select(b => (sbyte)b).ToArray();
        BluetoothConnector.CallStatic("SendCommand", deviceID, signedPacket);
        await SubscribeStream(true, token, onDataReceived: data =>
        {
            //ShowByteData(data);
            receiveData = data;
        });
#elif UNITY_STANDALONE_WIN
        BleApi.SubscribeCharacteristic(deviceID, serviceID, characteristicID, false);

        if (characteristicID != "{6E400003-B5A3-F393-E0A9-E50E24DCCA9E}")
        {
            await WriteToDevice(deviceID, serviceID, characteristicID, Packet);
        }
        else
        {
            await WriteToDevice(deviceID, serviceID, "{6E400002-B5A3-F393-E0A9-E50E24DCCA9E}", Packet);
        }
        await SubscribeStream(true, token, onDataReceived: data =>
        {
            receiveData = data;
        });
#elif UNITY_IOS
#else
#endif
        if (receiveData[5] != 0x40 || receiveData[6] != 0xF2)
        {
            return false;
        }
        else
        {
            return true;
        }
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
#elif UNITY_IOS
#else
#endif
    }

    public async UniTask QuickScan()
    {
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
        BleApi.StartDeviceScan();
        await UniTask.Delay(20);
        BleApi.StopDeviceScan();
        await UniTask.Delay(20);
#elif UNITY_IOS
#else
#endif
    }

    public void QuitWrench(string deviceID)
    {
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
        BleApi.Quit(deviceID);
#elif UNITY_IOS
#else
#endif
    }

    // Android check device connected
    public bool AndroidCheckDeviceConnected(string deviceID)
    {
#if UNITY_ANDROID
        bool connected = BluetoothConnector.CallStatic<bool>("IsDeviceConnected", deviceID);
        return connected;
#elif UNITY_STANDALONE_WIN
        return false;
#endif
    }

    public void AndroidReturnUUIDs(string uuids)
    {
        Android_serviceID = uuids.Split("+")[0];
        Android_characteristicID = uuids.Split("+")[1];
    }

    // Android receive BLE data callback
    public void AndroidReceivedBleData(string dataString)
    {
        try
        {
            byte[] receivedBytes = Convert.FromBase64String(dataString);
            OnAndroidDataReceivedAction?.Invoke(receivedBytes);
        }
        catch (FormatException e)
        {
            Debug.LogError("Base64 decoding failed: " + e.Message);
        }
    }

    // Show any byte data
    public void ShowByteData(byte[] ShowByte)
    {
        string hexData = BitConverter.ToString(ShowByte);
        ReadLog($"byte data : {hexData}");
    }

    // Encode unit and mode to byte
    private byte EncodeUnitMode(string unit, string mode)
    {
        int unitCode = unit switch
        {
            "N.m" => 0,
            "in.lb" => 1,
            "ft.lb" => 2,
            "kg.cm" => 3,
            _ => 0 // preset
        };

        int modeCode = mode switch
        {
            "Peak" => 0,
            "Angle" => 3,
            "ONESTEP" => 4,
            "PAL" => 5,
            "QC" => 6,
            "QCT" => 7,
            _ => 0 // preset
        };

        // low bits is unit, high bits is mode
        return (byte)((modeCode << 4) | (unitCode & 0x0F));
    }

    // Calculate CRC code
    private static byte[] CalculateCRC(byte[] pkt, int offset, int dLen, bool set)
    {
        if (dLen + offset > pkt.Length || dLen <= 0)
            return Array.Empty<byte>();

        int crc = 0x8821;

        for (int i = 0; i < dLen; i++)
        {
            int tmp = pkt[i + offset] ^ crc;
            tmp = (tmp ^ (tmp << 4)) & 0xFF;
            crc = (((tmp << 8) | (crc >> 8)) ^ (tmp >> 4) ^ (tmp << 3)) & 0xFFFF;
        }

        int writeIndex = dLen + offset;
        if (set)
        {
            pkt[writeIndex] = (byte)(crc & 0xFF);
            pkt[writeIndex + 1] = (byte)((crc >> 8) & 0xFF);
            return pkt;
        }
        else
        {
            int crc0 = crc & 0xFF;
            int crc1 = (crc >> 8) & 0xFF;
            if (pkt[writeIndex] == crc0 && pkt[writeIndex + 1] == crc1)
                return new byte[1]; // valid
            else
                return Array.Empty<byte>(); // invalid
        }
    }

    // This function will be called by Java class to send Log messages,
    // DO NOT CHANGE ITS NAME OR IT WILL NOT BE FOUND BY THE JAVA CLASS
    public void ReadLog(string data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            char c = data[i];
            if (c < 32 || c > 126)
            {
                Debug.LogWarning($"Detected a non-ASCII character: '{c}' (Unicode: \\u{((int)c):X4}) at position {i}. This may cause a font rendering issue.");
            }
        }
        Debug.Log(data);
    }

    private bool ContainsInvalidChars(string s)
    {
        foreach (char c in s)
        {
            // 如果遇到無法顯示的字元、問號、或超出正常範圍
            if (c == '�' || c == '?' || c < 32 || c > 126)
            {
                return true;
            }
        }
        return false;
    }

    private void BleApiErrorMessageShow()
    {
#if UNITY_STANDALONE_WIN
        BleApi.ErrorMessage res = new BleApi.ErrorMessage();
        BleApi.GetError(out res);
        ReadLog($"{res.msg}");
#endif
    }

    private void OnApplicationQuit()
    {
        ReadLog("exit program release BLE resource");
#if UNITY_ANDROID
#elif UNITY_STANDALONE_WIN
        BleApi.Quit();
#elif UNITY_IOS
#else
#endif
    }
}
