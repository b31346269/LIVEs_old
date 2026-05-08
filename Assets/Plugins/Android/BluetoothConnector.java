package com.example.unity3dbluetoothplugin;


import android.Manifest;
import android.annotation.SuppressLint;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothSocket;
import android.bluetooth.BluetoothGatt;
import android.bluetooth.BluetoothGattCallback;
import android.bluetooth.BluetoothGattCharacteristic;
import android.bluetooth.BluetoothGattService;
import android.bluetooth.BluetoothProfile;
import android.bluetooth.le.BluetoothLeScanner;
import android.bluetooth.le.ScanCallback;
import android.bluetooth.le.ScanFilter;
import android.bluetooth.le.ScanResult;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.os.Handler;
import android.os.Looper;
import android.widget.Toast;
import android.util.Log;

import com.unity3d.player.UnityPlayer;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.HashSet;

public class BluetoothConnector {

    private static BluetoothAdapter BleAdapter = null;
    private static BluetoothConnector BleConnector = null;
    private static BluetoothLeScanner BleScanner = null;
    private static BluetoothManager BleManager = null;

    private static DeviceListAdapter BleDeviceListAdapter;
    private static Handler handler;
    private static Handler DelayHandler = new Handler(Looper.getMainLooper());
    private static ScanCallback BleScanCallback;
    private static Set<String> discoveredDevices = new HashSet<>();

    public static final Map<String, BluetoothConnectionManager> connectedDevicesMap = new HashMap<>();

    private static final Set<String> ServiceUUIDsFilter = new HashSet<String>() {{
        add("0000FFF0-0000-1000-8000-00805F9B34FB");  // TI2541 UART
        add("6E400001-B5A3-F393-E0A9-E50E24DCCA9E");  // Nordic NUS
        add("0000A002-0000-1000-8000-00805F9B34FB");  // ESP32 SPP
    }};

    private static final Set<String> CharacteristicUUIDsfilter = new HashSet<String>() {{
        add("0000FFF5-0000-1000-8000-00805F9B34FB");  // TI2541 UART
        // add("6E400002-B5A3-F393-E0A9-E50E24DCCA9E");  // Nordic NUS RX #write
        add("6E400003-B5A3-F393-E0A9-E50E24DCCA9E");  // Nordic NUS TX #read
        add("0000C304-0000-1000-8000-00805F9B34FB");  // ESP32 SPP TX
        add("0000C305-0000-1000-8000-00805F9B34FB");  // ESP32 SPP RX
    }};

    static {
        if (Looper.myLooper() == null) {
            Looper.prepare();
        }
        handler = new Handler();
    }

    @SuppressLint("MissingPermission")
    public static BluetoothConnector getInstance() {
        if (BleConnector == null)
            BleConnector = new BluetoothConnector();
        return BleConnector;
    };

    @SuppressLint("MissingPermission")
    public BluetoothConnector() {
        //checkPermissions(UnityPlayer.currentActivity.getApplicationContext(), UnityPlayer.currentActivity);
        BleManager = UnityPlayer.currentActivity.getApplication().getApplicationContext().getSystemService(BluetoothManager.class);
        BleAdapter = BleManager.getAdapter();

        if(!BleAdapter.isEnabled())
        {
            Intent enableBtIntent = new Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE);
            UnityPlayer.currentActivity.startActivityForResult(enableBtIntent, 1);
        }

        if (!BleAdapter.isEnabled())
            BleAdapter.enable();

        BleScanner = BleAdapter.getBluetoothLeScanner();

        BleDeviceListAdapter = new DeviceListAdapter();

        IntentFilter filter = new IntentFilter();
        filter.addAction(BluetoothDevice.ACTION_FOUND);
        filter.addAction(BluetoothAdapter.ACTION_DISCOVERY_STARTED);
        filter.addAction(BluetoothAdapter.ACTION_DISCOVERY_FINISHED);

        BroadcastReceiver receiver = new BroadcastReceiver() {
            @Override
            public void onReceive(Context context, Intent intent) {
                String action = intent.getAction();
                if (BluetoothDevice.ACTION_FOUND.equals(action)) {
                    BluetoothDevice device = intent.getParcelableExtra(BluetoothDevice.EXTRA_DEVICE);
                    if (BleDeviceListAdapter.AddDevice(device)){
                        String deviceName = device.getName()==null? "null": device.getName();
                        String macAddress = device.getAddress();
                        //UnityPlayer.UnitySendMessage("BluetoothManager", "NewDeviceFound", macAddress + "+" + deviceName);
                    }
                } else if (BluetoothAdapter.ACTION_DISCOVERY_STARTED.equals(action)) {
                    //UnityPlayer.UnitySendMessage("BluetoothManager", "ScanStatus", "started");
                } else if (BluetoothAdapter.ACTION_DISCOVERY_FINISHED.equals(action)) {
                    //UnityPlayer.UnitySendMessage("BluetoothManager", "ScanStatus", "stopped");
                }
            }
        };
        UnityPlayer.currentActivity.getApplication().getApplicationContext().registerReceiver(receiver, filter);
    };

    @SuppressLint("MissingPermission")
    private static void StartScanDevices(String filterName) {
        UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "BT start scan...");
        if (BleScanner == null) {
            BleScanner = BleAdapter.getBluetoothLeScanner();
        }
        discoveredDevices.clear();
        
        //Start Scan, ScanFilter and ScanSettings are options in ScanCallback()
        BleScanCallback = new ScanCallback() {
            @Override
            public void onScanResult(int callbackType, ScanResult result) {
                BluetoothDevice device = result.getDevice();
                
                //Filter by Device Name
                String name = null;
                if (result.getScanRecord() != null && result.getScanRecord().getDeviceName() != null) {
                    name = result.getScanRecord().getDeviceName();
                } else if (device.getName() != null) {
                    name = device.getName();
                }
                if (filterName != null && !filterName.isEmpty()) {
                    if (name == null || !name.toLowerCase().startsWith(filterName.toLowerCase())) {
                        return;
                    }
                }

                //Filter by Device Type "LE"
                String deviceType = "Unknown";
                if (device.getType() == 1) {
                    deviceType = "Classic";
                } else if (device.getType() == 2) {
                    deviceType = "LE";
                } else if (device.getType() == 3) {
                    deviceType = "DUAL";
                }
                if (!deviceType.equals("LE")) {
                    Log.w("StartConnection", "Only LE devices are supported. This " + name + " is a " + deviceType + " device.");
                }

                String macAddress = device.getAddress();
                if (discoveredDevices.contains(macAddress)) return;
                discoveredDevices.add(macAddress);
                UnityPlayer.UnitySendMessage("Scan", "NewDeviceFound", "AndroidDevice-" + macAddress + "+" + name);
            }

            @Override
            public void onScanFailed(int errorCode) {
                Log.e("StartScanDevices", "Scan Failed");
            }
        };
        BleScanner.startScan(BleScanCallback);
    };

    @SuppressLint("MissingPermission")
    private static void StopScanDevices() {
        UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "BT stop scan...");
        if (BleScanner != null && BleScanCallback != null) {
            BleScanner.stopScan(BleScanCallback);
        }
    };

    @SuppressLint("MissingPermission")
    private static boolean IsDeviceConnected(String macAddress) {
        //UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "checking device is connected");
        if (connectedDevicesMap.containsKey(macAddress)) {
            return true;
        } else {
            return false;
        }
    };

    @SuppressLint("MissingPermission")
    private static void StartConnection(String macAddress){
        UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "connecting to " + macAddress);
        try{
            if(!BluetoothAdapter.checkBluetoothAddress(macAddress)) {
                throw new IllegalArgumentException("Connecting to a invalid bluetooth address : " + macAddress);
            }
            BluetoothDevice device = BleAdapter.getRemoteDevice(macAddress);

            if (connectedDevicesMap.containsKey(macAddress)) {
                Log.d("StartConnection", "Device " + macAddress + " is already being connected.");
                BluetoothConnectionManager deviceManager = connectedDevicesMap.get(macAddress);
                deviceManager.connect();
                return; // Don't reconnect the connected device
            }
            BluetoothConnectionManager deviceManager = new BluetoothConnectionManager(UnityPlayer.currentActivity.getApplicationContext(), device);
            connectedDevicesMap.put(macAddress, deviceManager);
            deviceManager.connect();
            Log.i("StartConnection", "Connecting to " + macAddress + " successed");
        }
        catch (Exception ex)
        {
            if (connectedDevicesMap.containsKey(macAddress)) {
                connectedDevicesMap.remove(macAddress);
            }
            Log.e("StartConnection", "StartConnection Error : " + ex);
        }
    };

    @SuppressLint("MissingPermission")
    private static void StopConnection(String macAddress, byte[] data){
        UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "stop connection...");
        try{
            if(!BluetoothAdapter.checkBluetoothAddress(macAddress)) {
                throw new IllegalArgumentException("Connecting to a invalid bluetooth address : " + macAddress);
            }
            if (connectedDevicesMap.containsKey(macAddress)) {
                BluetoothConnectionManager deviceManager = connectedDevicesMap.get(macAddress);
                deviceManager.writeToDevice(data);
                DelayHandler.postDelayed(() -> {
                    deviceManager.disconnect();
                }, 500);
                //connectedDevicesMap.remove(macAddress);
                //Log.i("StopConnection", "Disconnect to " + macAddress + " successed");
            } else {
                //Log.d("StopConnection", "Device " + macAddress + " not found in connected devices list.");
            }
        }
        catch (Exception ex)
        {
            if (connectedDevicesMap.containsKey(macAddress)) {
                connectedDevicesMap.remove(macAddress);
            }
            Log.e("StopConnection", "StopConnection Error : " + ex);
        }
    };

    @SuppressLint("MissingPermission")
    private static void SendCommand(String macAddress, byte[] data){
        //UnityPlayer.UnitySendMessage("BluetoothManager", "ReadLog", "Android send command to device...");
        try {
            if(!BluetoothAdapter.checkBluetoothAddress(macAddress)) {
                throw new IllegalArgumentException("Connecting to a invalid bluetooth address : " + macAddress);
            }
            if (connectedDevicesMap.containsKey(macAddress)) {
                BluetoothConnectionManager deviceManager = connectedDevicesMap.get(macAddress);
                deviceManager.writeToDevice(data);
                //Log.i("SendCommand", "Lock Command Packet send success");
            } else {
                //Log.d("SendCommand", "Device " + macAddress + " not found in connected devices list.");
            }
        } catch (Exception ex) {
            if (connectedDevicesMap.containsKey(macAddress)) {
                connectedDevicesMap.remove(macAddress);
            }
            Log.e("SendCommand", "Lock command packet send Error : " + ex);
        }
    };

    public static void Toast(String info){
        Toast.makeText(UnityPlayer.currentActivity.getApplicationContext(), info,Toast.LENGTH_SHORT).show();
    };
}