using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 퀘스트 팝업의 한 줄. 프리팹에 붙이고 아래 필드를 연결한다.
///  Row
///   ├ DescText     (TMP_Text)  퀘스트 설명
///   ├ ProgressFill (Image, Type = Filled / Horizontal)  진행 막대
///   ├ ProgressText (TMP_Text)  "2/3"
///   ├ ClaimButton  (Button)    보상 받기
///   │   └ ClaimLabel (TMP_Text)  "잉크 +10"
///   └ ClaimedMark  (GameObject) 수령 완료 표시(체크 등)
/// </summary>
public class QuestRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text descText;
    [SerializeField] private Image progressFill;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private Button claimButton;
    [SerializeField] private TMP_Text claimLabel;
    [SerializeField] private GameObject claimedMark;

    [Header("색")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color doneColor = new Color(0.55f, 0.85f, 0.45f);

    public void Setup(QuestData q, int inkReward, Action onClaim)
    {
        descText.text = DailyQuestManager.Describe(q);

        float ratio = q.target > 0 ? Mathf.Clamp01((float)q.progress / q.target) : 0f;
        progressFill.fillAmount = ratio;
        progressFill.color = q.IsDone ? doneColor : normalColor;
        progressText.text = $"{Mathf.Min(q.progress, q.target)}/{q.target}";

        bool canClaim = q.IsDone && !q.claimed;
        claimButton.gameObject.SetActive(!q.claimed);
        claimButton.interactable = canClaim;
        if (claimLabel != null) claimLabel.text = canClaim ? $"잉크 +{inkReward}" : "진행 중";
        if (claimedMark != null) claimedMark.SetActive(q.claimed);

        claimButton.onClick.RemoveAllListeners();
        claimButton.onClick.AddListener(() => onClaim?.Invoke());
    }

    /// <summary> 도전 과제처럼 QuestData 없이 값만 넘겨서 쓰는 설정 </summary>
    public void SetupGeneric(string desc, int progress, int target, bool claimed, string rewardLabel, Action onClaim)
    {
        bool isDone = progress >= target;
        descText.text = desc;

        float ratio = target > 0 ? Mathf.Clamp01((float)progress / target) : 0f;
        progressFill.fillAmount = ratio;
        progressFill.color = isDone ? doneColor : normalColor;
        progressText.text = $"{Mathf.Min(progress, target)}/{target}";

        bool canClaim = isDone && !claimed;
        claimButton.gameObject.SetActive(!claimed);
        claimButton.interactable = canClaim;
        if (claimLabel != null) claimLabel.text = canClaim ? rewardLabel : "진행 중";
        if (claimedMark != null) claimedMark.SetActive(claimed);

        claimButton.onClick.RemoveAllListeners();
        claimButton.onClick.AddListener(() => onClaim?.Invoke());
    }
}