using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary> 튜토리얼 한 단계 </summary>
public class TutorialStep
{
    public string id;
    public string text;
    public string targetId;       // 강조할 칸 (TutorialTarget 의 id). 없으면 화면 전체를 어둡게
    public bool showNext;         // "다음" 버튼으로 넘어가는 단계인지
    public string waitEvent;      // showNext 가 false 일 때 이 신호(TutorialManager.Notify)를 기다림
    public Action onEnter;        // 이 단계가 시작될 때 할 일 (자모 지급 등)
    public Action onExit;         // 이 단계가 끝날 때 할 일
    public bool freeInput;        // true 면 화면을 어둡게 막지 않고 말풍선만 보여 줌 (직접 조작하는 단계)
    public Func<string> textFunc; // 상황에 따라 글이 달라질 때 (null 이면 text 사용)
    public bool checkpoint;       // 앱을 껐다 켜거나 화면을 나갔을 때 돌아올 수 있는 지점
    public string rewindEvent;    // 이 신호가 오면 마지막 checkpoint 로 되돌아감 (예: 공방 나가기)
    public string jumpEvent;      // 이 신호가 오면 jumpTo 단계로 건너뜀 (예: 미리 조각을 끝내 버린 경우)
    public string jumpTo;
    public string[] blockIds;     // 자유 조작 단계에서 눌리지 않게 막을 칸들 (TutorialTarget 의 id)
    public float bubbleY = float.NaN;   // 말풍선 세로 위치 (화면 높이 비율, 0=가운데). NaN 이면 자동
    public bool hideSkip;               // true 면 이 단계에서 "건너뛰기" 버튼을 숨김
    public string skipFlag;       // 이 기록이 이미 있으면 이 단계를 건너뜀 (한 번 끝낸 실습·지급을 다시 하지 않게)
    public bool targetNoClick;    // true 면 강조한 칸을 눌러도 반응하지 않게 막음 (설명만 하는 칸)
    public bool avoidKeypad;      // true 면 말풍선이 자모 키패드를 가리지 않게 키패드 위쪽에 둠
    public Func<bool> skipWhen;   // true 를 돌려주면 이 단계를 건너뜀
    public bool skipIfMissing;    // 강조할 칸이 지금 화면에 없으면 이 단계를 건너뜀 (이미 그 화면을 벗어난 경우)

    public TutorialStep(string id, string text, string targetId = null, bool showNext = true, string waitEvent = null,
                        Action onEnter = null, Action onExit = null, bool freeInput = false, Func<string> textFunc = null,
                        bool checkpoint = false, string rewindEvent = null,
                        string jumpEvent = null, string jumpTo = null, string[] blockIds = null, bool skipIfMissing = false,
                        float bubbleY = float.NaN, bool hideSkip = false,
                        string skipFlag = null, bool targetNoClick = false,
                        Func<bool> skipWhen = null, bool avoidKeypad = false)
    {
        this.id = id; this.text = text; this.targetId = targetId; this.showNext = showNext;
        this.waitEvent = waitEvent; this.onEnter = onEnter; this.onExit = onExit;
        this.freeInput = freeInput; this.textFunc = textFunc;
        this.checkpoint = checkpoint; this.rewindEvent = rewindEvent;
        this.jumpEvent = jumpEvent; this.jumpTo = jumpTo; this.blockIds = blockIds; this.skipIfMissing = skipIfMissing;
        this.bubbleY = bubbleY; this.hideSkip = hideSkip;
        this.skipFlag = skipFlag; this.targetNoClick = targetNoClick; this.skipWhen = skipWhen; this.avoidKeypad = avoidKeypad;
    }
}

/// <summary>
/// 첫 실행 튜토리얼 진행. 단계 목록을 순서대로 보여 주고, 진행 단계를 저장한다.
/// 다른 스크립트에서는 TutorialManager.Notify("이벤트이름") 한 줄로 신호를 보낸다.
/// </summary>
public class TutorialManager : MonoBehaviour
{
    [SerializeField] private TutorialOverlay overlay;
    [SerializeField] private bool autoStart = true;
    [SerializeField] private float startDelay = 1.0f;

    private const string KeyDone = "tutorial_done";
    private const string FlagPrefix = "tutorial_flag_";

    // 이 신호가 오면 "그 실습을 끝냈다"고 기록한다 (다시 시작해도 같은 지급·실습을 반복하지 않음)
    private static readonly Dictionary<string, string> FlagEvents = new Dictionary<string, string>
    {
        { "WordFound:바다", "word" }, { "MyDictRegistered", "dict" }, { "BoxBought", "box" },
    };
    private static readonly string[] AllFlags = { "word", "dict", "box" };

    private static bool HasFlag(string f) => PlayerPrefs.GetInt(FlagPrefix + f, 0) == 1;
    private static void SetFlag(string f) { PlayerPrefs.SetInt(FlagPrefix + f, 1); PlayerPrefs.Save(); }
    private const string KeyStep = "tutorial_step";

    public static TutorialManager Instance { get; private set; }
    public static bool IsRunning => Instance != null && Instance.running;

    private List<TutorialStep> steps;
    private int index = -1;
    private bool running;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        if (overlay == null) overlay = GetComponentInChildren<TutorialOverlay>(true);
        steps = BuildSteps();
        overlay.NextClicked += OnNext;
        overlay.SkipClicked += Finish;
        overlay.Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private IEnumerator Start()
    {
        if (!autoStart || PlayerPrefs.GetInt(KeyDone, 0) == 1) yield break;
        yield return new WaitForSecondsRealtime(startDelay);
        while (IdlePopup.IsBlocking) yield return null;   // 자리 비움 보고 팝업이 닫힐 때까지 기다림
        StartFrom(PlayerPrefs.GetString(KeyStep, ""));
    }

    // ======================================================================
    //  단계 목록  (이후 단계에서 여기에 실제 튜토리얼 단계를 채워 넣는다)
    // ======================================================================
    // 조각하는 동안 눌리면 안 되는 버튼 (뒤로 / 공방 나가기)
    private static readonly string[] CarveBlock = { "carve_back", "workshop_exit" };
    private static readonly string[] TypesetBlock = { "typeset_exit" };
    private static readonly string[] DictBlock = { "mydict_exit" };
    private static readonly string[] DictPopupBlock = { "mypopup_delete", "mypopup_edit" };
    private readonly List<RectTransform> blockBuf = new List<RectTransform>();

    // 이미 '글샘'이 나만의 사전에 있으면(직접 등록했거나 예전 기록이 남은 경우) 등록 실습은 할 수 없으니 건너뜀
    private static bool DictExists()
    {
        return MyDictionary.Instance != null && MyDictionary.Instance.Has("글샘");
    }

    private List<TutorialStep> BuildSteps()
    {
        return new List<TutorialStep>
        {
            // ===== 0. 소개 =====
            new TutorialStep("b_intro1",
                "어서 오세요! 여기는 <color=#E0B040>집현전</color>이에요.",
                showNext: true, checkpoint: true),

            new TutorialStep("b_intro2",
                "저는 글자를 새기는 <color=#E0B040>각수</color>예요. 이곳에서 당신의 글자 만들기를 도와드릴게요.",
                showNext: true),

            new TutorialStep("b_intro3",
                "집현전은 글을 만들고 모으는 곳이에요. 자모를 모아 <color=#E0B040>단어</color>를 만들고, 도감을 채워 가요.",
                showNext: true),

            new TutorialStep("b_intro4",
                "그럼 집현전을 간단히 소개해 드릴게요.",
                showNext: true),

            // ===== 1. 방치 시스템 =====
            new TutorialStep("b_idle",
                "저는 공방에서 열심히 글자를 새기고 있어요.\n<color=#E0B040>다음 자모</color> 시간이 되면 자모와 잉크를 하나씩 만들어 드려요.",
                targetId: "idle_timer", showNext: true, checkpoint: true),

            new TutorialStep("b_offline",
                "게임을 꺼 두어도 괜찮아요! 자리를 비운 동안에도 기본 <color=#E0B040>8시간</color>까지 쌓이고, 다시 켜면 얼마나 만들었는지 알려 드려요.\n상점에서 더 늘릴 수도 있어요.",
                showNext: true),

            // ===== 2. 공방: ㄱ 조각 + 불기 =====
            new TutorialStep("b_goWorkshop",
                "자모는 직접 조각할 수도 있어요.\n<color=#E0B040>공방</color> 버튼을 눌러 보세요.",
                targetId: "tab_workshop", showNext: false, waitEvent: "WorkshopOpened", checkpoint: true),

            new TutorialStep("b_pickG",
                "먼저 <color=#E0B040>ㄱ</color>을 골라 볼게요.",
                targetId: "glyph_ㄱ", showNext: false, waitEvent: "GlyphPicked:ㄱ", rewindEvent: "WorkshopExit"),

            new TutorialStep("b_carve",
                "손가락으로 글자 가이드를 따라 문질러서 파 보세요.",
                showNext: false, waitEvent: "CarveStroke", freeInput: true, rewindEvent: "WorkshopExit",
                jumpEvent: "Carved", jumpTo: "b_done", blockIds: CarveBlock),

            new TutorialStep("b_blow", "",
                showNext: true, waitEvent: "Blown", freeInput: true, rewindEvent: "WorkshopExit",
                jumpEvent: "Carved", jumpTo: "b_done", blockIds: CarveBlock,
                textFunc: () => MicIsOff()
                    ? "마이크가 꺼져있어요, 설정에서 켜면 불어서 조각을 날릴 수 있어요."
                    : "나무 부스러기가 쌓였죠? 마이크에 <color=#E0B040>후~</color> 하고 불면 부스러기가 날아가요! 불어 보세요."),

            new TutorialStep("b_finishCarve",
                "글자를 80% 이상 파고 <color=#E0B040>완료</color> 버튼을 눌러 보세요!",
                showNext: false, waitEvent: "Carved", freeInput: true, rewindEvent: "WorkshopExit", blockIds: CarveBlock),

            new TutorialStep("b_done",
                "이렇게 자모를 직접 조각해서 모을 수 있어요. 이제 모은 자모로 단어를 만들어 볼게요.",
                showNext: true, checkpoint: true),

            // ===== 3. 조판: 자모 지급 → 바다 만들기 =====
            new TutorialStep("c_exitWorkshop",
                "먼저 공방에서 나가 볼까요?\n<color=#E0B040>나가기</color> 버튼을 눌러 주세요.",
                targetId: "workshop_exit", showNext: false, waitEvent: "WorkshopExit",
                checkpoint: true, skipIfMissing: true),

            new TutorialStep("c_goTypeset",
                "이번엔 단어를 만들어 볼게요.\n<color=#E0B040>조판</color> 버튼을 눌러 주세요.",
                targetId: "tab_typeset", showNext: false, waitEvent: "TypesetOpened", checkpoint: true),

            new TutorialStep("c_grant",
                "처음이니까 자모를 몇 개 지급해 드릴게요!\n<color=#E0B040>ㅂ  ㅏ  ㄷ  ㅏ</color>를 받았어요.",
                showNext: true, rewindEvent: "TypesetExit", skipFlag: "word",
                onEnter: () => { GrantTutorialGlyphs(); SetTypesetLock("바다", "ㅂㅏㄷ"); }),

            new TutorialStep("c_rule",
                "자모를 눌러 글자를 만들고 <color=#E0B040>검색</color>하면, 사전에 있는 단어는 <color=#E0B040>도감</color>에 기록돼요.\n도감에는 <color=#E0B040>1~4글자</color> 단어만 기록할 수 있어요.",
                showNext: true, rewindEvent: "TypesetExit"),

            new TutorialStep("c_type",
                "<color=#E0B040>ㅂ → ㅏ → ㄷ → ㅏ</color> 순서로 눌러서 '바다'를 만들어 보세요.",
                showNext: false, waitEvent: "Typed:바다", freeInput: true, rewindEvent: "TypesetExit",
                blockIds: TypesetBlock, bubbleY: 0f, skipFlag: "word", avoidKeypad: true),

            new TutorialStep("c_search",
                "'바다'가 만들어졌어요! <color=#E0B040>검색</color> 버튼을 눌러 보세요.",
                targetId: "typeset_search", showNext: false, waitEvent: "WordFound:바다", rewindEvent: "TypesetExit",
                skipFlag: "word"),

            new TutorialStep("c_chain",
                "단어를 찾으면 잉크와 포인트를 받아요.\n여기 <color=#E0B040>이을 글자</color>로 시작하는 단어를 이으면 <color=#E0B040>끝말잇기 콤보</color> 보너스를 더 받아요!",
                targetId: "typeset_chain", showNext: true, hideSkip: true, skipIfMissing: true,
                onEnter: ClearTypesetLock),

            // ===== 4. 도감 =====
            new TutorialStep("c_exitTypeset",
                "조판에서 나가서 도감을 확인해 볼까요?\n<color=#E0B040>나가기</color> 버튼을 눌러 주세요.",
                targetId: "typeset_exit", showNext: false, waitEvent: "TypesetExit", checkpoint: true, skipIfMissing: true),

            new TutorialStep("c_goDex",
                "찾은 단어는 <color=#E0B040>도감</color>에 모여요. 도감 버튼을 눌러 보세요.",
                targetId: "tab_dex", showNext: false, waitEvent: "DexOpened", checkpoint: true),

            new TutorialStep("c_dex",
                "'바다'가 도감에 기록됐어요!\n단어를 눌러서 뜻을 확인해 보세요.",
                targetId: "dex_firstword", showNext: false, waitEvent: "DexWordOpened", skipIfMissing: true),

            new TutorialStep("c_dexPopup",
                "도감에서는 이렇게 단어의 뜻을 볼 수 있어요.\n단어를 모아 도감을 채워 가는 게 이 게임의 목표예요. 확인했으면 닫기를 눌러 주세요.",
                targetId: "dex_firstword", showNext: false, waitEvent: "DexWordClosed", freeInput: true, skipIfMissing: true),

            new TutorialStep("c_dexExit",
                "도감을 다 봤으면 <color=#E0B040>나가기</color>를 눌러 주세요.",
                targetId: "dex_exit", showNext: false, waitEvent: "DexExit", skipIfMissing: true),

            // ===== 5. 나만의 사전 =====
            new TutorialStep("d_goDict",
                "다음은 <color=#E0B040>나만의 사전</color>이에요. 버튼을 눌러 보세요.",
                targetId: "tab_mydict", showNext: false, waitEvent: "MyDictOpened", checkpoint: true),

            new TutorialStep("d_dict1",
                "사전에 없는 단어도 <color=#E0B040>직접 등록</color>할 수 있어요!\n나만의 단어와 뜻을 적어서 나만의 사전을 채워 보세요.",
                showNext: true),

            new TutorialStep("d_dict2",
                "뜻을 적을 때는 글자 수만큼 <color=#E0B040>잉크</color>를 써요.\n잉크는 방치로 자모가 만들어질 때, 단어를 찾을 때, 퀘스트를 완료할 때 모을 수 있어요.",
                showNext: true),

            new TutorialStep("d_dictNew",
                "하나 등록해 볼게요!\n<color=#E0B040>새 단어 만들기</color>를 눌러 보세요.",
                targetId: "mydict_new", showNext: false, waitEvent: "MyDictFormOpened", skipFlag: "dict", skipWhen: DictExists),

            new TutorialStep("d_dictGrant",
                "단어 이름은 <color=#E0B040>'글샘'</color>으로 해 볼게요.\n필요한 자모와 잉크를 드릴게요!",
                showNext: true, skipFlag: "dict", skipWhen: DictExists,
                onEnter: () => { GrantDictItems(); SetTypesetLock("글샘", "ㄱㅡㄹㅅㅐㅁ", "글이 솟아나는 샘"); }),

            new TutorialStep("d_dictType",
                "<color=#E0B040>ㄱ → ㅡ → ㄹ → ㅅ → ㅐ → ㅁ</color> 순서로 눌러서 '글샘'을 만들어 보세요.",
                showNext: false, waitEvent: "MyDictTyped:글샘", freeInput: true, blockIds: DictBlock,
                bubbleY: 0f, skipFlag: "dict", skipWhen: DictExists, jumpEvent: "MyDictRegistered", jumpTo: "d_dictDone", avoidKeypad: true),

            new TutorialStep("d_dictMeaning",
                "이번엔 <color=#E0B040>뜻</color>을 적어 보세요.\n<color=#E0B040>글이 솟아나는 샘</color>이라고 그대로 적어 주세요.",
                showNext: false, waitEvent: "MyDictReady", freeInput: true, blockIds: DictBlock, skipFlag: "dict", skipWhen: DictExists, bubbleY: -0.22f,
                jumpEvent: "MyDictRegistered", jumpTo: "d_dictDone"),

            new TutorialStep("d_dictRegister",
                "<color=#E0B040>등록</color> 버튼을 눌러 보세요.\n실수를 막으려고 <color=#E0B040>두 번</color> 눌러야 등록돼요.",
                targetId: "mydict_register", showNext: false, waitEvent: "MyDictRegistered", skipFlag: "dict", skipWhen: DictExists, bubbleY: -0.15f),

            new TutorialStep("d_dictCheck",
                "'글샘'이 나만의 사전에 등록됐어요!\n단어를 눌러서 내가 적은 뜻을 확인해 보세요.",
                targetId: "mydict_firstword", showNext: false, waitEvent: "MyWordOpened", skipIfMissing: true,
                onEnter: ClearTypesetLock),

            new TutorialStep("d_dictPopup",
                "내가 적은 뜻이 이렇게 보여요. 확인했으면 닫아 주세요.",
                targetId: "mydict_firstword", showNext: false, waitEvent: "MyWordClosed", freeInput: true, skipIfMissing: true,
                blockIds: DictPopupBlock, bubbleY: -0.15f),

            new TutorialStep("d_dictDone",
                "이렇게 사전에 없는 단어도 나만의 사전에 등록할 수 있어요!\n조판에서 사전에 없는 단어를 검색해도 <color=#E0B040>'나만의 사전에 등록'</color> 버튼이 나와요.",
                showNext: true, freeInput: true, blockIds: DictBlock, skipIfMissing: true, targetId: "mydict_exit",
                bubbleY: 0f, onEnter: ClearTypesetLock),

            new TutorialStep("d_dictExit",
                "<color=#E0B040>나가기</color>를 눌러 주세요.",
                targetId: "mydict_exit", showNext: false, waitEvent: "MyDictExit", skipIfMissing: true),

            // ===== 6. 상점 =====
            new TutorialStep("d_goShop",
                "마지막으로 <color=#E0B040>상점</color>에 가 볼게요.",
                targetId: "tab_shop", showNext: false, waitEvent: "ShopOpened", checkpoint: true),

            new TutorialStep("d_shop1",
                "상점에서는 포인트로 <color=#E0B040>업그레이드</color>를 사거나, <color=#E0B040>활자</color>와 <color=#E0B040>잉크</color>를 살 수 있어요.",
                showNext: true, rewindEvent: "ShopExit"),

            new TutorialStep("d_grant", "",
                showNext: true, rewindEvent: "ShopExit", skipFlag: "box",
                onEnter: GrantTutorialPoints,
                textFunc: () => grantedNow
                    ? "처음이니까 <color=#E0B040>80 P</color>를 드릴게요!"
                    : "활자 꾸러미를 살 포인트는 이미 드렸어요. 하나 사 볼까요?"),

            new TutorialStep("d_buy",
                "<color=#E0B040>활자 꾸러미</color>를 사 볼까요?\n무작위 자모가 한꺼번에 나와요!",
                targetId: "shop_box_row", showNext: false, waitEvent: "BoxBought", rewindEvent: "ShopExit", skipFlag: "box",
                onEnter: () => StartCoroutine(CenterNextFrame("shop_box_row"))),

            new TutorialStep("d_boxWait",
                "꾸러미에서 자모가 나왔어요!\n확인했으면 <color=#E0B040>확인</color> 버튼을 눌러 주세요.",
                targetId: "shop_exit", showNext: false, waitEvent: "BoxClosed", freeInput: true, skipIfMissing: true,
                jumpEvent: "ShopExit", jumpTo: "d_quest",
                skipWhen: () => !boxBoughtThisRun),   // 이번에 꾸러미를 산 경우에만 (다시 보기에서는 건너뜀)

            new TutorialStep("d_shopExit",
                "<color=#E0B040>나가기</color>를 눌러 주세요.",
                targetId: "shop_exit", showNext: false, waitEvent: "ShopExit", skipIfMissing: true),

            // ===== 7. 메인 화면: 퀘스트 / 도전 과제 / 설정 =====
            new TutorialStep("d_quest",
                "왼쪽의 <color=#E0B040>두루마리</color> 버튼에서 <color=#E0B040>일일 퀘스트</color>를 볼 수 있어요.\n매일 새 퀘스트가 열리고, 완료하면 보상을 받아요.",
                targetId: "quest_icon", showNext: true, checkpoint: true, targetNoClick: true),

            new TutorialStep("d_ach",
                "같은 곳에서 <color=#E0B040>도전 과제</color>도 볼 수 있어요.\n단계를 달성할 때마다 더 큰 포인트를 받아요.",
                targetId: "quest_icon", showNext: true, targetNoClick: true),

            new TutorialStep("d_settings",
                "그 위의 <color=#E0B040>톱니바퀴</color>는 설정이에요.\n소리와 진동을 바꾸고, 튜토리얼을 다시 볼 수도 있어요.",
                targetId: "settings_icon", showNext: true, targetNoClick: true),

            new TutorialStep("d_end",
                "준비 끝! 자모를 모아 단어를 만들고, 도감을 가득 채워 보세요.",
                showNext: true),
        };
    }

    // ---------- 상점 튜토리얼 보조 ----------
    private const string KeyGranted = "tutorial_points_granted";
    private const string KeyDictInk = "tutorial_dict_ink_granted";
    private const long TutorialPoints = 80;
    private static bool grantedNow;
    private static bool boxBoughtThisRun;   // 이번 튜토리얼에서 꾸러미를 샀는지

    // 처음 한 번만 80 P 지급 (다시 보기에서는 또 주지 않음)
    private static void GrantTutorialPoints()
    {
        grantedNow = PlayerPrefs.GetInt(KeyGranted, 0) == 0;
        if (!grantedNow) return;
        JamoInventory.Instance.AddPoints(TutorialPoints);
        JamoInventory.Instance.Save();
        PlayerPrefs.SetInt(KeyGranted, 1);
        PlayerPrefs.Save();
    }

    // "글샘" 등록에 필요한 자모(ㄱ ㅡ ㄹ ㅅ ㅐ ㅁ 각 1개)와 잉크를 채워 준다. 잉크는 처음 한 번만
    private static void GrantDictItems()
    {
        var inv = JamoInventory.Instance;
        foreach (char ch in "ㄱㅡㄹㅅㅐㅁ")
        {
            string g = ch.ToString();
            if (inv.Count(g) < 1) inv.Add(g, 1);
        }
        if (PlayerPrefs.GetInt(KeyDictInk, 0) == 0)
        {
            const long target = 30;
            if (inv.Ink < target) inv.AddInk(target - inv.Ink);
            PlayerPrefs.SetInt(KeyDictInk, 1);
            PlayerPrefs.Save();
        }
        inv.Save();
    }

    // 강조할 칸이 스크롤 목록 안에 있으면 화면 가운데로 스크롤
    private IEnumerator CenterNextFrame(string id)
    {
        yield return null;
        yield return null;
        RectTransform rt = TutorialTarget.Find(id);
        if (rt == null) yield break;
        var sr = rt.GetComponentInParent<ScrollRect>();
        if (sr == null || sr.content == null) yield break;

        Canvas.ForceUpdateCanvases();
        RectTransform vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector2 rowCenter = vp.InverseTransformPoint((c[0] + c[2]) * 0.5f);
        float dy = vp.rect.center.y - rowCenter.y;

        sr.StopMovement();
        sr.content.anchoredPosition += new Vector2(0f, dy);
        sr.verticalNormalizedPosition = Mathf.Clamp01(sr.verticalNormalizedPosition);
    }

    // ---------- 조판 튜토리얼 보조 ----------
    /// <summary> 튜토리얼 중 검색을 허용할 단어 (null 이면 제한 없음) </summary>
    public static string TypesetOnly { get; private set; }
    /// <summary> 튜토리얼 중 누를 수 있는 자모 (null 이면 제한 없음) </summary>
    public static string KeyFilter { get; private set; }
    public static event Action LockChanged;

    /// <summary> 튜토리얼 중 등록을 허용할 뜻 (null 이면 제한 없음) </summary>
    public static string MeaningOnly { get; private set; }

    private static void SetTypesetLock(string only, string keys, string meaning = null)
    {
        TypesetOnly = only; KeyFilter = keys; MeaningOnly = meaning;
        LockChanged?.Invoke();
    }

    private static void ClearTypesetLock() { SetTypesetLock(null, null, null); }

    /// <summary> 적은 뜻이 지정한 뜻과 같은지 (띄어쓰기까지 맞아야 함. 연속된 공백과 앞뒤 공백은 무시) </summary>
    public static bool MatchesMeaning(string typed)
    {
        if (MeaningOnly == null) return true;
        return Normalize(typed) == Normalize(MeaningOnly);
    }

    private static string Normalize(string t)
    {
        if (string.IsNullOrEmpty(t)) return "";
        var sb = new System.Text.StringBuilder();
        bool space = false;
        foreach (char c in t)
        {
            if (c == '\u200B') continue;
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // 바다에 필요한 자모(ㅂ 1, ㅏ 2, ㄷ 1)가 모자라면 채워 준다
    private static void GrantTutorialGlyphs()
    {
        var inv = JamoInventory.Instance;
        string[] g = { "ㅂ", "ㅏ", "ㄷ" };
        int[] need = { 1, 2, 1 };
        for (int i = 0; i < g.Length; i++)
        {
            int lack = need[i] - inv.Count(g[i]);
            if (lack > 0) inv.Add(g[i], lack);
        }
        inv.Save();
    }

    // 마이크를 못 쓰는 상태인지 (권한 없음, 또는 민감도 끄기)
    private static bool MicIsOff()
    {
        return !MicPermission.IsGranted || MicSettings.Sensitivity01 <= 0.001f;
    }

    // ======================================================================
    //  진행
    // ======================================================================
    public static void Notify(string evt)
    {
        if (Instance == null || !Instance.running) return;
        Instance.OnEvent(evt);
    }

    private void OnEvent(string evt)
    {
        if (FlagEvents.TryGetValue(evt, out string flag)) SetFlag(flag);
        if (evt == "BoxBought") boxBoughtThisRun = true;

        var s = Current;
        if (s == null) return;
        if (s.rewindEvent == evt) { Go(LastCheckpoint(index)); return; }   // 화면을 나갔으면 그 부분을 처음부터
        if (s.jumpEvent == evt && !string.IsNullOrEmpty(s.jumpTo))
        {
            int j = steps.FindIndex(x => x.id == s.jumpTo);
            if (j >= 0) { Go(j); return; }
        }
        if (s.waitEvent == evt) Next();   // "다음" 버튼이 있는 단계도, 신호가 먼저 오면 넘어감
    }

    private int LastCheckpoint(int from)
    {
        int i = Mathf.Clamp(from, 0, steps.Count - 1);
        while (i > 0 && !steps[i].checkpoint) i--;
        return i;
    }

    private TutorialStep Current => running && index >= 0 && index < steps.Count ? steps[index] : null;

    private void StartFrom(string stepId)
    {
        int i = string.IsNullOrEmpty(stepId) ? 0 : steps.FindIndex(s => s.id == stepId);
        if (i < 0) i = 0;
        i = LastCheckpoint(i);   // 중간 단계에서 껐으면 그 부분의 처음부터
        running = true;
        boxBoughtThisRun = false;
        index = -1;
        Go(i);
    }

    private void Go(int i)
    {
        index = i;
        if (index >= steps.Count) { Finish(); return; }

        var s = steps[index];
        PlayerPrefs.SetString(KeyStep, s.id);
        PlayerPrefs.Save();

        if (s.skipFlag != null && HasFlag(s.skipFlag)) { Go(index + 1); return; }
        if (s.skipWhen != null && s.skipWhen()) { Go(index + 1); return; }
        if (s.skipIfMissing && TutorialTarget.Find(s.targetId) == null) { Go(index + 1); return; }

        s.onEnter?.Invoke();
        ShowCurrent();
    }

    // 현재 단계의 말풍선을 (다시) 보여 준다. onEnter 는 다시 부르지 않는다
    private void ShowCurrent()
    {
        var s = Current;
        if (s == null) return;
        string text = s.textFunc != null ? s.textFunc() : s.text;
        overlay.SetBlockers(null);   // 앞 단계의 막을 걷어냄
        overlay.Show(text, TutorialTarget.Find(s.targetId), s.showNext, !s.freeInput, s.bubbleY, !s.hideSkip, s.avoidKeypad);
        retryTarget = s.targetId != null;
    }

    private bool retryTarget;

    private bool suspended;

    private void Update()
    {
        // 자리 비움 보고 같은 팝업이 떠 있는 동안에는 튜토리얼을 잠시 숨겼다가, 닫히면 현재 단계를 다시 보여 준다
        if (running && IdlePopup.IsBlocking != suspended)
        {
            suspended = IdlePopup.IsBlocking;
            if (suspended) overlay.Hide();
            else ShowCurrent();
        }
        if (suspended) return;

        var s = Current;
        if (!running || s == null) return;

        // 눌리면 안 되는 칸 막기 (칸이 화면에 나타나면 바로 막는다)
        if (s.blockIds != null || s.targetNoClick)
        {
            blockBuf.Clear();
            if (s.blockIds != null)
                foreach (var id in s.blockIds) { var b = TutorialTarget.Find(id); if (b != null) blockBuf.Add(b); }
            if (s.targetNoClick) { var t = TutorialTarget.Find(s.targetId); if (t != null) blockBuf.Add(t); }
            overlay.SetBlockers(blockBuf);
        }

        // 강조할 칸이 아직 화면에 없으면(화면 전환 중) 나타날 때까지 계속 찾는다
        if (!retryTarget) return;
        overlay.SetTarget(TutorialTarget.Find(s.targetId));
    }

    private void OnNext()
    {
        var s = Current;
        if (s != null && s.showNext) Next();
    }

    private void Next()
    {
        Current?.onExit?.Invoke();
        Go(index + 1);
    }

    private void Finish()
    {
        Current?.onExit?.Invoke();
        running = false;
        retryTarget = false;
        ClearTypesetLock();
        PlayerPrefs.SetInt(KeyDone, 1);
        PlayerPrefs.DeleteKey(KeyStep);
        PlayerPrefs.Save();
        overlay.Hide();
    }

    // ======================================================================
    //  처음부터 다시
    // ======================================================================
    /// <summary> 설정의 "튜토리얼 다시 보기"나 전체 초기화에서 부른다 </summary>
    /// <summary> 전체 초기화용: 튜토리얼 진행뿐 아니라 80 P 지급 기록도 지운다 </summary>
    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(KeyGranted);
        PlayerPrefs.DeleteKey(KeyDictInk);
        foreach (string f in AllFlags) PlayerPrefs.DeleteKey(FlagPrefix + f);
        ResetProgress();
    }

    public static void ResetProgress()
    {
        PlayerPrefs.DeleteKey(KeyDone);
        PlayerPrefs.DeleteKey(KeyStep);
        PlayerPrefs.Save();
    }

    public void Restart()
    {
        ResetProgress();
        StartFrom("");
    }

    /// <summary> 전체 초기화 직후: 지급·실습 기록까지 지우고 처음 하는 사람처럼 시작 </summary>
    public void StartFresh()
    {
        ResetAll();
        StartFrom("");
    }

    [ContextMenu("테스트: 처음 하는 사람처럼 (지급·실습 기록도 초기화)")]
    private void DebugFirstRun() { if (Application.isPlaying) { ResetAll(); StartFrom(""); } }

    [ContextMenu("테스트: 다시 보기 (지급·실습 기록 유지)")]
    private void DebugRestart() { if (Application.isPlaying) Restart(); }
}