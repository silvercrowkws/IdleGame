using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 상점 탭 화면. DexScreen처럼 상하단 UI를 숨기고 이 화면을 보여준다.
///
///  ShopScreen (이 스크립트 + CanvasGroup)
///   ├ PointsText (TMP, PointsView 붙임)   ← 상단 UI가 숨겨지므로 여기에 따로 표시
///   ├ InkText    (TMP, InkView 붙임)
///   ├ ListRoot   (Vertical Layout Group)  ← ShopRowUI 프리팹이 생성됨 (업그레이드, 잉크 충전)
///   ├ GlyphGridRoot (Grid Layout Group)   ← 자모 버튼이 생성됨 (40개)
///   ├ SelectedPanel
///   │   ├ SelectedText (TMP)  "ㄱ  보유 3개"
///   │   ├ PriceText    (TMP)  "개당 10 P"
///   │   ├ Buy1Button   (Button) "1개 구매"
///   │   └ Buy5Button   (Button) "5개 구매"
///   └ ExitButton (Button) → Exit() 연결
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class ShopScreen : MonoBehaviour
{
    [Header("화면 전환")]
    [SerializeField] private CanvasGroup[] normalUI;   // 상점에서 숨길 기존 UI (TopUI, BottomUI, MainHud ...)

    [Header("업그레이드·잉크 충전 목록")]
    [SerializeField] private Transform listRoot;
    [SerializeField] private ShopRowUI rowPrefab;

    [Header("자모 구매")]
    [SerializeField] private Transform glyphGridRoot;
    [SerializeField] private Button glyphButtonPrefab;      // 자식에 TMP_Text 1개
    [SerializeField] private TMP_Text selectedText;
    [SerializeField] private TMP_Text priceText;
    [SerializeField] private Button buy1Button;
    [SerializeField] private Button buy5Button;
    [SerializeField] private int bulkCount = 5;

    [Header("자모 판매 (선택)")]
    [SerializeField] private Button sell1Button;     // "1개 판매"
    [SerializeField] private Button sellAllButton;   // "전부 판매"

    [Header("꾸러미 연출 (선택)")]
    [SerializeField] private BoxOpenPopup boxPopup;

    [Header("꾸러미 결과 글자 (선택, SelectedPanel 안에 TMP 하나)")]
    [SerializeField] private TMP_Text resultText;

    [Tooltip("상점 칸에서 자모 글자 크기 (프리팹은 그대로 두고 여기서만 줄임)")]
    [SerializeField] private float glyphFontSize = 44f;

    [Header("소리")]
    [SerializeField] private AudioClip buyClip;
    [SerializeField, Range(0f, 1f)] private float buyVolume = 0.7f;

    [Header("색")]
    [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.4f);
    [SerializeField] private Color normalColor = Color.white;

    [Header("광고 무료 꾸러미")]
    [SerializeField] private Button freeBoxButton;
    [SerializeField] private TMP_Text freeBoxLabel;
    [SerializeField] private int freeBoxPerDay = 3;

    private const string FreeBoxKey = "free_box";
    private bool freeBoxBusy;
    private float freeBoxTimer;

    private CanvasGroup group;
    private readonly List<ShopRowUI> rows = new List<ShopRowUI>();
    private readonly Dictionary<string, TMP_Text> glyphLabels = new Dictionary<string, TMP_Text>();
    private readonly Dictionary<string, Image> glyphBgs = new Dictionary<string, Image>();
    private AudioSource audioSource;
    private string selected;
    private bool built, subscribed;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        Apply(group, false);   // 처음엔 숨김

        if (buy1Button != null) buy1Button.onClick.AddListener(() => BuySelected(1));
        if (buy5Button != null) buy5Button.onClick.AddListener(() => BuySelected(bulkCount));
        if (sell1Button != null) sell1Button.onClick.AddListener(() => SellSelected(false));
        if (sellAllButton != null) sellAllButton.onClick.AddListener(() => SellSelected(true));
        if (freeBoxButton != null) freeBoxButton.onClick.AddListener(OnFreeBoxClicked);
    }

    private void OnDestroy() => Subscribe(false);

    private void Update()
    {
        if (freeBoxButton == null || group.alpha < 0.5f) return;
        freeBoxTimer -= Time.unscaledDeltaTime;
        if (freeBoxTimer > 0f) return;
        freeBoxTimer = 0.3f;
        RefreshFreeBox();   // 광고 준비 상태와 날짜 변경을 계속 반영
    }

    // ---------- 화면 전환 ----------
    // 상점 탭 버튼이 부르는 함수
    public void Enter()
    {
        foreach (var g in normalUI) Apply(g, false);
        Apply(group, true);

        if (boxPopup != null) boxPopup.Close();
        Build();
        Subscribe(true);
        if (resultText != null) resultText.text = "";
        SelectGlyph(selected ?? JamoTable.All[0].ToString());
        Refresh();
        TutorialManager.Notify("ShopOpened");
    }

    // 나가기 버튼이 부르는 함수
    public void Exit()
    {
        if (boxPopup != null) boxPopup.Close();
        Subscribe(false);
        Apply(group, false);
        foreach (var g in normalUI) Apply(g, true);
        TutorialManager.Notify("ShopExit");
    }

    private static void Apply(CanvasGroup g, bool on)
    {
        g.alpha = on ? 1f : 0f;
        g.interactable = on;
        g.blocksRaycasts = on;
    }

    // ---------- 만들기 ----------
    private void Build()
    {
        if (built) return;
        built = true;

        foreach (var def in ShopManager.Instance.Items)
        {
            var d = def;
            var row = Instantiate(rowPrefab, listRoot);
            row.name = "Row_" + d.id;
            rows.Add(row);
            if (d.kind == ShopItemKind.JamoBox)
                TutorialTarget.Register("shop_box_row", (RectTransform)row.transform);   // 추가
        }

        foreach (char ch in JamoTable.All)
        {
            string g = ch.ToString();
            Button b = Instantiate(glyphButtonPrefab, glyphGridRoot);
            var label = b.GetComponentInChildren<TMP_Text>();
            label.fontSize = glyphFontSize;
            label.lineSpacing = -20f;
            glyphLabels[g] = label;
            glyphBgs[g] = b.GetComponent<Image>();
            b.onClick.AddListener(() => SelectGlyph(g));
        }
    }

    private void Subscribe(bool on)
    {
        var shop = ShopManager.Instance;
        var inv = JamoInventory.Instance;
        if (shop == null || inv == null) return;

        if (on && !subscribed)
        {
            shop.OnChanged += Refresh;
            shop.OnBoxOpened += ShowBoxResult;
            inv.OnPointsChanged += OnPoints;
            inv.OnChanged += OnGlyphChanged;
            subscribed = true;
        }
        else if (!on && subscribed)
        {
            shop.OnChanged -= Refresh;
            shop.OnBoxOpened -= ShowBoxResult;
            inv.OnPointsChanged -= OnPoints;
            inv.OnChanged -= OnGlyphChanged;
            subscribed = false;
        }
    }

    // 꾸러미에서 나온 자모를 글자별로 묶어 보여준다 (쌍자음·복합 모음은 금색)
    private void ShowBoxResult(List<string> glyphs)
    {
        if (boxPopup != null) boxPopup.Show(glyphs);   // 팝업 연출
        else Debug.LogWarning("ShopScreen: Box Popup이 연결되지 않았어요. ShopScreen의 Inspector에서 BoxPopup을 연결해 주세요.");
        if (resultText == null) return;

        var counts = new Dictionary<string, int>();
        var order = new List<string>();
        foreach (string g in glyphs)
        {
            if (!counts.ContainsKey(g)) { counts[g] = 0; order.Add(g); }
            counts[g]++;
        }

        var sb = new System.Text.StringBuilder("획득: ");
        foreach (string g in order)
        {
            bool rare = ShopManager.IsRareGlyph(g);
            string item = counts[g] > 1 ? $"{g}×{counts[g]}" : g;
            sb.Append(rare ? $"<color=#E0B040>{item}</color>" : item).Append("  ");
        }
        resultText.text = sb.ToString();
    }

    private void OnPoints(long _) => Refresh();
    private void OnGlyphChanged(string g, int n) => Refresh();

    // ---------- 갱신 ----------
    private void Refresh()
    {
        var shop = ShopManager.Instance;
        for (int i = 0; i < rows.Count && i < shop.Items.Count; i++)
        {
            var d = shop.Items[i];
            var row = rows[i];
            row.Setup(d, shop, () =>
            {
                if (!shop.TryBuy(d)) return;
                if (d.kind == ShopItemKind.JamoBox)
                {
                    TutorialManager.Notify("BoxBought");   // 추가
                    return;   // 꾸러미는 자체 연출과 소리가 있음
                }
                PlayBuy(1f);
                row.PlayBuyFeedback();
            });
        }

        var inv = JamoInventory.Instance;
        foreach (var kv in glyphLabels)
            kv.Value.text = $"{kv.Key}\n<size=55%>{inv.Count(kv.Key)}</size>";

        RefreshSelected();
        RefreshFreeBox();
    }

    private void SelectGlyph(string g)
    {
        selected = g;
        if (resultText != null) resultText.text = "";
        foreach (var kv in glyphBgs)
            if (kv.Value != null) kv.Value.color = kv.Key == g ? selectedColor : normalColor;
        RefreshSelected();
    }

    private void RefreshSelected()
    {
        if (string.IsNullOrEmpty(selected)) return;

        var shop = ShopManager.Instance;
        var inv = JamoInventory.Instance;
        int price = shop.GlyphPrice(selected);

        if (selectedText != null) selectedText.text = $"{selected}  보유 {inv.Count(selected)}개";
        int have = inv.Count(selected);
        int sell = shop.SellPrice(selected);
        if (priceText != null) priceText.text = $"구매 {price} P  ·  판매 {sell} P";
        if (sell1Button != null) sell1Button.interactable = have >= 1;
        if (sellAllButton != null)
        {
            sellAllButton.interactable = have >= 1;
            var lb = sellAllButton.GetComponentInChildren<TMP_Text>();
            if (lb != null) lb.text = have >= 1 ? $"전부 판매 (+{sell * have})" : "전부 판매";
        }
        if (buy1Button != null) buy1Button.interactable = inv.Points >= price;
        if (buy5Button != null) buy5Button.interactable = inv.Points >= (long)price * bulkCount;
    }

    private void PlayBuy(float pitch)
    {
        if (buyClip == null) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(buyClip, buyVolume * SoundSettings.Sfx);
    }

    // 톡 커졌다 돌아오기
    private IEnumerator Punch(Transform t, float amount, float time)
    {
        for (float e = 0f; e < time; e += Time.unscaledDeltaTime)
        {
            if (t == null) yield break;
            t.localScale = Vector3.one * (1f + amount * Mathf.Sin(e / time * Mathf.PI));
            yield return null;
        }
        if (t != null) t.localScale = Vector3.one;
    }

    private void SellSelected(bool all)
    {
        if (string.IsNullOrEmpty(selected)) return;
        int have = JamoInventory.Instance.Count(selected);
        int count = all ? have : 1;
        if (count <= 0) return;
        if (!ShopManager.Instance.TrySellGlyph(selected, count)) return;

        PlayBuy(1.25f);
        if (glyphLabels.TryGetValue(selected, out var label)) StartCoroutine(Punch(label.transform, 0.3f, 0.25f));
        if (priceText != null) StartCoroutine(Punch(priceText.transform, 0.12f, 0.25f));
    }

    private void BuySelected(int count)
    {
        if (string.IsNullOrEmpty(selected)) return;
        if (!ShopManager.Instance.TryBuyGlyph(selected, count)) return;

        PlayBuy(count > 1 ? 1.12f : 1f);
        if (glyphLabels.TryGetValue(selected, out var label)) StartCoroutine(Punch(label.transform, 0.45f, 0.3f));
        if (selectedText != null) StartCoroutine(Punch(selectedText.transform, 0.12f, 0.25f));
    }

    private void RefreshFreeBox()
    {
        if (freeBoxButton == null || freeBoxLabel == null) return;

        int left = AdLimits.Remaining(FreeBoxKey, freeBoxPerDay);
        bool ready = AdManager.Instance != null && AdManager.Instance.IsReady;

        freeBoxButton.interactable = left > 0 && ready && !freeBoxBusy;

        if (left <= 0) freeBoxLabel.text = "오늘은 모두 받음";
        else if (!ready) freeBoxLabel.text = "광고 준비 중";
        else freeBoxLabel.text = (AdManager.AdsRemoved ? "무료 꾸러미" : "광고 무료 꾸러미") + $" {left}/{freeBoxPerDay}";
    }

    private void OnFreeBoxClicked()
    {
        if (freeBoxBusy || AdManager.Instance == null) return;
        if (AdLimits.Remaining(FreeBoxKey, freeBoxPerDay) <= 0) return;

        freeBoxBusy = true;
        freeBoxButton.interactable = false;

        AdManager.Instance.ShowRewarded(
            () =>
            {
                freeBoxBusy = false;
                AdLimits.Use(FreeBoxKey);
                ShopManager.Instance.GiveFreeBox();
                RefreshFreeBox();
            },
            msg =>
            {
                freeBoxBusy = false;
                if (resultText != null) resultText.text = msg;   // 아래 패널에 안내
                RefreshFreeBox();
            });
    }
}