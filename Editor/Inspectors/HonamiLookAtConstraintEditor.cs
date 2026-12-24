using UnityEditor;
using UnityEngine;
using HonamiAnimationSystem.Runtime.Riggings;

namespace HonamiAnimationSystem.Editor.Riggings
{
    [CustomEditor(typeof(HonamiLookAtConstraint))]
    [CanEditMultipleObjects]
    public sealed class HonamiLookAtConstraintEditor : UnityEditor.Editor
    {
        private SerializedProperty _targetSource;
        private SerializedProperty _targetMode;
        private SerializedProperty _lookAtType;
        private SerializedProperty _lookAtMode;
        private SerializedProperty _upMode;
        private SerializedProperty _target;
        private SerializedProperty _worldUpObject;
        private SerializedProperty _worldUpAxis;
        private SerializedProperty _boneUpLocalAxis;
        private SerializedProperty _targets;
        private HonamiAvatarTargetList _avatarTargets;
        private SerializedProperty _lerpSpeed;
        private SerializedProperty _limitAngle;
        private SerializedProperty _maxAngle;
        private SerializedProperty _weight;
        private SerializedProperty _eyeTransform;
        private SerializedProperty _eyeCenterOffset;

        private void OnEnable()
        {
            _targetSource = serializedObject.FindProperty("targetSource");
            _targetMode = serializedObject.FindProperty("targetMode");
            _lookAtType = serializedObject.FindProperty("lookAtType");
            _lookAtMode = serializedObject.FindProperty("lookAtMode");
            _upMode = serializedObject.FindProperty("upMode");
            _target = serializedObject.FindProperty("target");
            _worldUpObject = serializedObject.FindProperty("worldUpObject");
            _worldUpAxis = serializedObject.FindProperty("worldUpAxis");
            _boneUpLocalAxis = serializedObject.FindProperty("boneUpLocalAxis");
            _targets = serializedObject.FindProperty("targets");
            _avatarTargets = new HonamiAvatarTargetList(serializedObject, DrawAimSettings, ApplyAvatarTargetDefaults);
            _lerpSpeed = serializedObject.FindProperty("lerpSpeed");
            _limitAngle = serializedObject.FindProperty("limitAngle");
            _maxAngle = serializedObject.FindProperty("maxAngle");
            _weight = serializedObject.FindProperty("weight");
            _eyeTransform = serializedObject.FindProperty("eyeTransform");
            _eyeCenterOffset = serializedObject.FindProperty("eyeCenterOffset");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            HonamiInspectorGUI.SectionHeader("SETTINGS");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(_weight);
                EditorGUILayout.PropertyField(_targetSource);
                if (_targetSource.enumValueIndex == (int)HonamiLookAtTargetSource.Manual)
                    EditorGUILayout.PropertyField(_targetMode);
                EditorGUILayout.PropertyField(_lookAtType);
                EditorGUILayout.PropertyField(_lookAtMode);
                if (_lookAtMode.enumValueIndex != (int)HonamiLookAtMode.LocalRotation)
                    EditorGUILayout.PropertyField(_upMode);
            }

            EditorGUILayout.Space(5);
            HonamiInspectorGUI.SectionHeader("GLOBAL TARGETS");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(_target);
                if (_lookAtMode.enumValueIndex != (int)HonamiLookAtMode.LocalRotation &&
                    _upMode.enumValueIndex == (int)HonamiUpMode.Object)
                    EditorGUILayout.PropertyField(_worldUpObject);
                if (_lookAtMode.enumValueIndex != (int)HonamiLookAtMode.LocalRotation &&
                    _upMode.enumValueIndex == (int)HonamiUpMode.World)
                    EditorGUILayout.PropertyField(_worldUpAxis);
                if (_lookAtMode.enumValueIndex != (int)HonamiLookAtMode.LocalRotation &&
                    _upMode.enumValueIndex == (int)HonamiUpMode.BoneAxis)
                    EditorGUILayout.PropertyField(_boneUpLocalAxis, new GUIContent("Bone Local Up Axis"));
            }

            EditorGUILayout.Space(5);
            if (_targetSource.enumValueIndex == (int)HonamiLookAtTargetSource.Avatar)
            {
                _avatarTargets.Draw();
            }
            else
            {
                DrawManualTargets();
            }

            EditorGUILayout.Space(5);
            HonamiInspectorGUI.SectionHeader("CONSTRAINTS & LIMITS");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(_lerpSpeed);
                EditorGUILayout.PropertyField(_eyeTransform, new GUIContent("Eye Transform", "Optional transform marking the exact center of the eyes. If assigned, ignores Eye Center Offset."));
                EditorGUILayout.PropertyField(_eyeCenterOffset, new GUIContent("Eye Center Offset", "Local-space offset from bone to eye center. Shifts the look origin so the gaze appears to come from the eyes."));
                EditorGUILayout.PropertyField(_limitAngle);
                if (_limitAngle.boolValue)
                    EditorGUILayout.PropertyField(_maxAngle);
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawManualTargets()
        {
            HonamiInspectorGUI.SectionHeader("CONSTRAINED OBJECTS");

            if (_targetMode.enumValueIndex == (int)HonamiTargetMode.Single)
            {
                if (_targets.arraySize == 0) _targets.arraySize = 1;
                DrawTargetSettings(_targets.GetArrayElementAtIndex(0), "Object", true);
                return;
            }

            int newSize = EditorGUILayout.IntField("Count", _targets.arraySize);
            if (newSize != _targets.arraySize) _targets.arraySize = newSize;

            for (int i = 0; i < _targets.arraySize; i++)
            {
                SerializedProperty element = _targets.GetArrayElementAtIndex(i);
                SerializedProperty transformProp = element.FindPropertyRelative("transform");
                string label = transformProp.objectReferenceValue != null ? transformProp.objectReferenceValue.name : $"Object {i}";

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    element.isExpanded = EditorGUILayout.Foldout(element.isExpanded, label, true);
                    if (element.isExpanded)
                    {
                        DrawTargetSettings(element, null, false);
                        if (GUILayout.Button("Remove", EditorStyles.miniButton))
                        {
                            _targets.DeleteArrayElementAtIndex(i);
                            break;
                        }
                    }
                }
            }

            if (GUILayout.Button("Add Object", GUILayout.Height(25)))
            {
                _targets.InsertArrayElementAtIndex(_targets.arraySize);
                SerializedProperty newElement = _targets.GetArrayElementAtIndex(_targets.arraySize - 1);
                newElement.FindPropertyRelative("aimAxis").vector3Value = Vector3.forward;
                newElement.FindPropertyRelative("upAxis").vector3Value = Vector3.up;
                newElement.FindPropertyRelative("weightX").floatValue = 1f;
                newElement.FindPropertyRelative("weightY").floatValue = 1f;
                newElement.FindPropertyRelative("weightZ").floatValue = 1f;
            }
        }

        private static void DrawAimSettings(SerializedProperty prop)
        {
            EditorGUILayout.Space(2);
            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("aimAxis"));
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("upAxis"));
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("rotationOffset"));
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("positionOffset"));

                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField("Axis Weights", EditorStyles.miniLabel);
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("weightX"), new GUIContent("X Weight"));
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("weightY"), new GUIContent("Y Weight"));
                EditorGUILayout.PropertyField(prop.FindPropertyRelative("weightZ"), new GUIContent("Z Weight"));
            }
        }

        private static void ApplyAvatarTargetDefaults(SerializedProperty prop)
        {
            prop.FindPropertyRelative("aimAxis").vector3Value = Vector3.forward;
            prop.FindPropertyRelative("upAxis").vector3Value = Vector3.up;
            prop.FindPropertyRelative("rotationOffset").vector3Value = Vector3.zero;
            prop.FindPropertyRelative("positionOffset").vector3Value = Vector3.zero;
            prop.FindPropertyRelative("weightX").floatValue = 1f;
            prop.FindPropertyRelative("weightY").floatValue = 1f;
            prop.FindPropertyRelative("weightZ").floatValue = 1f;
        }

        private void DrawTargetSettings(SerializedProperty prop, string label, bool showBox)
        {
            if (showBox) EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.PropertyField(prop.FindPropertyRelative("transform"), label != null ? new GUIContent(label) : GUIContent.none);

            DrawAimSettings(prop);

            if (showBox) EditorGUILayout.EndVertical();
        }
    }
}
