using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public enum ShopItemKind
{
    IdleSpeed,        // 방치 속도: 자모 1개 만드는 시간이 줄어든다 (영구, 단계별)
    OfflineStorage,   // 보관 업그레이드: 꺼져 있는 동안 인정하는 최대 시간이 늘어난다 (영구, 단계별)
    InkPack,          // 잉크 충전: 포인트를 내고 잉크를 받는다 (소모형, 반복 구매)
    InkBoost,         // 방치로 자모 1개를 만들 때 받는 잉크 증가 (영구, 단계별)
    TwinJamo,         // 방치로 자모를 만들 때 확률로 1개 추가 (영구, 단계별)
    JamoBox,          // 무작위 자모 묶음 (소모형, 반복 구매)
    CarveBonus        // 조각 보너스: A·S 등급으로 조각하면 확률로 같은 자모 +1 (영구, 단계별)
}

[Serializable]
public class ShopItemDef
{
    public string id = "item";
    public string title = "아이템";
    [TextArea] public string desc = "";
    public ShopItemKind kind;

    [Tooltip("1단계(처음) 가격")]
    public long baseCost = 100;
    [Tooltip("단계가 오를 때마다 가격에 곱하는 값. 1이면 항상 같은 가격")]
    public float costGrowth = 1.5f;
    [Tooltip("최대 단계. 0이면 제한 없음 (잉크 충전처럼 반복 구매하는 것)")]
    public int maxLevel = 10;

    [Tooltip("IdleSpeed: 단계당 줄어드는 비율(0.05 = 5%)\nOfflineStorage: 단계당 늘어나는 시간(초)\nInkPack: 한 번에 받는 잉크 양\nInkBoost: 단계당 늘어나는 잉크\nTwinJamo: 단계당 늘어나는 확률(0.02 = 2%)\nJamoBox: 한 번에 나오는 자모 수\nCarveBonus: 단계당 늘어나는 S 등급 확률(0.05 = 5%), A 등급은 그 절반")]
    public float valuePerLevel = 0.05f;
}

[Serializable]
class ShopSave
{
    public List<string> ids = new List<string>();
    public List<int> levels = new List<int>();
}

/// <summary>
/// 상점 데이터: 가격, 구매, 단계 저장. 화면은 ShopScreen이 맡는다.
/// (Singleton의 Awake를 가리지 않도록 이 클래스에는 Awake를 두지 않는다)
/// </summary>
public class ShopManager : Singleton<ShopManager>
{
    [Header("상점 품목")]
    [SerializeField] private List<ShopItemDef> items = DefaultItems();

    // 기본 품목. 씬에 이미 있는 ShopManager에 없는 품목(id 기준)은 자동으로 채워 넣는다
    private static List<ShopItemDef> DefaultItems() => new List<ShopItemDef>
    {
        new ShopItemDef { id = "idle_speed", title = "각수의 숙련", kind = ShopItemKind.IdleSpeed,
            desc = "자모를 만드는 시간이 줄어요", baseCost = 100, costGrowth = 1.5f, maxLevel = 10, valuePerLevel = 0.05f },
        new ShopItemDef { id = "offline_storage", title = "넉넉한 작업대", kind = ShopItemKind.OfflineStorage,
            desc = "자리를 비운 동안 쌓이는 시간이 늘어요", baseCost = 100, costGrowth = 1.5f, maxLevel = 8, valuePerLevel = 3600f },
        new ShopItemDef { id = "ink_boost", title = "진한 먹물", kind = ShopItemKind.InkBoost,
            desc = "자모를 만들 때 받는 잉크가 늘어요", baseCost = 150, costGrowth = 1.7f, maxLevel = 4, valuePerLevel = 1f },
        new ShopItemDef { id = "twin_jamo", title = "쌍둥이 활자", kind = ShopItemKind.TwinJamo,
            desc = "자모를 만들 때 가끔 하나를 더 얻어요", baseCost = 120, costGrowth = 1.6f, maxLevel = 5, valuePerLevel = 0.02f },
        new ShopItemDef { id = "carve_bonus", title = "장인의 손맛", kind = ShopItemKind.CarveBonus,
            desc = "A·S 등급 조각 시 자모를 하나 더 얻어요", baseCost = 100, costGrowth = 1.4f, maxLevel = 10, valuePerLevel = 0.05f },
        new ShopItemDef { id = "ink_pack", title = "잉크 한 병", kind = ShopItemKind.InkPack,
            desc = "잉크를 채워요", baseCost = 20, costGrowth = 1f, maxLevel = 0, valuePerLevel = 30f },
        new ShopItemDef { id = "jamo_box", title = "활자 꾸러미", kind = ShopItemKind.JamoBox,
            desc = "무작위 자모를 한꺼번에! 쌍자음·복합 모음도 나와요", baseCost = 80, costGrowth = 1f, maxLevel = 0, valuePerLevel = 10f },
    };

    [Header("조각 보상 (등급별 고정 포인트)")]
    [SerializeField] private int carvePointsA = 2;
    [SerializeField] private int carvePointsS = 5;

    [Header("자모 구매 가격 (포인트)")]
    [SerializeField] private int basicGlyphPrice = 10;     // ㄱㄴㄷㄹㅁㅂㅅㅇㅈㅊㅋㅌㅍㅎ ㅏㅑㅓㅕㅗㅛㅜㅠㅡㅣ ㅐㅔ
    [SerializeField] private int doubleConsonantPrice = 25; // ㄲㄸㅃㅆㅉ
    [SerializeField] private int diphthongPrice = 30;       // ㅒㅖ
    [SerializeField] private int complexVowelPrice = 20;    // ㅘㅙㅚㅝㅞㅟㅢ

    [Tooltip("자모를 팔 때 구매가의 몇 %를 포인트로 돌려받는지 (0.5 = 절반)")]
    [SerializeField, Range(0f, 1f)] private float sellRate = 0.5f;

    public IReadOnlyList<ShopItemDef> Items { get { EnsureLoaded(); return items; } }

    /// <summary> 자모 꾸러미를 열었을 때 (나온 자모 목록) </summary>
    public event Action<List<string>> OnBoxOpened;

    /// <summary> 구매나 단계가 바뀔 때 </summary>
    public event Action OnChanged;

    private readonly Dictionary<string, int> levels = new Dictionary<string, int>();
    private bool loaded;

    private string FilePath => Path.Combine(Application.persistentDataPath, "shop.json");

    // ---------- 단계 ----------
    public int Level(ShopItemDef d)
    {
        EnsureLoaded();
        return levels.TryGetValue(d.id, out int n) ? n : 0;
    }

    /// <summary> 반복 구매하는 소모형 (단계가 없다) </summary>
    public static bool IsConsumable(ShopItemDef d) => d.kind == ShopItemKind.InkPack || d.kind == ShopItemKind.JamoBox;

    public bool IsMax(ShopItemDef d) => d.maxLevel > 0 && Level(d) >= d.maxLevel;

    public long Cost(ShopItemDef d)
    {
        int lv = IsConsumable(d) ? 0 : Level(d);
        return (long)Math.Round(d.baseCost * Math.Pow(d.costGrowth, lv));
    }

    // ---------- 효과 (IdleClock이 읽는다) ----------
    private ShopItemDef Find(ShopItemKind k) { EnsureLoaded(); return items.Find(i => i.kind == k); }

    /// <summary> 자모 만드는 시간에 곱하는 값 (1이면 그대로, 0.5면 절반) </summary>
    public float IdleTimeMultiplier
    {
        get
        {
            var d = Find(ShopItemKind.IdleSpeed);
            if (d == null) return 1f;
            return Mathf.Clamp(1f - Level(d) * d.valuePerLevel, 0.1f, 1f);
        }
    }

    /// <summary> 꺼져 있는 동안 인정하는 시간에 더하는 초 </summary>
    public float OfflineBonusSeconds
    {
        get
        {
            var d = Find(ShopItemKind.OfflineStorage);
            return d == null ? 0f : Level(d) * d.valuePerLevel;
        }
    }

    /// <summary> 방치로 자모 1개를 만들 때 더 받는 잉크 </summary>
    public int InkBonus
    {
        get
        {
            var d = Find(ShopItemKind.InkBoost);
            return d == null ? 0 : Mathf.RoundToInt(Level(d) * d.valuePerLevel);
        }
    }

    /// <summary> 방치로 자모를 만들 때 하나 더 나올 확률 (0~1) </summary>
    public float TwinChance
    {
        get
        {
            var d = Find(ShopItemKind.TwinJamo);
            return d == null ? 0f : Mathf.Clamp01(Level(d) * d.valuePerLevel);
        }
    }

    // ---------- 조각 보상 ----------
    public struct CarveRewardResult
    {
        public int points;          // 받은 포인트
        public bool extraGlyph;     // 같은 자모를 하나 더 받았는지
    }

    /// <summary> 등급별 보너스 자모 확률 (S는 단계당 valuePerLevel, A는 그 절반) </summary>
    public float CarveBonusChance(string grade)
    {
        var d = Find(ShopItemKind.CarveBonus);
        if (d == null) return 0f;
        float s = Mathf.Clamp01(Level(d) * d.valuePerLevel);
        return grade == "S" ? s : grade == "A" ? s * 0.5f : 0f;
    }

    /// <summary>
    /// 조각 성공 보상을 지급한다: 포인트(A +2, S +5) 와 확률로 같은 자모 +1.
    /// 기본으로 받는 자모 1개는 CarvingBoard가 따로 지급한다.
    /// </summary>
    public CarveRewardResult ApplyCarveReward(string glyph, string grade)
    {
        var r = new CarveRewardResult();
        var inv = JamoInventory.Instance;

        r.points = grade == "S" ? carvePointsS : grade == "A" ? carvePointsA : 0;
        if (r.points > 0) inv.AddPoints(r.points);

        float chance = CarveBonusChance(grade);
        if (chance > 0f && UnityEngine.Random.value < chance)
        {
            inv.Add(glyph);
            r.extraGlyph = true;
        }
        return r;
    }

    // ---------- 구매 ----------
    public bool CanAfford(ShopItemDef d) => JamoInventory.Instance.Points >= Cost(d);

    public bool TryBuy(ShopItemDef d)
    {
        if (IsMax(d)) return false;
        if (!JamoInventory.Instance.TryUsePoints(Cost(d))) return false;

        if (d.kind == ShopItemKind.InkPack)
        {
            JamoInventory.Instance.AddInk((long)d.valuePerLevel);
        }
        else if (d.kind == ShopItemKind.JamoBox)
        {
            var got = new List<string>();
            int n = Mathf.Max(1, Mathf.RoundToInt(d.valuePerLevel));
            for (int i = 0; i < n; i++)
            {
                string g = JamoTable.RandomGlyph();   // 방치와 같은 확률 (쌍자음·복합 모음은 덜 나옴)
                JamoInventory.Instance.Add(g);
                got.Add(g);
            }
            AchievementManager.Instance.Report(AchKind.BoxOpened, 1);
            JamoInventory.Instance.Save();
            OnChanged?.Invoke();
            OnBoxOpened?.Invoke(got);
            return true;
        }
        else
        {
            levels[d.id] = Level(d) + 1;
            Save();
        }

        JamoInventory.Instance.Save();   // 포인트도 바로 저장
        OnChanged?.Invoke();
        return true;
    }

    [Header("광고 무료 꾸러미")]
    [SerializeField] private int freeBoxJamo = 10;   // 광고로 받는 꾸러미의 자모 수 (포인트로 사는 건 10개)

    // 광고를 보고 받는 무료 꾸러미 (포인트는 쓰지 않음)
    public bool GiveFreeBox()
    {
        EnsureLoaded();

        var got = new List<string>();
        for (int i = 0; i < Mathf.Max(1, freeBoxJamo); i++)
        {
            string g = JamoTable.RandomGlyph();
            JamoInventory.Instance.Add(g);
            got.Add(g);
        }
        JamoInventory.Instance.Save();
        OnChanged?.Invoke();
        OnBoxOpened?.Invoke(got);   // 꾸러미 열기 연출이 그대로 나옴
        return true;
    }

    /// <summary> 쌍자음·ㅒㅖ·복합 모음처럼 잘 안 나오는 자모 </summary>
    public static bool IsRareGlyph(string glyph)
        => !string.IsNullOrEmpty(glyph) && "ㄲㄸㅃㅆㅉㅒㅖㅘㅙㅚㅝㅞㅟㅢ".IndexOf(glyph[0]) >= 0;

    public int GlyphPrice(string glyph)
    {
        if (string.IsNullOrEmpty(glyph)) return basicGlyphPrice;
        char c = glyph[0];
        if ("ㄲㄸㅃㅆㅉ".IndexOf(c) >= 0) return doubleConsonantPrice;
        if ("ㅒㅖ".IndexOf(c) >= 0) return diphthongPrice;
        if ("ㅘㅙㅚㅝㅞㅟㅢ".IndexOf(c) >= 0) return complexVowelPrice;
        return basicGlyphPrice;
    }

    /// <summary> 자모 1개를 팔 때 받는 포인트 (구매가의 절반, 소수점은 버림) </summary>
    public int SellPrice(string glyph) => Mathf.FloorToInt(GlyphPrice(glyph) * sellRate);

    /// <summary> 자모를 판다. 모자라면 false </summary>
    public bool TrySellGlyph(string glyph, int count = 1)
    {
        if (count <= 0) return false;
        var inv = JamoInventory.Instance;
        if (inv.Count(glyph) < count) return false;
        if (!inv.TryUse(glyph, count)) return false;

        inv.AddPoints((long)SellPrice(glyph) * count);
        inv.Save();
        OnChanged?.Invoke();
        return true;
    }

    public bool TryBuyGlyph(string glyph, int count = 1)
    {
        if (count <= 0) return false;
        var inv = JamoInventory.Instance;
        if (!inv.TryUsePoints((long)GlyphPrice(glyph) * count)) return false;

        inv.Add(glyph, count);
        inv.Save();
        OnChanged?.Invoke();
        return true;
    }

    // ---------- 효과 문구 ----------
    public static string FormatTime(double sec)
    {
        int s = Mathf.RoundToInt((float)sec);
        if (s >= 3600)
        {
            int h = s / 3600, m = (s % 3600) / 60;
            return m == 0 ? $"{h}시간" : $"{h}시간 {m}분";
        }
        if (s >= 60) return s % 60 == 0 ? $"{s / 60}분" : $"{s / 60}분 {s % 60}초";
        return $"{s}초";
    }

    /// <summary> 지금 효과 → 다음 단계 효과 (최대면 지금 효과만) </summary>
    public string EffectText(ShopItemDef d)
    {
        int lv = Level(d);
        switch (d.kind)
        {
            case ShopItemKind.IdleSpeed:
                {
                    double baseSec = IdleClock.Instance.BaseSecondsPerJamo;
                    double now = baseSec * Mathf.Clamp(1f - lv * d.valuePerLevel, 0.1f, 1f);
                    double next = baseSec * Mathf.Clamp(1f - (lv + 1) * d.valuePerLevel, 0.1f, 1f);
                    string head = $"자모 1개 {FormatTime(now)}";
                    return IsMax(d) ? head : $"{head} → {FormatTime(next)}";
                }
            case ShopItemKind.OfflineStorage:
                {
                    double baseSec = IdleClock.Instance.BaseMaxOfflineSeconds;
                    double now = baseSec + lv * d.valuePerLevel;
                    double next = baseSec + (lv + 1) * d.valuePerLevel;
                    string head = $"최대 {FormatTime(now)}";
                    return IsMax(d) ? head : $"{head} → {FormatTime(next)}";
                }
            case ShopItemKind.InkBoost:
                {
                    int baseInk = IdleClock.Instance.BaseInkPerJamo;
                    int now = baseInk + Mathf.RoundToInt(lv * d.valuePerLevel);
                    int next = baseInk + Mathf.RoundToInt((lv + 1) * d.valuePerLevel);
                    string head = $"자모 1개당 잉크 {now}";
                    return IsMax(d) ? head : $"{head} → {next}";
                }
            case ShopItemKind.TwinJamo:
                {
                    int now = Mathf.RoundToInt(lv * d.valuePerLevel * 100f);
                    int next = Mathf.RoundToInt((lv + 1) * d.valuePerLevel * 100f);
                    string head = $"추가 획득 확률 {now}%";
                    return IsMax(d) ? head : $"{head} → {next}%";
                }
            case ShopItemKind.CarveBonus:
                {
                    float sNow = lv * d.valuePerLevel * 100f, sNext = (lv + 1) * d.valuePerLevel * 100f;
                    string head = $"보너스 자모 S {sNow:0.#}% · A {sNow / 2f:0.#}%";
                    return IsMax(d) ? head : $"{head} → S {sNext:0.#}% · A {sNext / 2f:0.#}%";
                }
            case ShopItemKind.JamoBox:
                return $"무작위 자모 {Mathf.RoundToInt(d.valuePerLevel)}개";
            default:
                return $"잉크 +{(long)d.valuePerLevel}";
        }
    }

    // ---------- 저장 ----------
    private void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        levels.Clear();

        // 씬에 저장된 목록에 없는 기본 품목 추가
        if (items == null) items = new List<ShopItemDef>();
        foreach (var def in DefaultItems())
            if (!items.Exists(i => i.id == def.id)) items.Add(def);

        // 보기 좋은 순서: 단계가 오르는 업그레이드 → 잉크 한 병 → 활자 꾸러미(맨 아래)
        items = items.Where(i => !IsConsumable(i))
            .Concat(items.Where(i => i.kind == ShopItemKind.InkPack))
            .Concat(items.Where(i => i.kind == ShopItemKind.JamoBox))
            .ToList();

        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonUtility.FromJson<ShopSave>(File.ReadAllText(FilePath));
            if (s == null) return;
            for (int i = 0; i < s.ids.Count && i < s.levels.Count; i++) levels[s.ids[i]] = s.levels[i];
        }
        catch (Exception ex)
        {
            Debug.LogWarning("상점 저장 파일을 읽지 못했습니다: " + ex.Message);
        }
    }

    public void Save()
    {
        EnsureLoaded();
        var s = new ShopSave();
        foreach (var kv in levels) { s.ids.Add(kv.Key); s.levels.Add(kv.Value); }

        try
        {
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(s, true));
            File.Copy(tmp, FilePath, true);
            File.Delete(tmp);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("상점 저장 실패: " + ex.Message);
        }
    }

    /// <summary> 구매한 단계를 모두 처음 상태로 (저장 파일도 삭제) </summary>
    public void ResetAll()
    {
        EnsureLoaded();
        levels.Clear();
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        OnChanged?.Invoke();
        Debug.Log("상점 구매 기록을 초기화했습니다.");
    }

    [ContextMenu("테스트: 상점 단계 초기화")]
    private void DebugReset() => ResetAll();
}