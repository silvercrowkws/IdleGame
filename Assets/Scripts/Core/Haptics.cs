using UnityEngine;

/// <summary>
/// 진동 도우미. 짧은 진동(10~40ms)과 패턴 진동을 낸다.
/// 안드로이드는 네이티브 Vibrator를 직접 호출하고, 에디터·다른 기기에서는 아무것도 하지 않는다.
/// 설정 화면에서 Haptics.Level (0 끄기, 1 약함, 2 보통, 3 강함)을 바꾼다.
/// </summary>
public static class Haptics
{
    private const string LevelKey = "haptics_level";
    private const string OldKey = "haptics_on";    // 예전 켜기·끄기 값 (이어받기용)
    private const float MinGap = 0.02f;            // 너무 촘촘하면 진동이 뭉치므로 최소 간격

    public static readonly string[] LevelNames = { "끄기", "약함", "보통", "강함" };
    private static readonly float[] Power = { 0f, 0.5f, 1f, 1.8f };

    /// <summary> 0 끄기 / 1 약함 / 2 보통 / 3 강함 </summary>
    public static int Level
    {
        get
        {
            if (PlayerPrefs.HasKey(LevelKey)) return Mathf.Clamp(PlayerPrefs.GetInt(LevelKey), 0, 3);
            return PlayerPrefs.GetInt(OldKey, 1) == 1 ? 2 : 0;
        }
        set
        {
            PlayerPrefs.SetInt(LevelKey, Mathf.Clamp(value, 0, 3));
            PlayerPrefs.Save();
        }
    }

    public static bool Enabled
    {
        get => Level > 0;
        set => Level = value ? 2 : 0;
    }

    private static float lastTime = -10f;
    private static float Mul => Power[Level];

    /// <summary> 짧게 한 번. ms: 길이, amp: 세기(1~255, 설정 단계에 따라 보정됨) </summary>
    public static void Pulse(int ms = 12, int amp = 60)
    {
        if (Level == 0) return;
        if (Time.unscaledTime - lastTime < MinGap) return;
        lastTime = Time.unscaledTime;
        VibrateOnce(Mathf.RoundToInt(ms * Mathf.Sqrt(Mul)), Scale(amp));
    }

    /// <summary> 설정 화면에서 단계를 고를 때 느껴 보라고 한 번 울린다 </summary>
    public static void Preview()
    {
        if (Level == 0) return;
        lastTime = Time.unscaledTime;
        VibrateOnce(Mathf.RoundToInt(25 * Mathf.Sqrt(Mul)), Scale(100));
    }

    /// <summary> 조각 성공: 등급이 높을수록 길고 여러 번 </summary>
    public static void Success(string grade)
    {
        if (Level == 0) return;
        switch (grade)
        {
            case "S": Wave(new long[] { 0, 30, 50, 30, 50, 70 }, new[] { 0, 120, 0, 180, 0, 255 }); break;
            case "A": Wave(new long[] { 0, 30, 60, 50 }, new[] { 0, 110, 0, 190 }); break;
            default: Wave(new long[] { 0, 40 }, new[] { 0, 130 }); break;
        }
    }

    /// <summary> 조각 실패: 낮고 둔하게 한 번 </summary>
    public static void Fail()
    {
        if (Level == 0) return;
        Wave(new long[] { 0, 110 }, new[] { 0, 90 });
    }

    private static int Scale(int amp) => Mathf.Clamp(Mathf.RoundToInt(amp * Mul), 1, 255);

    private static int[] Scale(int[] amps)
    {
        var r = new int[amps.Length];
        for (int i = 0; i < amps.Length; i++) r[i] = amps[i] == 0 ? 0 : Scale(amps[i]);
        return r;
    }

    // ---------- 플랫폼 ----------
#if UNITY_ANDROID && !UNITY_EDITOR
    private static AndroidJavaObject vibrator;
    private static AndroidJavaClass effectClass;
    private static bool inited, failed;

    private static void Init()
    {
        if (inited) return;
        inited = true;
        try
        {
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            effectClass = new AndroidJavaClass("android.os.VibrationEffect");
        }
        catch (System.Exception e) { failed = true; Debug.LogWarning("Haptics 초기화 실패: " + e.Message); }
    }

    private static void VibrateOnce(int ms, int amp)
    {
        Init();
        if (failed || vibrator == null) { Fallback(); return; }
        try
        {
            using (var fx = effectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, Mathf.Clamp(amp, 1, 255)))
                vibrator.Call("vibrate", fx);
        }
        catch (System.Exception e) { failed = true; Debug.LogWarning("Haptics 실패: " + e.Message); }
    }

    private static void Wave(long[] timings, int[] amps)
    {
        Init();
        if (failed || vibrator == null) { Fallback(); return; }
        try
        {
            using (var fx = effectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, Scale(amps), -1))
                vibrator.Call("vibrate", fx);
        }
        catch (System.Exception e) { failed = true; Debug.LogWarning("Haptics 실패: " + e.Message); }
    }
#else
    private static void VibrateOnce(int ms, int amp) { }
    private static void Wave(long[] timings, int[] amps) { }
#endif

    // 네이티브 호출이 안 될 때 쓰는 기본 진동 (이 호출이 있어야 빌드에 VIBRATE 권한이 자동으로 들어감)
    private static void Fallback()
    {
#if UNITY_ANDROID || UNITY_IOS
        Handheld.Vibrate();
#endif
    }
}