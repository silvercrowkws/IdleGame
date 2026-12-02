using UnityEngine;

/// <summary>
/// Inspector에서 값을 보여주기만 하고 수정은 못 하게 한다.
/// 사용: [SerializeField, ReadOnly] private int value;
/// </summary>
public class ReadOnlyAttribute : PropertyAttribute { }

#if UNITY_EDITOR
[UnityEditor.CustomPropertyDrawer(typeof(ReadOnlyAttribute))]
public class ReadOnlyDrawer : UnityEditor.PropertyDrawer
{
    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        bool prev = GUI.enabled;
        GUI.enabled = false;   // 회색으로 표시되고 수정 불가
        UnityEditor.EditorGUI.PropertyField(position, property, label, true);
        GUI.enabled = prev;
    }

    public override float GetPropertyHeight(UnityEditor.SerializedProperty property, GUIContent label)
    {
        return UnityEditor.EditorGUI.GetPropertyHeight(property, label, true);
    }
}
#endif