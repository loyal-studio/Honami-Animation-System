using HonamiAnimationSystem.Runtime.Core;
using UnityEngine;

namespace HonamiAnimationSystem.Runtime.Riggings
{
    // Resolving a bone walks the hierarchy by path and scans the replacer list by name, so it is
    // done once per binding instead of per frame; Reset drops the cache when either can change.
    internal struct HonamiAvatarBoneCache
    {
        private HonamiAnimator _animator;
        private HonamiBoneReplacer _replacer;
        private Transform[] _bones;
        private bool _componentsCached;
        private bool _bonesResolved;

        public readonly Transform this[int index] => _bones[index];

        public void Reset()
        {
            _animator = null;
            _replacer = null;
            _componentsCached = false;
            _bonesResolved = false;
        }

        // Returns true when every entry has to be resolved again.
        public bool Prepare(int count)
        {
            bool resized = _bones == null || _bones.Length != count;
            if (resized) _bones = new Transform[count];

            bool rebuild = resized || !_bonesResolved;
            _bonesResolved = true;
            return rebuild;
        }

        public void Refresh(int index, bool enabled, bool rebuild, Transform owner, HonamiAnimator animator, string boneName, string bonePath)
        {
            if (!enabled)
            {
                _bones[index] = null;
                return;
            }

            // an entry that stayed unresolved keeps retrying, so a bone spawned later still binds
            if (rebuild || _bones[index] == null)
                _bones[index] = Resolve(owner, animator, boneName, bonePath);
        }

        public Transform Resolve(Transform owner, HonamiAnimator animator, string boneName, string bonePath)
        {
            if (!_componentsCached)
            {
                _animator = animator;
                for (Transform p = owner.parent; _animator == null && p != null; p = p.parent)
                    p.TryGetComponent(out _animator);

                if (_animator != null) _animator.TryGetComponent(out _replacer);
                _componentsCached = true;
            }

            if (_animator == null) return null;

            if (_replacer != null)
            {
                Transform replacement = _replacer.GetReplacement(boneName);
                if (replacement != null) return replacement;
                if (_replacer.disableUnreplacedBones) return null;
            }

            Transform root = _animator.transform;
            return string.IsNullOrEmpty(bonePath) ? root : root.Find(bonePath);
        }
    }
}
