using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 모든 저장 데이터를 처음 상태로 되돌린다 (되돌릴 수 없음).
///  - 자모 인벤토리, 찾은 단어, 잉크, 포인트, 끝말잇기, 방치 진행도 (inventory.json)
///  - 도감 (dex.json), 나만의 사전 (mydict.json), 일일 퀘스트 (quest.json), 상점 (shop.json)
///
/// 사용: 빈 오브젝트에 붙이고, 컴포넌트 ⋮ 메뉴의 "전체 초기화"를 누른다 (Play 중).
/// 플레이 중이 아닐 때는 상단 메뉴 Tools > 저장 데이터 > 파일 모두 삭제 를 쓴다.
/// </summary>
public class GameResetter : MonoBehaviour
{
    [Tooltip("켜면 빌드(실기기)에서도 초기화가 동작한다. 평소에는 꺼 둘 것")]
    [SerializeField] private bool allowInBuild = false;

    [ContextMenu("전체 초기화 (되돌릴 수 없음)")]
    public void ResetEverything()
    {
        if (!Application.isEditor && !allowInBuild)
        {
            Debug.LogWarning("GameResetter: 빌드에서는 초기화할 수 없어요. (Allow In Build가 꺼져 있음)");
            return;
        }
        if (!Application.isPlaying)
        {
            Debug.LogWarning("GameResetter: Play 중에만 쓸 수 있어요. 지금은 Tools > 저장 데이터 > 파일 모두 삭제를 쓰세요.");
            return;
        }

        JamoInventory.Instance.ResetAll();       // 자모, 찾은 단어, 잉크, 포인트, 끝말잇기, 방치 진행도
        WordCollection.Instance.ResetAll();      // 도감
        MyDictionary.Instance.ResetAll();        // 나만의 사전
        DailyQuestManager.Instance.ResetAll();   // 일일 퀘스트
        ShopManager.Instance.ResetAll();         // 상점 구매 기록
        AchievementManager.Instance.ResetAll();  // 도전 과제
        TutorialManager.ResetAll();              // 튜토리얼 기록
        AdLimits.ResetAll();                     // 광고 제거 구매 기록은 지우지 않음

        Debug.Log("게임을 처음 상태로 초기화했습니다.");
    }

    public static readonly string[] SaveFiles =
    {
        "inventory.json", "dex.json", "mydict.json", "quest.json", "shop.json", "achievements.json"
    };

#if UNITY_EDITOR
    [MenuItem("Tools/저장 데이터/파일 모두 삭제 (Play 중이 아닐 때)")]
    private static void DeleteFiles()
    {
        if (Application.isPlaying)
        {
            EditorUtility.DisplayDialog("저장 데이터", "Play를 멈춘 뒤에 사용하세요.\n(Play 중에는 GameResetter의 전체 초기화를 쓰세요)", "확인");
            return;
        }
        if (!EditorUtility.DisplayDialog("저장 데이터 삭제",
                "inventory, dex, mydict, quest, shop, achievements 저장 파일을 모두 삭제합니다.\n되돌릴 수 없어요.", "삭제", "취소")) return;

        int n = 0;
        foreach (string name in SaveFiles)
        {
            foreach (string suffix in new[] { "", ".bak", ".tmp" })
            {
                string path = Path.Combine(Application.persistentDataPath, name + suffix);
                if (File.Exists(path)) { File.Delete(path); n++; }
            }
        }
        Debug.Log($"저장 파일 {n}개를 삭제했습니다.");
    }

    [MenuItem("Tools/저장 데이터/저장 폴더 열기")]
    private static void OpenFolder()
    {
        EditorUtility.RevealInFinder(Application.persistentDataPath);
    }
#endif
}