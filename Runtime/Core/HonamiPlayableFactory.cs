using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace HonamiAnimationSystem.Runtime.Core
{
    public static class HonamiPlayableFactory
    {
        public static Playable CreateAndConnect(PlayableGraph graph, HonamiRuntimeController controller, HonamiState state, AnimationMixerPlayable parentMixer, int portIndex, System.Func<PlayableGraph, Playable> mirrorFactory = null)
        {
            parentMixer.SetInputWeight(portIndex, 0f);
            var node = controller.GetActiveNode(state);
            if (node == null || node.IsVirtual) return Playable.Null;

            Playable root = node.CreatePlayable(graph, state, mirrorFactory);
            if (root.IsValid()) graph.Connect(root, 0, parentMixer, portIndex);

            return root;
        }

        internal static Playable CreateClipOutput(
            PlayableGraph graph,
            AnimationClip clip,
            float speed,
            float startTime,
            bool loop,
            System.Func<PlayableGraph, Playable> mirrorFactory)
        {
            AnimationClipPlayable clipPlayable = AnimationClipPlayable.Create(graph, clip);
            clipPlayable.SetSpeed(speed);
            clipPlayable.SetTime(startTime);
            clipPlayable.Play();

            if (loop) clipPlayable.SetDuration(Mathf.Infinity);
            if (mirrorFactory == null) return clipPlayable;

            Playable mirrorPlayable = mirrorFactory(graph);
            if (!mirrorPlayable.IsValid()) return clipPlayable;

            mirrorPlayable.SetInputCount(1);
            graph.Connect(clipPlayable, 0, mirrorPlayable, 0);
            mirrorPlayable.SetInputWeight(0, 1f);
            return mirrorPlayable;
        }
    }
}
