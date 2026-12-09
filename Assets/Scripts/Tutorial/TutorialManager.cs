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

    public TutorialStep(string id, string text, string targetId = null, bool showNext = true, string waitEvent = null,
                        Action onEnter = null, Action onExit = null)
    {
        this.id = id; this.text = text; this.targetId = targetId; this.showNext = showNext;
        this.waitEvent = waitEvent; this.onEnter = onEnter; this.onExit = onExit;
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
        if (overlay == null) overlay = GetComponentInChildren<TutorialOverlay>(true);   // 추가한 줄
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
        StartFrom(PlayerPrefs.GetString(KeyStep, ""));
    }

    // ======================================================================
    //  단계 목록  (이후 단계에서 여기에 실제 튜토리얼 단계를 채워 넣는다)
    // ======================================================================
    private List<TutorialStep> BuildSteps()
    {
        return new List<TutorialStep>
        {
            new TutorialStep("a_welcome", "[테스트] 말풍선이 잘 보이나요?\n글자가 한 글자씩 나오고, 누르면 한 번에 나와요.", showNext: true),
            new TutorialStep("a_workshop", "공방 버튼을 눌러 보세요.", targetId: "tab_workshop", showNext: false, waitEvent: "WorkshopOpened"),
            new TutorialStep("a_end", "[테스트] 끝! 구멍 안의 버튼만 눌리고 나머지는 막혀 있었어요.", showNext: true),
        };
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
        if (s != null && !s.showNext && s.waitEvent == evt) Next();
    }

    private TutorialStep Current => running && index >= 0 && index < steps.Count ? steps[index] : null;

    private void StartFrom(string stepId)
    {
        int i = string.IsNullOrEmpty(stepId) ? 0 : steps.FindIndex(s => s.id == stepId);
        if (i < 0) i = 0;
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
        overlay.Show(s.text, TutorialTarget.Find(s.targetId), s.showNext);
        retryTarget = s.targetId != null;
    }

    private bool retryTarget;

    private void Update()
    {
        // 강조할 칸이 아직 화면에 없으면(화면 전환 중) 나타날 때까지 계속 찾는다
        if (!running || !retryTarget) return;
        var s = Current;
        if (s == null) return;
        var t = TutorialTarget.Find(s.targetId);
        overlay.SetTarget(t);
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