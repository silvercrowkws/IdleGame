using System;
using System.Diagnostics;

// 앵커(검증된 네트워크 시각) + 단조 시계로 인터넷이 끊겨도 신뢰 가능한 시각 계산
public static class TrustedTime
{
    private static DateTime anchorUtc;
    private static long anchorTimestamp;
    private static bool hasAnchor;

    // 네트워크 시각을 한 번이라도 받았는지 (이게 false 면 NowUtc 는 기기 시계라 믿으면 안 됨)
    public static bool HasAnchor => hasAnchor;

    public static void SetAnchor(DateTime networkUtc)
    {
        anchorUtc = networkUtc;
        anchorTimestamp = Stopwatch.GetTimestamp();
        hasAnchor = true;
    }

    public static DateTime NowUtc
    {
        get
        {
            if (!hasAnchor) return DateTime.UtcNow;
            double sec = (double)(Stopwatch.GetTimestamp() - anchorTimestamp) / Stopwatch.Frequency;
            return anchorUtc.AddSeconds(sec);
        }
    }
}