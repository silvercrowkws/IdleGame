using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>
/// 메인 HUD 칸: 도감에 모은 단어 수와 대사전 대비 비율을 보여준다.
/// 예) "도감 128단어 (0.057%)"
/// 분모는 사전 파일에서 불러온 고유 단어 수(WordDictionary.Count)이고, 나만의 사전 단어는 세지 않는다.
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class DexCountView : MonoBehaviour
{
    private TMP_Text text;
    private WordCollection collection;

    private void Awake()
    {
        text = GetComponent<TMP_Text>();
    }

    private void Start()
    {
        collection = WordCollection.Instance;
        collection.OnChanged += Refresh;
        Refresh();

        // 사전이 아직 로딩 중이면 다 불러온 뒤에 퍼센트를 붙인다
        if (!WordDictionary.Instance.IsLoaded)
            StartCoroutine(WaitForDictionary());
    }

    private void OnDestroy()
    {
        if (collection != null) collection.OnChanged -= Refresh;
    }

    private IEnumerator WaitForDictionary()
    {
        var dict = WordDictionary.Instance;
        dict.Ensure();
        yield return new WaitUntil(() => dict.IsLoaded);
        Refresh();
    }

    private void Refresh()
    {
        int found = collection.Count;
        var dict = WordDictionary.Instance;

        if (dict != null && dict.IsLoaded && dict.Count > 0)
        {
            float percent = found * 100f / dict.Count;
            text.text = $"도감 {found:N0}단어 ({percent.ToString("F3", CultureInfo.InvariantCulture)}%)";
        }
        else
        {
            text.text = $"도감 {found:N0}단어";
        }
    }
}