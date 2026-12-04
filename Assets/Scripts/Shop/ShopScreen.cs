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

    [Tooltip("상점 칸에서 자모 글자 크기 (프리팹은 그대로 두고 여기서만 줄임)")]
    [SerializeField] private float glyphFontSize = 44f;

    [Header("색")]
    [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.4f);
    [SerializeField] private Color normalColor = Color.white;

    private CanvasGroup group;
    private readonly List<ShopRowUI> rows = new List<ShopRowUI>();
    private readonly Dictionary<string, TMP_Text> glyphLabels = new Dictionary<string, TMP_Text>();
    private readonly Dictionary<string, Image> glyphBgs = new Dictionary<string, Image>();
    private string selected;
    private bool built, subscribed;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        Apply(group, false);   // 처음엔 숨김

        if (buy1Button != null) buy1Button.onClick.AddListener(() => BuySelected(1));
        if (buy5Button != null) buy5Button.onClick.AddListener(() => BuySelected(bulkCount));
    }

    private void OnDestroy() => Subscribe(false);

    // ---------- 화면 전환 ----------
    // 상점 탭 버튼이 부르는 함수
    public void Enter()
    {
        foreach (var g in normalUI) Apply(g, false);
        Apply(group, true);

        Build();
        Subscribe(true);
        SelectGlyph(selected ?? JamoTable.All[0].ToString());
        Refresh();
    }

    // 나가기 버튼이 부르는 함수
    public void Exit()
    {
        Subscribe(false);
        Apply(group, false);
        foreach (var g in normalUI) Apply(g, true);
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
            inv.OnPointsChanged += OnPoints;
            inv.OnChanged += OnGlyphChanged;
            subscribed = true;
        }
        else if (!on && subscribed)
        {
            shop.OnChanged -= Refresh;
            inv.OnPointsChanged -= OnPoints;
            inv.OnChanged -= OnGlyphChanged;
            subscribed = false;
        }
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
            rows[i].Setup(d, shop, () => shop.TryBuy(d));
        }

        var inv = JamoInventory.Instance;
        foreach (var kv in glyphLabels)
            kv.Value.text = $"{kv.Key}\n<size=55%>{inv.Count(kv.Key)}</size>";

        RefreshSelected();
    }

    private void SelectGlyph(string g)
    {
        selected = g;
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
        if (priceText != null) priceText.text = $"개당 {price} P";
        if (buy1Button != null) buy1Button.interactable = inv.Points >= price;
        if (buy5Button != null) buy5Button.interactable = inv.Points >= (long)price * bulkCount;
    }

    private void BuySelected(int count)
    {
        if (string.IsNullOrEmpty(selected)) return;
        ShopManager.Instance.TryBuyGlyph(selected, count);
    }
}