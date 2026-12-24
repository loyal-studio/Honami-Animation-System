using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace HonamiAnimationSystem.Editor.Preview
{
    /// <summary>
    /// Embeddable live skeleton viewport with a compact playback transport. Subclasses supply the
    /// clips, the blended duration and the pose.
    /// </summary>
    internal abstract class HonamiBlendPreview : VisualElement, IDisposable
    {
        private readonly HonamiPreviewStage _stage = new();
        private readonly HonamiPreviewSkeleton _skeleton = new();
        private readonly List<AnimationClip> _clipBuffer = new();

        private readonly IMGUIContainer _viewport;
        private readonly Label _emptyHint;
        private readonly Slider _timeSlider;
        private readonly Button _playButton;

        private bool _playing;
        private float _time;
        private bool _loop = true;
        private bool _needsReframe = true;
        private double _lastUpdate;

        protected HonamiBlendPreview(string elementName, float viewportHeight)
        {
            name = elementName;
            style.flexDirection = FlexDirection.Column;

            _viewport = new IMGUIContainer(OnViewportGUI)
            {
                style =
                {
                    height = viewportHeight,
                    flexShrink = 0,
                    marginBottom = 4,
                    borderTopLeftRadius = 4,
                    borderTopRightRadius = 4,
                    borderBottomLeftRadius = 4,
                    borderBottomRightRadius = 4,
                    overflow = Overflow.Hidden
                }
            };
            Add(_viewport);

            _emptyHint = new Label("No clips with transform curves.")
            {
                style =
                {
                    display = DisplayStyle.None,
                    color = HonamiEditorTheme.MutedText,
                    fontSize = 9,
                    unityTextAlign = TextAnchor.MiddleCenter,
                    whiteSpace = WhiteSpace.Normal,
                    marginBottom = 4
                }
            };
            Add(_emptyHint);

            var bar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };

            _playButton = new Button(TogglePlay) { text = "Play", style = { width = 46, marginRight = 4, fontSize = 10 } };
            bar.Add(_playButton);

            _timeSlider = new Slider(0f, 1f) { value = _time, style = { flexGrow = 1, marginRight = 4 } };
            _timeSlider.RegisterValueChangedCallback(evt => { _time = evt.newValue; MarkDirty(); });
            bar.Add(_timeSlider);

            var loopToggle = new Toggle { value = _loop, tooltip = "Loop", style = { marginRight = 2 } };
            loopToggle.RegisterValueChangedCallback(evt => _loop = evt.newValue);
            bar.Add(loopToggle);

            bar.Add(new Button(Refresh) { text = "Fit", style = { width = 32, fontSize = 10 } });
            Add(bar);

            RegisterCallback<AttachToPanelEvent>(_ => OnAttach());
            RegisterCallback<DetachFromPanelEvent>(_ => Dispose());
        }

        protected abstract void CollectClips(List<AnimationClip> into);
        protected abstract float GetDuration();
        protected abstract void SamplePose(HonamiPreviewSkeleton skeleton, float normalizedTime);

        public void MarkDirty() => _viewport.MarkDirtyRepaint();

        public void Refresh()
        {
            _needsReframe = true;
            MarkDirty();
        }

        private void OnAttach()
        {
            _lastUpdate = EditorApplication.timeSinceStartup;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        private void TogglePlay()
        {
            _playing = !_playing;
            _playButton.text = _playing ? "Pause" : "Play";
            _lastUpdate = EditorApplication.timeSinceStartup;
        }

        private void OnEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            float delta = (float)(now - _lastUpdate);
            _lastUpdate = now;

            if (!_playing) return;

            float duration = GetDuration();
            if (duration <= 0.0001f) duration = 1f;

            _time += delta / duration;
            if (_loop)
            {
                _time = Mathf.Repeat(_time, 1f);
            }
            else
            {
                _time = Mathf.Clamp01(_time);
                if (_time >= 1f) TogglePlay();
            }

            _timeSlider.SetValueWithoutNotify(_time);
            MarkDirty();
        }

        private bool EnsureSkeleton()
        {
            _clipBuffer.Clear();
            CollectClips(_clipBuffer);
            if (_clipBuffer.Count == 0) return false;

            if (!_skeleton.IsBuilt || _skeleton.NeedsRebuild(_clipBuffer))
            {
                _skeleton.Build(_clipBuffer);
                _needsReframe = true;
            }

            return _skeleton.IsBuilt;
        }

        private void OnViewportGUI()
        {
            if (_stage.HandleInput(Event.current)) MarkDirty();

            if (Event.current.type != EventType.Repaint) return;

            bool ready = EnsureSkeleton();
            _emptyHint.style.display = ready ? DisplayStyle.None : DisplayStyle.Flex;
            if (!ready) return;

            SamplePose(_skeleton, _time);

            if (_needsReframe)
            {
                _stage.Frame(_skeleton.ComputeBounds());
                _needsReframe = false;
            }

            Rect rect = _viewport.contentRect;
            Texture texture = _stage.Render(rect, _skeleton.Bones, _skeleton.ParentIndex);
            if (texture != null) GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
        }

        public void Dispose()
        {
            EditorApplication.update -= OnEditorUpdate;
            _stage.Dispose();
            _skeleton.Dispose();
        }
    }
}
