using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 일일 퀘스트 팝업. 열려 있는 동안만 갱신한다.
///  QuestPopup (이 스크립트, 처음엔 비활성이어도 됨)
///   ├ Dim (Image, 반투명 검정, Raycast Target ON → 뒤쪽 클릭 차단, 누르면 닫기용 Button 추가 가능)
///   └ Panel
///       ├ TitleText, ResetText (TMP_Text)
///       ├ CloseButton (Button)
///       └ ListRoot (Vertical Layout Group) ← QuestRowUI 프리팹이 여기에 생성됨
/// </summary>
public class QuestPopup : MonoBehaviour
{
    [SerializeField] private GameObject root;            // 켜고 끌 오브젝트 (보통 이 오브젝트의 Panel/Dim 묶음)
    [SerializeField] private Transform listRoot;
    [SerializeField] private QuestRowUI rowPrefab;
    [SerializeField] private TMP_Text resetText;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button dimCloseButton;      // 선택: 배경을 눌러 닫기

    private readonly List<QuestRowUI> rows = new List<QuestRowUI>();
    private float nextTimerUpdate;
    private bool subscribed;

    public bool IsOpen => root != null && root.activeSelf;

    private void Awake()
    {
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (dimCloseButton != null) dimCloseButton.onClick.AddListener(Close);
    }

    public void Open()
    {
        root.SetActive(true);
        Subscribe(true);
        Refresh();
        UpdateResetText();
    }

    public void Close()
    {
        Subscribe(false);
        root.SetActive(false);
    }

    private void OnDisable() => Subscribe(false);

    private void Subscribe(bool on)
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr == null) return;

        if (on && !subscribed) { mgr.OnQuestsChanged += Refresh; subscribed = true; }
        else if (!on && subscribed) { mgr.OnQuestsChanged -= Refresh; subscribed = false; }
    }

    private void Update()
    {
        // 팝업이 열려 있을 때만 남은 시간을 1초마다 갱신
        if (!IsOpen) return;
        if (Time.unscaledTime < nextTimerUpdate) return;
        nextTimerUpdate = Time.unscaledTime + 1f;
        UpdateResetText();
    }

    private void Refresh()
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr == null || !IsOpen) return;

        var quests = mgr.Quests;

        // 줄이 모자라면 만들고, 남으면 숨긴다 (재사용)
        while (rows.Count < quests.Count)
            rows.Add(Instantiate(rowPrefab, listRoot));

        for (int i = 0; i < rows.Count; i++)
        {
            bool used = i < quests.Count;
            rows[i].gameObject.SetActive(used);
            if (!used) continue;

            int index = i;   // 클로저용 복사
            rows[i].Setup(quests[i], mgr.InkReward, () => mgr.Claim(index));
        }
    }

    private void UpdateResetText()
    {
        if (resetText == null) return;
        var mgr = DailyQuestManager.Instance;
        if (mgr == null || !mgr.IsReady) { resetText.text = ""; return; }

        TimeSpan t = DailyQuestManager.TimeUntilReset();
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        resetText.text = $"초기화까지 {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }
}