using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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

    public TutorialStep(string id, string text, string targetId = null, bool showNext = true, string waitEvent = null,
                        Action onEnter = null, Action onExit = null, bool freeInput = false, Func<string> textFunc = null,
                        bool checkpoint = false, string rewindEvent = null,
                        string jumpEvent = null, string jumpTo = null, string[] blockIds = null)
    {
        this.id = id; this.text = text; this.targetId = targetId; this.showNext = showNext;
        this.waitEvent = waitEvent; this.onEnter = onEnter; this.onExit = onExit;
        this.freeInput = freeInput; this.textFunc = textFunc;
        this.checkpoint = checkpoint; this.rewindEvent = rewindEvent;
        this.jumpEvent = jumpEvent; this.jumpTo = jumpTo; this.blockIds = blockIds;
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
    private readonly List<RectTransform> blockBuf = new List<RectTransform>();

    private List<TutorialStep> BuildSteps()
    {
        return new List<TutorialStep>
        {
            // ----- 1. 방치 시스템 설명 -----
            new TutorialStep("b_idle",
                "각수가 공방에서 열심히 일하고 있어요.\n<color=#E0B040>다음 자모</color> 시간이 되면 자모와 잉크를 하나씩 만들어 줘요. 자리를 비워도 계속 일한답니다!",
                targetId: "idle_timer", showNext: true, checkpoint: true),

            // ----- 2. 공방으로 이동 → ㄱ 조각 → 불기 -----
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
                "첫 자모를 만들었어요! 이렇게 모은 자모로 다음엔 단어를 만들어 볼게요.",
                showNext: true, checkpoint: true),
        };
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

        s.onEnter?.Invoke();
        ShowCurrent();
    }

    // 현재 단계의 말풍선을 (다시) 보여 준다. onEnter 는 다시 부르지 않는다
    private void ShowCurrent()
    {
        var s = Current;
        if (s == null) return;
        string text = s.textFunc != null ? s.textFunc() : s.text;
        overlay.Show(text, TutorialTarget.Find(s.targetId), s.showNext, !s.freeInput);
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
        if (s.blockIds != null)
        {
            blockBuf.Clear();
            foreach (var id in s.blockIds) { var b = TutorialTarget.Find(id); if (b != null) blockBuf.Add(b); }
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
        PlayerPrefs.SetInt(KeyDone, 1);
        PlayerPrefs.DeleteKey(KeyStep);
        PlayerPrefs.Save();
        overlay.Hide();
    }

    // ======================================================================
    //  처음부터 다시
    // ======================================================================
    /// <summary> 설정의 "튜토리얼 다시 보기"나 전체 초기화에서 부른다 </summary>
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

    [ContextMenu("테스트: 튜토리얼 처음부터")]
    private void DebugRestart() { if (Application.isPlaying) Restart(); }
}