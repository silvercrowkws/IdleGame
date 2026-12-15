using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class IdlePopup : MonoBehaviour
{
    [Header("방치 보고")]
    [SerializeField] private CanvasGroup reportGroup;
    [SerializeField] private TMP_Text awayText;
    [SerializeField] private TMP_Text listText;

    [Header("인터넷 필요")]
    [SerializeField] private CanvasGroup gateGroup;

    private IdleClock clock;

    [Header("광고 2배")]
    [SerializeField] private Button doubleButton;
    [SerializeField] private TMP_Text doubleLabel;

    private IdleReport currentReport;   // 지금 팝업에 보이는 보고
    private bool currentDoubled;        // 이 보고는 이미 2배를 받았는지
    private bool adBusy;                // 광고 재생 중
    private float msgUntil;             // 안내 문구를 보여 주는 시간
    private const string DoubleText = "광고 보고 2배";

    [SerializeField] private RectTransform confirmRect;   // 확인 버튼
    [SerializeField] private float buttonGap = 16f;       // 두 버튼 사이 간격
    private float buttonY;                                // 두 버튼의 높이 (확인 버튼 기준)

    private void Awake()
    {
        SetVisible(reportGroup, false);
        SetVisible(gateGroup, false);

        buttonY = confirmRect.anchoredPosition.y;
        doubleButton.onClick.AddListener(OnDoubleClicked);
        doubleButton.gameObject.SetActive(false);
    }

    private void Start()
    {
        clock = IdleClock.Instance;
        clock.OnSettled += ShowReport;
        clock.OnStateChanged += OnState;
        OnState(clock.State);
    }

    private void OnDestroy()
    {
        if (clock == null) return;
        clock.OnSettled -= ShowReport;
        clock.OnStateChanged -= OnState;
    }

    public static bool IsBlocking { get; private set; }

    private void Update()
    {
        IsBlocking = reportGroup.alpha > 0.5f || gateGroup.alpha > 0.5f;

        // 광고가 준비되면 버튼을 켠다
        if (reportGroup.alpha > 0.5f && doubleButton.gameObject.activeSelf && !adBusy && Time.unscaledTime >= msgUntil)
        {
            bool ready = AdManager.Instance != null && AdManager.Instance.IsReady;
            doubleButton.interactable = ready;
            doubleLabel.text = ready ? DoubleText : "광고 준비 중...";
        }
    }

    private void OnDoubleClicked()
    {
        if (adBusy || currentDoubled || currentReport == null || AdManager.Instance == null) return;

        adBusy = true;
        doubleButton.interactable = false;
        IdleReport r = currentReport;

        AdManager.Instance.ShowRewarded(
            () => { adBusy = false; GrantDouble(r); },
            msg => { adBusy = false; ShowDoubleMessage(msg); });
    }

    // 끝까지 본 뒤: 받은 자모와 잉크를 한 번 더 지급
    private void GrantDouble(IdleReport r)
    {
        if (r != currentReport || currentDoubled) return;
        currentDoubled = true;

        var inv = JamoInventory.Instance;
        foreach (string g in r.produced) inv.Add(g);
        if (r.ink > 0) inv.AddInk(r.ink);
        inv.Save();

        doubleButton.gameObject.SetActive(false);
        LayoutButtons(false);
        listText.text += "\n\n<color=#E0B040>광고 보상으로 2배 지급!</color>";
    }

    private void ShowDoubleMessage(string msg)
    {
        doubleLabel.text = msg;
        msgUntil = Time.unscaledTime + 2f;
    }

    private void OnDisable() { IsBlocking = false; }


    // 인터넷이 없으면 진행을 막는 화면을 띄운다
    private void OnState(IdleClock.ClockState s)
    {
        SetVisible(gateGroup, s == IdleClock.ClockState.NeedInternet);
    }

    private void ShowReport(IdleReport r)
    {
        awayText.text = r.capped
            ? $"{Format(r.awaySeconds)} 동안 자리를 비웠어요\n(최대 {Format(r.countedSeconds)}까지 반영돼요)"
            : $"{Format(r.awaySeconds)} 동안 자리를 비웠어요";

        if (r.produced.Count == 0)
        {
            listText.text = "아직 새로 만들어진 자모가 없어요";
        }
        else
        {
            // 같은 글자끼리 묶어서 세기
            var counts = new Dictionary<string, int>();
            foreach (string g in r.produced)
            {
                counts.TryGetValue(g, out int n);
                counts[g] = n + 1;
            }

            var sb = new StringBuilder();
            sb.Append($"자모 {r.produced.Count}개를 만들었어요\n\n");

            int col = 0;
            foreach (char c in JamoTable.All)
            {
                string g = c.ToString();
                if (!counts.TryGetValue(g, out int n)) continue;
                sb.Append($"{g} x{n}");
                sb.Append(++col % 4 == 0 ? "\n" : "     ");
            }

            sb.Append($"\n\n잉크 +{r.ink}");
            listText.text = sb.ToString();
        }

        currentReport = r;
        currentDoubled = false;
        adBusy = false;
        msgUntil = 0f;
        bool withAd = r.produced.Count > 0 || r.ink > 0;
        doubleButton.gameObject.SetActive(withAd);
        LayoutButtons(withAd);

        if (withAd && AdManager.AdsRemoved) GrantDouble(r);   // 광고 제거 구매자는 바로 2배
        SetVisible(reportGroup, true);
    }

    // 확인 버튼
    public void Close()
    {
        SetVisible(reportGroup, false);
    }

    // 다시 시도 버튼
    public void Retry()
    {
        clock.Retry();
    }

    private static void SetVisible(CanvasGroup g, bool on)
    {
        g.alpha = on ? 1f : 0f;
        g.interactable = on;
        g.blocksRaycasts = on;
    }

    private static string Format(double seconds)
    {
        System.TimeSpan t = System.TimeSpan.FromSeconds(seconds);
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}시간 {t.Minutes}분";
        if (t.TotalMinutes >= 1) return $"{t.Minutes}분 {t.Seconds}초";
        return $"{t.Seconds}초";
    }

    // 광고 버튼이 있으면 좌우로, 없으면 확인 버튼만 가운데로
    private void LayoutButtons(bool withAd)
    {
        var dRect = (RectTransform)doubleButton.transform;
        float off = confirmRect.rect.width * 0.5f + buttonGap * 0.5f;

        dRect.anchoredPosition = new Vector2(-off, buttonY);
        confirmRect.anchoredPosition = new Vector2(withAd ? off : 0f, buttonY);
    }
}