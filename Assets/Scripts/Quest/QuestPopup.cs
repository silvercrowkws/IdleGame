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
[RequireComponent(typeof(AudioSource))]
public class QuestPopup : MonoBehaviour
{
    [SerializeField] private GameObject root;            // 켜고 끌 오브젝트 (보통 이 오브젝트의 Panel/Dim 묶음)
    [SerializeField] private Transform listRoot;
    [SerializeField] private QuestRowUI rowPrefab;
    [SerializeField] private TMP_Text resetText;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button dimCloseButton;      // 선택: 배경을 눌러 닫기

    [Header("올클리어 보상 (하단 버튼)")]
    [SerializeField] private Button bonusButton;
    [SerializeField] private TMP_Text bonusLabel;
    [SerializeField] private CanvasGroup bonusGroup;     // 버튼에 붙인 Canvas Group (반투명 표현용)
    [SerializeField, Range(0f, 1f)] private float inactiveAlpha = 0.4f;

    [Header("효과음")]
    [SerializeField] private AudioClip claimClip;        // 퀘스트 보상 수령 (띠링~)
    [SerializeField] private AudioClip bonusClip;        // 올클리어 보상 수령
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.8f;
    private AudioSource sfx;

    private readonly List<QuestRowUI> rows = new List<QuestRowUI>();
    private float nextTimerUpdate;
    private bool subscribed;

    public bool IsOpen => root != null && root.activeSelf;

    private void Awake()
    {
        sfx = GetComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.loop = false;

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (dimCloseButton != null) dimCloseButton.onClick.AddListener(Close);
        if (bonusButton != null) bonusButton.onClick.AddListener(OnBonusClicked);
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

    private DailyQuestManager subscribedMgr;

    private void Subscribe(bool on)
    {
        if (on)
        {
            if (subscribed) return;
            subscribedMgr = DailyQuestManager.Instance;
            if (subscribedMgr == null) return;
            subscribedMgr.OnQuestsChanged += Refresh;
            subscribed = true;
        }
        else
        {
            // 종료 중에 Instance 를 다시 부르면 경고가 나므로, 구독할 때 저장해 둔 참조를 쓴다
            if (!subscribed) return;
            if (subscribedMgr != null) subscribedMgr.OnQuestsChanged -= Refresh;
            subscribedMgr = null;
            subscribed = false;
        }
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
            rows[i].Setup(quests[i], mgr.InkReward, () => { if (mgr.Claim(index)) PlaySfx(claimClip); });
        }

        RefreshBonus(mgr);
    }

    private void OnBonusClicked()
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr != null && mgr.ClaimBonus())   // 성공하면 OnQuestsChanged 로 Refresh 가 다시 불린다
            PlaySfx(bonusClip);
    }

    private void PlaySfx(AudioClip clip)
    {
        if (clip != null && sfx != null) sfx.PlayOneShot(clip, sfxVolume * SoundSettings.Sfx);
    }

    // 하단 올클리어 버튼: 전부 완료 전엔 반투명 + 클릭 불가, 완료하면 활성화, 받으면 "수령 완료"
    private void RefreshBonus(DailyQuestManager mgr)
    {
        if (bonusButton == null) return;

        bool claimed = mgr.BonusClaimed;
        bool canClaim = mgr.AllCompleted && !claimed;

        bonusButton.interactable = canClaim;
        if (bonusGroup != null) bonusGroup.alpha = canClaim ? 1f : inactiveAlpha;

        if (bonusLabel != null)
        {
            if (claimed) bonusLabel.text = "전부 완료 보상 수령 완료";
            else if (canClaim) bonusLabel.text = $"전부 완료! 포인트 +{mgr.AllClearPoints} 받기";
            else bonusLabel.text = $"전부 완료 보상  포인트 +{mgr.AllClearPoints}";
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