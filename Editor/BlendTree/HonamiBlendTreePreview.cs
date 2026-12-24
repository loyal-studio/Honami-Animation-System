using System.Collections.Generic;
using UnityEngine;
using HonamiAnimationSystem.Runtime.Core;
using HonamiAnimationSystem.Editor.Preview;

namespace HonamiAnimationSystem.Editor.BlendTree
{
    /// <summary>
    /// Live skeleton preview for a blend tree, sampled at the state's preview value. Designed to sit
    /// inside the output node card.
    /// </summary>
    internal sealed class HonamiBlendTreePreview : HonamiBlendPreview
    {
        private readonly BlendTreeState _state;

        public HonamiBlendTreePreview(BlendTreeState state) : base("honami-blendtree-preview", 160f)
        {
            _state = state;
        }

        protected override void CollectClips(List<AnimationClip> into)
        {
            var motions = _state.Node?.blendMotions;
            if (motions == null) return;

            foreach (var motion in motions)
            {
                if (motion?.clip != null) into.Add(motion.clip);
            }
        }

        protected override float GetDuration()
        {
            var node = _state.Node;
            if (node == null || node.blendMotions == null || node.blendMotions.Count == 0) return 1f;
            return HonamiBlendTreeEvaluator.GetDurationFromMotions(node.blendMotions, _state.PreviewValue);
        }

        protected override void SamplePose(HonamiPreviewSkeleton skeleton, float normalizedTime)
        {
            bool reversed = _state.State != null && _state.State.isReversed;
            skeleton.SampleBlend(_state.Node.blendMotions, _state.PreviewValue, normalizedTime, reversed);
        }
    }
}
