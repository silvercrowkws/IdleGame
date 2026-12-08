using UnityEngine;

/// <summary>
/// 소리 크기 설정 (전체 / 배경음악 / 효과음). 값은 PlayerPrefs에 저장된다.
///  - 전체  : AudioListener.volume 으로 모든 소리에 적용
///  - 배경음악: BgmPlayer.Volume 에 곱해짐
///  - 효과음 : 효과음을 내는 곳에서 PlayOneShot 볼륨에 SoundSettings.Sfx 를 곱해 쓴다
/// </summary>
public static class SoundSettings
{
    private const string MasterKey = "vol_master";
    private const string SfxKey = "vol_sfx";

    public static float Master
    {
        get => PlayerPrefs.GetFloat(MasterKey, 1f);
        set
        {
            PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value));
            AudioListener.volume = Mathf.Clamp01(value);
        }
    }

    public static float Bgm
    {
        get => BgmPlayer.Volume;
        set => BgmPlayer.Volume = value;
    }

    public static float Sfx
    {
        get => PlayerPrefs.GetFloat(SfxKey, 1f);
        set => PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value));
    }

    public static void Save() => PlayerPrefs.Save();

    // 게임이 시작될 때 저장된 전체 소리 크기를 적용 (씬에 따로 둘 필요 없음)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        AudioListener.volume = Master;
    }
}