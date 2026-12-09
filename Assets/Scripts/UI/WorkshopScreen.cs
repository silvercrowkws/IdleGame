using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class WorkshopScreen : MonoBehaviour
{
    [SerializeField] private CanvasGroup[] normalUI;   // 공방 중에 숨길 기존 UI (TopUI, BottomUI)
    [SerializeField] private CarvingBoard board;
    [SerializeField] private GlyphPicker picker;
    [SerializeField] private BreathInput breath;

    private CanvasGroup group;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        Apply(group, false);   // 처음엔 숨김
    }

    // 공방 버튼이 부르는 함수
    public void Enter()
    {
        foreach (var g in normalUI) Apply(g, false);
        Apply(group, true);
        picker.Show();
        breath.StartListening();
        TutorialManager.Notify("WorkshopOpened");
    }

    // 나가기 버튼이 부르는 함수
    public void Exit()
    {
        if (board.IsOpen) board.Cancel();
        picker.Hide();
        Apply(group, false);
        foreach (var g in normalUI) Apply(g, true);
        breath.StopListening();
        TutorialManager.Notify("WorkshopExit");   // 추가
    }

    private static void Apply(CanvasGroup g, bool on)
    {
        g.alpha = on ? 1f : 0f;
        g.interactable = on;
        g.blocksRaycasts = on;
    }
}