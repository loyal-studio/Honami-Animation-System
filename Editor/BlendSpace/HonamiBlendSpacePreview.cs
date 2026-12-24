using System;
using System.Collections.Generic;
using UnityEngine;
using HonamiAnimationSystem.Editor.Preview;
using HonamiAnimationSystem.Runtime.Core;

namespace HonamiAnimationSystem.Editor.BlendSpace
{
    /// <summary>
    /// Live skeleton preview for a blend space: samples the node at the window's current axis values
    /// so dragging a motion or the sample handle updates the pose immediately.
    /// </summary>
    internal sealed class HonamiBlendSpacePreview : HonamiBlendPreview
    {
        private readonly Func<HonamiBlendSpaceNode> _nodeGetter;
        private readonly Func<float[]> _sampleGetter;
        private readonly Func<bool> _reversedGetter;

        public HonamiBlendSpacePreview(Func<HonamiBlendSpaceNode> nodeGetter, Func<float[]> sampleGetter, Func<bool> reversedGetter)
            : base("honami-blendspace-preview", 190f)
        {
            _nodeGetter = nodeGetter;
            _sampleGetter = sampleGetter;
            _reversedGetter = reversedGetter;
            style.flexShrink = 0;
        }

        protected override void CollectClips(List<AnimationClip> into)
        {
            var motions = _nodeGetter()?.blendMotions;
            if (motions == null) return;

            foreach (var motion in motions)
            {
                if (motion?.clip != null) into.Add(motion.clip);
            }
        }

        protected override float GetDuration()
        {
            var node = _nodeGetter();
            int count = node?.blendMotions?.Count ?? 0;
            if (count == 0) return 1f;

            Span<float> weights = count <= 64 ? stackalloc float[count] : new float[count];
            HonamiBlendSpaceSolver.CalculateWeights(node.blendMotions, node.AxisCount, node.spaceType, _sampleGetter(), weights);
            return HonamiBlendSpaceSolver.GetBlendedDuration(node.blendMotions, weights);
        }

        protected override void SamplePose(HonamiPreviewSkeleton skeleton, float normalizedTime)
        {
            var node = _nodeGetter();
            skeleton.SampleBlendSpace(node.blendMotions, node.AxisCount, node.spaceType, _sampleGetter(), normalizedTime, _reversedGetter());
        }
    }
}
