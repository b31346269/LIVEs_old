package com.example.unity3dbluetoothplugin;

import android.bluetooth.BluetoothDevice;

import java.util.HashMap;
import java.util.Map;

public class DeviceListAdapter {
    public Map<String, BluetoothDevice> BleDevicesMap = new HashMap<String, BluetoothDevice>();

    public boolean AddDevice(BluetoothDevice device) {
        if (this.BleDevicesMap.get(device.getAddress()) != null) {
            return false;
        }

        this.BleDevicesMap.put(device.getAddress(), device);
        return true;
    }

    public int getCount() {
        return this.BleDevicesMap.size();
    }

    public BluetoothDevice getItem(String i) {
        return this.BleDevicesMap.get(i);
    }

    public void clearAll(){
        this.BleDevicesMap.clear();
    }
}
