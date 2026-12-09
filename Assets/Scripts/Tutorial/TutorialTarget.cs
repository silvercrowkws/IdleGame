using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 튜토리얼이 강조할 수 있는 버튼·칸에 붙이는 표식. id 로 찾는다.
/// 예) 공방 탭 버튼: id = "tab_workshop"
/// 코드로 만든 칸(프리팹에서 생성)은 TutorialTarget.Register("id", rectTransform)로 직접 등록한다.
/// </summary>
public class TutorialTarget : MonoBehaviour
{
    [SerializeField] private string id;

    private static readonly Dictionary<string, RectTransform> map = new Dictionary<string, RectTransform>();

    private void OnEnable()
    {
        if (!string.IsNullOrEmpty(id)) map[id] = (RectTransform)transform;
    }

    private void OnDisable()
    {
        if (!string.IsNullOrEmpty(id) && map.TryGetValue(id, out var rt) && rt == transform) map.Remove(id);
    }

    public static RectTransform Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return map.TryGetValue(id, out var rt) && rt != null && IsVisible(rt) ? rt : null;
    }

    private static readonly List<CanvasGroup> groupBuf = new List<CanvasGroup>();

    // 켜져 있고, 투명 처리(CanvasGroup alpha 0)된 화면 속에 있지 않은지
    private static bool IsVisible(RectTransform rt)
    {
        if (!rt.gameObject.activeInHierarchy) return false;
        rt.GetComponentsInParent(false, groupBuf);
        foreach (var g in groupBuf)
        {
            if (g.alpha <= 0.01f) return false;
            if (g.ignoreParentGroups) break;
        }
        return true;
    }

    public static void Register(string id, RectTransform rt)
    {
        if (!string.IsNullOrEmpty(id) && rt != null) map[id] = rt;
    }

    public static void Unregister(string id)
    {
        if (!string.IsNullOrEmpty(id)) map.Remove(id);
    }
}