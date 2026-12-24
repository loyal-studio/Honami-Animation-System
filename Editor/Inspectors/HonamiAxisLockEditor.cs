using HonamiAnimationSystem.Runtime.Riggings;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace HonamiAnimationSystem.Editor.Inspectors
{
    [CustomEditor(typeof(HonamiAxisLock))]
    [CanEditMultipleObjects]
    public sealed class HonamiAxisLockEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            root.Add(new PropertyField(serializedObject.FindProperty("weight")));

            var locks = new VisualElement();
            root.Add(locks);
            Rebuild(serializedObject);
            root.TrackSerializedObjectValue(serializedObject, Rebuild);
            return root;

            void Rebuild(SerializedObject so)
            {
                locks.Clear();
                locks.Add(HonamiStateInspector.BuildConstraints(so, so.FindProperty("locks"), "Locked Axes"));
            }
        }
    }
}
