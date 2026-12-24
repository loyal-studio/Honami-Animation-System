using System;
using UnityEditor;
using UnityEngine;
using HonamiAnimationSystem.Runtime.Core;
using HonamiAnimationSystem.Runtime.Riggings;

namespace HonamiAnimationSystem.Editor.Riggings
{
    /// <summary>
    /// Inspector block for constraints that pick their bones from a Honami Avatar. The owner supplies
    /// the per-bone settings and their defaults.
    /// </summary>
    internal sealed class HonamiAvatarTargetList
    {
        private readonly SerializedProperty _honamiAnimator;
        private readonly SerializedProperty _avatar;
        private readonly SerializedProperty _targets;
        private readonly string _ownerName;
        private readonly Action<SerializedProperty> _drawSettings;
        private readonly Action<SerializedProperty> _applyDefaults;

        public HonamiAvatarTargetList(SerializedObject owner, Action<SerializedProperty> drawSettings, Action<SerializedProperty> applyDefaults)
        {
            _honamiAnimator = owner.FindProperty("honamiAnimator");
            _avatar = owner.FindProperty("avatar");
            _targets = owner.FindProperty("avatarTargets");
            _ownerName = owner.targetObject.GetType().Name;
            _drawSettings = drawSettings;
            _applyDefaults = applyDefaults;
        }

        public void Draw()
        {
            HonamiInspectorGUI.SectionHeader("AVATAR OBJECTS");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.PropertyField(_honamiAnimator);
                EditorGUILayout.PropertyField(_avatar);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Populate From Avatar", GUILayout.Height(24))) PopulateFromAvatar();
                    if (GUILayout.Button("Validate Animator", GUILayout.Height(24))) ValidateAnimator();
                    if (GUILayout.Button("Clear", GUILayout.Width(70), GUILayout.Height(24))) _targets.ClearArray();
                }
            }

            EditorGUILayout.Space(5);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                int newSize = EditorGUILayout.IntField("Count", _targets.arraySize);
                if (newSize != _targets.arraySize) _targets.arraySize = newSize;

                for (int i = 0; i < _targets.arraySize; i++)
                {
                    if (!DrawTarget(i)) break;
                }

                if (GUILayout.Button("Add Bone", GUILayout.Height(25)))
                    AddTarget(string.Empty, string.Empty);
            }
        }

        private bool DrawTarget(int index)
        {
            SerializedProperty element = _targets.GetArrayElementAtIndex(index);
            SerializedProperty boneName = element.FindPropertyRelative("boneName");
            SerializedProperty bonePath = element.FindPropertyRelative("bonePath");
            string label = !string.IsNullOrEmpty(boneName.stringValue) ? boneName.stringValue : bonePath.stringValue;
            if (string.IsNullOrEmpty(label)) label = $"Avatar Bone {index}";

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    element.isExpanded = EditorGUILayout.Foldout(element.isExpanded, label, true);
                    if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(70)))
                    {
                        _targets.DeleteArrayElementAtIndex(index);
                        return false;
                    }
                }

                if (element.isExpanded)
                {
                    EditorGUILayout.PropertyField(element.FindPropertyRelative("enabled"));
                    EditorGUILayout.PropertyField(boneName);
                    EditorGUILayout.PropertyField(bonePath);
                    _drawSettings(element);
                }
            }

            return true;
        }

        private void AddTarget(string boneName, string bonePath)
        {
            _targets.InsertArrayElementAtIndex(_targets.arraySize);
            SerializedProperty element = _targets.GetArrayElementAtIndex(_targets.arraySize - 1);
            element.FindPropertyRelative("enabled").boolValue = true;
            element.FindPropertyRelative("boneName").stringValue = boneName;
            element.FindPropertyRelative("bonePath").stringValue = bonePath;
            _applyDefaults(element);
        }

        private void PopulateFromAvatar()
        {
            HonamiAvatar sourceAvatar = _avatar.objectReferenceValue as HonamiAvatar;
            if (sourceAvatar == null && _honamiAnimator.objectReferenceValue is HonamiAnimator animator)
                sourceAvatar = animator.Avatar;

            if (sourceAvatar == null)
            {
                Debug.LogWarning($"{_ownerName}: assign a Honami Avatar or a Honami Animator with Avatar first.");
                return;
            }

            _targets.ClearArray();
            foreach (var bone in sourceAvatar.bones)
            {
                if (bone.enabled) AddTarget(bone.boneName, bone.bonePath);
            }
        }

        private void ValidateAnimator()
        {
            HonamiAnimator animator = _honamiAnimator.objectReferenceValue as HonamiAnimator;
            if (animator == null)
            {
                Debug.LogWarning($"{_ownerName}: assign Honami Animator to validate avatar bone paths.");
                return;
            }

            Transform root = animator.transform;
            animator.TryGetComponent(out HonamiBoneReplacer replacer);

            int resolved = 0;
            int missing = 0;

            for (int i = 0; i < _targets.arraySize; i++)
            {
                SerializedProperty element = _targets.GetArrayElementAtIndex(i);
                if (!element.FindPropertyRelative("enabled").boolValue) continue;

                string boneName = element.FindPropertyRelative("boneName").stringValue;
                string bonePath = element.FindPropertyRelative("bonePath").stringValue;
                Transform bone = null;

                if (replacer != null)
                {
                    bone = replacer.GetReplacement(boneName);
                    if (bone == null && replacer.disableUnreplacedBones)
                    {
                        missing++;
                        Debug.LogWarning($"{_ownerName}: '{boneName}' is disabled by HonamiBoneReplacer because it has no replacement.", animator);
                        continue;
                    }
                }

                if (bone == null)
                    bone = string.IsNullOrEmpty(bonePath) ? root : root.Find(bonePath);

                if (bone != null)
                {
                    resolved++;
                }
                else
                {
                    missing++;
                    Debug.LogWarning($"{_ownerName}: missing avatar bone '{boneName}' at path '{bonePath}'.", animator);
                }
            }

            Debug.Log($"{_ownerName}: avatar validation finished. Resolved: {resolved}, Missing: {missing}.", animator);
        }
    }
}
