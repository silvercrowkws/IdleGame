using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 활자 꾸러미를 열 때 나오는 팝업 연출.
/// 상자가 흔들리고 → 열리며 번쩍 → 자모 카드가 하나씩 튀어나옴 → 확인.
/// 연출 중에 화면을 누르면 바로 결과로 넘어간다.
///
///  BoxPopup (이 스크립트 + AudioSource, 처음엔 비활성이어도 됨)
///   └ Root                     ← 켜고 끌 오브젝트 (화면 전체 Stretch)
///       ├ Dim      (Image 검정 알파 200, Raycast ON, Button 추가 → Skip Button)
///       ├ Title    (TMP)
///       ├ Box      (RectTransform + Image)
///       ├ CardRoot (GridLayoutGroup)   ← 카드 프리팹이 생성됨
///       ├ Confirm  (Button "확인")
///       └ Flash    (Image 흰색, 화면 전체 Stretch, Raycast OFF)  ← 가장 아래(맨 위에 그려짐)
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class BoxOpenPopup : MonoBehaviour
{
    [Header("연결")]
    [SerializeField] private GameObject root;
    [SerializeField] private RectTransform box;
    [SerializeField] private Image boxImage;
    [SerializeField] private Sprite closedSprite;
    [SerializeField] private Sprite openSprite;        // 비워도 됨 (열린 모습이 없으면 번쩍임만)
    [SerializeField] private Image flash;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Transform cardRoot;
    [SerializeField] private RectTransform cardPrefab; // Root(슬롯) > Visual(Image) > Label(TMP)
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button skipButton;        // 배경(Dim)에 붙인 버튼. 연출 중에 누르면 건너뛰기 (닫기는 확인 버튼만)

    [Header("시간(초)")]
    [SerializeField] private float shakeTime = 0.8f;
    [SerializeField] private float cardInterval = 0.14f;
    [SerializeField] private float cardFlyTime = 0.45f;

    [Header("색")]
    [SerializeField] private Color normalCard = Color.white;
    [SerializeField] private Color rareCard = new Color(0.88f, 0.69f, 0.25f);

    [Header("소리")]
    [SerializeField] private AudioClip shakeClip;
    [SerializeField] private AudioClip openClip;
    [SerializeField] private AudioClip popClip;
    [SerializeField] private AudioClip rareClip;
    [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

    private AudioSource audioSource;
    private Coroutine run;
    private bool skip, finished;

    public bool IsOpen => root != null && root.activeSelf;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;

        if (confirmButton != null) confirmButton.onClick.AddListener(Close);
        if (skipButton != null) skipButton.onClick.AddListener(OnBackgroundClicked);
        if (root != null) root.SetActive(false);
    }

    public void Show(List<string> glyphs)
    {
        if (run != null) StopCoroutine(run);
        root.SetActive(true);
        run = StartCoroutine(Run(glyphs));
    }

    public void Close()
    {
        bool wasOpen = root != null && root.activeSelf;
        if (run != null) { StopCoroutine(run); run = null; }
        ClearCards();
        root.SetActive(false);
        if (wasOpen) TutorialManager.Notify("BoxClosed");   // 추가
    }

    // 배경을 누르면 연출만 건너뛴다. 닫는 것은 확인 버튼으로만
    private void OnBackgroundClicked()
    {
        if (!finished) skip = true;
    }

    // ---------- 연출 ----------
    private IEnumerator Run(List<string> glyphs)
    {
        skip = false;
        finished = false;
        ClearCards();

        confirmButton.gameObject.SetActive(false);
        titleText.text = "활자 꾸러미";
        flash.color = new Color(1, 1, 1, 0);
        boxImage.sprite = closedSprite;
        boxImage.color = Color.white;
        box.gameObject.SetActive(true);
        box.localScale = Vector3.one;
        box.localRotation = Quaternion.identity;

        // 카드(슬롯)를 먼저 만들어 자리를 잡아 둔다
        var visuals = new List<RectTransform>();
        var rares = new List<bool>();
        foreach (string g in glyphs)
        {
            RectTransform slot = Instantiate(cardPrefab, cardRoot);
            RectTransform visual = slot.GetChild(0) as RectTransform;
            bool rare = ShopManager.IsRareGlyph(g);

            visual.GetComponentInChildren<TMP_Text>().text = g;
            visual.GetComponent<Image>().color = rare ? rareCard : normalCard;
            visual.localScale = Vector3.zero;
            visuals.Add(visual);
            rares.Add(rare);
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)cardRoot);

        // 1) 흔들기
        Play(shakeClip, 1f);
        for (float e = 0f; e < shakeTime && !skip; e += Time.unscaledDeltaTime)
        {
            float p = e / shakeTime;
            float amp = Mathf.Lerp(3f, 14f, p);
            box.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(e * 55f) * amp);
            box.localScale = Vector3.one * (1f + 0.05f * p * Mathf.Sin(e * 33f));
            yield return null;
        }
        box.localRotation = Quaternion.identity;

        // 2) 열림: 커졌다가 번쩍
        Play(openClip, 1f);
        if (openSprite != null) boxImage.sprite = openSprite;
        for (float e = 0f; e < 0.3f && !skip; e += Time.unscaledDeltaTime)
        {
            float p = e / 0.3f;
            box.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(p * Mathf.PI));
            flash.color = new Color(1, 1, 1, 0.9f * (1f - p));
            yield return null;
        }
        box.localScale = Vector3.one;
        flash.color = new Color(1, 1, 1, 0);

        // 3) 카드가 하나씩 튀어나옴
        bool anyRare = false;
        for (int i = 0; i < visuals.Count; i++)
        {
            if (skip) break;
            anyRare |= rares[i];
            StartCoroutine(FlyCard(visuals[i], rares[i], i));
            if (cardInterval > 0f) yield return WaitUnscaled(cardInterval);
        }
        yield return WaitUnscaled(cardFlyTime);

        // 건너뛰었으면 전부 제자리로
        foreach (var v in visuals)
        {
            v.localPosition = Vector3.zero;
            v.localScale = Vector3.one;
        }
        for (int i = 0; i < rares.Count; i++) anyRare |= rares[i];

        // 4) 마무리
        titleText.text = anyRare ? "희귀 자모가 나왔어요!" : "자모를 얻었어요!";
        confirmButton.gameObject.SetActive(true);
        finished = true;
        run = null;
    }

    private IEnumerator FlyCard(RectTransform visual, bool rare, int index)
    {
        Vector3 start = box.position;
        Vector3 end = visual.parent.position;     // 슬롯 위치
        float scaleTo = 1f;

        Play(rare ? rareClip : popClip, rare ? 1f : 1f + 0.04f * index);

        for (float e = 0f; e < cardFlyTime && !skip; e += Time.unscaledDeltaTime)
        {
            float p = e / cardFlyTime;
            float k = EaseOutBack(p);
            visual.position = Vector3.LerpUnclamped(start, end, k);
            float s = Mathf.LerpUnclamped(0f, scaleTo, k);
            if (rare) s *= 1f + 0.25f * Mathf.Sin(p * Mathf.PI);   // 희귀 자모는 한 번 더 커졌다 돌아옴
            visual.localScale = Vector3.one * Mathf.Max(0f, s);
            yield return null;
        }
        visual.position = end;
        visual.localScale = Vector3.one;
    }

    // ---------- 도구 ----------
    private static float EaseOutBack(float p)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        p = Mathf.Clamp01(p) - 1f;
        return 1f + c3 * p * p * p + c1 * p * p;
    }

    private IEnumerator WaitUnscaled(float t)
    {
        for (float e = 0f; e < t && !skip; e += Time.unscaledDeltaTime) yield return null;
    }

    private void Play(AudioClip clip, float pitch)
    {
        if (clip == null || skip) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, volume * SoundSettings.Sfx);
    }

    private void ClearCards()
    {
        if (cardRoot == null) return;
        for (int i = cardRoot.childCount - 1; i >= 0; i--) Destroy(cardRoot.GetChild(i).gameObject);
    }

    [ContextMenu("테스트: 연출 보기")]
    private void DebugShow()
    {
        if (!Application.isPlaying) { Debug.Log("Play 중에만 쓸 수 있어요."); return; }
        Show(new List<string> { "ㄱ", "ㅏ", "ㄴ", "ㄲ", "ㅏ", "ㄷ", "ㅙ", "ㅏ", "ㄹ", "ㅣ" });
    }

    private void OnDisable()
    {
        if (audioSource != null) audioSource.pitch = 1f;
    }
}