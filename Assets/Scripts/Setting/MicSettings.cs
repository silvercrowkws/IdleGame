using System;
using System.Collections;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

public enum MicRequestResult { Granted, Denied, Blocked }   // Blocked = 시스템이 더는 팝업을 안 띄움 (기기 설정에서 켜야 함)

/// <summary>
/// 설정 화면용 마이크 도우미. 기존 MicPermission은 그대로 두고 여기서 다시 요청과 설정 열기를 맡는다.
/// </summary>
public static class MicSettings
{
    private const string SensKey = "mic_sensitivity";

    /// <summary> 마이크 민감도 슬라이더 값 (0~1, 기본 0.5). 높을수록 약하게 불어도 반응 </summary>
    public static float Sensitivity01
    {
        get => PlayerPrefs.GetFloat(SensKey, 0.5f);
        set => PlayerPrefs.SetFloat(SensKey, Mathf.Clamp01(value));
    }

    /// <summary> 0.5배 ~ 2배 (슬라이더 0.5에서 1배) </summary>
    public static float SensMultiplier => Mathf.Pow(2f, (Sensitivity01 - 0.5f) * 2f);

    /// <summary> 민감도 슬라이더가 0이면 마이크를 쓰지 않는다 </summary>
    public static bool Enabled => Sensitivity01 > 0.001f;

    public static bool HasDevice => Microphone.devices.Length > 0;

    /// <summary> 권한 요청 팝업을 다시 띄운다. 시스템이 팝업을 막은 상태면 Blocked </summary>
    public static IEnumerator RequestAgain(Action<MicRequestResult> done)
    {
        if (MicPermission.IsGranted) { done(MicRequestResult.Granted); yield break; }

#if UNITY_ANDROID && !UNITY_EDITOR
        bool finished = false, dontAsk = false, granted = false;
        var cb = new PermissionCallbacks();
        cb.PermissionGranted += p => { granted = true; finished = true; };
        cb.PermissionDenied += p => { finished = true; };
        cb.PermissionDeniedAndDontAskAgain += p => { dontAsk = true; finished = true; };

        float t0 = Time.realtimeSinceStartup;
        Permission.RequestUserPermissions(new[] { Permission.Microphone }, cb);
        while (!finished && Time.realtimeSinceStartup - t0 < 60f) yield return null;
        float took = Time.realtimeSinceStartup - t0;

        if (granted || MicPermission.IsGranted) done(MicRequestResult.Granted);
        else if (dontAsk || took < 0.35f) done(MicRequestResult.Blocked);   // 팝업이 안 뜨고 바로 거절됨
        else done(MicRequestResult.Denied);
#elif UNITY_IOS && !UNITY_EDITOR
        yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
        done(MicPermission.IsGranted ? MicRequestResult.Granted : MicRequestResult.Blocked);   // iOS는 한 번 거절하면 설정에서만 가능
#else
        done(MicPermission.IsGranted ? MicRequestResult.Granted : MicRequestResult.Denied);
        yield break;
#endif
    }

    /// <summary> 이 앱의 기기 설정 화면을 연다 </summary>
    public static void OpenAppSettings()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var uriClass = new AndroidJavaClass("android.net.Uri"))
            {
                string pkg = activity.Call<string>("getPackageName");
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", pkg, null))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                {
                    intent.Call<AndroidJavaObject>("addFlags", 0x10000000);   // FLAG_ACTIVITY_NEW_TASK
                    activity.Call("startActivity", intent);
                }
            }
        }
        catch (Exception e) { Debug.LogWarning("설정 화면을 열지 못했어요: " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        Application.OpenURL("app-settings:");
#else
        Debug.Log("기기 설정 열기는 폰에서만 동작해요.");
#endif
    }
}