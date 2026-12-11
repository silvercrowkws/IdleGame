using System.Collections;
using System.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 설정 화면. 다른 탭 화면(상점, 도감)처럼 상하단 UI를 숨기고 이 화면을 보여준다.
///
///  SettingsScreen (이 스크립트 + CanvasGroup)
///   ├ ExitButton → Exit()
///   ├ 소리  : 슬라이더 3개(전체, 배경음악, 효과음) + 값 글자
///   ├ 진동  : 버튼 4개 (끄기, 약함, 보통, 강함)
///   ├ 마이크: 상태 글자, 권한 버튼, 안내 글자, 민감도 슬라이더, 입력 막대(Image Filled)
///   └ 초기화: 버튼, 확인 패널(예 / 아니오)
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class SettingsScreen : MonoBehaviour
{
    [Header("튜토리얼")]
    [SerializeField] private Button tutorialReplayButton;   // "튜토리얼 다시 보기"

    [Header("화면 전환")]
    [SerializeField] private CanvasGroup[] normalUI;

    [Header("소리")]
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Slider bgmSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private TMP_Text masterText;
    [SerializeField] private TMP_Text bgmText;
    [SerializeField] private TMP_Text sfxText;
    [Tooltip("효과음 슬라이더를 움직일 때 들려줄 소리 (선택)")]
    [SerializeField] private AudioClip sfxPreview;
    [SerializeField, Range(0f, 1f)] private float previewVolume = 0.6f;

    [Header("진동 (끄기, 약함, 보통, 강함 순서)")]
    [SerializeField] private Button[] vibButtons;
    [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.4f);
    [SerializeField] private Color normalColor = Color.white;

    [Header("마이크")]
    [SerializeField] private BreathInput breath;
    [SerializeField] private TMP_Text micStatusText;
    [SerializeField] private Button micButton;
    [SerializeField] private TMP_Text micButtonLabel;
    [SerializeField] private TMP_Text micHintText;
    [SerializeField] private Slider micSensSlider;
    [SerializeField] private TMP_Text micSensText;
    [SerializeField] private Image micMeterFill;     // Image Type = Filled, Fill Method = Horizontal

    [Header("전체 초기화")]
    [SerializeField] private Button resetButton;
    [SerializeField] private GameObject resetConfirmRoot;
    [SerializeField] private Button resetYesButton;
    [SerializeField] private Button resetNoButton;
    [SerializeField] private TMP_Text resetResultText;

    private CanvasGroup group;
    private AudioSource audioSource;
    private bool isOpen, needOpenSettings, requesting;
    private float meter, lastPreview;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        Apply(group, false);

        if (masterSlider != null) masterSlider.onValueChanged.AddListener(v => { v = Snap(masterSlider, v); SoundSettings.Master = v; ShowPercent(masterText, v); });
        if (bgmSlider != null) bgmSlider.onValueChanged.AddListener(v => { v = Snap(bgmSlider, v); SoundSettings.Bgm = v; ShowPercent(bgmText, v); });
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSfxChanged);

        for (int i = 0; i < vibButtons.Length; i++)
        {
            int level = i;
            if (vibButtons[i] != null) vibButtons[i].onClick.AddListener(() => SetVib(level));
        }

        if (micButton != null) micButton.onClick.AddListener(OnMicButton);
        if (micSensSlider != null) micSensSlider.onValueChanged.AddListener(v => { v = Snap(micSensSlider, v); MicSettings.Sensitivity01 = v; ShowSens(v); ApplyMicEnabled(); });

        if (resetButton != null) resetButton.onClick.AddListener(() => ShowConfirm(true));
        if (resetNoButton != null) resetNoButton.onClick.AddListener(() => ShowConfirm(false));
        if (resetYesButton != null) resetYesButton.onClick.AddListener(DoReset);

        if (tutorialReplayButton != null) tutorialReplayButton.onClick.AddListener(ReplayTutorial);
    }

    // ---------- 화면 전환 ----------
    // 설정 버튼이 부르는 함수
    public void Enter()
    {
        foreach (var g in normalUI) Apply(g, false);
        Apply(group, true);
        isOpen = true;

        RefreshAll();
        ShowConfirm(false);
        if (resetResultText != null) resetResultText.text = "";
        if (MicPermission.IsGranted && breath != null) breath.StartListening();
    }

    // 나가기 버튼이 부르는 함수
    public void Exit()
    {
        isOpen = false;
        if (breath != null) breath.StopListening();
        SoundSettings.Save();
        PlayerPrefs.Save();
        Apply(group, false);
        foreach (var g in normalUI) Apply(g, true);
    }

    private static void Apply(CanvasGroup g, bool on)
    {
        g.alpha = on ? 1f : 0f;
        g.interactable = on;
        g.blocksRaycasts = on;
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) { SoundSettings.Save(); PlayerPrefs.Save(); }
    }

    // 기기 설정에서 마이크를 켜고 돌아왔을 때 상태를 다시 읽는다
    private void OnApplicationFocus(bool focus)
    {
        if (!focus || !isOpen) return;
        RefreshMic();
        if (MicPermission.IsGranted && breath != null) breath.StartListening();
    }

    // ---------- 갱신 ----------
    private void RefreshAll()
    {
        if (masterSlider != null) { masterSlider.SetValueWithoutNotify(SoundSettings.Master); ShowPercent(masterText, SoundSettings.Master); }
        if (bgmSlider != null) { bgmSlider.SetValueWithoutNotify(SoundSettings.Bgm); ShowPercent(bgmText, SoundSettings.Bgm); }
        if (sfxSlider != null) { sfxSlider.SetValueWithoutNotify(SoundSettings.Sfx); ShowPercent(sfxText, SoundSettings.Sfx); }
        RefreshVib();
        if (micSensSlider != null) { micSensSlider.SetValueWithoutNotify(MicSettings.Sensitivity01); ShowSens(MicSettings.Sensitivity01); }
        needOpenSettings = false;
        RefreshMic();
    }

    private static void ShowPercent(TMP_Text t, float v)
    {
        if (t != null) t.text = Mathf.RoundToInt(v * 100f) + "%";
    }

    private void ShowSens(float v)
    {
        if (micSensText == null) return;
        micSensText.text = v <= 0.001f ? "끄기" : v < 0.34f ? "낮음" : v > 0.66f ? "높음" : "보통";
    }

    private const float Step = 0.05f;   // 5%씩

    // 값을 5% 단위로 맞추고, 슬라이더 손잡이도 그 자리로 옮긴다
    private static float Snap(Slider s, float v)
    {
        float snapped = Mathf.Round(v / Step) * Step;
        snapped = Mathf.Clamp01(snapped);
        s.SetValueWithoutNotify(snapped);
        return snapped;
    }

    private void OnSfxChanged(float v)
    {
        v = Snap(sfxSlider, v);
        if (Mathf.Approximately(v, SoundSettings.Sfx)) return;   // 같은 단계면 소리를 또 내지 않음

        SoundSettings.Sfx = v;
        ShowPercent(sfxText, v);
        if (sfxPreview != null && Time.unscaledTime - lastPreview > 0.18f)
        {
            lastPreview = Time.unscaledTime;
            audioSource.PlayOneShot(sfxPreview, previewVolume * v);
        }
    }

    // ---------- 진동 ----------
    private void SetVib(int level)
    {
        Haptics.Level = level;
        RefreshVib();
        Haptics.Preview();   // 고른 세기를 바로 느껴 보게
    }

    private void RefreshVib()
    {
        for (int i = 0; i < vibButtons.Length; i++)
        {
            if (vibButtons[i] == null) continue;
            var img = vibButtons[i].GetComponent<Image>();
            if (img != null) img.color = i == Haptics.Level ? selectedColor : normalColor;
        }
    }

    // ---------- 마이크 ----------
    private void RefreshMic()
    {
        bool granted = MicPermission.IsGranted;
        bool hasDev = MicSettings.HasDevice || !granted;   // 권한이 없을 땐 장치 목록이 비어 있을 수 있음

        if (micStatusText != null)
            micStatusText.text = !granted ? "마이크: 꺼짐"
                               : !MicSettings.Enabled ? "마이크: 사용 안 함"
                               : (hasDev ? "마이크: 켜짐" : "마이크: 장치를 찾을 수 없어요");

        if (micButton != null) micButton.gameObject.SetActive(!granted);
        if (micButtonLabel != null) micButtonLabel.text = needOpenSettings ? "기기 설정 열기" : "마이크 권한 켜기";
        if (micHintText != null)
        {
            micHintText.gameObject.SetActive(!granted);
            micHintText.text = needOpenSettings
                ? "기기 설정 > 권한 > 마이크를 허용으로 바꿔 주세요."
                : "마이크가 꺼져 있으면 불어서 조각을 날릴 수 없어요.";
        }
        if (micSensSlider != null) micSensSlider.interactable = granted;
        if (!granted) meter = 0f;
    }

    private void ApplyMicEnabled()
    {
        if (breath == null) return;
        if (!MicSettings.Enabled) breath.StopListening();
        else if (MicPermission.IsGranted) breath.StartListening();
        RefreshMic();
    }

    private void OnMicButton()
    {
        if (requesting) return;
        if (needOpenSettings) { MicSettings.OpenAppSettings(); return; }
        StartCoroutine(RequestMic());
    }

    private IEnumerator RequestMic()
    {
        requesting = true;
        MicRequestResult result = MicRequestResult.Denied;
        yield return MicSettings.RequestAgain(r => result = r);
        requesting = false;

        needOpenSettings = result == MicRequestResult.Blocked;
        RefreshMic();
        if (result == MicRequestResult.Granted && breath != null) breath.StartListening();
    }

    private void Update()
    {
        if (!isOpen || micMeterFill == null) return;
        float target = (breath != null && MicPermission.IsGranted) ? breath.Power : 0f;
        meter = Mathf.Lerp(meter, Mathf.Clamp01(target), 0.35f);

        var rt = (RectTransform)micMeterFill.transform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(Mathf.Clamp01(meter), 1f);   // 막대 너비를 직접 조절
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // ---------- 전체 초기화 ----------
    private void ShowConfirm(bool on)
    {
        if (resetConfirmRoot != null) resetConfirmRoot.SetActive(on);
    }

    private void DoReset()
    {
        ShowConfirm(false);

        JamoInventory.Instance.ResetAll();       // 자모, 찾은 단어, 잉크, 포인트, 끝말잇기, 방치 진행도
        WordCollection.Instance.ResetAll();      // 도감
        MyDictionary.Instance.ResetAll();        // 나만의 사전
        DailyQuestManager.Instance.ResetAll();   // 일일 퀘스트
        ShopManager.Instance.ResetAll();         // 상점 구매 기록
        AchievementManager.Instance.ResetAll();  // 도전 과제 (추가)
        TutorialManager.ResetAll();              // 튜토리얼 기록 (추가)

        if (resetResultText != null) resetResultText.text = "처음 상태로 되돌렸어요.";

        // 추가: 처음 하는 사람처럼 튜토리얼을 바로 다시 시작
        Exit();
        if (TutorialManager.Instance != null) TutorialManager.Instance.StartFresh();
    }

    // 튜토리얼 다시 보기: 지급·실습은 건너뛰고 설명 위주로 안내
    private void ReplayTutorial()
    {
        Exit();
        if (TutorialManager.Instance != null) TutorialManager.Instance.Restart();
    }

}