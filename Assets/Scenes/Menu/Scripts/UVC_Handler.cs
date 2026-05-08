using HoleDataModels_protobuf;
using Serenegiant;
using Serenegiant.UVC;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;


[RequireComponent(typeof(UVCManager))]
public class UVC_Handler : MonoBehaviour//, IUVCDrawer
{
    public static UVC_Handler Instance { get; private set; }

    // UVC variables
    public List<UVCManager.CameraInfo> cameras;
    public UVCFilter[] UVCFilters;
    private const string TAG = "UVC#";
    private bool UACEnabled = false;
    public GameObject AudioTarget;
    [SerializeField] private UVCManager uvcManager;
    [SerializeField] private UVCDrawer uvcDrawer;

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

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        cameras = uvcManager.GetAttachedDevices();
        StartCoroutine(CheckAndInitUVC());
    }

    private IEnumerator CheckAndInitUVC()
    {
        while (cameras.Count == 0)
        {
            cameras = uvcManager.GetAttachedDevices();
            Debug.LogWarning("UVC 尚未初始化完成，等待 1 秒後重試...");

            yield return new WaitForSeconds(1f);
        }

        Debug.Log("UVC 已準備就緒。");
        stopPreview();
    }

    private void OnDestroy()
    {

    }

    public void startPreview()
    {
        Debug.Log($"UVC_Handler Instance found, cameras count:{cameras.Count}");
        if (uvcManager == null)
        {
            Debug.LogError("找不到 UVCManager");
            return;
        }
        cameras = uvcManager.GetAttachedDevices();
        uvcManager.StartPreview(cameras[0].device,UVCVideoSize.INVALID);
    }

    public void stopPreview()
    {
        if (uvcManager == null)
        {
            Debug.LogError("找不到 UVCManager");
            return;
        }
        cameras = uvcManager.GetAttachedDevices();
        uvcManager.StopPreview(cameras[0].device);
    }

    public void addRenderTarget(GameObject gameObject)
    {
        uvcDrawer.RenderTargets.Clear();
        uvcDrawer.RenderTargets.Add(gameObject);
        uvcDrawer.UpdateRenderTarget();
        Debug.Log($"uvcDrawer.RenderTargets.count:{uvcDrawer.RenderTargets.Count}");
    }
}
