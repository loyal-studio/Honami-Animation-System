using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace HonamiAnimationSystem.Runtime.Core
{
    public enum HonamiBroadcastTargetMode
    {
        AllLinked,
        ChildrenOnly,
        ByTag
    }

    public enum HonamiBrainLinkMode
    {
        Childs,
        Manual
    }

    [AddComponentMenu("Honami Animation/Honami Linked Animator Brain")]
    public sealed class HonamiLinkedAnimator : MonoBehaviour
    {
        [Header("Link Settings")]
        public HonamiBrainLinkMode linkMode = HonamiBrainLinkMode.Childs;
        public List<HonamiAnimatorBase> manualAnimators = new List<HonamiAnimatorBase>();

        [Header("Blueprint Graph")]
        public HonamiLinkedAnimatorGraph graph;

        private readonly HashSet<HonamiAnimatorBase> _linkedAnimators = new HashSet<HonamiAnimatorBase>();

        // Controller-backed subset, so parameter broadcasts need no per-call type test.
        private readonly List<HonamiAnimator> _fullAnimators = new List<HonamiAnimator>();

        private readonly HonamiLinkedAnimatorExecutor _executor = new();

        public IReadOnlyCollection<HonamiAnimatorBase> LinkedAnimators => _linkedAnimators;
        public IReadOnlyList<HonamiAnimator> FullAnimators => _fullAnimators;
        public HonamiLinkedAnimatorGraph Graph => graph;
        public IReadOnlyList<HonamiLinkedAnimatorNodeBase> ActiveNodes => _executor.ActiveNodes;

        private void Awake()
        {
            _executor.Initialize(this);
            RefreshLinkedAnimators();
        }

        private void Update()
        {
            if (_executor.HasActiveExecutions)
                _executor.Tick(Time.deltaTime);
        }

        private readonly List<HonamiAnimatorBase> _animatorBuffer = new List<HonamiAnimatorBase>();

        // Anything that plays a state runs user code: state enter/exit callbacks can Link, Unlink or
        // destroy animators, which mutates the very collection being walked. Every fan-out that can
        // reach user code walks a pooled snapshot and filters it lazily.
        private Sweep<HonamiAnimatorBase> SweepLinked(in HonamiLinkedTarget target = default)
        {
            List<HonamiAnimatorBase> snapshot = ListPool<HonamiAnimatorBase>.Get();
            foreach (var animator in _linkedAnimators) snapshot.Add(animator);
            return new Sweep<HonamiAnimatorBase>(this, snapshot, target);
        }

        private Sweep<HonamiAnimator> SweepFull(in HonamiLinkedTarget target = default)
        {
            List<HonamiAnimator> snapshot = ListPool<HonamiAnimator>.Get();
            snapshot.AddRange(_fullAnimators);
            return new Sweep<HonamiAnimator>(this, snapshot, target);
        }

        private ref struct Sweep<T> where T : HonamiAnimatorBase
        {
            private readonly HonamiLinkedAnimator _brain;
            private readonly List<T> _snapshot;
            private readonly HonamiLinkedTarget _target;
            private int _index;
            private int _reached;

            public Sweep(HonamiLinkedAnimator brain, List<T> snapshot, in HonamiLinkedTarget target)
            {
                _brain = brain;
                _snapshot = snapshot;
                _target = target;
                _index = -1;
                _reached = 0;
            }

            public T Current => _snapshot[_index];

            public Sweep<T> GetEnumerator() => this;

            public bool MoveNext()
            {
                Transform root = _target.Mode == HonamiBroadcastTargetMode.ChildrenOnly ? _brain.transform : null;

                while (!_target.IsSatisfied(_reached) && ++_index < _snapshot.Count)
                {
                    if (!_target.Accepts(_snapshot[_index], root, _reached)) continue;

                    _reached++;
                    return true;
                }

                return false;
            }

            public void Dispose() => ListPool<T>.Release(_snapshot);
        }

        public void RefreshLinkedAnimators()
        {
            foreach (var anim in _linkedAnimators)
            {
                if (anim != null && anim._linkedBrain == this)
                    anim._linkedBrain = null;
            }
            _linkedAnimators.Clear();
            _fullAnimators.Clear();

            if (linkMode == HonamiBrainLinkMode.Childs)
            {
                _animatorBuffer.Clear();
                GetComponentsInChildren<HonamiAnimatorBase>(true, _animatorBuffer);
                foreach (var child in _animatorBuffer)
                {
                    if (child != null && !child.preventLinking)
                    {
                        Track(child);
                    }
                }
            }
            else if (linkMode == HonamiBrainLinkMode.Manual)
            {
                if (manualAnimators != null)
                {
                    foreach (var anim in manualAnimators)
                    {
                        if (anim != null && !anim.preventLinking)
                        {
                            Track(anim);
                        }
                    }
                }
            }
        }

        private void Track(HonamiAnimatorBase animator)
        {
            if (!_linkedAnimators.Add(animator)) return;

            animator._linkedBrain = this;
            if (animator is HonamiAnimator full)
                _fullAnimators.Add(full);
        }

        public void Link(HonamiAnimatorBase animator)
        {
            if (animator == null || animator.preventLinking) return;

            Track(animator);

            if (linkMode == HonamiBrainLinkMode.Manual && !manualAnimators.Contains(animator))
                manualAnimators.Add(animator);

            if (animator is HonamiAnimator full && full.CurrentController != null)
                full.SetController(full.CurrentController);
        }

        public void Unlink(HonamiAnimatorBase animator)
        {
            if (animator == null) return;

            _linkedAnimators.Remove(animator);
            if (animator is HonamiAnimator full)
                _fullAnimators.Remove(full);

            if (animator._linkedBrain == this)
                animator._linkedBrain = null;

            if (linkMode == HonamiBrainLinkMode.Manual)
                manualAnimators.Remove(animator);
        }

        private void OnDestroy()
        {
            foreach (var anim in _linkedAnimators)
            {
                if (anim != null && anim._linkedBrain == this)
                    anim._linkedBrain = null;
            }
        }

        /// <summary>
        /// Swaps the controller on every controller-backed linked animator.
        /// </summary>
        public void SetController(
            HonamiRuntimeController newController,
            float transitionDuration = 0f,
            AnimationCurve transitionCurve = null,
            HonamiControllerTransitionMode mode = HonamiControllerTransitionMode.ContinueEvaluating)
        {
            foreach (HonamiAnimator animator in SweepFull())
                animator.SetController(newController, transitionDuration, transitionCurve, mode);
        }

        /// <summary>
        /// Applies a controller profile state on every linked animator that carries a <see cref="HonamiControllerProfile"/>.
        /// </summary>
        public void SetProfile(
            string stateName,
            float transitionDuration = -1f,
            AnimationCurve transitionCurve = null,
            HonamiControllerTransitionMode? mode = null)
        {
            foreach (HonamiAnimator animator in SweepFull())
            {
                if (animator.TryGetComponent<HonamiControllerProfile>(out var profile))
                    profile.SetProfile(stateName, transitionDuration, transitionCurve, mode);
            }
        }

        private float _globalWeight = 1f;

        public float GlobalWeight
        {
            get => _globalWeight;
            set
            {
                _globalWeight = Mathf.Clamp01(value);
                foreach (var animator in _linkedAnimators)
                {
                    if (animator != null) animator.GlobalWeight = _globalWeight;
                }
            }
        }

        /// <summary>
        /// Fires an action on every linked animator the target accepts. Returns how many reacted.
        /// </summary>
        public int SetActionID(HonamiActionID actionId, float transitionDuration = 0.25f, in HonamiLinkedTarget target = default)
        {
            if (actionId == null) return 0;

            int reached = 0;
            foreach (HonamiAnimatorBase animator in SweepLinked(target))
            {
                animator.ReactToAction(actionId, transitionDuration);
                reached++;
            }

            return reached;
        }

        /// <summary>
        /// Plays a state by name - a clip name on Clip Players - on every linked animator the target accepts.
        /// Returns how many were told to play.
        /// </summary>
        public int PlayState(string stateName, float transitionDuration = 0.25f, in HonamiLinkedTarget target = default)
        {
            int reached = 0;
            foreach (HonamiAnimatorBase animator in SweepLinked(target))
            {
                animator.Play(stateName, transitionDuration);
                reached++;
            }

            return reached;
        }

        /// <summary>
        /// Plays a state by Honami name hash. Only controller-backed animators can resolve a hash.
        /// </summary>
        public int PlayState(int stateHash, float transitionDuration = 0.25f, in HonamiLinkedTarget target = default)
        {
            int reached = 0;
            foreach (HonamiAnimator animator in SweepFull(target))
            {
                animator.PlayState(stateHash, transitionDuration);
                reached++;
            }

            return reached;
        }

        public void TrySkipState(int stateHashToSkip, int targetStateHash, float transitionDuration = 0.25f, int layer = 0, bool forceRestart = false, AnimationCurve curve = null, float destinationStartTime = 0f)
        {
            foreach (HonamiAnimator animator in SweepFull())
                animator.TrySkipState(stateHashToSkip, targetStateHash, transitionDuration, layer, forceRestart, curve, destinationStartTime);
        }

        public void TrySkipState(string stateToSkip, string targetState, float transitionDuration = 0.25f, int layer = 0, bool forceRestart = false, AnimationCurve curve = null, float destinationStartTime = 0f)
            => TrySkipState(HonamiAnimatorBase.StringToHash(stateToSkip), HonamiAnimatorBase.StringToHash(targetState), transitionDuration, layer, forceRestart, curve, destinationStartTime);

        public void TrySkipStateByGuid(string guidToSkip, string targetGuid, float transitionDuration = 0.25f, int layer = 0, bool forceRestart = false, AnimationCurve curve = null, float destinationStartTime = 0f)
        {
            foreach (HonamiAnimator animator in SweepFull())
                animator.TrySkipStateByGuid(guidToSkip, targetGuid, transitionDuration, layer, forceRestart, curve, destinationStartTime);
        }

        public void TryAutoSkipState(int stateHashToSkip, int layer = 0, bool ignoreExitTime = false, bool cancelEvents = false)
        {
            foreach (HonamiAnimator animator in SweepFull())
                animator.TryAutoSkipState(stateHashToSkip, layer, ignoreExitTime, cancelEvents);
        }

        public void TryAutoSkipState(string stateToSkip, int layer = 0, bool ignoreExitTime = false, bool cancelEvents = false)
            => TryAutoSkipState(HonamiAnimatorBase.StringToHash(stateToSkip), layer, ignoreExitTime, cancelEvents);

        public void TryAutoSkipStateByGuid(string guidToSkip, int layer = 0, bool ignoreExitTime = false, bool cancelEvents = false)
        {
            foreach (HonamiAnimator animator in SweepFull())
                animator.TryAutoSkipStateByGuid(guidToSkip, layer, ignoreExitTime, cancelEvents);
        }

        public void SetFloat(string name, float value, in HonamiLinkedTarget target = default)
            => SetFloat(HonamiAnimatorBase.StringToHash(name), value, target);

        public void SetFloat(int id, float value, in HonamiLinkedTarget target = default)
        {
            foreach (HonamiAnimator animator in SweepFull(target))
                animator.SetFloat(id, value);
        }

        public void SetInteger(string name, int value, in HonamiLinkedTarget target = default)
            => SetInteger(HonamiAnimatorBase.StringToHash(name), value, target);

        public void SetInteger(int id, int value, in HonamiLinkedTarget target = default)
        {
            foreach (HonamiAnimator animator in SweepFull(target))
                animator.SetInteger(id, value);
        }

        public void SetBool(string name, bool value, in HonamiLinkedTarget target = default)
            => SetBool(HonamiAnimatorBase.StringToHash(name), value, target);

        public void SetBool(int id, bool value, in HonamiLinkedTarget target = default)
        {
            foreach (HonamiAnimator animator in SweepFull(target))
                animator.SetBool(id, value);
        }

        public void SetTrigger(string name, in HonamiLinkedTarget target = default)
            => SetTrigger(HonamiAnimatorBase.StringToHash(name), target);

        public void SetTrigger(int id, in HonamiLinkedTarget target = default)
        {
            foreach (HonamiAnimator animator in SweepFull(target))
                animator.SetTrigger(id);
        }

        public void ResetTrigger(string name, in HonamiLinkedTarget target = default)
            => ResetTrigger(HonamiAnimatorBase.StringToHash(name), target);

        public void ResetTrigger(int id, in HonamiLinkedTarget target = default)
        {
            foreach (HonamiAnimator animator in SweepFull(target))
                animator.ResetTrigger(id);
        }

        public void SetLayerWeight(int layer, float weight)
        {
            for (int i = 0; i < _fullAnimators.Count; i++)
            {
                if (_fullAnimators[i] != null) _fullAnimators[i].SetLayerWeight(layer, weight);
            }
        }

        public void PauseAll()
        {
            foreach (var animator in _linkedAnimators)
            {
                if (animator != null) animator.Pause();
            }
        }

        public void ResumeAll()
        {
            foreach (var animator in _linkedAnimators)
            {
                if (animator != null) animator.Resume();
            }
        }

        public void StopAll()
        {
            foreach (HonamiAnimatorBase animator in SweepLinked())
                animator.StopAll();
        }

        public void TriggerEvent(string eventName)
        {
            if (graph == null) return;
            _executor.TriggerEvent(graph, eventName);
        }

        public void TriggerEvent(HonamiLinkedAnimatorEvent brainEvent) => _executor.TriggerEvent(brainEvent);

        public void StopBrainEvents() => _executor.StopAll();

        /// <summary>
        /// Copies every linked animator the target accepts into <paramref name="result"/> and returns how many were written.
        /// </summary>
        public int GetAllLinkedNonAlloc(System.Span<HonamiAnimatorBase> result, in HonamiLinkedTarget target = default)
        {
            int count = 0;
            foreach (var animator in _linkedAnimators)
            {
                if (count >= result.Length || target.IsSatisfied(count)) break;
                if (!target.Accepts(animator, transform, count)) continue;

                result[count++] = animator;
            }

            return count;
        }

        /// <summary>
        /// Same as GetAllLinkedNonAlloc but restricted to controller-backed animators, so Clip Players are skipped.
        /// </summary>
        public int GetLinkedAnimatorsNonAlloc(System.Span<HonamiAnimator> result, in HonamiLinkedTarget target = default)
        {
            int count = 0;
            for (int i = 0; i < _fullAnimators.Count; i++)
            {
                if (count >= result.Length || target.IsSatisfied(count)) break;
                if (!target.Accepts(_fullAnimators[i], transform, count)) continue;

                result[count++] = _fullAnimators[i];
            }

            return count;
        }

        public bool TryGetAnimatorByTag(HonamiTagID tag, out HonamiAnimator animator)
        {
            for (int i = 0; i < _fullAnimators.Count; i++)
            {
                if (_fullAnimators[i] != null && _fullAnimators[i].linkingTag == tag)
                {
                    animator = _fullAnimators[i];
                    return true;
                }
            }

            animator = null;
            return false;
        }

        /// <summary>
        /// True when at least one controller-backed linked animator currently has the named state active on the layer.
        /// </summary>
        public bool AnyPlayingState(string stateName, int layer = 0)
            => AnyPlayingState(HonamiAnimatorBase.StringToHash(stateName), layer);

        public bool AnyPlayingState(int stateHash, int layer = 0)
        {
            for (int i = 0; i < _fullAnimators.Count; i++)
            {
                if (_fullAnimators[i] != null && _fullAnimators[i].IsStateActive(stateHash, layer)) return true;
            }

            return false;
        }

        /// <summary>
        /// How many controller-backed linked animators currently have the named state active on the layer.
        /// </summary>
        public int CountPlayingState(string stateName, int layer = 0)
        {
            int stateHash = HonamiAnimatorBase.StringToHash(stateName);
            int count = 0;

            for (int i = 0; i < _fullAnimators.Count; i++)
            {
                if (_fullAnimators[i] != null && _fullAnimators[i].IsStateActive(stateHash, layer)) count++;
            }

            return count;
        }
    }
}
