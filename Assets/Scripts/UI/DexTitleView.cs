using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class DexTitleTier
{
    public int minWords;       // 이 단어 수 이상이면 이 칭호
    public string title;
    public Sprite emblem;      // 이 칭호의 문양
}

/// <summary>
/// 도감에 모은 단어 수에 따른 칭호와 문양을 보여준다.
/// 단계표는 Inspector에서 수정할 수 있다. (minWords 오름차순으로 적을 것)
/// 문양(Image)과 칭호 글자(TMP)는 따로 연결하며, 둘 중 하나만 써도 된다.
/// </summary>
public class DexTitleView : MonoBehaviour
{
    [Header("표시")]
    [SerializeField] private Image emblemImage;      // 문양
    [SerializeField] private TMP_Text titleText;     // 칭호 이름 (선택)

    [SerializeField]
    private List<DexTitleTier> tiers = new List<DexTitleTier>
    {
        new DexTitleTier { minWords = 0,      title = "견습생" },
        new DexTitleTier { minWords = 100,    title = "활자 견습" },
        new DexTitleTier { minWords = 300,    title = "활자공" },
        new DexTitleTier { minWords = 500,    title = "숙련 활자공" },
        new DexTitleTier { minWords = 1000,   title = "조판공" },
        new DexTitleTier { minWords = 3000,   title = "조판 장인" },
        new DexTitleTier { minWords = 5000,   title = "활자 장인" },
        new DexTitleTier { minWords = 10000,  title = "활자 명인" },
        new DexTitleTier { minWords = 30000,  title = "인쇄소 지기" },
        new DexTitleTier { minWords = 50000,  title = "인쇄소 주인" },
        new DexTitleTier { minWords = 100000, title = "우리말 지기" },
        new DexTitleTier { minWords = 150000, title = "우리말의 수호자" },
        new DexTitleTier { minWords = 200000, title = "살아 있는 대사전" },
    };

    [SerializeField] private bool showNextGoal = false;   // 켜면 "견습생 (다음 100)" 처럼 다음 단계 기준을 함께 표시

    /// <summary>
    /// 칭호가 올랐을 때 (새 칭호 이름). 게임을 켤 때의 초기 표시는 알리지 않는다.
    /// </summary>
    public event Action<string> OnTitleChanged;

    private WordCollection collection;
    private int currentTier = -1;

    private void Start()
    {
        collection = WordCollection.Instance;
        collection.OnChanged += Refresh;
        Refresh(false);
    }

    private void OnDestroy()
    {
        if (collection != null) collection.OnChanged -= Refresh;
    }

    private void Refresh() => Refresh(true);

    private void Refresh(bool notify)
    {
        if (tiers == null || tiers.Count == 0)
        {
            if (titleText != null) titleText.text = "";
            return;
        }

        int count = collection.Count;
        int tier = FindTier(count);

        if (tier != currentTier)
        {
            bool promoted = currentTier >= 0 && tier > currentTier;
            currentTier = tier;
            if (notify && promoted) OnTitleChanged?.Invoke(tiers[tier].title);
        }

        if (emblemImage != null)
        {
            emblemImage.sprite = tiers[tier].emblem;
            emblemImage.enabled = tiers[tier].emblem != null;
        }

        if (titleText != null)
        {
            string label = tiers[tier].title;
            if (showNextGoal && tier + 1 < tiers.Count)
                label += $" (다음 {tiers[tier + 1].minWords:N0})";
            titleText.text = label;
        }
    }

    // 현재 단어 수에 해당하는 단계 (가장 높은 minWords 를 넘은 단계)
    private int FindTier(int count)
    {
        int result = 0;
        for (int i = 0; i < tiers.Count; i++)
            if (count >= tiers[i].minWords) result = i;
        return result;
    }
}