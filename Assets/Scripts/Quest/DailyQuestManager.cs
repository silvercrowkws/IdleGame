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
    CarveAccuracy,      // A 등급 이상으로 조각 성공하기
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
    public int seed;                                      // 이 퀘스트를 만든 시드 (날짜 × 100 + 번호)
    public bool bonusClaimed;                             // 올클리어 보상을 받았는지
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

    [Header("현재 퀘스트 시드 (확인용, 수정 불가)")]
    [SerializeField, ReadOnly] private int currentSeed;

    [Header("퀘스트 수")]
    [SerializeField] private int randomQuestCount = 3;   // 고정 2개 + 랜덤 3개 = 5개

    [Header("랜덤 값 범위 (min 이상 max 이하)")]
    [SerializeField] private Vector2Int carveCount = new Vector2Int(1, 3);
    [SerializeField] private Vector2Int findWordCount = new Vector2Int(3, 5);
    [SerializeField] private Vector2Int wordLength = new Vector2Int(1, 4);
    [SerializeField] private int comboTarget = 3;
    [SerializeField] private int fieldWordCount = 1;
    [SerializeField] private Vector2Int blowChipCount = new Vector2Int(20, 40);   // 불어서 날릴 나무 조각 수

    [Header("전문 분야 (사전 파일에서 자동 수집)")]
    [Tooltip("Resources 폴더의 사전 파일 이름 (확장자 제외). 탭 구분: 단어 / 유형 / 전문 분야 / 뜻")]
    [SerializeField] private string dictionaryResource = "words";
    [Tooltip("퀘스트에서 제외할 분야 값")]
    [SerializeField] private List<string> excludedFields = new List<string> { "없음" };
    [Tooltip("항목(줄)이 이 수 이상인 분야만 퀘스트 후보로 사용 (너무 적으면 달성이 어려움)")]
    [SerializeField] private int minWordsPerField = 50;

    [Header("보상")]
    [SerializeField] private int inkReward = 10;
    [Tooltip("퀘스트를 전부 완료했을 때 받는 포인트")]
    [SerializeField] private int allClearPoints = 100;

    // 상태가 바뀔 때마다 (UI 갱신용)
    public event Action OnQuestsChanged;
    // 보상을 받을 때 (잉크 지급 연결용): 지급량
    public event Action<int> OnRewardClaimed;
    // 올클리어 보상을 받을 때: 지급한 포인트
    public event Action<int> OnBonusClaimed;

    public IReadOnlyList<QuestData> Quests => save.quests;
    public int InkReward => inkReward;
    public int AllClearPoints => allClearPoints;
    public bool BonusClaimed => save.bonusClaimed;

    /// <summary>오늘의 퀘스트를 전부 완료했는지 (보상 수령 여부와 무관)</summary>
    public bool AllCompleted
    {
        get
        {
            if (save.quests.Count == 0) return false;
            foreach (var q in save.quests) if (!q.IsDone) return false;
            return true;
        }
    }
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

    // variant: 0~99. 평소에는 0(같은 날엔 같은 퀘스트), 테스트 메뉴에서만 다른 값으로 다른 조합을 뽑는다.
    private void Generate(string dateKey, int variant = 0)
    {
        save = new QuestSave { date = dateKey };

        // 날짜로 시드를 고정 → 같은 날엔 같은 퀘스트 (저장 파일을 지워도 동일)
        save.seed = int.Parse(dateKey) * 100 + variant;
        currentSeed = save.seed;
        var rng = new System.Random(save.seed);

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
            case QuestType.BlowChips: q.target = rng.Next(blowChipCount.x, blowChipCount.y + 1); break;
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
    ///  CarveAccuracy : 조각 성공 + 등급이 A 이상이면 Report(CarveAccuracy)
    ///  FindWord      : 새 단어를 찾았을 때 Report(FindWord)
    ///  BlowChips     : 바람에 날린 나무 조각이 판 밖으로 사라질 때 Report(BlowChips, 개수)
    ///  ComboChain    : 끝말잇기 성공 시 Report(ComboChain), 끊기면 BreakChain()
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

    /// <summary>조각 성공 시 호출. grade 는 "S", "A", "B" ... (A 이상이면 CarveAccuracy 진행)</summary>
    public void ReportCarve(string grade)
    {
        Report(QuestType.Carve);
        if (grade == "S" || grade == "A") Report(QuestType.CarveAccuracy);
    }

    /// <summary>
    /// 끝말잇기가 끊겼을 때 호출. 아직 완료하지 못한 ComboChain 퀘스트의 연속 횟수를 0으로 되돌린다.
    /// (이어졌을 때는 Report(ComboChain) 으로 1씩 올린다. 퀘스트 이전에 쌓인 콤보는 세지 않는다.)
    /// </summary>
    public void BreakChain()
    {
        if (!ready) return;
        bool changed = false;
        foreach (var q in save.quests)
        {
            if (q.type != QuestType.ComboChain || q.IsDone || q.progress == 0) continue;
            q.progress = 0;
            changed = true;
        }
        if (changed) Changed();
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

    /// <summary>
    /// 올클리어 보상(포인트) 수령. 아직 못 받은 퀘스트 잉크도 같이 받는다. multiplier=2면 광고 보상 2배.
    /// </summary>
    /// <param name="multiplier"></param>
    /// <returns></returns>
    public bool ClaimBonus(int multiplier = 1)
    {
        if (!ready || save.bonusClaimed || !AllCompleted) return false;

        // 못 받은 퀘스트 잉크 보상을 한꺼번에 지급
        foreach (var q in save.quests)
        {
            if (!q.IsDone || q.claimed) continue;
            q.claimed = true;
            JamoInventory.Instance.AddInk(inkReward);
        }

        int points = allClearPoints * Mathf.Max(1, multiplier);
        save.bonusClaimed = true;
        JamoInventory.Instance.AddPoints(points);
        JamoInventory.Instance.Save();   // 잉크·포인트 함께 저장
        Changed();                       // 목록이 "수령 완료"로 바뀜
        OnBonusClaimed?.Invoke(points);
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
            case QuestType.CarveAccuracy: return "A 등급 이상으로 조각 성공하기";
            case QuestType.BlowChips: return $"후~ 불어서 나무 조각 {q.target}개 날리기";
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

    /// <summary>
    /// 테스트용: 퀘스트 한 칸을 다른 퀘스트로 바꾼다 (진행도/수령 초기화).
    /// index 가 음수이면 마지막 칸. 바꿨으면 true.
    /// </summary>
    public bool ReplaceQuest(int index, QuestType type, int target, string param = null)
    {
        if (!ready || save.quests.Count == 0) return false;
        if (index < 0) index = save.quests.Count - 1;
        if (index >= save.quests.Count) return false;

        save.quests[index] = new QuestData { type = type, target = target, progress = 0, claimed = false, param = param };
        Changed();
        return true;
    }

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
        Generate(TodayKey(), UnityEngine.Random.Range(0, 100));   // 테스트: 매번 다른 조합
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
            if (loaded != null && loaded.quests != null)
            {
                save = loaded;
                // 시드가 기록되기 전에 저장된 파일: 날짜 기준 기본 시드로 표시
                if (save.seed == 0 && int.TryParse(save.date, out int d)) save.seed = d * 100;
                currentSeed = save.seed;
            }
        }
        catch (Exception e) { Debug.LogWarning($"[Quest] 불러오기 실패: {e.Message}"); }
    }

    public void ResetAll()
    {
        try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch { }
        Generate(TodayKey());   // 오늘 퀘스트를 처음 상태로 새로 만듦 (진행도·수령·올클리어 보상 초기화)
        Changed();
        Debug.Log("퀘스트를 초기화했습니다.");
    }
}