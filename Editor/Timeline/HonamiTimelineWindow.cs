using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using HonamiAnimationSystem.Runtime.Core;
using HonamiAnimationSystem.Runtime.Timeline;

namespace HonamiAnimationSystem.Editor.Timeline
{
    public sealed class HonamiTimelineWindow : EditorWindow
    {
        private const string TabsSessionKey = "Honami_Timeline_Tabs";

        private readonly List<TimelineState> _tabs = new();
        private readonly List<TimelineState> _sampleBuffer = new();
        private int _activeIndex;
        private double _lastIdleSampleTime;

        private HonamiNotificationPanel _notificationPanel;
        private TimelineToolbarView _toolbarView;
        private HonamiTabBar _tabBar;
        private TimelinePanelView _panel;
        [NonSerialized] private bool _refreshQueued;
        [NonSerialized] private bool _previewing;

        private TimelineState Active
        {
            get
            {
                if (_tabs.Count == 0) return null;
                _activeIndex = Mathf.Clamp(_activeIndex, 0, _tabs.Count - 1);
                return _tabs[_activeIndex];
            }
        }

        [MenuItem("Window/Honami/Honami Timeline")]
        public static void OpenWindow()
        {
            var w = GetWindow<HonamiTimelineWindow>();
            w.titleContent = HonamiEditorIcons.IconContent("HonamiTimelineWhite", "Honami Timeline");
            w.minSize = new Vector2(600, 300);
        }

        public static void InspectState(HonamiRuntimeController controller, string stateGuid)
        {
            var w = GetWindow<HonamiTimelineWindow>();
            if (w == null || controller == null) return;
            w.FocusOrOpenState(controller, stateGuid);
        }

        public static void InspectTimeline(HonamiTimeline timeline)
        {
            var w = GetWindow<HonamiTimelineWindow>();
            if (w == null || timeline == null) return;
            w.FocusOrOpenTimeline(timeline);
        }

        [UnityEditor.Callbacks.OnOpenAsset(0)]
#if UNITY_6000_5_OR_NEWER
        public static bool OnOpenAsset(EntityId entityId, int line)
        {
            var obj = EditorUtility.EntityIdToObject(entityId);
#else
        public static bool OnOpenAsset(int instanceID, int line)
        {
            var obj = EditorUtility.InstanceIDToObject(instanceID);
#endif
            if (obj is HonamiTimeline timeline)
            {
                InspectTimeline(timeline);
                return true;
            }
            return false;
        }

        private void OnEnable()
        {
            titleContent = HonamiEditorIcons.IconContent("HonamiTimelineWhite", "Honami Timeline");

            _refreshQueued = false;
            RestoreTabs();

            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
            HonamiAppearanceSettings.Changed -= OnAppearanceChanged;
            HonamiAppearanceSettings.Changed += OnAppearanceChanged;
            Selection.selectionChanged -= OnSelectionChanged;
            Selection.selectionChanged += OnSelectionChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            PrefabStage.prefabSaving -= OnPrefabSaving;
            PrefabStage.prefabSaving += OnPrefabSaving;

            ConstructLayout();
        }

        private void OnDisable()
        {
            SaveTabs();

            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.delayCall -= ProcessQueuedRefresh;
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            PrefabStage.prefabSaving -= OnPrefabSaving;
            HonamiAppearanceSettings.Changed -= OnAppearanceChanged;
            _appearanceRebuild?.Cancel();
            _refreshQueued = false;

            StopPreview();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (_previewing && change is PlayModeStateChange.ExitingEditMode or PlayModeStateChange.ExitingPlayMode)
                DisablePreview();
        }

        // The preview pose must not end up in the saved file; the next editor tick brings the preview back.
        private void OnSceneSaving(Scene scene, string path) => PausePreview();
        private void OnPrefabSaving(GameObject prefabRoot) => PausePreview();

        private void PausePreview()
        {
            if (_previewing) StopPreview();
        }

        private void StopPreview()
        {
            _previewing = false;
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i] == null) continue;
                _tabs[i].ClearCache();
                _tabs[i].LastSampledTime = float.NaN;
            }
            TimelinePreview.Stop();
        }

        private void DisablePreview()
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i] == null) continue;
                _tabs[i].PreviewEnabled = false;
                _tabs[i].IsPlaying = false;
                _tabs[i].IsRecording = false;
            }
            StopPreview();
            RequestRefreshViews();
        }

        private void OnUndoRedoPerformed() => RequestRefreshViews();

        private static TimelineState NewTabState()
        {
            var s = new TimelineState();
            s.LoadSettings();
            return s;
        }

        private static bool IsTabEmpty(TimelineState s) =>
            s.Controller == null && s.ActiveTimeline == null && s.ActiveClip == null;

        private void FocusOrOpenState(HonamiRuntimeController controller, string stateGuid)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t.Mode == TimelineMode.HonamiState && t.Controller == controller && t.SelectedState?.guid == stateGuid)
                {
                    SelectTab(i);
                    return;
                }
            }

            var target = Active != null && IsTabEmpty(Active) ? Active : null;
            if (target == null)
            {
                target = NewTabState();
                _tabs.Add(target);
            }

            target.Mode = TimelineMode.HonamiState;
            target.Controller = controller;
            target.SelectedState = controller.ActiveStates.FirstOrDefault(s => s != null && s.guid == stateGuid);
            target.SelectedLayerIndex = target.SelectedState != null ? target.SelectedState.layerIndex : -1;
            SelectTab(_tabs.IndexOf(target));
        }

        private void FocusOrOpenTimeline(HonamiTimeline timeline)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t.Mode == TimelineMode.HonamiTimeline && t.ActiveTimeline == timeline)
                {
                    SelectTab(i);
                    return;
                }
            }

            var target = Active != null && IsTabEmpty(Active) ? Active : null;
            if (target == null)
            {
                target = NewTabState();
                _tabs.Add(target);
            }

            target.Mode = TimelineMode.HonamiTimeline;
            target.ActiveTimeline = timeline;
            target.PlayheadTime = 0f;
            target.IsPlaying = false;
            SelectTab(_tabs.IndexOf(target));
        }

        private void SelectTab(int index)
        {
            _activeIndex = Mathf.Clamp(index, 0, _tabs.Count - 1);
            ConstructLayout();
            RequestRefreshViews();
        }

        private void CloseTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;
            _tabs[index].ClearCache();
            if (_tabs[index].PreviewEnabled)
                HonamiTimelineModuleEditorRegistry.StopAllPreviews();
            _tabs.RemoveAt(index);

            if (index < _activeIndex) _activeIndex--;
            _activeIndex = Mathf.Clamp(_activeIndex, 0, _tabs.Count - 1);

            ConstructLayout();
            RequestRefreshViews();
        }

        private void AddTab()
        {
            _tabs.Add(NewTabState());
            SelectTab(_tabs.Count - 1);
        }

        private static bool IsSameTabContent(TimelineState a, TimelineState b)
        {
            if (a.Mode != b.Mode) return false;
            return a.Mode switch
            {
                TimelineMode.HonamiTimeline => a.ActiveTimeline != null && a.ActiveTimeline == b.ActiveTimeline,
                TimelineMode.HonamiClipEdit => a.ActiveClip != null && a.ActiveClip == b.ActiveClip,
                _ => a.Controller != null && a.Controller == b.Controller &&
                     (a.SelectedState?.guid ?? string.Empty) == (b.SelectedState?.guid ?? string.Empty)
            };
        }

        private bool DeduplicateTabs()
        {
            if (_tabs.Count < 2) return false;
            var active = Active;
            bool removedAny = false;

            for (int i = 0; i < _tabs.Count; i++)
            {
                var keeper = _tabs[i];
                if (keeper == null) continue;
                for (int j = _tabs.Count - 1; j > i; j--)
                {
                    var other = _tabs[j];
                    if (other == null || !IsSameTabContent(keeper, other)) continue;
                    if (other == active)
                    {
                        _tabs[i] = other;
                        _tabs[j] = keeper;
                        keeper = other;
                    }
                    _tabs[j].ClearCache();
                    _tabs.RemoveAt(j);
                    removedAny = true;
                }
            }

            if (removedAny)
                _activeIndex = Mathf.Max(0, _tabs.IndexOf(active));
            return removedAny;
        }

        private void OnSelectionChanged()
        {
            if (Selection.activeObject is HonamiTimeline timeline)
            {
                for (int i = 0; i < _tabs.Count; i++)
                {
                    if (_tabs[i].Mode == TimelineMode.HonamiTimeline && _tabs[i].ActiveTimeline == timeline)
                    {
                        if (i != _activeIndex) SelectTab(i);
                        Repaint();
                        RequestRefreshViews();
                        return;
                    }
                }

                var s = Active;
                if (s == null)
                {
                    FocusOrOpenTimeline(timeline);
                    return;
                }
                s.Mode = TimelineMode.HonamiTimeline;
                if (s.ActiveTimeline != timeline)
                {
                    s.ActiveTimeline = timeline;
                    s.PlayheadTime = 0f;
                    s.IsPlaying = false;
                    s.ClearCache();
                }
                Repaint();
                RequestRefreshViews();
            }
            else if (Selection.activeGameObject != null)
            {
                var director = Selection.activeGameObject.GetComponentInParent<HonamiDirector>(true);
                if (director != null && director.Timeline != null)
                {
                    for (int i = 0; i < _tabs.Count; i++)
                    {
                        if (_tabs[i].Mode == TimelineMode.HonamiTimeline && _tabs[i].ActiveTimeline == director.Timeline)
                        {
                            if (i != _activeIndex) SelectTab(i);
                            _tabs[i].ForgetDirector();
                            Repaint();
                            RequestRefreshViews();
                            return;
                        }
                    }

                    var s = Active;
                    if (s == null)
                    {
                        FocusOrOpenTimeline(director.Timeline);
                        return;
                    }
                    s.Mode = TimelineMode.HonamiTimeline;
                    if (s.ActiveTimeline != director.Timeline)
                    {
                        s.ActiveTimeline = director.Timeline;
                        s.PlayheadTime = 0f;
                        s.IsPlaying = false;
                        s.ClearCache();
                    }
                    else
                    {
                        s.ForgetDirector();
                    }
                    Repaint();
                    RequestRefreshViews();
                    return;
                }

                var activeState = Active;
                if (activeState != null && activeState.Mode == TimelineMode.HonamiState)
                {
                    RebindToSelectedAnimator(activeState);
                    activeState.ClearCache();
                }
                RequestRefreshViews();
            }
            else
            {
                var s = Active;
                if (s != null && s.Mode == TimelineMode.HonamiState)
                {
                    RebindToSelectedAnimator(s);
                    s.ClearCache();
                }
                RequestRefreshViews();
            }
        }

        // A tab opened from one animator stays pinned to that animator's override controller, so selecting a
        // sibling instance of the same base graph previewed the wrong controller until the tab was reopened.
        private static void RebindToSelectedAnimator(TimelineState s)
        {
            if (s.Mode != TimelineMode.HonamiState || s.Controller == null) return;

            var go = Selection.activeGameObject;
            if (go == null) return;

            var anim = go.GetComponentInParent<HonamiAnimator>(true);
            if (anim == null) return;

            var selected = anim.CurrentController;
            if (selected == null || selected == s.Controller) return;

            var baseController = s.Controller.BaseController;
            if (baseController == null || selected.BaseController != baseController) return;

            string guid = s.SelectedStateGuid;
            s.Controller = selected;
            s.SelectedState = selected.ActiveStates?.FirstOrDefault(st => st != null && st.guid == guid);
        }

        private void OnInspectorUpdate() => Repaint();

        private void OnEditorUpdate()
        {
            bool anyPlaying = false;
            bool anyDragging = false;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t == null) continue;
                if (t.IsDraggingPlayhead) anyDragging = true;
                if (t.IsPlaying && !t.IsDraggingPlayhead)
                {
                    if (EditorApplication.timeSinceStartup - t.LastUpdateTime < 1.0 / 60.0) return;
                    anyPlaying = true;
                    break;
                }
            }

            if (!anyPlaying && !anyDragging)
            {
                if (EditorApplication.timeSinceStartup - _lastIdleSampleTime < 1.0 / 60.0) return;
                _lastIdleSampleTime = EditorApplication.timeSinceStartup;
            }

            _panel?.RefreshTimeAxisIfChanged();

            var active = Active;
            bool activeWasPlaying = active != null && active.IsPlaying && !active.IsDraggingPlayhead;

            for (int i = 0; i < _tabs.Count; i++)
                TickState(_tabs[i]);

            _sampleBuffer.Clear();
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i] != null && _tabs[i].PreviewEnabled)
                    _sampleBuffer.Add(_tabs[i]);
            }

            if (_sampleBuffer.Count == 0)
            {
                PausePreview();
            }
            else
            {
                _previewing = true;
                try
                {
                    TimelinePreview.SampleMany(_sampleBuffer);
                }
                catch (Exception exception)
                {
                    // Left on, a broken preview would throw again on every editor tick.
                    Debug.LogException(exception);
                    DisablePreview();
                    return;
                }
            }

            if (!anyPlaying) return;

            if (activeWasPlaying && active.IsPlaying)
                _panel?.TickRefresh();
            else
                RequestRefreshViews();
        }

        private void TickState(TimelineState s)
        {
            if (s == null) return;
            if (!s.IsPlaying) return;
            float dt = (float)(EditorApplication.timeSinceStartup - s.LastUpdateTime);
            s.LastUpdateTime = EditorApplication.timeSinceStartup;
            if (s.IsDraggingPlayhead) return;

            float speed = Mathf.Abs(s.PlaybackSpeed);
            bool backwards = s.IsPlayingBackwards;
            float step = dt * speed * (backwards ? -1f : 1f);

            float loopStart = 0f;
            float loopEnd = -1f;
            if (s.Mode == TimelineMode.HonamiTimeline && s.ActiveTimeline != null)
            {
                foreach (var marker in s.ActiveTimeline.Markers)
                {
                    if (marker is HonamiTimelineLoopMarker lm && lm.endTime > lm.time &&
                        s.PlayheadTime >= lm.time - Mathf.Abs(step) && s.PlayheadTime <= lm.endTime)
                    {
                        loopStart = lm.time;
                        loopEnd = lm.endTime;
                        break;
                    }
                }
            }

            float duration = s.GetDuration();
            bool loop = s.SelectedState?.loop ?? false;
            if (s.ForceLoop) loop = true;

            s.PlayheadTime += step;
            if (loopEnd > 0f)
            {
                float length = loopEnd - loopStart;
                if (s.PlayheadTime > loopEnd) s.PlayheadTime = loopStart + Mathf.Repeat(s.PlayheadTime - loopStart, length);
                else if (s.PlayheadTime < loopStart) s.PlayheadTime = loopEnd - Mathf.Repeat(loopStart - s.PlayheadTime, length);
            }
            else if (s.PlayheadTime > duration)
            {
                if (loop && duration > 0f) s.PlayheadTime = Mathf.Repeat(s.PlayheadTime, duration);
                else { s.PlayheadTime = duration; s.IsPlaying = false; s.PlaybackSpeed = 1f; }
            }
            else if (s.PlayheadTime < 0f)
            {
                if (loop && duration > 0f) s.PlayheadTime = Mathf.Repeat(s.PlayheadTime, duration);
                else { s.PlayheadTime = 0f; s.IsPlaying = false; s.PlaybackSpeed = 1f; }
            }
        }

        private HonamiAppearanceRebuildScheduler _appearanceRebuild;

        private void OnAppearanceChanged()
        {
            Repaint();
            _appearanceRebuild ??= new HonamiAppearanceRebuildScheduler(() =>
            {
                ConstructLayout();
                RequestRefreshViews();
                Repaint();
            });
            _appearanceRebuild.Request();
        }

        private void ConstructLayout()
        {
            _refreshQueued = false;
            rootVisualElement.Clear();
            rootVisualElement.style.backgroundColor = TimelineTheme.WindowBg;
            rootVisualElement.style.flexDirection = FlexDirection.Column;

            _tabBar = new HonamiTabBar(
                () => _tabs.Count, () => _activeIndex, SelectTab, CloseTab, AddTab,
                i => TabTitle(_tabs[i]), i => TabIcon(_tabs[i]),
                i => _tabs[i].PreviewEnabled, "Preview enabled: this tab drives the scene")
            {
                ActiveTabColor = TimelineTheme.PanelBg
            };
            rootVisualElement.Add(_tabBar);

            var active = Active;
            if (active == null)
            {
                _toolbarView = null;
                _panel = null;
                rootVisualElement.Add(HonamiEditorLayout.EmptyState(
                    HonamiEditorIcons.TimelineWhite, "Honami Timeline", "No Tabs Open",
                    "Open a Honami Timeline asset or a state from the Graph window,\nor create a new tab with +."));
            }
            else
            {
                _toolbarView = new TimelineToolbarView(active, RequestRefreshViews);
                rootVisualElement.Add(_toolbarView);

                _panel = new TimelinePanelView(active, () => true, () => { }, RequestRefreshViews);
                rootVisualElement.Add(_panel);
            }

            _notificationPanel = new HonamiNotificationPanel();
            rootVisualElement.Add(_notificationPanel);
        }

        private void RefreshViews()
        {
            if (this == null) return;
            DeduplicateTabs();
            _toolbarView?.Refresh();
            _tabBar?.Refresh();
            _panel?.Refresh();
            Repaint();
        }

        private void RequestRefreshViews()
        {
            if (_refreshQueued) return;
            _refreshQueued = true;
            EditorApplication.delayCall += ProcessQueuedRefresh;
        }

        private void ProcessQueuedRefresh()
        {
            _refreshQueued = false;
            if (this == null) return;
            RefreshViews();
        }

        [Serializable]
        private sealed class TabSessionData
        {
            public int mode;
            public string controllerId;
            public string stateGuid;
            public int layerIndex;
            public string timelineId;
            public string clipId;
        }

        [Serializable]
        private sealed class TabSessionList
        {
            public List<TabSessionData> tabs = new();
            public int activeIndex;
        }

        private void SaveTabs()
        {
            var data = new TabSessionList { activeIndex = _activeIndex };
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t == null) continue;
                data.tabs.Add(new TabSessionData
                {
                    mode = (int)t.Mode,
                    controllerId = ToObjectId(t.Controller),
                    stateGuid = t.SelectedState?.guid ?? string.Empty,
                    layerIndex = t.SelectedLayerIndex,
                    timelineId = ToObjectId(t.ActiveTimeline),
                    clipId = ToObjectId(t.ActiveClip)
                });
            }
            SessionState.SetString(TabsSessionKey, JsonUtility.ToJson(data));
        }

        private void RestoreTabs()
        {
            _tabs.Clear();
            _activeIndex = 0;

            string json = SessionState.GetString(TabsSessionKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;

            TabSessionList data;
            try { data = JsonUtility.FromJson<TabSessionList>(json); }
            catch { return; }
            if (data?.tabs == null) return;

            foreach (var td in data.tabs)
            {
                var s = NewTabState();
                s.Mode = (TimelineMode)td.mode;

                switch (s.Mode)
                {
                    case TimelineMode.HonamiState:
                        s.Controller = FromObjectId<HonamiRuntimeController>(td.controllerId);
                        if (s.Controller == null) continue;
                        s.SelectedState = s.Controller.ActiveStates?.FirstOrDefault(st => st != null && st.guid == td.stateGuid);
                        s.SelectedLayerIndex = td.layerIndex;
                        break;
                    case TimelineMode.HonamiTimeline:
                        s.ActiveTimeline = FromObjectId<HonamiTimeline>(td.timelineId);
                        if (s.ActiveTimeline == null) continue;
                        break;
                    case TimelineMode.HonamiClipEdit:
                        s.ActiveClip = FromObjectId<AnimationClip>(td.clipId);
                        if (s.ActiveClip == null) continue;
                        break;
                }
                _tabs.Add(s);
            }

            _activeIndex = Mathf.Clamp(data.activeIndex, 0, Mathf.Max(0, _tabs.Count - 1));
            DeduplicateTabs();
        }

        private static string TabTitle(TimelineState state)
        {
            return state.Mode switch
            {
                TimelineMode.HonamiTimeline => state.ActiveTimeline != null ? state.ActiveTimeline.name : "Timeline",
                TimelineMode.HonamiClipEdit => state.ActiveClip != null ? state.ActiveClip.name : "Clip",
                _ => state.SelectedState?.stateName
                     ?? (state.Controller != null ? state.Controller.name : "State")
            };
        }

        private static Texture TabIcon(TimelineState state)
        {
            return state.Mode switch
            {
                TimelineMode.HonamiTimeline => HonamiEditorIcons.TimelineWhite,
                TimelineMode.HonamiClipEdit => EditorGUIUtility.IconContent("AnimationClip Icon").image,
                _ => HonamiEditorIcons.Controller
            };
        }

        private static string ToObjectId(UnityEngine.Object obj)
        {
            return obj == null ? string.Empty : GlobalObjectId.GetGlobalObjectIdSlow(obj).ToString();
        }

        private static T FromObjectId<T>(string id) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(id) || !GlobalObjectId.TryParse(id, out var gid)) return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as T;
        }
    }
}
