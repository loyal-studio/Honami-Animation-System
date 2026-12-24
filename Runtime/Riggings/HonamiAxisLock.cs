using HonamiAnimationSystem.Runtime.Core;
using UnityEngine;

namespace HonamiAnimationSystem.Runtime.Riggings
{
    [AddComponentMenu("Honami Animation/Riggings/Honami Axis Lock")]
    [DisallowMultipleComponent]
    public sealed class HonamiAxisLock : HonamiRig, IEarlyInitRig
    {
        public HonamiConstraints locks;

        private Transform _bone;
        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private Vector3 _restScale;
        private bool _restCaptured;

        public override bool RunsLast => true;

        private void Awake() => EarlyInit();

        // Play Mode only, so the bone stays freely editable while authoring.
        public void EarlyInit()
        {
            if (_restCaptured || !Application.isPlaying) return;

            _bone = transform;
            _bone.GetLocalPositionAndRotation(out _restPosition, out _restRotation);
            _restScale = _bone.localScale;
            _restCaptured = true;
        }

        public override void ResetRig() { }

        public override void ProcessRig(float deltaTime)
        {
            float w = EffectiveWeight;
            if (!_restCaptured || w <= 0.001f) return;

            bool lockRotation = locks.lockRotationX || locks.lockRotationY || locks.lockRotationZ;

            if (lockRotation || locks.lockPositionX || locks.lockPositionY || locks.lockPositionZ)
            {
                _bone.GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                BlendLocked(ref position, _restPosition, locks.lockPositionX, locks.lockPositionY, locks.lockPositionZ, w);
                if (lockRotation) rotation = Quaternion.Slerp(rotation, RemoveLockedRotation(rotation), w);
                _bone.SetLocalPositionAndRotation(position, rotation);
            }

            if (locks.lockScaleX || locks.lockScaleY || locks.lockScaleZ)
            {
                Vector3 scale = _bone.localScale;
                BlendLocked(ref scale, _restScale, locks.lockScaleX, locks.lockScaleY, locks.lockScaleZ, w);
                _bone.localScale = scale;
            }
        }

        private static void BlendLocked(ref Vector3 value, in Vector3 rest, bool x, bool y, bool z, float w)
        {
            if (x) value.x = Mathf.Lerp(value.x, rest.x, w);
            if (y) value.y = Mathf.Lerp(value.y, rest.y, w);
            if (z) value.z = Mathf.Lerp(value.z, rest.z, w);
        }

        // Quaternion components relative to rest instead of Euler angles: no gimbal flips near 90 degrees.
        private Quaternion RemoveLockedRotation(Quaternion rotation)
        {
            Quaternion delta = Quaternion.Inverse(_restRotation) * rotation;
            if (locks.lockRotationX) delta.x = 0f;
            if (locks.lockRotationY) delta.y = 0f;
            if (locks.lockRotationZ) delta.z = 0f;
            return _restRotation * Quaternion.Normalize(delta);
        }
    }
}
