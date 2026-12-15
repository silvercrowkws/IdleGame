using System;
using UnityEngine;

// 광고로 받는 보상의 "하루 횟수 제한"을 센다. 날짜가 바뀌면 자동으로 0부터 다시 센다.
// 날짜는 일일 퀘스트와 같은 시계를 써서, 기기 시간을 바꿔도 소용없게 한다.
public static class AdLimits
{
    private static string Today
    {
        get
        {
            try { return DailyQuestManager.NowProvider().ToString("yyyyMMdd"); }
            catch { return DateTime.Now.ToString("yyyyMMdd"); }
        }
    }

    private static string DateKey(string key) => $"adlimit_{key}_date";
    private static string CountKey(string key) => $"adlimit_{key}_count";

    // 오늘 이미 쓴 횟수
    public static int Used(string key)
    {
        if (PlayerPrefs.GetString(DateKey(key), "") != Today) return 0;
        return PlayerPrefs.GetInt(CountKey(key), 0);
    }

    // 오늘 남은 횟수
    public static int Remaining(string key, int maxPerDay) => Mathf.Max(0, maxPerDay - Used(key));

    // 한 번 썼다고 기록
    public static void Use(string key)
    {
        int n = Used(key) + 1;
        PlayerPrefs.SetString(DateKey(key), Today);
        PlayerPrefs.SetInt(CountKey(key), n);
        PlayerPrefs.Save();
    }

    public static void Reset(string key)
    {
        PlayerPrefs.DeleteKey(DateKey(key));
        PlayerPrefs.DeleteKey(CountKey(key));
    }

    // 전체 초기화용 (광고 제거 구매 기록은 건드리지 않는다)
    public static void ResetAll()
    {
        Reset("free_box");
    }
}