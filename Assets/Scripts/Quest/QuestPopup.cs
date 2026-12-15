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

    [Header("탭 (일일 퀘스트 / 도전 과제)")]
    [SerializeField] private Button dailyTabButton;
    [SerializeField] private Button achTabButton;
    [SerializeField] private Color tabSelectedColor = new Color(0.851f, 0.643f, 0.255f);   // D9A441
    [SerializeField] private Color tabNormalColor = new Color(0.227f, 0.165f, 0.118f);     // 3A2A1E
    [SerializeField] private Color tabSelectedText = new Color(0.169f, 0.106f, 0.055f);    // 2B1B0E
    [SerializeField] private Color tabNormalText = new Color(0.961f, 0.914f, 0.816f);      // F5E9D0

    [Header("목록 줄 높이 (한 화면에 몇 줄이 꽉 차게 보일지)")]
    [SerializeField] private RectTransform viewport;   // ListScroll > Viewport
    [SerializeField] private int visibleRows = 5;

    [Header("올클리어 보상 (하단 버튼)")]
    [SerializeField] private Button bonusButton;
    [SerializeField] private TMP_Text bonusLabel;
    [SerializeField] private CanvasGroup bonusGroup;     // 버튼에 붙인 Canvas Group (반투명 표현용)
    [SerializeField, Range(0f, 1f)] private float inactiveAlpha = 0.4f;

    [Header("올클리어 광고 2배 (오른쪽 버튼)")]
    [SerializeField] private Button bonusAdButton;
    [SerializeField] private TMP_Text bonusAdLabel;
    [SerializeField] private CanvasGroup bonusAdGroup;   // 광고 버튼의 Canvas Group (반투명용)
    [SerializeField] private float bonusGap = 16f;   // 두 버튼 사이 간격

    private bool bonusAdBusy;
    private float bonusAdMsgUntil, bonusAdTimer;
    private float bonusMinX, bonusMaxX, bonusOffMinX, bonusOffMaxX;   // 원래 한 개일 때의 가로 범위

    [Header("효과음")]
    [SerializeField] private AudioClip claimClip;        // 퀘스트 보상 수령 (띠링~)
    [SerializeField] private AudioClip bonusClip;        // 올클리어 보상 수령
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.8f;
    private AudioSource sfx;

    private enum Tab { Daily, Achievement }
    private Tab tab = Tab.Daily;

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

        if (bonusButton != null)
        {
            var br = (RectTransform)bonusButton.transform;
            bonusMinX = br.anchorMin.x; bonusMaxX = br.anchorMax.x;
            bonusOffMinX = br.offsetMin.x; bonusOffMaxX = br.offsetMax.x;
        }
        if (bonusAdButton != null) bonusAdButton.onClick.AddListener(OnBonusAdClicked);

        if (dailyTabButton != null) dailyTabButton.onClick.AddListener(() => SetTab(Tab.Daily));
        if (achTabButton != null) achTabButton.onClick.AddListener(() => SetTab(Tab.Achievement));
    }

    private void SetTab(Tab t)
    {
        tab = t;
        UpdateTabVisuals();
        Refresh();
        UpdateResetText();
    }

    private void UpdateTabVisuals()
    {
        Paint(dailyTabButton, tab == Tab.Daily);
        Paint(achTabButton, tab == Tab.Achievement);
        if (bonusButton != null) bonusButton.gameObject.SetActive(tab == Tab.Daily);
        if (bonusAdButton != null && tab != Tab.Daily) bonusAdButton.gameObject.SetActive(false);   // 추가
    }

    private void Paint(Button b, bool selected)
    {
        if (b == null) return;
        var img = b.GetComponent<Image>();
        if (img != null) img.color = selected ? tabSelectedColor : tabNormalColor;
        var label = b.GetComponentInChildren<TMP_Text>();
        if (label != null) label.color = selected ? tabSelectedText : tabNormalText;
    }

    public void Open()
    {
        root.SetActive(true);
        Subscribe(true);
        tab = Tab.Daily;          // 열 때는 항상 일일 퀘스트부터
        UpdateTabVisuals();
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
    private AchievementManager subscribedAch;

    private void Subscribe(bool on)
    {
        if (on)
        {
            if (subscribed) return;
            subscribedMgr = DailyQuestManager.Instance;
            if (subscribedMgr == null) return;
            subscribedMgr.OnQuestsChanged += Refresh;
            subscribedAch = AchievementManager.Instance;
            if (subscribedAch != null) subscribedAch.OnChanged += Refresh;
            subscribed = true;
        }
        else
        {
            // 종료 중에 Instance 를 다시 부르면 경고가 나므로, 구독할 때 저장해 둔 참조를 쓴다
            if (!subscribed) return;
            if (subscribedMgr != null) subscribedMgr.OnQuestsChanged -= Refresh;
            if (subscribedAch != null) subscribedAch.OnChanged -= Refresh;
            subscribedMgr = null;
            subscribedAch = null;
            subscribed = false;
        }
    }

    private void Update()
    {
        if (!IsOpen) return;

        // 광고 준비 상태: 0.3초마다 (1초 타이머보다 위에 있어야 함)
        bonusAdTimer -= Time.unscaledDeltaTime;
        if (bonusAdTimer <= 0f && tab == Tab.Daily && DailyQuestManager.Instance != null)
        {
            bonusAdTimer = 0.3f;
            RefreshBonusAd(DailyQuestManager.Instance);
        }

        // 팝업이 열려 있을 때만 남은 시간을 1초마다 갱신
        if (Time.unscaledTime < nextTimerUpdate) return;
        nextTimerUpdate = Time.unscaledTime + 1f;
        UpdateResetText();
        if (tab == Tab.Achievement) RefreshAchievements();
    }

    private void Refresh()
    {
        if (!IsOpen) return;
        if (tab == Tab.Achievement) { RefreshAchievements(); return; }
        RefreshDaily();
    }

    // 보이는 영역 높이를 visibleRows 줄이 꽉 채우도록 줄 높이를 맞춘다 (줄이 더 많으면 스크롤)
    private void FitRows()
    {
        if (viewport == null || visibleRows <= 0) return;
        Canvas.ForceUpdateCanvases();

        var vlg = listRoot.GetComponent<VerticalLayoutGroup>();
        float spacing = vlg != null ? vlg.spacing : 0f;
        float pad = vlg != null ? vlg.padding.vertical : 0f;
        float h = (viewport.rect.height - pad - spacing * (visibleRows - 1)) / visibleRows;
        if (h < 60f) return;

        foreach (var r in rows)
        {
            var le = r.GetComponent<LayoutElement>();
            if (le == null) le = r.gameObject.AddComponent<LayoutElement>();
            le.minHeight = h;
            le.preferredHeight = h;
        }
    }

    private void RefreshAchievements()
    {
        var ach = AchievementManager.Instance;
        if (ach == null) return;

        var defs = AchievementManager.Defs;
        while (rows.Count < defs.Length)
            rows.Add(Instantiate(rowPrefab, listRoot));

        for (int i = 0; i < rows.Count; i++)
        {
            bool used = i < defs.Length;
            rows[i].gameObject.SetActive(used);
            if (!used) continue;

            var def = defs[i];
            var info = ach.Info(def);
            rows[i].SetupGeneric(info.desc, info.progress, info.target, info.allDone, $"포인트 +{info.reward}",
                () => { if (ach.Claim(def)) PlaySfx(claimClip); });
        }

        FitRows();
        UpdateResetText();
    }

    private void RefreshDaily()
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr == null) return;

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

        FitRows();
        RefreshBonus(mgr);
    }

    private void OnBonusClicked()
    {
        var mgr = DailyQuestManager.Instance;
        int mul = AdManager.AdsRemoved ? 2 : 1;
        if (mgr != null && mgr.ClaimBonus(mul))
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
        bool adMode = !claimed && bonusAdButton != null && !AdManager.AdsRemoved;   // 수령 전엔 두 버튼 모두 표시
        int basePts = mgr.AllClearPoints;

        bonusButton.interactable = canClaim;
        if (bonusGroup != null) bonusGroup.alpha = canClaim ? 1f : inactiveAlpha;
        if (bonusAdGroup != null) bonusAdGroup.alpha = canClaim ? 1f : inactiveAlpha;
        if (bonusAdButton != null) bonusAdButton.gameObject.SetActive(adMode);
        LayoutBonus(adMode);

        if (bonusLabel != null)
        {
            if (claimed) bonusLabel.text = "전부 완료 보상 수령 완료";
            else if (AdManager.AdsRemoved) bonusLabel.text = canClaim ? $"전부 완료! 포인트 +{basePts * 2} 받기" : $"전부 완료 보상  포인트 +{basePts * 2}";
            else if (adMode) bonusLabel.text = canClaim ? $"포인트 +{basePts} 받기" : $"전부 완료 보상 +{basePts}";
            else bonusLabel.text = canClaim ? $"전부 완료! 포인트 +{basePts} 받기" : $"전부 완료 보상  포인트 +{basePts}";
        }
        RefreshBonusAd(mgr);
    }

    // 광고 버튼이 있으면 원래 버튼 자리를 반으로 나눠 좌우로, 없으면 원래대로
    private void LayoutBonus(bool withAd)
    {
        var b = (RectTransform)bonusButton.transform;

        if (!withAd || bonusAdButton == null)
        {
            SetBonusX(b, bonusMinX, bonusMaxX, bonusOffMinX, bonusOffMaxX);
            return;
        }

        var a = (RectTransform)bonusAdButton.transform;
        float mid = (bonusMinX + bonusMaxX) * 0.5f;
        SetBonusX(b, bonusMinX, mid, bonusOffMinX, -bonusGap * 0.5f);
        SetBonusX(a, mid, bonusMaxX, bonusGap * 0.5f, bonusOffMaxX);
    }

    private static void SetBonusX(RectTransform r, float minX, float maxX, float offMin, float offMax)
    {
        r.anchorMin = new Vector2(minX, r.anchorMin.y);
        r.anchorMax = new Vector2(maxX, r.anchorMax.y);
        r.offsetMin = new Vector2(offMin, r.offsetMin.y);
        r.offsetMax = new Vector2(offMax, r.offsetMax.y);
    }

    private void RefreshBonusAd(DailyQuestManager mgr)
    {
        if (bonusAdButton == null || !bonusAdButton.gameObject.activeSelf || bonusAdLabel == null) return;
        if (Time.unscaledTime < bonusAdMsgUntil) return;

        bool canClaim = mgr.AllCompleted && !mgr.BonusClaimed;
        bool ready = AdManager.Instance != null && AdManager.Instance.IsReady;
        bonusAdButton.interactable = canClaim && ready && !bonusAdBusy;

        if (!canClaim) bonusAdLabel.text = $"광고 보고 포인트 +{mgr.AllClearPoints * 2}";
        else bonusAdLabel.text = ready ? $"광고 보고 포인트 +{mgr.AllClearPoints * 2} 받기" : "광고 준비 중";
    }

    private void OnBonusAdClicked()
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr == null || bonusAdBusy || AdManager.Instance == null) return;
        if (!mgr.AllCompleted || mgr.BonusClaimed) return;

        bonusAdBusy = true;
        bonusAdButton.interactable = false;

        AdManager.Instance.ShowRewarded(
            () =>
            {
                bonusAdBusy = false;
                if (mgr.ClaimBonus(2)) PlaySfx(bonusClip);   // 성공하면 Refresh가 다시 불린다
            },
            msg =>
            {
                bonusAdBusy = false;
                bonusAdLabel.text = "다시 시도해 주세요";
                bonusAdMsgUntil = Time.unscaledTime + 2f;
            });
    }

    private void UpdateResetText()
    {
        if (resetText == null) return;

        if (tab == Tab.Achievement)
        {
            var ach = AchievementManager.Instance;
            resetText.text = ach == null ? "" : $"달성 {ach.ReachedTiers} / {ach.TotalTiers}";
            return;
        }

        var mgr = DailyQuestManager.Instance;
        if (mgr == null || !mgr.IsReady) { resetText.text = ""; return; }

        TimeSpan t = DailyQuestManager.TimeUntilReset();
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        resetText.text = $"초기화까지 {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }
}