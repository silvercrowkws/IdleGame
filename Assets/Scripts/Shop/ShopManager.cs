using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum ShopItemKind
{
    IdleSpeed,        // 방치 속도: 자모 1개 만드는 시간이 줄어든다 (영구, 단계별)
    OfflineStorage,   // 보관 업그레이드: 꺼져 있는 동안 인정하는 최대 시간이 늘어난다 (영구, 단계별)
    InkPack           // 잉크 충전: 포인트를 내고 잉크를 받는다 (소모형, 반복 구매)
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

    [Tooltip("IdleSpeed: 단계당 줄어드는 비율(0.05 = 5%)\nOfflineStorage: 단계당 늘어나는 시간(초)\nInkPack: 한 번에 받는 잉크 양")]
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
    [SerializeField]
    private List<ShopItemDef> items = new List<ShopItemDef>
    {
        new ShopItemDef { id = "idle_speed", title = "각수의 숙련", kind = ShopItemKind.IdleSpeed,
            desc = "자모를 만드는 시간이 줄어요", baseCost = 100, costGrowth = 1.5f, maxLevel = 10, valuePerLevel = 0.05f },
        new ShopItemDef { id = "offline_storage", title = "넉넉한 작업대", kind = ShopItemKind.OfflineStorage,
            desc = "자리를 비운 동안 쌓이는 시간이 늘어요", baseCost = 100, costGrowth = 1.5f, maxLevel = 8, valuePerLevel = 3600f },
        new ShopItemDef { id = "ink_pack", title = "잉크 한 병", kind = ShopItemKind.InkPack,
            desc = "잉크를 채워요", baseCost = 20, costGrowth = 1f, maxLevel = 0, valuePerLevel = 30f },
    };

    [Header("자모 구매 가격 (포인트)")]
    [SerializeField] private int basicGlyphPrice = 10;     // ㄱㄴㄷㄹㅁㅂㅅㅇㅈㅊㅋㅌㅍㅎ ㅏㅑㅓㅕㅗㅛㅜㅠㅡㅣ ㅐㅔ
    [SerializeField] private int doubleConsonantPrice = 25; // ㄲㄸㅃㅆㅉ
    [SerializeField] private int diphthongPrice = 30;       // ㅒㅖ
    [SerializeField] private int complexVowelPrice = 20;    // ㅘㅙㅚㅝㅞㅟㅢ

    public IReadOnlyList<ShopItemDef> Items => items;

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

    public bool IsMax(ShopItemDef d) => d.maxLevel > 0 && Level(d) >= d.maxLevel;

    public long Cost(ShopItemDef d)
    {
        int lv = d.kind == ShopItemKind.InkPack ? 0 : Level(d);
        return (long)Math.Round(d.baseCost * Math.Pow(d.costGrowth, lv));
    }

    // ---------- 효과 (IdleClock이 읽는다) ----------
    private ShopItemDef Find(ShopItemKind k) => items.Find(i => i.kind == k);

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
        else
        {
            levels[d.id] = Level(d) + 1;
            Save();
        }

        JamoInventory.Instance.Save();   // 포인트도 바로 저장
        OnChanged?.Invoke();
        return true;
    }

    public int GlyphPrice(string glyph)
    {
        if (string.IsNullOrEmpty(glyph)) return basicGlyphPrice;
        char c = glyph[0];
        if ("ㄲㄸㅃㅆㅉ".IndexOf(c) >= 0) return doubleConsonantPrice;
        if ("ㅒㅖ".IndexOf(c) >= 0) return diphthongPrice;
        if ("ㅘㅙㅚㅝㅞㅟㅢ".IndexOf(c) >= 0) return complexVowelPrice;
        return basicGlyphPrice;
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

    [ContextMenu("테스트: 상점 단계 초기화")]
    private void DebugReset()
    {
        EnsureLoaded();
        levels.Clear();
        Save();
        OnChanged?.Invoke();
    }
}