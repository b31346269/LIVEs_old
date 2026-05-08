package com.example.unity3dbluetoothplugin;


import android.Manifest;
import android.annotation.SuppressLint;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothSocket;
import android.bluetooth.BluetoothStatusCodes;
import android.bluetooth.BluetoothGatt;
import android.bluetooth.BluetoothGattCallback;
import android.bluetooth.BluetoothGattCharacteristic;
import android.bluetooth.BluetoothGattDescriptor; //new import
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
import android.util.Base64;

import com.example.unity3dbluetoothplugin.BluetoothConnector;
import com.unity3d.player.UnityPlayer;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.HashSet;
import java.util.LinkedList;
import java.util.Queue;

public class BluetoothConnectionManager {

    private BluetoothDevice device;
    private BluetoothGatt BleGatt; // use to BLE connect
    private Context context;
    private String macAddress;
    private String serviceUuid;
    private String characteristicUuid;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private BluetoothGattCharacteristic subscribeCharacteristic;
    private BluetoothGattDescriptor subscribeDescriptor;
    private static final UUID CLIENT_CHARACTERISTIC_CONFIG_UUID = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb");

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

    public BluetoothConnectionManager(Context context, BluetoothDevice device) {
        this.context = context.getApplicationContext();
        this.device = device;
    };

    @SuppressLint("MissingPermission")
    public void connect() {
        if (BleGatt == null) {
            Log.i("BluetoothConnectionManager", "Attempting to connect to " + device.getAddress());
            BleGatt = device.connectGatt(context, false, gattCallback);
        } else {
            Log.i("BluetoothConnectionManager", "Device " + device.getAddress() + " already connected or connection in progress. Attempting reconnect.");
            BleGatt.connect();
        }
    };

    public void disconnect() {
        if (BleGatt != null) {
            /*Log.i("BluetoothConnectionManager", "Disconnecting from " + device.getAddress());*/
            BleGatt.disconnect();
        }
    };

    private final BluetoothGattCallback gattCallback = new BluetoothGattCallback() {
        @Override
        public void onConnectionStateChange(BluetoothGatt gatt, int status, int NewStatus) {
            Log.i("onConnectionStateChange", "Status Change");
            if (NewStatus == BluetoothProfile.STATE_CONNECTED) {
                macAddress = BleGatt.getDevice().getAddress();
                //Log.i("onConnectionStateChange", "Device connected: " + macAddress);
                if (gatt.discoverServices()) {
                    //Log.d("onConnectionStateChange", "Initiate service discovery success.");
                    if (!gatt.requestMtu(256)){
                        Log.e("onConnectionStateChange", "Failed to request MTU.");
                        return;
                    }
                    BleGatt = gatt;
                } else {
                    Log.e("onConnectionStateChange", "Failed to initiate service discovery.");
                }
            } else if (NewStatus == BluetoothProfile.STATE_DISCONNECTED || status != BluetoothGatt.GATT_SUCCESS) {
                gatt.close();
                BleGatt = null;
                if (BluetoothConnector.connectedDevicesMap.containsKey(macAddress)) {
                    BluetoothConnector.connectedDevicesMap.remove(macAddress);
                    //Log.d("onConnectionStateChange", "Removed " + macAddress + " from connected devices map.");
                }
                Log.w("onConnectionStateChange", "Device disconnected: " + macAddress);
            }
        }
    
        @Override
        public void onServicesDiscovered(BluetoothGatt gatt, int status) {
            if (status == BluetoothGatt.GATT_SUCCESS && gatt != null) {
                BleGatt = gatt;
                macAddress = BleGatt.getDevice().getAddress();
                List<BluetoothGattService> services = BleGatt.getServices();
                Log.d("onServicesDiscovered", macAddress + " services discovered successfully.");
                for (BluetoothGattService service : services) {
                    serviceUuid = service.getUuid().toString().toUpperCase();
                    if (ServiceUUIDsFilter.contains(serviceUuid)) {
                        List<BluetoothGattCharacteristic> characteristics = service.getCharacteristics();
                        for (BluetoothGattCharacteristic characteristic : characteristics) {
                            characteristicUuid = characteristic.getUuid().toString().toUpperCase();
                            if (CharacteristicUUIDsfilter.contains(characteristicUuid)) {
                                Log.d("onServicesDiscovered", "Find Service : " + serviceUuid + " Find Characteristic : " + characteristicUuid + " Find properties : " + characteristic.getProperties());
                                UnityPlayer.UnitySendMessage("BluetoothManager", "AndroidReturnUUIDs", serviceUuid + "+" + characteristicUuid);
                                subscribeCharacteristic = characteristic;
                                if (!BleGatt.setCharacteristicNotification(characteristic, true)) {
                                    Log.e("onServicesDiscovered", "Failed to set characteristic notification.");
                                    continue;
                                }
                                subscribeDescriptor = characteristic.getDescriptor(CLIENT_CHARACTERISTIC_CONFIG_UUID);
                                if (subscribeDescriptor == null) {
                                    Log.e("onServicesDiscovered", "Descriptor error, no CCCD found.");
                                    continue;
                                }
                                int properties = characteristic.getProperties();
                                byte[] descriptorValue;
                                if ((properties & BluetoothGattCharacteristic.PROPERTY_INDICATE) != 0) { // indication
                                    descriptorValue = BluetoothGattDescriptor.ENABLE_INDICATION_VALUE;
                                } else if ((properties & BluetoothGattCharacteristic.PROPERTY_NOTIFY) != 0) { // notification
                                    descriptorValue = BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE;
                                } else {
                                    Log.e("onServicesDiscovered", "Descriptor set value error BLE device don't support indication or notification.");
                                    continue;
                                }
                                handler.postDelayed(() -> {
                                    if (BleGatt.writeDescriptor(subscribeDescriptor, descriptorValue) != BluetoothStatusCodes.SUCCESS) {
                                        Log.e("onServicesDiscovered", "WriteDescriptor set value error.");
                                    }
                                }, 500);
                            }
                        }
                    }
                }
            } else {
                Log.e("onServicesDiscovered", "Failed to find any service.");
            }
        }

        @Override
        public void onCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value, int status) {
            if (status == BluetoothGatt.GATT_SUCCESS) {
                BleGatt = gatt;
                String data = new String(value, StandardCharsets.UTF_8);
                //Log.d("onCharacteristicRead", "Characteristic read: " + characteristic.getUuid().toString() + ", Value: " + data);
                UnityPlayer.UnitySendMessage("BluetoothManager", "AndroidReceivedBleData", data); // Send data to Unity
            } else {
                Log.e("onCharacteristicRead", "Characteristic read failed: " + characteristic.getUuid().toString() + ", status: " + status);
            }
        }

        @Override
        public void onCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value) {
            BleGatt = gatt;
            String data = Base64.encodeToString(value, Base64.NO_WRAP);
            UnityPlayer.UnitySendMessage("BluetoothManager", "AndroidReceivedBleData", data); // Send data to Unity
        }

        @Override
        public void onCharacteristicWrite(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, int status) {
            if (status == BluetoothGatt.GATT_SUCCESS) {
                BleGatt = gatt;
                //Log.d("onCharacteristicWrite", "Characteristic write successful: " + characteristic.getUuid().toString() + ", value: " + bytesToHexString(characteristic.getValue()));
            } else {
                Log.e("onCharacteristicWrite", "Characteristic write failed: " + characteristic.getUuid().toString() + ", status: " + status);
            }
        }

        @Override
        public void onDescriptorRead(BluetoothGatt gatt, BluetoothGattDescriptor descriptor, int status, byte[] value) {
            String data = new String(value, StandardCharsets.UTF_8);
            if (status == BluetoothGatt.GATT_SUCCESS) {
                BleGatt = gatt;
                //Log.d("onDescriptorRead", "Descriptor read successful: " + descriptor.getUuid().toString() + ", Value: " + data);
            } else {
                Log.e("onDescriptorRead", "Descriptor read failed: " + descriptor.getUuid().toString() + ", status: " + status);
            }
        }

        @Override
        public void onDescriptorWrite(BluetoothGatt gatt, BluetoothGattDescriptor descriptor, int status) {
            if (status == BluetoothGatt.GATT_SUCCESS) {
                BleGatt = gatt;
                //Log.d("onDescriptorWrite", "Descriptor write successful: " + descriptor.getUuid().toString());
            } else {
                Log.e("onDescriptorWrite", "Descriptor write failed: " + descriptor.getUuid().toString() + ", status: " + status);
            }
        }
    };

    @SuppressLint("MissingPermission")
    public void writeToDevice(byte[] data) {
        Log.w("writeToDevice", "writing to device.");
        if (BleGatt == null) {
            Log.e("writeToDevice", "GATT is null, cannot write to device.");
            return;
        }

        try {
            int properties = subscribeCharacteristic.getProperties();
            int characteristicValue;
            if ((properties & BluetoothGattCharacteristic.PROPERTY_WRITE) != 0) { // write permission
                characteristicValue = BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT;
            } else if ((properties & BluetoothGattCharacteristic.PROPERTY_WRITE_NO_RESPONSE) != 0) { // characteristic can be written without response
                characteristicValue = BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE;
            } else {
                Log.e("writeToDevice", "Characteristic set value error BLE device don't support write operations.");
                return;
            }

            if (BleGatt.writeCharacteristic(subscribeCharacteristic, data, characteristicValue) == BluetoothStatusCodes.SUCCESS) {
                //Log.d("writeToDevice", "Writing : " + bytesToHexString(data) + " to for device " + macAddress);
            } else {
                Log.e("writeToDevice", "Failed to initiate write to device " + macAddress);
            }
        } catch (Exception ex) {
            Log.e("writeToDevice", "Writing To Device Error : " + ex);
        }
        
    };

    private static String bytesToHexString(byte[] bytes) {
        if (bytes == null) {
            return "null";
        }
        StringBuilder sb = new StringBuilder();
        for (byte b : bytes) {
            sb.append(String.format(Locale.US, "%02x ", b));
        }
        return sb.toString().trim();
    };
}