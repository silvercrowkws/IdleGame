using System;
using System.Collections;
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

    private RewardedAd rewarded;
    private bool sdkReady, loading, showing;
    private int retry;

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
        Debug.Log("[Ad] AdManager 시작 (광고 단위: " + UnitId + ")");

#if UNITY_EDITOR
        // 에디터에는 동의 창이 없으므로 확인을 건너뛰고 바로 SDK를 켠다
        InitSdk();
#else
        GatherConsent();
#endif
    }

    // ---------- 1. 개인정보 동의 (필요한 지역에서만 창이 뜸) ----------
    private void GatherConsent()
    {
        var request = new ConsentRequestParameters();

        ConsentInformation.Update(request, (FormError updateError) =>
        {
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (updateError != null)
                    Debug.LogWarning("[Ad] 동의 정보 확인 실패: " + updateError.Message);

                // 동의 창이 필요한 지역이면 보여 주고, 아니면 그냥 지나감
                ConsentForm.LoadAndShowConsentFormIfRequired((FormError formError) =>
                {
                    MobileAdsEventExecutor.ExecuteInUpdate(() =>
                    {
                        if (formError != null)
                            Debug.LogWarning("[Ad] 동의 창 오류: " + formError.Message);
                        InitSdk();
                    });
                });
            });
        });
    }

    // ---------- 2. SDK 켜기 ----------
    private void InitSdk()
    {
        if (sdkReady) return;

        // 동의가 안 돼서 광고를 요청할 수 없는 상태면 켜지 않음 (에디터는 확인 생략)
#if !UNITY_EDITOR
        if (!ConsentInformation.CanRequestAds())
#else
        if (false)
#endif
        {
            Debug.Log("[Ad] 광고 요청 불가 (동의 필요)");
            return;
        }

        MobileAds.Initialize(_ =>
        {
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                sdkReady = true;
                Debug.Log("[Ad] SDK 준비 완료");
                Load();
            });
        });
    }

    // ---------- 3. 광고 미리 불러오기 ----------
    private void Load()
    {
        if (!sdkReady || loading || IsReady) return;
        loading = true;

        if (rewarded != null) { rewarded.Destroy(); rewarded = null; }

        RewardedAd.Load(UnitId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
        {
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                loading = false;

                if (error != null || ad == null)
                {
                    Debug.LogWarning("[Ad] 불러오기 실패: " + (error != null ? error.GetMessage() : "null"));
                    ScheduleRetry();
                    return;
                }

                retry = 0;
                rewarded = ad;
                Debug.Log("[Ad] 광고 준비됨");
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
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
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
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                showing = false;
                Debug.LogWarning("[Ad] 재생 실패: " + error.GetMessage());
                ReadyChanged?.Invoke(false);
                rewarded = null;
                onFail?.Invoke("광고를 재생하지 못했어요. 잠시 후 다시 시도해 주세요.");
                Load();
            });
        };

        ad.Show((Reward reward) =>
        {
            MobileAdsEventExecutor.ExecuteInUpdate(() => earned = true);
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