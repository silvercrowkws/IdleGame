using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using UnityEngine;

public enum QuestType
{
    Attendance,         // 오늘 첫 접속 (고정, 자동 완료)
    StartsWith,         // '?'(초성)으로 시작하는 단어 찾기 (고정, 매일 랜덤 글자)
    Carve,              // 자모 N개 조각하기
    FindWord,           // 새 단어 N개 찾기
    CarveAccuracy,      // 일치율 90% 이상으로 조각 성공하기
    BlowChips,          // 후~ 불어서 나무 조각 날리기
    WordLength,         // N글자 단어 찾기
    ComboChain,         // 끝말잇기 콤보 3연속 달성하기
    MakeDizzy,          // 캐릭터 어지럽게 만들기
    FieldWords,         // 특정 전문 분야 단어 3개 찾기
    RegisterCustomWord  // 나만의 단어 등록하기
}

[Serializable]
public class QuestData
{
    public QuestType type;
    public int target;
    public int progress;
    public bool claimed;
    public string param;   // StartsWith: 초성 / WordLength: 글자 수 / FieldWords: 전문 분야

    public bool IsDone => progress >= target;
}

[Serializable]
public class QuestSave
{
    public string date;                                   // yyyyMMdd
    public List<QuestData> quests = new List<QuestData>();
}

/// <summary>
/// 일일 퀘스트 관리: 하루 5개(고정 2 + 랜덤 3), 자정에 초기화, JSON 저장.
/// 게임의 각 지점에서 DailyQuestManager.Instance.Report(...) 로 사건을 알려주면 진행도가 오른다.
/// </summary>
public class DailyQuestManager : Singleton<DailyQuestManager>
{
    // ── 시간 공급자 ──
    // 기본값이 TrustedTime 에 연결되어 있다. (TrustedTime 에 HasAnchor 를 추가해야 함)
    // 앵커(검증된 네트워크 시각)가 아직 없으면 퀘스트를 만들지/갱신하지 않고 기다린다.
    // 자정 기준은 기기 현지 시각(한국이면 KST).
    public static Func<bool> IsTimeReady = () => TrustedTime.HasAnchor;
    public static Func<DateTime> NowProvider = () => TrustedTime.NowUtc.ToLocalTime();

    [Header("퀘스트 수")]
    [SerializeField] private int randomQuestCount = 3;   // 고정 2개 + 랜덤 3개 = 5개

    [Header("랜덤 값 범위 (min 이상 max 이하)")]
    [SerializeField] private Vector2Int carveCount = new Vector2Int(1, 3);
    [SerializeField] private Vector2Int findWordCount = new Vector2Int(3, 5);
    [SerializeField] private Vector2Int wordLength = new Vector2Int(1, 4);
    [SerializeField] private int comboTarget = 3;
    [SerializeField] private int fieldWordCount = 3;
    [SerializeField] private float accuracyThreshold = 90f;

    [Header("전문 분야 (사전 파일에서 자동 수집)")]
    [Tooltip("Resources 폴더의 사전 파일 이름 (확장자 제외). 탭 구분: 단어 / 유형 / 전문 분야 / 뜻")]
    [SerializeField] private string dictionaryResource = "words";
    [Tooltip("퀘스트에서 제외할 분야 값")]
    [SerializeField] private List<string> excludedFields = new List<string> { "없음" };
    [Tooltip("항목(줄)이 이 수 이상인 분야만 퀘스트 후보로 사용 (너무 적으면 달성이 어려움)")]
    [SerializeField] private int minWordsPerField = 50;

    [Header("보상")]
    [SerializeField] private int inkReward = 10;

    // 상태가 바뀔 때마다 (UI 갱신용)
    public event Action OnQuestsChanged;
    // 보상을 받을 때 (잉크 지급 연결용): 지급량
    public event Action<int> OnRewardClaimed;

    public IReadOnlyList<QuestData> Quests => save.quests;
    public float AccuracyThreshold => accuracyThreshold;
    public int InkReward => inkReward;
    public bool IsReady => ready;

    /// <summary>완료한 퀘스트 수 (보상 수령 여부와 무관)</summary>
    public int CompletedCount
    {
        get { int n = 0; foreach (var q in save.quests) if (q.IsDone) n++; return n; }
    }

    /// <summary>완료했지만 보상을 아직 받지 않은 퀘스트 수 (알림 점용)</summary>
    public int ClaimableCount
    {
        get { int n = 0; foreach (var q in save.quests) if (q.IsDone && !q.claimed) n++; return n; }
    }

    /// <summary>다음 자정(초기화)까지 남은 시간</summary>
    public static TimeSpan TimeUntilReset()
    {
        DateTime now = NowProvider();
        return now.Date.AddDays(1) - now;
    }

    private QuestSave save = new QuestSave();
    private string SavePath => Path.Combine(Application.persistentDataPath, "quest.json");
    private bool ready;
    private float nextDayCheck;

    // 초성 표 (유니코드 한글 음절 → 초성)
    private const string Initials = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";
    private static readonly string[] StartPool = { "ㄱ", "ㄴ", "ㄷ", "ㄹ", "ㅁ", "ㅂ", "ㅅ", "ㅇ", "ㅈ", "ㅊ", "ㅋ", "ㅌ", "ㅍ", "ㅎ" };

    // ───────────────────────── 생명주기 ─────────────────────────

    private IEnumerator Start()
    {
        // 신뢰 시간이 준비될 때까지 대기 (인터넷이 없으면 진행 차단하는 기존 규칙과 동일)
        yield return new WaitUntil(() => IsTimeReady());

        Load();
        ready = true;
        EnsureToday();

        // Singleton 이 OnApplicationQuit 을 쓰고 있어서 여기서는 같은 이름의 함수를 만들지 않는다
        Application.quitting += SaveOnQuit;
    }

    private void OnDestroy()
    {
        Application.quitting -= SaveOnQuit;
    }

    private void SaveOnQuit()
    {
        if (ready) Save();
    }

    private void Update()
    {
        if (!ready) return;

        // 접속 중 자정을 넘기는 경우 대비 (1초마다 날짜 확인)
        if (Time.unscaledTime < nextDayCheck) return;
        nextDayCheck = Time.unscaledTime + 1f;
        EnsureToday();
    }

    private void OnApplicationFocus(bool focus)
    {
        if (!ready) return;

        if (focus) EnsureToday();   // 백그라운드에서 돌아오면 즉시 날짜 재확인
        else Save();
    }

    private void OnApplicationPause(bool pause)
    {
        if (ready && pause) Save();
    }

    // ───────────────────────── 날짜 / 생성 ─────────────────────────

    private static string TodayKey() => NowProvider().ToString("yyyyMMdd");

    private void EnsureToday()
    {
        string today = TodayKey();
        if (save.date == today && save.quests.Count > 0) return;

        Generate(today);
        Save();
        OnQuestsChanged?.Invoke();
    }

    private void Generate(string dateKey)
    {
        save = new QuestSave { date = dateKey };

        // 날짜로 시드를 고정 → 같은 날엔 같은 퀘스트 (저장 파일을 지워도 동일)
        var rng = new System.Random(int.Parse(dateKey));

        // 고정 2개
        save.quests.Add(new QuestData { type = QuestType.Attendance, target = 1, progress = 1 });   // 접속했으니 즉시 완료
        save.quests.Add(new QuestData { type = QuestType.StartsWith, target = 1, param = StartPool[rng.Next(StartPool.Length)] });

        // 랜덤 후보 풀
        var pool = new List<QuestType>
        {
            QuestType.Carve, QuestType.FindWord, QuestType.CarveAccuracy, QuestType.BlowChips,
            QuestType.WordLength, QuestType.ComboChain, QuestType.MakeDizzy, QuestType.RegisterCustomWord
        };

        // 전문 분야는 새 퀘스트를 만들 때(하루 한 번)만 사전에서 수집
        List<string> fields = CollectFields();
        if (fields.Count > 0) pool.Add(QuestType.FieldWords);

        // 섞어서 앞에서 N개
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int n = Mathf.Min(randomQuestCount, pool.Count);
        for (int i = 0; i < n; i++)
            save.quests.Add(CreateQuest(pool[i], rng, fields));
    }

    // 사전의 3번째 열(전문 분야)을 모아서, 줄 수가 충분한 분야만 반환
    private List<string> CollectFields()
    {
        var result = new List<string>();
        var asset = Resources.Load<TextAsset>(dictionaryResource);
        if (asset == null)
        {
            Debug.LogWarning($"[Quest] Resources/{dictionaryResource} 를 찾을 수 없어 전문 분야 퀘스트를 제외합니다.");
            return result;
        }

        var counts = new Dictionary<string, int>();
        using (var reader = new StringReader(asset.text))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] cols = line.Split(new[] { '\t' }, 4);
                if (cols.Length < 3) continue;

                string f = cols[2].Trim();
                if (f.Length == 0 || excludedFields.Contains(f)) continue;

                counts.TryGetValue(f, out int c);
                counts[f] = c + 1;
            }
        }

        foreach (var kv in counts)
            if (kv.Value >= minWordsPerField) result.Add(kv.Key);

        result.Sort(StringComparer.Ordinal);   // 날짜 시드와 합쳐져 항상 같은 순서 → 같은 날 같은 결과
        return result;
    }

    private QuestData CreateQuest(QuestType type, System.Random rng, List<string> fields)
    {
        var q = new QuestData { type = type, target = 1 };
        switch (type)
        {
            case QuestType.Carve: q.target = rng.Next(carveCount.x, carveCount.y + 1); break;
            case QuestType.FindWord: q.target = rng.Next(findWordCount.x, findWordCount.y + 1); break;
            case QuestType.WordLength: q.param = rng.Next(wordLength.x, wordLength.y + 1).ToString(); break;
            case QuestType.ComboChain: q.target = comboTarget; break;
            case QuestType.FieldWords:
                q.target = fieldWordCount;
                q.param = fields[rng.Next(fields.Count)];
                break;
        }
        return q;
    }

    // ───────────────────────── 사건 보고 ─────────────────────────

    /// <summary>
    /// 게임에서 일어난 일을 알린다.
    ///  Carve         : 자모 조각 성공할 때마다 Report(Carve)
    ///  CarveAccuracy : 조각 성공 + 일치율이 기준 이상이면 Report(CarveAccuracy)
    ///  FindWord      : 새 단어를 찾았을 때 Report(FindWord)
    ///  BlowChips     : 불어서 조각이 날아갔을 때 Report(BlowChips)
    ///  ComboChain    : 콤보 연속 횟수가 바뀔 때 ReportMax(ComboChain, 현재 연속 횟수)
    ///  MakeDizzy     : 캐릭터가 Dizzy 에 들어갈 때 Report(MakeDizzy)
    ///  RegisterCustomWord : 나만의 단어 등록 시 Report(RegisterCustomWord)
    ///  단어 관련 퀘스트(StartsWith / WordLength / FieldWords)는 새 단어를 찾을 때 ReportWord(...) 한 번이면 된다.
    /// </summary>
    public void Report(QuestType type, int amount = 1)
    {
        if (!ready) return;
        EnsureToday();
        bool changed = false;
        foreach (var q in save.quests)
        {
            if (q.type != type || q.IsDone) continue;
            q.progress = Mathf.Min(q.target, q.progress + amount);
            changed = true;
        }
        if (changed) Changed();
    }

    /// <summary>콤보처럼 "연속 N번 달성" 퀘스트용. 현재 값이 더 크면 갱신.</summary>
    public void ReportMax(QuestType type, int value)
    {
        if (!ready) return;
        EnsureToday();
        bool changed = false;
        foreach (var q in save.quests)
        {
            if (q.type != type || q.IsDone) continue;
            int v = Mathf.Min(q.target, value);
            if (v > q.progress) { q.progress = v; changed = true; }
        }
        if (changed) Changed();
    }

    /// <summary>
    /// 새 단어를 찾았을 때 호출. fields 는 그 단어의 모든 뜻(줄)에 달린 전문 분야들 (없으면 null 또는 빈 목록).
    /// FindWord / StartsWith / WordLength / FieldWords 를 한 번에 처리한다.
    /// </summary>
    public void ReportWord(string word, IEnumerable<string> fields)
    {
        if (!ready || string.IsNullOrEmpty(word)) return;
        EnsureToday();

        string initial = GetInitial(word[0]);
        bool changed = false;

        foreach (var q in save.quests)
        {
            if (q.IsDone) continue;
            switch (q.type)
            {
                case QuestType.FindWord:
                    q.progress++; changed = true; break;

                case QuestType.StartsWith:
                    if (initial == q.param) { q.progress = q.target; changed = true; }
                    break;

                case QuestType.WordLength:
                    if (word.Length.ToString() == q.param) { q.progress = q.target; changed = true; }
                    break;

                case QuestType.FieldWords:
                    if (fields != null && ContainsField(fields, q.param)) { q.progress++; changed = true; }
                    break;
            }
            q.progress = Mathf.Min(q.progress, q.target);
        }
        if (changed) Changed();
    }

    private static bool ContainsField(IEnumerable<string> fields, string target)
    {
        foreach (var f in fields)
            if (f == target) return true;
        return false;
    }

    /// <summary>조각 성공 시 호출. accuracy 는 0~100 (일치율).</summary>
    public void ReportCarve(float accuracy)
    {
        Report(QuestType.Carve);
        if (accuracy >= accuracyThreshold) Report(QuestType.CarveAccuracy);
    }

    // ───────────────────────── 보상 ─────────────────────────

    /// <summary>완료한 퀘스트의 보상 수령. 성공하면 true.</summary>
    public bool Claim(int index)
    {
        if (!ready) return false;
        if (index < 0 || index >= save.quests.Count) return false;
        var q = save.quests[index];
        if (!q.IsDone || q.claimed) return false;

        q.claimed = true;
        JamoInventory.Instance.AddInk(inkReward);   // 잉크 지급
        Changed();
        OnRewardClaimed?.Invoke(inkReward);         // UI 연출 등 추가 반응이 필요할 때
        return true;
    }

    // ───────────────────────── 표시용 ─────────────────────────

    public static string Describe(QuestData q)
    {
        switch (q.type)
        {
            case QuestType.Attendance: return "오늘 첫 접속";
            case QuestType.StartsWith: return $"'{q.param}'으로 시작하는 단어 찾기";
            case QuestType.Carve: return $"자모 {q.target}개 조각하기";
            case QuestType.FindWord: return $"새 단어 {q.target}개 찾기";
            case QuestType.CarveAccuracy: return "일치율 90% 이상으로 조각 성공하기";
            case QuestType.BlowChips: return "후~ 불어서 나무 조각 날리기";
            case QuestType.WordLength: return $"{q.param}글자 단어 찾기";
            case QuestType.ComboChain: return $"끝말잇기 콤보 {q.target}연속 달성하기";
            case QuestType.MakeDizzy: return "캐릭터 어지럽게 만들기";
            case QuestType.FieldWords: return $"{q.param} 분야 단어 {q.target}개 찾기";
            case QuestType.RegisterCustomWord: return "나만의 단어 등록하기";
        }
        return "";
    }

    // 한글 음절의 초성 (한글이 아니면 그대로)
    public static string GetInitial(char c)
    {
        if (c >= 0xAC00 && c <= 0xD7A3)
            return Initials[(c - 0xAC00) / 588].ToString();
        return c.ToString();
    }

    // ───────────────────────── 테스트용 (Inspector 의 컴포넌트 톱니 메뉴에서 실행) ─────────────────────────

    [ContextMenu("테스트: 퀘스트 1개 진행")]
    private void Test_ProgressOne()
    {
        foreach (var q in save.quests)
            if (!q.IsDone) { q.progress++; break; }
        Changed();
    }

    [ContextMenu("테스트: 전부 완료")]
    private void Test_CompleteAll()
    {
        foreach (var q in save.quests) q.progress = q.target;
        Changed();
    }

    [ContextMenu("테스트: 퀘스트 다시 생성(진행도/수령 초기화)")]
    private void Test_Reset()
    {
        Generate(TodayKey());
        Changed();
    }

    // ───────────────────────── 저장 / 불러오기 ─────────────────────────

    private void Changed()
    {
        Save();
        OnQuestsChanged?.Invoke();
    }

    private void Save()
    {
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(save)); }
        catch (Exception e) { Debug.LogWarning($"[Quest] 저장 실패: {e.Message}"); }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(SavePath)) return;
            var loaded = JsonUtility.FromJson<QuestSave>(File.ReadAllText(SavePath));
            if (loaded != null && loaded.quests != null) save = loaded;
        }
        catch (Exception e) { Debug.LogWarning($"[Quest] 불러오기 실패: {e.Message}"); }
    }
}