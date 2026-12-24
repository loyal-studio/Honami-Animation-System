using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Pool;
using HonamiAnimationSystem.Runtime.Core;

namespace HonamiAnimationSystem.Runtime.Riggings
{
    /// <summary>
    /// Collects the <see cref="HonamiRig"/> components under one animator and drives them, either as
    /// playables spliced into the animation graph or, for rigs that produce no playable, as a
    /// post-evaluation pass.
    /// </summary>
    [AddComponentMenu("Honami Animation/Honami Rigging Processor")]
    [ExecuteAlways]
    public sealed class HonamiRiggingProcessor : MonoBehaviour
    {
        private readonly List<HonamiRig> _rigs = new();
        private readonly List<HonamiRig> _graphBoundRigs = new();
        private readonly List<HonamiRig> _postEvaluationRigs = new();

        private bool _boundToGraph;

        // Rig callbacks are user code and may enable, disable or reparent rigs, which mutates the very
        // list being walked, so every driving loop iterates a pooled snapshot instead.
        private static PooledObject<List<HonamiRig>> Snapshot(List<HonamiRig> source, out List<HonamiRig> sweep)
        {
            PooledObject<List<HonamiRig>> lease = ListPool<HonamiRig>.Get(out sweep);
            sweep.AddRange(source);
            return lease;
        }

        /// <summary>
        /// Every rig this processor owns, in evaluation order.
        /// </summary>
        public IReadOnlyList<HonamiRig> Rigs => _rigs;

        /// <summary>
        /// The rigs that produced an animation playable and run inside the graph.
        /// </summary>
        public IReadOnlyList<HonamiRig> GraphBoundRigs => _graphBoundRigs;

        /// <summary>
        /// The rigs with no playable, driven from <see cref="ProcessPostEvaluationRigs"/> after the graph evaluates.
        /// </summary>
        public IReadOnlyList<HonamiRig> PostEvaluationRigs => _postEvaluationRigs;

        /// <summary>
        /// True once an animator has spliced this processor into its playable graph.
        /// </summary>
        public bool IsBoundToGraph => _boundToGraph;

        private void OnEnable()
        {
            RefreshRigs();
        }

        private static int IndexOfRig(List<HonamiRig> rigs, HonamiRig rig)
        {
            for (int i = 0; i < rigs.Count; i++)
            {
                if (ReferenceEquals(rigs[i], rig)) return i;
            }

            return -1;
        }

        private static void RemoveRig(List<HonamiRig> rigs, HonamiRig rig)
        {
            int index = IndexOfRig(rigs, rig);
            if (index >= 0) rigs.RemoveAt(index);
        }

        private static void AddRig(List<HonamiRig> rigs, HonamiRig rig)
        {
            int index = rigs.Count;
            if (!rig.RunsLast)
            {
                while (index > 0 && rigs[index - 1].RunsLast) index--;
            }

            rigs.Insert(index, rig);
        }

        public void RegisterRig(HonamiRig rig)
        {
            if (rig == null || IndexOfRig(_rigs, rig) >= 0) return;

            AddRig(_rigs, rig);
            rig.ResetRig();

            if (_boundToGraph && IndexOfRig(_postEvaluationRigs, rig) < 0 && IndexOfRig(_graphBoundRigs, rig) < 0)
            {
                AddRig(_postEvaluationRigs, rig);
            }
        }

        // ReferenceEquals, not Unity's ==: a rig already torn down on the native side still has to be
        // pulled out of these lists, and the == overload would report it as null and skip the removal.
        public void UnregisterRig(HonamiRig rig)
        {
            if (ReferenceEquals(rig, null)) return;

            RemoveRig(_rigs, rig);
            RemoveRig(_graphBoundRigs, rig);
            RemoveRig(_postEvaluationRigs, rig);
        }

        private void LateUpdate()
        {
            if (_boundToGraph && Application.isPlaying) return;

            float deltaTime = Time.deltaTime;
            using (Snapshot(_rigs, out List<HonamiRig> sweep))
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    HonamiRig rig = sweep[i];
                    if (rig && rig.enabled && rig.gameObject.activeInHierarchy)
                        rig.ProcessRig(deltaTime);
                }
            }
        }

        private void OnDestroy()
        {
            DisposeAllJobs();
        }

        public Playable InsertIntoGraph(Animator animator, PlayableGraph graph, Playable previousPlayable)
        {
            DisposeAllJobs();
            RefreshRigs();

            Playable current = previousPlayable;
            using (Snapshot(_rigs, out List<HonamiRig> sweep))
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    HonamiRig rig = sweep[i];
                    if (rig == null || !rig.gameObject.activeInHierarchy) continue;

                    Playable rigPlayable = rig.CreatePlayable(animator, graph);
                    if (!rigPlayable.IsValid())
                    {
                        _postEvaluationRigs.Add(rig);
                        continue;
                    }

                    graph.Connect(current, 0, rigPlayable, 0);
                    rigPlayable.SetInputWeight(0, 1f);
                    current = rigPlayable;

                    _graphBoundRigs.Add(rig);
                }
            }

            // the animator drives every rig from here on, even when none of them produced a playable -
            // letting LateUpdate run them too would tick stateful rigs twice per frame
            _boundToGraph = true;
            return current;
        }

        public void PrepareAllRigs(float deltaTime)
        {
            using (Snapshot(_graphBoundRigs, out List<HonamiRig> sweep))
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    HonamiRig rig = sweep[i];
                    if (rig != null) rig.PrepareJobData(deltaTime);
                }
            }
        }

        public void ProcessPostEvaluationRigs(float deltaTime)
        {
            using (Snapshot(_postEvaluationRigs, out List<HonamiRig> sweep))
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    HonamiRig rig = sweep[i];
                    if (rig != null && rig.enabled) rig.ProcessRig(deltaTime);
                }
            }
        }

        public void RefreshRigs()
        {
            if (!this) return;

            using (ListPool<HonamiRig>.Get(out List<HonamiRig> found))
            {
                GetComponentsInChildren(true, found);

                _rigs.Clear();
                for (int i = 0; i < found.Count; i++)
                {
                    HonamiRig rig = found[i];
                    if (rig != null && IsMyRig(rig)) AddRig(_rigs, rig);
                }
            }

            // Second pass, once _rigs is complete: ResetRig and EarlyInit run user code that may refresh again.
            using (Snapshot(_rigs, out List<HonamiRig> sweep))
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    HonamiRig rig = sweep[i];
                    if (rig == null) continue;

                    rig.ResetRig();
                    if (rig is IEarlyInitRig earlyInit) earlyInit.EarlyInit();
                }
            }
        }

        // A nested processor or animator claims the rigs below it, so stop the walk there.
        private bool IsMyRig(HonamiRig rig)
        {
            Transform current = rig.transform;
            while (current != null)
            {
                if (current == transform) return true;
                if (current.TryGetComponent<HonamiRiggingProcessor>(out _) || current.TryGetComponent<HonamiAnimatorBase>(out _)) return false;
                current = current.parent;
            }

            return false;
        }

        private void DisposeAllJobs()
        {
            using (Snapshot(_graphBoundRigs, out List<HonamiRig> sweep))
            {
                // ReferenceEquals: a destroyed rig still owns native job memory that must be released.
                for (int i = 0; i < sweep.Count; i++)
                {
                    if (!ReferenceEquals(sweep[i], null)) sweep[i].DisposeJobData();
                }
            }

            _graphBoundRigs.Clear();
            _postEvaluationRigs.Clear();
            _boundToGraph = false;
        }
    }
}
