using AuscultaVR.Data;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Editor
{
    /// <summary>Shows importer-owned fields read-only.</summary>
    [CustomPropertyDrawer(typeof(ImporterOwnedAttribute))]
    sealed class ImporterOwnedDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUI.GetPropertyHeight(property, label, true);
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUI.PropertyField(position, property, label, true);
        }
    }
}
