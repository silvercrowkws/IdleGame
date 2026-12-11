using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class JamoKey : MonoBehaviour
{
    [SerializeField] private TMP_Text glyphText;   // 가운데 큰 글자
    [SerializeField] private TMP_Text countText;   // 오른쪽 아래 수량

    private Button button;

    public void Setup(string glyph, Action<string> onClick)
    {
        button = GetComponent<Button>();
        glyphText.text = glyph;
        button.onClick.AddListener(() => onClick(glyph));
    }

    private bool locked, has;

    public void SetCount(int n)
    {
        countText.text = n.ToString();
        has = n > 0;
        button.interactable = has && !locked;   // 0개이거나 잠겼으면 눌리지 않음
        countText.alpha = has ? 1f : 0.35f;
    }

    // 튜토리얼 중 누르면 안 되는 키를 잠금
    public void SetLocked(bool v)
    {
        locked = v;
        if (button != null) button.interactable = has && !locked;
        glyphText.alpha = v ? 0.3f : 1f;
    }
}