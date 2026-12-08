using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 조각 성공 연출: 등급(B/A/S)에 따라 소리와 반짝임이 커진다.
///  - 소리: 나무 '탁' + 종소리 (B: 한 음, A: 세 음, S: 다섯 음 + 반짝)
///  - 번쩍임(Flash), 판이 톡 커졌다 돌아옴, 결과 글자가 등급 색으로 튀어오름
///  - 반짝이 별이 퍼져 나감 (A는 적게, S는 많이)
///
///  Board 쪽 구조 예:
///   CarveSuccessFx (이 스크립트 + AudioSource 자동)
///   ├ Flash      (Image, 화면 전체 Stretch, 흰색, Raycast OFF) ← Board 위에 그려지도록 위쪽에
///   └ ConfettiRoot (RectTransform, 색종이가 터져 나올 중심. 판의 가운데에 둠)
/// </summary>
public class CarveSuccessFx : MonoBehaviour
{
    [Header("연결")]
    [SerializeField] private RectTransform board;      // 톡 커졌다 돌아올 판 (없으면 생략)
    [SerializeField] private Image flash;              // 번쩍임 (없으면 생략)
    [SerializeField] private RectTransform confettiRoot;   // 색종이가 터져 나올 중심
    [SerializeField] private Sprite confettiSprite;        // 비워 두면 단색 네모(색종이)로 나옴

    [Header("소리")]
    [SerializeField] private AudioClip clipB;
    [SerializeField] private AudioClip clipA;
    [SerializeField] private AudioClip clipS;
    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    [Header("색")]
    [SerializeField] private Color colorB = new Color(0.93f, 0.93f, 0.93f);
    [SerializeField] private Color colorA = new Color(0.62f, 0.90f, 0.55f);
    [SerializeField] private Color colorS = new Color(0.88f, 0.69f, 0.25f);

    private AudioSource audioSource;
    private TMP_Text text;
    private Color textBaseColor;
    private Vector3 boardBaseScale = Vector3.one;
    private readonly List<GameObject> pieces = new List<GameObject>();

    // 색종이 색 (밝고 선명한 색)
    private static readonly Color[] ConfettiColors =
    {
        new Color(0.95f, 0.30f, 0.35f), new Color(0.98f, 0.76f, 0.20f), new Color(0.35f, 0.75f, 0.95f),
        new Color(0.45f, 0.85f, 0.50f), new Color(0.80f, 0.45f, 0.95f), new Color(1.00f, 0.55f, 0.75f),
    };
    private Coroutine routine;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        if (board != null) boardBaseScale = board.localScale;
        if (flash != null) flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, 0f);
    }

    /// <summary> 결과를 보여주고 다음으로 넘어가기 전까지 기다릴 시간 </summary>
    public float HoldTime(string grade) => grade == "S" ? 2.2f : grade == "A" ? 1.8f : 1.5f;

    public void Play(string grade, TMP_Text resultText)
    {
        Clear();
        text = resultText;
        if (text != null) textBaseColor = text.color;
        routine = StartCoroutine(Run(grade));
    }

    /// <summary> 연출을 멈추고 원래 상태로 (Board가 닫히거나 새로 시작할 때) </summary>
    public void Clear()
    {
        if (routine != null) { StopCoroutine(routine); routine = null; }
        foreach (var g in pieces) if (g != null) Destroy(g);
        pieces.Clear();

        if (flash != null) flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, 0f);
        if (board != null) board.localScale = boardBaseScale;
        if (text != null)
        {
            text.color = textBaseColor;
            text.transform.localScale = Vector3.one;
        }
    }

    private IEnumerator Run(string grade)
    {
        bool s = grade == "S", a = grade == "A";
        Color col = s ? colorS : a ? colorA : colorB;
        AudioClip clip = s ? clipS : a ? clipA : clipB;
        float flashPeak = s ? 0.55f : a ? 0.35f : 0.2f;
        float boardPunch = s ? 0.045f : a ? 0.03f : 0.018f;
        int confettiCount = s ? 70 : a ? 28 : 0;

        if (clip != null) audioSource.PlayOneShot(clip, volume * SoundSettings.Sfx);
        if (flash != null) flash.color = new Color(col.r, col.g, col.b, 0f);
        if (text != null) text.color = col;

        SpawnConfetti(confettiCount, s);

        const float t = 0.45f;
        for (float e = 0f; e < t; e += Time.unscaledDeltaTime)
        {
            float p = e / t;
            float pop = Mathf.Sin(Mathf.Min(1f, p * 1.4f) * Mathf.PI);

            if (flash != null) flash.color = new Color(col.r, col.g, col.b, flashPeak * (1f - p) * (1f - p));
            if (board != null) board.localScale = boardBaseScale * (1f + boardPunch * pop);
            if (text != null) text.transform.localScale = Vector3.one * (1f + (s ? 0.4f : 0.25f) * pop);
            yield return null;
        }

        if (flash != null) flash.color = new Color(col.r, col.g, col.b, 0f);
        if (board != null) board.localScale = boardBaseScale;
        if (text != null) text.transform.localScale = Vector3.one;
        routine = null;
    }

    private void SpawnConfetti(int count, bool big)
    {
        if (count <= 0 || confettiRoot == null) return;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Confetti", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(confettiRoot, false);
            var img = go.GetComponent<Image>();
            img.sprite = confettiSprite;          // 비어 있으면 단색 네모
            img.raycastTarget = false;
            img.color = ConfettiColors[Random.Range(0, ConfettiColors.Length)];
            pieces.Add(go);
            StartCoroutine(FlyConfetti(go.GetComponent<RectTransform>(), img, big));
        }
    }

    // 위로 터져 나갔다가 공기저항을 받으며 흔들흔들 떨어지는 색종이
    private IEnumerator FlyConfetti(RectTransform rt, Image img, bool big)
    {
        float angle = Random.Range(0f, Mathf.PI * 2f);
        float speed = Random.Range(500f, big ? 1500f : 1100f);
        Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed + Vector2.up * 350f;   // 위쪽으로 치우치게

        float w = Random.Range(16f, 30f);
        float h = w * Random.Range(0.45f, 0.7f);
        float life = Random.Range(1.3f, big ? 2.1f : 1.7f);
        float spin = Random.Range(-540f, 540f);
        float flipSpeed = Random.Range(8f, 18f);
        float flipPhase = Random.Range(0f, Mathf.PI * 2f);
        float delay = Random.Range(0f, 0.08f);

        const float gravity = 1100f;
        const float drag = 2.3f;

        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.zero;

        float e = -delay, rot = Random.Range(0f, 360f);
        Vector2 pos = Vector2.zero;
        while (e < life)
        {
            if (rt == null) yield break;
            float dt = Time.unscaledDeltaTime;
            e += dt;
            if (e < 0f) { yield return null; continue; }

            vel.y -= gravity * dt;                          // 중력
            vel *= Mathf.Max(0f, 1f - drag * dt);           // 공기저항 (종이라 천천히 떨어짐)
            pos += vel * dt;
            rot += spin * dt;

            float p = e / life;
            float flip = Mathf.Abs(Mathf.Cos(e * flipSpeed + flipPhase));   // 팔랑팔랑 뒤집히는 느낌

            rt.anchoredPosition = pos;
            rt.localRotation = Quaternion.Euler(0f, 0f, rot);
            rt.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, flip), 1f);

            var c = img.color; c.a = p < 0.7f ? 1f : 1f - (p - 0.7f) / 0.3f; img.color = c;   // 끝에서 서서히 사라짐
            yield return null;
        }
        if (rt != null) Destroy(rt.gameObject);
    }

    private void OnDisable()
    {
        Clear();
    }
}