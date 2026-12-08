using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 배경음악 재생기. 여러 곡을 차례대로(또는 섞어서) 이어 붙여 재생하고,
/// 곡이 끝나기 전에 다음 곡이 겹쳐 들어오는 크로스페이드로 자연스럽게 넘어간다.
///
/// 사용: 빈 오브젝트 "BgmPlayer"에 붙이고 Clips에 곡을 넣는다. AudioSource는 알아서 만든다.
/// 설정 화면: BgmPlayer.Volume (0~1)을 슬라이더에 연결하면 된다.
/// </summary>
public class BgmPlayer : MonoBehaviour
{
    [Header("곡 목록 (순서대로 재생됨)")]
    [SerializeField] private List<AudioClip> clips = new List<AudioClip>();
    [SerializeField] private bool shuffle = false;

    [Header("재생")]
    [Tooltip("곡이 끝나기 이만큼 전에 다음 곡이 겹쳐 들어온다 (초)")]
    [SerializeField, Range(1f, 12f)] private float crossfade = 5f;
    [Tooltip("배경음악 기본 크기. 설정 화면의 배경음악 슬라이더 값이 여기에 곱해진다")]
    [SerializeField, Range(0f, 1f)] private float baseVolume = 0.4f;
    [SerializeField] private bool playOnStart = true;
    [SerializeField] private bool persistAcrossScenes = false;

    private const string VolumeKey = "bgm_volume";

    /// <summary> 설정 화면의 배경음악 크기 (0~1, 기본 1) </summary>
    public static float Volume
    {
        get => PlayerPrefs.GetFloat(VolumeKey, 1f);
        set => PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
    }

    /// <summary> 슬라이더에서 손을 뗄 때 불러서 저장 </summary>
    public static void SaveVolume() => PlayerPrefs.Save();

    public static BgmPlayer Instance { get; private set; }

    private readonly AudioSource[] src = new AudioSource[2];
    private readonly float[] fade = new float[2];
    private int cur = -1;              // 지금 주인공인 AudioSource (0/1)
    private bool running;
    private readonly List<int> order = new List<int>();
    private int orderPos = -1;
    private int lastClip = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        if (persistAcrossScenes) DontDestroyOnLoad(gameObject);

        for (int i = 0; i < 2; i++)
        {
            src[i] = gameObject.AddComponent<AudioSource>();
            src[i].playOnAwake = false;
            src[i].loop = false;
            src[i].volume = 0f;
        }
    }

    private void Start()
    {
        if (playOnStart) Play();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Play()
    {
        if (clips.Count == 0) { Debug.LogWarning("BgmPlayer: Clips가 비어 있어요."); return; }
        if (running) return;
        running = true;
        order.Clear(); orderPos = -1; lastClip = -1;
        StartNext(0, true);
    }

    public void Stop()
    {
        running = false;
        cur = -1;
        for (int i = 0; i < 2; i++) { src[i].Stop(); fade[i] = 0f; }
    }

    /// <summary> 다음 곡으로 바로 넘어간다 (크로스페이드) </summary>
    public void SkipToNext()
    {
        if (!running) return;
        StartNext(cur < 0 ? 0 : 1 - cur, false);
    }

    private int PickClip()
    {
        int n = clips.Count;
        if (!shuffle) { orderPos = (orderPos + 1) % n; return orderPos; }

        // 한 바퀴를 섞어서 다 듣고 다시 섞는다 (직전 곡이 바로 또 나오지 않게)
        if (orderPos < 0 || orderPos >= order.Count)
        {
            order.Clear();
            for (int i = 0; i < n; i++) order.Add(i);
            for (int i = n - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            if (n > 1 && order[0] == lastClip) (order[0], order[n - 1]) = (order[n - 1], order[0]);
            orderPos = 0;
        }
        return order[orderPos++];
    }

    private void StartNext(int slot, bool first)
    {
        int idx = PickClip();
        lastClip = idx;
        var s = src[slot];
        s.clip = clips[idx];
        s.time = 0f;
        fade[slot] = 0f;   // 새 곡은 항상 0에서 서서히 커진다
        s.volume = 0f;
        s.Play();
        cur = slot;
    }

    private void Update()
    {
        if (!running || cur < 0) return;

        float dt = Time.unscaledDeltaTime;
        float vol = baseVolume * Volume;
        float len = Mathf.Max(0.5f, crossfade);

        for (int i = 0; i < 2; i++)
        {
            if (!src[i].isPlaying) continue;

            float target = (i == cur) ? 1f : 0f;
            fade[i] = Mathf.MoveTowards(fade[i], target, dt / len);
            // 겹치는 동안 합친 소리 크기가 일정하도록 사인 곡선을 쓴다
            src[i].volume = vol * Mathf.Sin(fade[i] * Mathf.PI * 0.5f);

            if (i != cur && fade[i] <= 0f) src[i].Stop();
        }

        // 지금 곡이 끝나기 전에 다음 곡을 겹쳐 넣는다
        var c = src[cur];
        if (c.clip == null) return;
        float remain = c.clip.length - c.time;
        if (!c.isPlaying || remain <= len)
            StartNext(1 - cur, false);
    }
}