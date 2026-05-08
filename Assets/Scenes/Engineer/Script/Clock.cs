using UnityEngine;
using TMPro;
using System;


public class Clock : MonoBehaviour
{
    public TextMeshProUGUI clockText;

    private void Start()
    {
        InvokeRepeating("UpdateTime", 0f, 1f);
    }

    private void UpdateTime()
    {
        DateTime currentTime = DateTime.Now;
        string formattedTime = currentTime.ToString("yyyy/MM/dd HH:mm:ss");
        clockText.text = formattedTime;
    }
}
