using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum AchKind { CarveTotal, CarveS, BestCombo, GlyphsCarved, BlownChips, BoxOpened, ShopLevels, LoginDays }

/// <summary> 도전 과제 하나 (3단계). targets 의 -1 은 "전부"(상점은 모든 업그레이드 만렙, 자모는 40종 전부) </summary>
public class AchDef
{
    public string id;
    public string format;       // {0} 자리에 목표 수가 들어감
    public AchKind kind;
    public int[] targets;
    public int[] rewards;       // 단계별 포인트

    public AchDef(string id, string format, AchKind kind, int[] targets, int[] rewards)
    { this.id = id; this.format = format; this.kind = kind; this.targets = targets; this.rewards = rewards; }
}

public struct AchInfo
{
    public int tier;          // 지금 도전 중인 단계 (0~2). 3이면 모두 받음
    public int progress;
    public int target;
    public int reward;
    public bool canClaim;     // 목표를 채웠고 아직 안 받음
    public bool allDone;      // 3단계 보상을 모두 받음
    public string desc;       // "조각 10회 성공  (1/3)"
}

[Serializable]
public class AchSave
{
    public List<string> counterKeys = new List<string>();
    public List<long> counterValues = new List<long>();
    public List<string> glyphs = new List<string>();        // 조각해 본 자모 (중복 없음)
    public List<string> days = new List<string>();          // 출석한 날짜 yyyyMMdd
    public List<string> claimIds = new List<string>();
    public List<int> claimTiers = new List<int>();          // 이미 받은 단계 수
}

/// <summary>
/// 도전 과제. 누적 기록을 저장하고, 단계별 보상(포인트)을 지급한다. (achievements.json)
/// (Singleton의 Awake를 가리지 않도록 이 클래스에는 Awake를 두지 않는다)
/// </summary>
public class AchievementManager : Singleton<AchievementManager>
{
    public const int TierCount = 3;

    public static readonly AchDef[] Defs =
    {
        new AchDef("carve_total", "조각 {0}회 성공",         AchKind.CarveTotal,   new[] { 10, 50, 200 },  new[] { 100, 300, 800 }),
        new AchDef("carve_s",     "S 등급 {0}회 조각",       AchKind.CarveS,       new[] { 5, 20, 50 },    new[] { 100, 400, 1000 }),
        new AchDef("combo",       "끝말잇기 {0}콤보 달성",   AchKind.BestCombo,    new[] { 5, 10, 20 },    new[] { 100, 300, 700 }),
        new AchDef("glyphs",      "자모 {0}종 조각하기",     AchKind.GlyphsCarved, new[] { 10, 25, -1 },   new[] { 100, 300, 600 }),
        new AchDef("blow",        "불어서 조각 {0}개 날리기", AchKind.BlownChips,  new[] { 50, 300, 1000 }, new[] { 100, 250, 600 }),
        new AchDef("box",         "활자 꾸러미 {0}번 열기",  AchKind.BoxOpened,    new[] { 3, 10, 30 },    new[] { 100, 250, 600 }),
        new AchDef("shop",        "상점 업그레이드 {0}단계 달성", AchKind.ShopLevels, new[] { 5, 20, -1 }, new[] { 100, 300, 800 }),
        new AchDef("login",       "{0}일 출석하기",          AchKind.LoginDays,    new[] { 3, 7, 30 },     new[] { 100, 300, 1000 }),
    };

    public event Action OnChanged;
    public event Action<int> OnClaimed;     // 받은 포인트

    private readonly Dictionary<string, long> counters = new Dictionary<string, long>();
    private readonly HashSet<string> glyphs = new HashSet<string>();
    private readonly HashSet<string> days = new HashSet<string>();
    private readonly Dictionary<string, int> claimed = new Dictionary<string, int>();

    private bool loaded, dirty;
    private float nextTick, nextSave;
    private int lastClaimable = -1;

    private string FilePath => Path.Combine(Application.persistentDataPath, "achievements.json");

    // ---------- 기록하기 ----------
    /// <summary> 누적 기록 올리기 (BlownChips, BoxOpened 등) </summary>
    public void Report(AchKind kind, int amount = 1)
    {
        if (amount <= 0) return;
        EnsureLoaded();
        string k = kind.ToString();
        counters.TryGetValue(k, out long cur);
        counters[k] = cur + amount;
        dirty = true;
    }

    /// <summary> 조각에 성공했을 때 </summary>
    public void ReportCarve(string glyph, string grade)
    {
        EnsureLoaded();
        Report(AchKind.CarveTotal, 1);
        if (grade == "S") Report(AchKind.CarveS, 1);
        if (!string.IsNullOrEmpty(glyph) && glyphs.Add(glyph)) dirty = true;
    }

    // ---------- 읽기 ----------
    public int Progress(AchKind kind)
    {
        EnsureLoaded();
        switch (kind)
        {
            case AchKind.BestCombo:
                return JamoInventory.Instance != null ? JamoInventory.Instance.BestCombo : 0;
            case AchKind.GlyphsCarved: return glyphs.Count;
            case AchKind.LoginDays: return days.Count;
            case AchKind.ShopLevels: return ShopLevelSum();
            default:
                counters.TryGetValue(kind.ToString(), out long v);
                return (int)Math.Min(v, int.MaxValue);
        }
    }

    private static int ShopLevelSum()
    {
        var shop = ShopManager.Instance;
        if (shop == null) return 0;
        int sum = 0;
        foreach (var d in shop.Items) if (!ShopManager.IsConsumable(d)) sum += shop.Level(d);
        return sum;
    }

    private static int ShopLevelMax()
    {
        var shop = ShopManager.Instance;
        if (shop == null) return 1;
        int sum = 0;
        foreach (var d in shop.Items) if (!ShopManager.IsConsumable(d)) sum += d.maxLevel;
        return Mathf.Max(1, sum);
    }

    public int Target(AchDef def, int tier)
    {
        int t = def.targets[tier];
        if (t > 0) return t;
        return def.kind == AchKind.ShopLevels ? ShopLevelMax() : JamoTable.All.Length;
    }

    private int ClaimedTiers(AchDef def)
    {
        claimed.TryGetValue(def.id, out int n);
        return Mathf.Clamp(n, 0, TierCount);
    }

    public AchInfo Info(AchDef def)
    {
        EnsureLoaded();
        int got = ClaimedTiers(def);
        bool all = got >= TierCount;
        int tier = all ? TierCount - 1 : got;      // 모두 받았으면 마지막 단계를 그대로 보여 줌
        int target = Target(def, tier);
        int prog = Progress(def.kind);

        var info = new AchInfo
        {
            tier = all ? TierCount : got,
            progress = prog,
            target = target,
            reward = def.rewards[tier],
            allDone = all,
            canClaim = !all && prog >= target,
        };
        string head = string.Format(def.format, target);
        info.desc = all
            ? $"<color=#E0B040>완료</color>  {head}"
            : $"<color=#E0B040>{tier + 1}단계</color>  {head}";
        return info;
    }

    /// <summary> 받을 수 있는 보상 수 </summary>
    public int ClaimableCount
    {
        get
        {
            int n = 0;
            foreach (var d in Defs) if (Info(d).canClaim) n++;
            return n;
        }
    }

    /// <summary> 목표를 채운 단계 수 (받았는지와 상관없이) / 전체 단계 수 </summary>
    public int ReachedTiers
    {
        get
        {
            int n = 0;
            foreach (var d in Defs)
                for (int t = 0; t < TierCount; t++)
                    if (Progress(d.kind) >= Target(d, t)) n++;
            return n;
        }
    }
    public int TotalTiers => Defs.Length * TierCount;

    // ---------- 보상 받기 ----------
    public bool Claim(AchDef def)
    {
        var info = Info(def);
        if (!info.canClaim) return false;

        JamoInventory.Instance.AddPoints(info.reward);
        JamoInventory.Instance.Save();
        claimed[def.id] = info.tier + 1;
        Save();
        OnChanged?.Invoke();
        OnClaimed?.Invoke(info.reward);
        return true;
    }

    // ---------- 주기적 점검 ----------
    private void Update()
    {
        if (!loaded) return;
        float now = Time.unscaledTime;

        if (now >= nextTick)
        {
            nextTick = now + 1f;
            TryRecordLogin();

            // 새로 받을 수 있게 되었는지 확인 → 아이콘 빨간 점 갱신
            int c = ClaimableCount;
            if (c != lastClaimable)
            {
                lastClaimable = c;
                OnChanged?.Invoke();
            }
        }

        if (dirty && now >= nextSave) Save();
    }

    private void TryRecordLogin()
    {
        if (!DailyQuestManager.IsTimeReady()) return;
        string day = DailyQuestManager.NowProvider().ToString("yyyyMMdd");
        if (days.Add(day)) dirty = true;
    }

    // ---------- 저장 ----------
    private void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;

        Application.quitting += SaveIfDirty;
        Application.focusChanged += f => { if (!f) SaveIfDirty(); };

        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonUtility.FromJson<AchSave>(File.ReadAllText(FilePath));
            if (s == null) return;
            for (int i = 0; i < s.counterKeys.Count && i < s.counterValues.Count; i++) counters[s.counterKeys[i]] = s.counterValues[i];
            foreach (var g in s.glyphs) glyphs.Add(g);
            foreach (var d in s.days) days.Add(d);
            for (int i = 0; i < s.claimIds.Count && i < s.claimTiers.Count; i++) claimed[s.claimIds[i]] = s.claimTiers[i];
        }
        catch (Exception ex)
        {
            Debug.LogWarning("도전 과제 저장 파일을 읽지 못했습니다: " + ex.Message);
        }
    }

    private void SaveIfDirty() { if (loaded && dirty) Save(); }

    public void Save()
    {
        EnsureLoaded();
        dirty = false;
        nextSave = Time.unscaledTime + 3f;

        var s = new AchSave();
        foreach (var kv in counters) { s.counterKeys.Add(kv.Key); s.counterValues.Add(kv.Value); }
        s.glyphs.AddRange(glyphs);
        s.days.AddRange(days);
        foreach (var kv in claimed) { s.claimIds.Add(kv.Key); s.claimTiers.Add(kv.Value); }

        try
        {
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(s, true));
            File.Copy(tmp, FilePath, true);
            File.Delete(tmp);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("도전 과제 저장 실패: " + ex.Message);
        }
    }

    /// <summary> 모든 기록과 받은 보상을 처음 상태로 (저장 파일도 삭제) </summary>
    public void ResetAll()
    {
        EnsureLoaded();
        counters.Clear(); glyphs.Clear(); days.Clear(); claimed.Clear();
        dirty = false;
        lastClaimable = -1;
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        OnChanged?.Invoke();
        Debug.Log("도전 과제를 초기화했습니다.");
    }

    [ContextMenu("테스트: 도전 과제 초기화")]
    private void DebugReset() => ResetAll();
}