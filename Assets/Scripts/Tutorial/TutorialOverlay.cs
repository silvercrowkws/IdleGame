using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 튜토리얼 화면 연출. 화면을 어둡게 덮고, 강조할 칸만 구멍을 내서 눌리게 하고, 말풍선과 화살표를 보여 준다.
/// 어두운 막과 강조 테두리는 코드로 만들어서 Unity에서 따로 만들 필요가 없다.
///
///  Overlay (이 스크립트, 처음엔 비활성)
///   ├ DimRoot (stretch, Pivot 0.5/0.5)   ← 어두운 막이 여기에 생성됨
///   ├ Arrow   (Image)
///   ├ Bubble  (Image) ├ CharacterImage ├ BubbleText (TMP) └ NextButton
///   └ SkipButton (Button) └ 글자 TMP
/// </summary>
public class TutorialOverlay : MonoBehaviour
{
    [Header("연결")]
    [SerializeField] private RectTransform dimRoot;
    [SerializeField] private RectTransform arrow;
    [SerializeField] private RectTransform bubble;
    [SerializeField] private TMP_Text bubbleText;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button skipButton;
    [SerializeField] private TMP_Text skipLabel;

    [Header("모양")]
    [SerializeField] private Color dimColor = new Color(0f, 0f, 0f, 0.78f);
    [SerializeField] private Color frameColor = new Color(0.878f, 0.69f, 0.251f, 1f);   // E0B040
    [SerializeField] private float holePadding = 14f;
    [SerializeField] private float frameThickness = 6f;
    [SerializeField] private float arrowBounce = 18f;
    [SerializeField, Range(0.05f, 0.45f)] private float bubbleOffsetRatio = 0.27f;   // 화면 높이의 이만큼 위/아래에 말풍선을 둠

    [Header("글자")]
    [SerializeField] private float typeInterval = 0.03f;

    public event Action NextClicked;
    public event Action SkipClicked;

    public bool Visible { get; private set; }

    private Image[] dims;     // 0 위, 1 아래, 2 왼쪽, 3 오른쪽, 4 전체
    private Image[] frame;    // 위, 아래, 왼쪽, 오른쪽 테두리
    private RectTransform target;
    private bool built, typing, skipConfirm, bubbleAtTop, bubbleSideSet;
    private Coroutine typeRoutine, skipRoutine;

    // ---------- 준비 ----------
    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        dims = new Image[5];
        for (int i = 0; i < 5; i++) dims[i] = MakeImage("Dim" + i, dimRoot, dimColor, true);
        frame = new Image[4];
        for (int i = 0; i < 4; i++) frame[i] = MakeImage("Frame" + i, dimRoot, frameColor, false);

        if (nextButton != null) nextButton.onClick.AddListener(OnNext);
        if (skipButton != null) skipButton.onClick.AddListener(OnSkip);

        // 말풍선을 누르면 글자를 한 번에 보여 줌
        var tap = bubble.GetComponent<Button>();
        if (tap == null) tap = bubble.gameObject.AddComponent<Button>();
        tap.transition = Selectable.Transition.None;
        tap.onClick.AddListener(() => { if (typing) FinishTyping(); });
    }

    private static Image MakeImage(string name, Transform parent, Color c, bool raycast)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = c;
        img.raycastTarget = raycast;
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = Vector2.zero;
        return img;
    }

    // ---------- 보이기 / 숨기기 ----------
    public void Show(string text, RectTransform targetRect, bool showNext)
    {
        gameObject.SetActive(true);
        EnsureBuilt();
        Visible = true;
        target = targetRect;
        bubbleSideSet = false;

        if (nextButton != null) nextButton.gameObject.SetActive(showNext);
        SetSkipConfirm(false);

        if (typeRoutine != null) StopCoroutine(typeRoutine);
        typeRoutine = StartCoroutine(Type(text));
        UpdateLayout();
    }

    public void SetTarget(RectTransform targetRect) { target = targetRect; }

    public void Hide()
    {
        Visible = false;
        target = null;
        if (typeRoutine != null) { StopCoroutine(typeRoutine); typeRoutine = null; }
        gameObject.SetActive(false);
    }

    // ---------- 글자 ----------
    private IEnumerator Type(string text)
    {
        typing = true;
        bubbleText.text = text;
        bubbleText.maxVisibleCharacters = 0;
        bubbleText.ForceMeshUpdate();
        int total = bubbleText.textInfo.characterCount;

        for (int i = 1; i <= total; i++)
        {
            bubbleText.maxVisibleCharacters = i;
            yield return new WaitForSecondsRealtime(typeInterval);
        }
        FinishTyping();
    }

    private void FinishTyping()
    {
        if (typeRoutine != null) { StopCoroutine(typeRoutine); typeRoutine = null; }
        bubbleText.maxVisibleCharacters = 99999;
        typing = false;
    }

    private void OnNext()
    {
        if (typing) { FinishTyping(); return; }   // 글자가 나오는 중이면 먼저 끝까지 보여 줌
        NextClicked?.Invoke();
    }

    // ---------- 건너뛰기 (두 번 눌러야 함) ----------
    private void OnSkip()
    {
        if (!skipConfirm)
        {
            SetSkipConfirm(true);
            if (skipRoutine != null) StopCoroutine(skipRoutine);
            skipRoutine = StartCoroutine(ResetSkipLater());
            return;
        }
        SetSkipConfirm(false);
        SkipClicked?.Invoke();
    }

    private IEnumerator ResetSkipLater()
    {
        yield return new WaitForSecondsRealtime(2.5f);
        SetSkipConfirm(false);
    }

    private void SetSkipConfirm(bool on)
    {
        skipConfirm = on;
        if (skipLabel != null) skipLabel.text = on ? "정말 건너뛸까요?" : "건너뛰기";
    }

    // ---------- 매 프레임: 구멍 · 화살표 · 말풍선 위치 ----------
    private void LateUpdate()
    {
        if (!Visible) return;
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        Rect area = dimRoot.rect;
        area = new Rect(-area.width * 0.5f, -area.height * 0.5f, area.width, area.height);

        bool hasHole = target != null && target.gameObject.activeInHierarchy;
        if (!hasHole)
        {
            // 강조할 칸이 없을 때: 화면 전체를 어둡게 (말풍선만 누를 수 있음)
            for (int i = 0; i < 4; i++) { dims[i].gameObject.SetActive(false); frame[i].gameObject.SetActive(false); }
            dims[4].gameObject.SetActive(true);
            Place(dims[4], area.xMin, area.yMin, area.width, area.height);
            if (arrow != null) arrow.gameObject.SetActive(false);
            PlaceBubble(area, null);
            return;
        }

        dims[4].gameObject.SetActive(false);
        Rect hole = ToLocalRect(target);
        hole.xMin -= holePadding; hole.xMax += holePadding;
        hole.yMin -= holePadding; hole.yMax += holePadding;

        // 테두리가 화면 밖으로 잘리지 않게 안쪽으로 제한
        hole.xMin = Mathf.Max(hole.xMin, area.xMin + frameThickness);
        hole.xMax = Mathf.Min(hole.xMax, area.xMax - frameThickness);
        hole.yMin = Mathf.Max(hole.yMin, area.yMin + frameThickness);
        hole.yMax = Mathf.Min(hole.yMax, area.yMax - frameThickness);

        // 구멍 둘레 네 조각 (구멍 안은 비워 두어서 뒤쪽 버튼이 눌린다)
        for (int i = 0; i < 4; i++) { dims[i].gameObject.SetActive(true); frame[i].gameObject.SetActive(true); }
        Place(dims[0], area.xMin, hole.yMax, area.width, area.yMax - hole.yMax);
        Place(dims[1], area.xMin, area.yMin, area.width, hole.yMin - area.yMin);
        Place(dims[2], area.xMin, hole.yMin, hole.xMin - area.xMin, hole.height);
        Place(dims[3], hole.xMax, hole.yMin, area.xMax - hole.xMax, hole.height);

        // 테두리 (살짝 깜빡임)
        float t = frameThickness;
        Color fc = frameColor; fc.a = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f);
        for (int i = 0; i < 4; i++) frame[i].color = fc;
        Place(frame[0], hole.xMin - t, hole.yMax, hole.width + t * 2f, t);
        Place(frame[1], hole.xMin - t, hole.yMin - t, hole.width + t * 2f, t);
        Place(frame[2], hole.xMin - t, hole.yMin, t, hole.height);
        Place(frame[3], hole.xMax, hole.yMin, t, hole.height);

        UpdateArrow(area, hole);
        PlaceBubble(area, hole);
    }

    private void UpdateArrow(Rect area, Rect hole)
    {
        if (arrow == null) return;
        arrow.gameObject.SetActive(true);

        bool targetLow = hole.center.y < 0f;                  // 강조 칸이 아래쪽이면 화살표는 위에서 아래로
        float bounce = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) * arrowBounce;
        float h = arrow.rect.height;

        arrow.anchorMin = arrow.anchorMax = new Vector2(0.5f, 0.5f);
        arrow.pivot = new Vector2(0.5f, 0.5f);
        float y = targetLow ? hole.yMax + h * 0.5f + 8f + bounce : hole.yMin - h * 0.5f - 8f - bounce;
        arrow.anchoredPosition = new Vector2(hole.center.x, y);
        arrow.localRotation = Quaternion.Euler(0f, 0f, targetLow ? 0f : 180f);   // 화살표 이미지는 아래를 가리킴
    }

    private void PlaceBubble(Rect area, Rect? hole)
    {
        // 강조 칸이 아래쪽이면 말풍선은 위쪽, 위쪽이면 아래쪽, 칸이 없으면 가운데
        float y;
        if (hole == null) y = 0f;
        else
        {
            bool top = hole.Value.center.y < 0f;
            if (!bubbleSideSet || top != bubbleAtTop) { bubbleAtTop = top; bubbleSideSet = true; }
            y = (bubbleAtTop ? 1f : -1f) * area.height * bubbleOffsetRatio;
        }
        bubble.anchorMin = bubble.anchorMax = new Vector2(0.5f, 0.5f);
        bubble.pivot = new Vector2(0.5f, 0.5f);
        bubble.anchoredPosition = new Vector2(0f, y);
    }

    // ---------- 좌표 ----------
    private Rect ToLocalRect(RectTransform rt)
    {
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector2 off = dimRoot.rect.center;
        Vector2 a = (Vector2)dimRoot.InverseTransformPoint(c[0]) - off;
        Vector2 b = (Vector2)dimRoot.InverseTransformPoint(c[2]) - off;
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    private static void Place(Image img, float x, float y, float w, float h)
    {
        var rt = (RectTransform)img.transform;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
    }
}