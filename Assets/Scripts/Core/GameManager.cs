using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameManager : Singleton<GameManager>
{
    [Header("프레임")]
    [SerializeField] private int targetFrameRate = 60; 

    [Header("화면")]
    [Tooltip("모바일에서 방치 중에도 화면이 꺼지지 않게 한다")]
    [SerializeField] private bool keepScreenOn = false;

    private void Start()
    {
        ApplyFrameRate();
        ApplyScreen();
    }

    private void ApplyFrameRate()
    {
        // VSync 가 켜져 있으면 targetFrameRate 가 무시되므로 끈다 (PC 에디터/빌드용)
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate;
    }

    private void ApplyScreen()
    {
        Screen.sleepTimeout = keepScreenOn ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
    }

    /// <summary>런타임에 프레임 제한을 바꾸고 싶을 때 (예: 절전 모드 30fps)</summary>
    public void SetTargetFrameRate(int fps)
    {
        targetFrameRate = fps;
        ApplyFrameRate();
    }

#if UNITY_EDITOR
    // 에디터에서 Inspector 값을 바꾸면 플레이 중에도 바로 반영
    private void OnValidate()
    {
        if (Application.isPlaying && Instance == this)
        {
            ApplyFrameRate();
            ApplyScreen();
        }
    }
#endif
}
