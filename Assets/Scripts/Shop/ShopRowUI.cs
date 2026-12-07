using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 상점의 한 줄 (업그레이드, 잉크 충전 공용). 프리팹에 붙이고 연결한다.
///  Row
///   ├ TitleText   (TMP_Text)  "각수의 숙련"
///   ├ LevelText   (TMP_Text)  "Lv.2/10"  (잉크 충전은 빈칸으로 둠)
///   ├ DescText    (TMP_Text)  설명
///   ├ EffectText  (TMP_Text)  "자모 1개 4분 → 3분 45초"
///   ├ BuyButton   (Button)
///   │   └ PriceLabel (TMP_Text)  "100 P"
///   └ MaxMark     (GameObject)  최대 단계 표시 (선택)
/// </summary>
public class ShopRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text descText;
    [SerializeField] private TMP_Text effectText;
    [SerializeField] private Button buyButton;
    [SerializeField] private TMP_Text priceLabel;
    [SerializeField] private GameObject maxMark;

    [Header("구매 연출")]
    [SerializeField] private Color flashColor = new Color(0.88f, 0.69f, 0.25f, 0.8f);
    [SerializeField] private float feedbackTime = 0.4f;

    private Image bg;
    private Color baseColor;
    private Coroutine feedback;

    private void Awake()
    {
        bg = GetComponent<Image>();
        if (bg != null) baseColor = bg.color;
    }

    /// <summary> 구매했을 때: 줄이 금색으로 번쩍하고 Lv·버튼이 톡 커졌다 돌아온다 </summary>
    public void PlayBuyFeedback()
    {
        if (!isActiveAndEnabled) return;
        if (feedback != null) StopCoroutine(feedback);
        feedback = StartCoroutine(FeedbackRoutine());
    }

    private IEnumerator FeedbackRoutine()
    {
        for (float e = 0f; e < feedbackTime; e += Time.unscaledDeltaTime)
        {
            float p = e / feedbackTime;
            float pop = Mathf.Sin(p * Mathf.PI);

            if (bg != null) bg.color = Color.Lerp(flashColor, baseColor, p);
            if (levelText != null) levelText.transform.localScale = Vector3.one * (1f + 0.4f * pop);
            if (effectText != null) effectText.transform.localScale = Vector3.one * (1f + 0.08f * pop);
            yield return null;
        }
        ResetVisual();
        feedback = null;
    }

    private void ResetVisual()
    {
        if (bg != null) bg.color = baseColor;
        if (levelText != null) levelText.transform.localScale = Vector3.one;
        if (effectText != null) effectText.transform.localScale = Vector3.one;
    }

    private void OnDisable()
    {
        feedback = null;
        ResetVisual();
    }

    public void Setup(ShopItemDef d, ShopManager shop, Action onBuy)
    {
        bool isMax = shop.IsMax(d);

        titleText.text = d.title;
        descText.text = d.desc;
        effectText.text = shop.EffectText(d);

        if (levelText != null)
            levelText.text = ShopManager.IsConsumable(d) ? "" :
                (d.maxLevel > 0 ? $"Lv.{shop.Level(d)}/{d.maxLevel}" : $"Lv.{shop.Level(d)}");

        buyButton.gameObject.SetActive(!isMax);
        buyButton.interactable = !isMax && shop.CanAfford(d);
        if (priceLabel != null) priceLabel.text = $"{shop.Cost(d):N0} P";
        if (maxMark != null) maxMark.SetActive(isMax);

        buyButton.onClick.RemoveAllListeners();
        buyButton.onClick.AddListener(() => onBuy?.Invoke());
    }
}