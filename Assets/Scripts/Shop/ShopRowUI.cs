using System;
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

    public void Setup(ShopItemDef d, ShopManager shop, Action onBuy)
    {
        bool isMax = shop.IsMax(d);

        titleText.text = d.title;
        descText.text = d.desc;
        effectText.text = shop.EffectText(d);

        if (levelText != null)
            levelText.text = d.kind == ShopItemKind.InkPack ? "" :
                (d.maxLevel > 0 ? $"Lv.{shop.Level(d)}/{d.maxLevel}" : $"Lv.{shop.Level(d)}");

        buyButton.gameObject.SetActive(!isMax);
        buyButton.interactable = !isMax && shop.CanAfford(d);
        if (priceLabel != null) priceLabel.text = $"{shop.Cost(d):N0} P";
        if (maxMark != null) maxMark.SetActive(isMax);

        buyButton.onClick.RemoveAllListeners();
        buyButton.onClick.AddListener(() => onBuy?.Invoke());
    }
}