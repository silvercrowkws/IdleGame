using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 일일 퀘스트 테스트: 숫자키로 마지막 칸(5번째) 퀘스트를 원하는 종류로 바꾼다.
/// 1 StartsWith / 2 FindWord / 3 WordLength / 4 ComboChain / 5 FieldWords / 6 Carve / 7 CarveAccuracy (A 등급 이상) / 8 BlowChips / 9 RegisterCustomWord
/// 바꾼 뒤 실제 게임 화면(조판, 조각)에서 해당 행동을 하면 진행도가 오르는지 퀘스트 창에서 확인한다.
/// </summary>
public class Test_06_Quest : TestBase
{
    [Header("바꿀 퀘스트 칸 (-1 이면 마지막 칸)")]
    [SerializeField] private int slotIndex = -1;

    [Header("테스트 값")]
    [SerializeField] private string startsWithInitial = "ㄱ";   // 예: '가수'
    [SerializeField] private int findWordTarget = 2;
    [SerializeField] private int wordLength = 2;
    [SerializeField] private int comboTarget = 3;
    [SerializeField] private string field = "음악";             // 사전의 전문 분야 값과 같아야 함
    [SerializeField] private int fieldWordTarget = 3;
    [SerializeField] private int carveTarget = 1;
    [SerializeField] private int carveAccuracyTarget = 1;
    [SerializeField] private int blowChipTarget = 5;

    protected override void OnTest1(InputAction.CallbackContext context)
        => Replace(QuestType.StartsWith, 1, startsWithInitial);

    protected override void OnTest2(InputAction.CallbackContext context)
        => Replace(QuestType.FindWord, findWordTarget, null);

    protected override void OnTest3(InputAction.CallbackContext context)
        => Replace(QuestType.WordLength, 1, wordLength.ToString());

    protected override void OnTest4(InputAction.CallbackContext context)
        => Replace(QuestType.ComboChain, comboTarget, null);

    protected override void OnTest5(InputAction.CallbackContext context)
        => Replace(QuestType.FieldWords, fieldWordTarget, field);

    protected override void OnTest6(InputAction.CallbackContext context)
        => Replace(QuestType.Carve, carveTarget, null);

    protected override void OnTest7(InputAction.CallbackContext context)
        => Replace(QuestType.CarveAccuracy, carveAccuracyTarget, null);

    protected override void OnTest8(InputAction.CallbackContext context)
        => Replace(QuestType.BlowChips, blowChipTarget, null);

    protected override void OnTest9(InputAction.CallbackContext context)
        => Replace(QuestType.RegisterCustomWord, 1, null);

    private void Replace(QuestType type, int target, string param)
    {
        var mgr = DailyQuestManager.Instance;
        if (mgr == null || !mgr.IsReady)
        {
            Debug.LogWarning("퀘스트 매니저가 아직 준비되지 않았습니다. (신뢰 시간 동기화 대기 중)");
            return;
        }

        if (mgr.ReplaceQuest(slotIndex, type, target, param))
            Debug.Log($"[퀘스트 테스트] 변경: {type}  목표 {target}  param '{param}'");
    }
}