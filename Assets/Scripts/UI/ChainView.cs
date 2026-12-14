using TMPro;
using UnityEngine;

/// <summary>
/// 메인 HUD 칸: 이을 글자와 콤보를 보여준다. (InkView, PointsView 와 같은 방식)
/// 예) "이을 글자 방 · 콤보 3" / "래 (내)" 처럼 두음법칙 글자도 함께 표시
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class ChainView : MonoBehaviour
{
    private TMP_Text text;
    private JamoInventory inventory;

    private void Awake()
    {
        text = GetComponent<TMP_Text>();
    }

    private void Start()
    {
        inventory = JamoInventory.Instance;
        inventory.OnChainChanged += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (inventory != null) inventory.OnChainChanged -= Refresh;
    }

    private void Refresh()
    {
        string hint = WordChain.Hint(inventory.LastChainWord);

        text.text = hint == ""
            ? "끝말잇기 시작 전"
            : $"이을 글자 <b>{hint}</b> · 끝말잇기 콤보 {inventory.Combo}";
    }
}