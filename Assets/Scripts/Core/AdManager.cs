using System;
using System.Collections;
using System.Collections.Generic;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

// 보상형 광고 담당.
//  - 시작할 때 개인정보 동의(UMP)를 확인한 뒤 광고 SDK를 켠다
//  - 광고를 미리 불러 두고, 보여 달라고 하면 끝까지 본 경우에만 보상 함수를 부른다
//  - 에디터와 개발용 빌드에서는 항상 구글 테스트 광고를 쓴다 (내 광고를 실수로 누르는 사고 방지)
public class AdManager : MonoBehaviour
{
    public static AdManager Instance { get; private set; }

    [Header("광고 단위 ID (AdMob에서 받은 것)")]
    [SerializeField] private string androidRewardedId = "ca-app-pub-6809708781450447/6483054693";

    [Header("테스트")]
    [Tooltip("켜면 정식 빌드에서도 테스트 광고를 쓴다 (정식 출시 전에는 꺼야 함)")]
    [SerializeField] private bool forceTestAds = false;

    // 구글이 공개한 Android 보상형 테스트 광고 ID
    private const string TestRewardedId = "ca-app-pub-3940256099942544/5224354917";

    [Tooltip("개발용 빌드에서 광고 상태를 화면에 글자로 보여 준다 (정식 빌드에서는 코드가 빠져서 안 보임)")]
    [SerializeField] private bool showOnScreenLog = true;

    private RewardedAd rewarded;
    private bool sdkReady, loading, showing, initStarted;
    private int retry, consentRetry;

    // ---------- 광고 SDK 콜백(다른 스레드)을 메인 스레드에서 실행하기 위한 줄 ----------
    // 플러그인 기본 실행기는 SDK를 켜기 전에는 동작하지 않아서, 동의 확인 단계에서 멈추는 문제가 있었다.
    // 그래서 이 스크립트가 직접 줄을 만들어 Update에서 처리한다.
    private static readonly Queue<Action> mainQueue = new Queue<Action>();

    private static void RunOnMain(Action a)
    {
        lock (mainQueue) mainQueue.Enqueue(a);
    }

    private void Update()
    {
        while (true)
        {
            Action a;
            lock (mainQueue)
            {
                if (mainQueue.Count == 0) break;
                a = mainQueue.Dequeue();
            }
            try { a(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    // ---------- 화면 로그 (개발용 빌드에서만 화면에 표시) ----------
    private static readonly List<string> logLines = new List<string>();

    private static void Log(string msg, bool warn = false)
    {
        if (warn) Debug.LogWarning(msg); else Debug.Log(msg);
#if DEVELOPMENT_BUILD
        if (msg.Length > 90) msg = msg.Substring(0, 90) + "...";
        logLines.Add(msg);
        while (logLines.Count > 8) logLines.RemoveAt(0);
#endif
    }

#if DEVELOPMENT_BUILD
    private GUIStyle logStyle;
    private void OnGUI()
    {
        if (!showOnScreenLog || logLines.Count == 0) return;

        int fs = Mathf.Max(16, Screen.height / 75);
        if (logStyle == null)
        {
            logStyle = new GUIStyle(GUI.skin.label) { fontSize = fs, wordWrap = false };
            logStyle.normal.textColor = Color.yellow;
        }
        float lineH = fs * 1.35f;
        var rect = new Rect(8, Screen.height * 0.30f, Screen.width - 16, lineH * logLines.Count + 10);
        GUI.color = new Color(0, 0, 0, 0.65f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(rect, string.Join("\n", logLines), logStyle);
    }
#endif

    // ---------- 광고 제거 (인앱결제로 구매) ----------
    // 광고 제거를 산 사람은 광고를 보지 않고도 보상형 혜택을 바로 받는다
    private const string AdsRemovedKey = "ads_removed";
    public static bool AdsRemoved => PlayerPrefs.GetInt(AdsRemovedKey, 0) == 1;

    public static void SetAdsRemoved(bool value)
    {
        PlayerPrefs.SetInt(AdsRemovedKey, value ? 1 : 0);
        PlayerPrefs.Save();
    }

    // 광고를 지금 바로 보여 줄 수 있는지 (버튼 활성화에 사용). 광고 제거를 샀으면 항상 준비된 상태
    public bool IsReady => AdsRemoved || (sdkReady && rewarded != null && rewarded.CanShowAd());

    // 준비 상태가 바뀔 때 (버튼 켜기/끄기용)
    public event Action<bool> ReadyChanged;

    private string UnitId
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return TestRewardedId;
#else
            return forceTestAds ? TestRewardedId : androidRewardedId;
#endif
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        Log("[Ad] 시작 / 단위 " + UnitId);

#if UNITY_EDITOR
        // 에디터에는 동의 창이 없으므로 확인을 건너뛰고 바로 SDK를 켠다
        InitSdk();
#else
        GatherConsent();
        StartCoroutine(Watchdog());
#endif
    }

    // 20초가 지나도 SDK가 안 켜졌으면 화면 로그에 알려 준다 (원인 찾기용)
    private IEnumerator Watchdog()
    {
        yield return new WaitForSecondsRealtime(20f);
        if (!sdkReady) Log("[Ad] 20초째 SDK 안 켜짐 (initStarted=" + initStarted + ")", true);
    }

    // ---------- 1. 개인정보 동의 (필요한 지역에서만 창이 뜸) ----------
    private void GatherConsent()
    {
        Log("[Ad] 동의 정보 확인 중...");
        var request = new ConsentRequestParameters();

        ConsentInformation.Update(request, (FormError updateError) =>
        {
            RunOnMain(() =>
            {
                if (updateError != null)
                    Log("[Ad] 동의 정보 확인 실패: " + updateError.Message, true);
                else
                    Log("[Ad] 동의 정보 확인 완료");

                // 동의 창이 필요한 지역이면 보여 주고, 아니면 그냥 지나감
                ConsentForm.LoadAndShowConsentFormIfRequired((FormError formError) =>
                {
                    RunOnMain(() =>
                    {
                        if (formError != null)
                            Log("[Ad] 동의 창 오류: " + formError.Message, true);
                        else
                            Log("[Ad] 동의 단계 끝");
                        InitSdk();
                    });
                });
            });
        });
    }

    // ---------- 2. SDK 켜기 ----------
    private void InitSdk()
    {
        if (sdkReady || initStarted) return;

        // 동의가 안 돼서 광고를 요청할 수 없는 상태면 켜지 않음 (에디터는 확인 생략)
#if !UNITY_EDITOR
        if (!ConsentInformation.CanRequestAds())
#else
        if (false)
#endif
        {
            // 네트워크가 잠깐 안 돼서 확인이 실패한 경우를 위해, 30초 뒤에 처음부터 다시 시도 (최대 6번)
            consentRetry++;
            Log("[Ad] 광고 요청 불가 -> " + (consentRetry <= 6 ? "30초 뒤 재시도 " + consentRetry + "/6" : "포기"), true);
            if (consentRetry <= 6) StartCoroutine(RetryConsent(30f));
            return;
        }

        initStarted = true;
        Log("[Ad] SDK 켜는 중...");
        MobileAds.Initialize(_ =>
        {
            RunOnMain(() =>
            {
                sdkReady = true;
                Log("[Ad] SDK 준비 완료");
                Load();
            });
        });
    }

    private IEnumerator RetryConsent(float sec)
    {
        yield return new WaitForSecondsRealtime(sec);
        GatherConsent();
    }

    // ---------- 3. 광고 미리 불러오기 ----------
    private void Load()
    {
        if (!sdkReady || loading || IsReady) return;
        loading = true;
        Log("[Ad] 광고 불러오는 중...");

        if (rewarded != null) { rewarded.Destroy(); rewarded = null; }

        RewardedAd.Load(UnitId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
        {
            RunOnMain(() =>
            {
                loading = false;

                if (error != null || ad == null)
                {
                    Log("[Ad] 불러오기 실패 (코드 " + (error != null ? error.GetCode().ToString() : "-") + "): " + (error != null ? error.GetMessage() : "null"), true);
                    ScheduleRetry();
                    return;
                }

                retry = 0;
                rewarded = ad;
                Log("[Ad] 광고 준비됨");
                ReadyChanged?.Invoke(true);
            });
        });
    }

    // 실패하면 점점 길게 기다렸다가 다시 시도 (15초, 30초, 60초, 최대 2분)
    private void ScheduleRetry()
    {
        ReadyChanged?.Invoke(false);
        retry++;
        float wait = Mathf.Min(15f * Mathf.Pow(2f, retry - 1), 120f);
        StartCoroutine(RetryAfter(wait));
    }

    private IEnumerator RetryAfter(float sec)
    {
        yield return new WaitForSecondsRealtime(sec);
        Load();
    }

    // ---------- 4. 보여 주기 ----------
    // onReward: 광고를 끝까지 봐서 보상을 줘야 할 때 불림
    // onFail:   보상 없이 끝났을 때 불림 (아직 준비 안 됨, 재생 실패, 중간에 닫음 등). 안내 문구에 사용
    public void ShowRewarded(Action onReward, Action<string> onFail = null)
    {
        // 광고 제거 구매자: 광고 없이 바로 보상
        if (AdsRemoved) { onReward?.Invoke(); return; }

        if (showing) { onFail?.Invoke("광고를 재생하는 중이에요."); return; }

        if (!IsReady)
        {
            onFail?.Invoke("광고를 준비하는 중이에요. 잠시 후 다시 눌러 주세요.");
            Load();
            return;
        }

        showing = true;
        bool earned = false;
        RewardedAd ad = rewarded;

        ad.OnAdFullScreenContentClosed += () =>
        {
            RunOnMain(() =>
            {
                showing = false;
                ReadyChanged?.Invoke(false);
                if (earned) onReward?.Invoke();   // 끝까지 본 경우에만 보상
                else onFail?.Invoke("광고를 끝까지 봐야 보상을 받을 수 있어요.");
                rewarded = null;
                Load();                            // 다음 광고 미리 불러오기
            });
        };

        ad.OnAdFullScreenContentFailed += (AdError error) =>
        {
            RunOnMain(() =>
            {
                showing = false;
                Log("[Ad] 재생 실패: " + error.GetMessage(), true);
                ReadyChanged?.Invoke(false);
                rewarded = null;
                onFail?.Invoke("광고를 재생하지 못했어요. 잠시 후 다시 시도해 주세요.");
                Load();
            });
        };

        ad.Show((Reward reward) =>
        {
            RunOnMain(() => earned = true);
        });
    }

    // ---------- 에디터 테스트용 ----------
    [ContextMenu("테스트: 광고 제거 켜기")]
    private void DebugAdsRemovedOn() { SetAdsRemoved(true); Debug.Log("[Ad] 광고 제거 켜짐"); }

    [ContextMenu("테스트: 광고 제거 끄기")]
    private void DebugAdsRemovedOff() { SetAdsRemoved(false); Debug.Log("[Ad] 광고 제거 꺼짐"); }

    // 플레이 중에 이 컴포넌트 우클릭 → "테스트: 광고 보여주기"
    [ContextMenu("테스트: 광고 보여주기")]
    private void DebugShow()
    {
        ShowRewarded(
            () => Debug.Log("[Ad] 보상 지급! (끝까지 봄)"),
            msg => Debug.Log("[Ad] 못 보여줌: " + msg));
    }
}