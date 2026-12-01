using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 메인 화면의 퀘스트 아이콘. 두루마리 이미지 + 오른쪽 아래 "완료/전체" 표기 + 보상 알림 점.
///  QuestIcon (Button + 이 스크립트, 빈 배경 Image 하나 필요: Raycast Target ON)
///   ├ ScrollImage (Image)   두루마리 아이콘 (Raycast Target OFF 권장)
///   ├ CountText   (TMP_Text) 오른쪽 아래 정렬, "2/5"
///   └ Badge       (Image 또는 빈 오브젝트) 오른쪽 위 빨간 점 (처음엔 꺼져 있어도 됨)
/// </summary>
[RequireComponent(typeof(Button))]
public class QuestIconButton : MonoBehaviour
{
    [SerializeField] private QuestPopup popup;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private GameObject badge;

    private Button button;
    private DailyQuestManager mgr;

    private void Awake()
    {
        button = GetComponent<Button>();
        button.onClick.AddListener(OnClick);
    }

    private void OnEnable()
    {
        mgr = DailyQuestManager.Instance;
        if (mgr != null) mgr.OnQuestsChanged += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        if (mgr != null) mgr.OnQuestsChanged -= Refresh;
        mgr = null;
    }

    private void Update()
    {
        // 퀘스트 준비 전(시간 동기화 대기)에는 표시를 비워뒀다가, 준비되면 한 번 갱신
        if (mgr != null && mgr.IsReady && countText.text.Length == 0) Refresh();
    }

    private void OnClick()
    {
        if (popup == null) return;
        if (popup.IsOpen) popup.Close();
        else popup.Open();
    }

    private void Refresh()
    {
        if (mgr == null || !mgr.IsReady)
        {
            countText.text = "";
            if (badge != null) badge.SetActive(false);
            return;
        }

        countText.text = $"{mgr.CompletedCount}/{mgr.Quests.Count}";
        if (badge != null) badge.SetActive(mgr.ClaimableCount > 0);
    }
}