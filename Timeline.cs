using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace LumaCut
{
    // Clips, playhead and viewport use source seconds. Only drawing and hit testing use pixels.
    public sealed class Timeline : FrameworkElement
    {
        public event Action<double> SeekRequested;
        public event Action<int> SelectionChanged;
        // Clip index, whether the in-point moved, new source time. Raised once on mouse-up.
        public event Action<int, bool, double> TrimRequested;

        static readonly DependencyPropertyKey IsPointerFocusedPropertyKey = DependencyProperty.RegisterReadOnly(
            "IsPointerFocused", typeof(bool), typeof(Timeline), new PropertyMetadata(false));
        public static readonly DependencyProperty IsPointerFocusedProperty = IsPointerFocusedPropertyKey.DependencyProperty;

        public bool IsPointerFocused { get { return (bool)GetValue(IsPointerFocusedProperty); } }

        const double TrackInset = 7;
        const double TrackTop = 23;
        const double BottomGap = 9;
        const double HandleWidth = 9;
        const double SeekIntervalMs = 55;
        static readonly double[] RulerIntervals =
            { .05, .1, .25, .5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600, 7200, 21600 };

        // The playhead crosses the picture itself. A white line with a black edge
        // stays visible on either theme, including on white and black frames.
        static readonly Pen PlayheadShadow = Stroke(Brushes.Black, 3.5);
        static readonly Pen PlayheadLine = Stroke(Brushes.White, 1.5);
        Paints paints;

        sealed class Paints
        {
            public readonly Brush Surface, Primary, TrackBackground, MissingThumbnail, DiscardedRange;
            public readonly Brush RulerText, OnPrimary, InactiveRange, InactiveBadge, OnInactiveBadge;
            public readonly Pen RulerTick, TrackBorder, EmptyTrackLine, ActiveBorder, InactiveBorder;
            public readonly Pen HandleGrip, DraftMarker;

            public Paints(Timeline owner, Brush surface, Brush primary)
            {
                Surface = surface;
                Primary = primary;
                TrackBackground = owner.BrushFor("SurfaceHigh");
                MissingThumbnail = owner.BrushFor("SurfaceHighest");
                RulerText = owner.BrushFor("OnSurfaceVariant");
                OnPrimary = owner.BrushFor("OnPrimary");
                InactiveRange = owner.BrushFor("PrimaryContainer");
                InactiveBadge = InactiveRange;
                OnInactiveBadge = owner.BrushFor("OnPrimaryContainer");

                var scrim = owner.BrushFor("Scrim").CloneCurrentValue();
                scrim.Opacity = .62;
                scrim.Freeze();
                DiscardedRange = scrim;

                RulerTick = Stroke(owner.BrushFor("Outline"), 1);
                TrackBorder = Stroke(owner.BrushFor("OutlineVariant"), 1);
                EmptyTrackLine = Stroke(owner.BrushFor("OutlineVariant"), 1, DashStyles.Dash);
                ActiveBorder = Stroke(primary, 2.5);
                InactiveBorder = Stroke(InactiveRange, 1.5);
                HandleGrip = Stroke(OnPrimary, 1.5);
                DraftMarker = Stroke(primary, 2, DashStyles.Dash);
            }
        }

        Brush BrushFor(string role)
        {
            return (Brush)FindResource(role);
        }

        void UpdatePaints()
        {
            // Theme changes replace resource brushes. Reuse pens on playback ticks.
            var primary = BrushFor("Primary");
            var surface = BrushFor("Surface");
            if (paints == null || paints.Primary != primary || paints.Surface != surface)
                paints = new Paints(this, surface, primary);
        }

        static readonly Typeface Monospace = new Typeface("Consolas");

        readonly List<Clip> clips = new List<Clip>();
        ImageSource[] thumbnails = new ImageSource[0];

        double duration;
        double fps = 30;
        double playhead;
        double viewStart;
        double viewDuration;
        double? draftInPoint;
        int selectedIndex = -1;

        enum DragMode { None, Scrub, TrimStart, TrimEnd }
        DragMode drag;
        int draggedClip = -1;
        double pressX;
        double draggedBoundary;
        bool trimMoved;
        DateTime lastSeekNotification;

        public Timeline()
        {
            Focusable = true;
            SetResourceReference(FocusVisualStyleProperty, "TimelineFocus");
            ClipToBounds = true;
            AutomationProperties.SetName(this, "素材时间线");
            AutomationProperties.SetHelpText(this, "单击定位；上、下方向键切换片段；拖动选区两端微调，也可在右键菜单中将边界移到播放头。");
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        }

        static Pen Stroke(Brush brush, double width, DashStyle dash = null)
        {
            var pen = new Pen(brush, width);
            if (dash != null) pen.DashStyle = dash;
            if (brush.IsFrozen) pen.Freeze();
            return pen;
        }

        public void SetMedia(double total, double frameRate)
        {
            duration = Math.Max(0, total);
            fps = frameRate > 0 ? frameRate : 30;
            playhead = 0;
            draftInPoint = null;
            selectedIndex = -1;
            clips.Clear();
            thumbnails = new ImageSource[0];

            EndDrag();
            if (IsMouseCaptured) ReleaseMouseCapture();
            Fit();
        }

        public void SetClips(IList<Clip> source, int selectedIndex)
        {
            clips.Clear();
            if (source != null) clips.AddRange(source);
            this.selectedIndex = selectedIndex;
            InvalidateVisual();
        }

        public void SetActiveClip(int index)
        {
            if (selectedIndex == index) return;
            selectedIndex = index;
            InvalidateVisual();
        }

        public void SetThumbnail(int index, int count, ImageSource image)
        {
            if (count <= 0 || index < 0 || index >= count) return;
            if (thumbnails.Length != count) thumbnails = new ImageSource[count];
            thumbnails[index] = image;
            InvalidateVisual();
        }

        public void SetPosition(double seconds)
        {
            seconds = Clamp(seconds, 0, duration);
            if (Math.Abs(playhead - seconds) < .0001) return;
            playhead = seconds;

            // Leave room ahead of the playhead when playback leaves a zoomed view.
            if (!IsMouseCaptured && !IsVisibleTime(playhead))
                viewStart = Clamp(playhead - viewDuration * .15, 0, duration - viewDuration);

            InvalidateVisual();
        }

        public void SetDraft(double? seconds)
        {
            draftInPoint = seconds;
            InvalidateVisual();
        }

        public void Fit()
        {
            viewStart = 0;
            viewDuration = duration;
            InvalidateVisual();
        }

        public void Zoom(double factor)
        {
            ZoomAt(factor, Clamp(playhead, viewStart, viewStart + viewDuration));
        }

        void ZoomAt(double factor, double anchorTime)
        {
            if (duration <= 0 || factor <= 0) return;
            double anchorFraction = (anchorTime - viewStart) / viewDuration;
            double shortestView = Math.Min(duration, Math.Max(.25, 8 / fps));
            viewDuration = Clamp(viewDuration / factor, shortestView, duration);
            viewStart = Clamp(anchorTime - anchorFraction * viewDuration, 0, duration - viewDuration);
            InvalidateVisual();
        }

        static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        bool IsVisibleTime(double seconds)
        {
            return seconds >= viewStart && seconds <= viewStart + viewDuration;
        }

        double TrackWidth { get { return Math.Max(1, ActualWidth - TrackInset * 2); } }
        double TrackBottom { get { return Math.Max(TrackTop + 1, ActualHeight - BottomGap); } }

        double XAtTime(double seconds)
        {
            return TrackInset + (seconds - viewStart) * TrackWidth / Math.Max(.0000001, viewDuration);
        }

        double TimeAtX(double x)
        {
            return Clamp(viewStart + (x - TrackInset) * viewDuration / TrackWidth, 0, duration);
        }

        double SnapToFrame(double seconds)
        {
            return Clamp(Math.Round(seconds * fps) / fps, 0, duration);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth < 20 || ActualHeight < 30) return;

            UpdatePaints();
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            var track = new Rect(TrackInset, TrackTop, TrackWidth, TrackBottom - TrackTop);
            dc.DrawRoundedRectangle(paints.TrackBackground, paints.TrackBorder, track, 3, 3);
            if (duration <= 0)
            {
                double center = track.Top + track.Height / 2;
                dc.DrawLine(paints.EmptyTrackLine, new Point(track.Left + 8, center), new Point(track.Right - 8, center));
                return;
            }

            DrawRuler(dc);
            dc.PushClip(new RectangleGeometry(track, 3, 3));
            DrawFilmstrip(dc, track);
            DrawClipRanges(dc, track);
            dc.Pop();

            if (draftInPoint.HasValue && IsVisibleTime(draftInPoint.Value))
                DrawDraftMarker(dc, draftInPoint.Value);
            if (IsVisibleTime(playhead))
                DrawPlayhead(dc);
        }

        FormattedText Label(string text, double size, Brush brush)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Monospace, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        static string RulerTime(double seconds, bool showMilliseconds)
        {
            var t = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 1000));
            string label = t.TotalHours >= 1
                ? String.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                : String.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
            return showMilliseconds ? label + "." + t.Milliseconds.ToString("000") : label;
        }

        void DrawRuler(DrawingContext dc)
        {
            double targetStep = viewDuration * 90 / TrackWidth;
            double step = targetStep;
            foreach (double candidate in RulerIntervals)
            {
                if (candidate < targetStep) continue;
                step = candidate;
                break;
            }

            double firstTick = Math.Ceiling((viewStart - .00000001) / step) * step;
            for (double time = firstTick; time <= viewStart + viewDuration + .0000001; time += step)
            {
                double x = XAtTime(time);
                dc.DrawLine(paints.RulerTick, new Point(x, TrackTop - 4), new Point(x, TrackTop - 1));
                var label = Label(RulerTime(time, step < 1), 11.5, paints.RulerText);
                if (x + label.Width < ActualWidth - 1)
                    dc.DrawText(label, new Point(x, 0));
            }
        }

        void DrawFilmstrip(DrawingContext dc, Rect track)
        {
            if (thumbnails.Length == 0) return;

            double sampleInterval = duration / thumbnails.Length;
            for (int i = 0; i < thumbnails.Length; i++)
            {
                double left = XAtTime(i * sampleInterval);
                double right = XAtTime((i + 1) * sampleInterval);
                if (right < track.Left || left > track.Right) continue;
                var cell = new Rect(left, track.Top, right - left, track.Height);
                var thumbnail = thumbnails[i];
                if (thumbnail == null)
                {
                    dc.DrawRectangle(paints.MissingThumbnail, null, cell);
                    continue;
                }

                // At high zoom a sample may span the whole view; tile it at its original aspect ratio.
                double nativeWidth = Math.Max(1, track.Height * thumbnail.Width / Math.Max(1, thumbnail.Height));
                var image = new ImageBrush(thumbnail) {
                    Stretch = Stretch.UniformToFill,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = new Rect(0, 0, Math.Min(cell.Width, nativeWidth), track.Height),
                    TileMode = TileMode.Tile
                };
                dc.DrawRectangle(image, null, cell);
            }
        }

        Rect ClipBounds(int index, Rect track)
        {
            var clip = clips[index];
            double start = index == draggedClip && drag == DragMode.TrimStart ? draggedBoundary : clip.Start;
            double end = index == draggedClip && drag == DragMode.TrimEnd ? draggedBoundary : clip.End;
            double left = XAtTime(start);
            double width = XAtTime(end) - left;
            return width > 0 ? new Rect(left, track.Top, width, track.Height) : Rect.Empty;
        }

        void DrawClipRanges(DrawingContext dc, Rect track)
        {
            if (clips.Count == 0) return;
            var kept = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (int i = 0; i < clips.Count; i++)
            {
                var bounds = ClipBounds(i, track);
                if (!bounds.IsEmpty) kept.Children.Add(new RectangleGeometry(bounds));
            }
            var discarded = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(track), kept);
            dc.DrawGeometry(paints.DiscardedRange, null, discarded);

            // Paint the active clip last so touching clips don't obscure its handles.
            for (int i = 0; i < clips.Count; i++)
                if (i != selectedIndex) DrawClip(dc, track, i, false);
            if (selectedIndex >= 0 && selectedIndex < clips.Count)
                DrawClip(dc, track, selectedIndex, true);
        }

        void DrawClip(DrawingContext dc, Rect track, int index, bool active)
        {
            var bounds = ClipBounds(index, track);
            if (bounds.IsEmpty || bounds.Right < track.Left || bounds.Left > track.Right) return;

            var color = active ? paints.Primary : paints.InactiveRange;
            var outline = new Rect(bounds.Left + .5, track.Top + 1,
                Math.Max(.5, bounds.Width - 1), Math.Max(1, track.Height - 2));
            dc.DrawRectangle(null, active ? paints.ActiveBorder : paints.InactiveBorder, outline);
            double handleWidth = active ? Math.Min(HandleWidth, bounds.Width / 3) : 2;
            dc.DrawRectangle(color, null, new Rect(bounds.Left, track.Top, handleWidth, track.Height));
            dc.DrawRectangle(color, null, new Rect(bounds.Right - handleWidth, track.Top, handleWidth, track.Height));
            if (active && handleWidth > 3)
            {
                double centerY = track.Top + track.Height / 2;
                DrawGrip(dc, bounds.Left + handleWidth / 2, centerY, handleWidth);
                DrawGrip(dc, bounds.Right - handleWidth / 2, centerY, handleWidth);
            }

            double visibleLeft = Math.Max(track.Left, bounds.Left);
            if (Math.Min(track.Right, bounds.Right) - visibleLeft <= 30) return;
            var number = Label((index + 1).ToString("00"), 12, active ? paints.OnPrimary : paints.OnInactiveBadge);
            var badge = new Rect(visibleLeft + handleWidth + 3, track.Top + 4, number.Width + 6, 17);
            dc.DrawRoundedRectangle(active ? paints.Primary : paints.InactiveBadge, null, badge, 2, 2);
            dc.DrawText(number, new Point(badge.Left + 3, badge.Top + 1));
        }

        void DrawGrip(DrawingContext dc, double x, double y, double width)
        {
            double offset = width >= 8 ? 1.5 : 0;
            dc.DrawLine(paints.HandleGrip, new Point(x - offset, y - 4), new Point(x - offset, y + 4));
            if (offset > 0)
                dc.DrawLine(paints.HandleGrip, new Point(x + offset, y - 4), new Point(x + offset, y + 4));
        }

        void DrawDraftMarker(DrawingContext dc, double seconds)
        {
            double x = XAtTime(seconds);
            dc.DrawLine(paints.DraftMarker, new Point(x, TrackTop - 2), new Point(x, TrackBottom + 2));
            dc.DrawText(Label("I", 12, paints.Primary), new Point(Clamp(x + 3, 0, ActualWidth - 10), TrackBottom - 16));
        }

        void DrawPlayhead(DrawingContext dc)
        {
            double x = XAtTime(playhead);
            var bottom = new Point(x, TrackBottom + 5);
            dc.DrawLine(PlayheadShadow, new Point(x, TrackTop - 6), bottom);
            dc.DrawLine(PlayheadLine, new Point(x, TrackTop - 7), bottom);
            var tip = new StreamGeometry();
            using (var path = tip.Open())
            {
                path.BeginFigure(new Point(x - 4.5, TrackTop - 8), true, true);
                path.LineTo(new Point(x + 4.5, TrackTop - 8), true, false);
                path.LineTo(new Point(x, TrackTop - 2), true, false);
            }
            dc.DrawGeometry(Brushes.White, paints.TrackBorder, tip);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (duration <= 0) return;

            // Clicking an already Tab-focused element doesn't give WPF a new focus event.
            // Hide its existing adorner without dropping keyboard focus or disrupting the drag.
            SetValue(IsPointerFocusedPropertyKey, true);
            Focus();
            BeginDrag(e.GetPosition(this));
            CaptureMouse();
            e.Handled = true;
        }

        void BeginDrag(Point point)
        {
            int index;
            bool atStart;
            if (TryHitHandle(point, out index, out atStart))
            {
                drag = atStart ? DragMode.TrimStart : DragMode.TrimEnd;
                draggedClip = index;
                draggedBoundary = atStart ? clips[index].Start : clips[index].End;
                pressX = point.X;
                trimMoved = false;
                SelectClip(index);
                SeekTo(draggedBoundary, true);
                Cursor = Cursors.SizeWE;
            }
            else
            {
                double time = TimeAtX(point.X);
                if (point.Y >= TrackTop && point.Y <= TrackBottom) SelectClipAt(time);
                drag = DragMode.Scrub;
                SeekTo(SnapToFrame(time), true);
                Cursor = Cursors.Hand;
            }
        }

        void SelectClipAt(double seconds)
        {
            for (int i = clips.Count - 1; i >= 0; i--)
            {
                if (seconds < clips[i].Start || seconds > clips[i].End) continue;
                SelectClip(i);
                return;
            }
        }

        void SelectClip(int index)
        {
            selectedIndex = index;
            var changed = SelectionChanged;
            if (changed != null) changed(index);
            InvalidateVisual();
        }

        bool TryHitHandle(Point point, out int index, out bool atStart)
        {
            index = -1;
            atStart = false;
            if (point.Y < TrackTop || point.Y > TrackBottom) return false;

            // Include the entire visible grip, not just the center of the boundary.
            double nearest = HandleWidth + .01;
            for (int i = 0; i < clips.Count; i++)
            {
                double toStart = Math.Abs(point.X - XAtTime(clips[i].Start));
                double toEnd = Math.Abs(point.X - XAtTime(clips[i].End));
                double distance = Math.Min(toStart, toEnd);
                // At a shared boundary, prefer the currently selected clip.
                if (distance < nearest || (i == selectedIndex && distance <= nearest))
                {
                    nearest = distance;
                    index = i;
                    atStart = toStart <= toEnd;
                }
            }
            return index >= 0;
        }

        void SeekTo(double seconds, bool immediate)
        {
            playhead = seconds;
            InvalidateVisual();
            var now = DateTime.UtcNow;
            if (!immediate && (now - lastSeekNotification).TotalMilliseconds < SeekIntervalMs) return;
            lastSeekNotification = now;
            var requested = SeekRequested;
            if (requested != null) requested(seconds);
        }

        void UpdateDrag(Point point, bool final)
        {
            double seconds = SnapToFrame(TimeAtX(point.X));
            if (drag == DragMode.Scrub)
            {
                SeekTo(seconds, final);
                return;
            }
            if (draggedClip < 0 || draggedClip >= clips.Count) return;

            // A click on a handle selects the edge. Only a deliberate drag creates an undoable trim.
            if (!trimMoved && Math.Abs(point.X - pressX) < SystemParameters.MinimumHorizontalDragDistance) return;
            trimMoved = true;
            var clip = clips[draggedClip];
            double frame = Math.Min(duration, 1 / fps);
            draggedBoundary = drag == DragMode.TrimStart
                ? Clamp(seconds, 0, Math.Max(0, clip.End - frame))
                : Clamp(seconds, Math.Min(duration, clip.Start + frame), duration);
            SeekTo(draggedBoundary, final);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var point = e.GetPosition(this);
            if (IsMouseCaptured && drag != DragMode.None)
            {
                UpdateDrag(point, false);
                return;
            }

            int index;
            bool atStart;
            if (duration <= 0) Cursor = Cursors.Arrow;
            else Cursor = TryHitHandle(point, out index, out atStart) ? Cursors.SizeWE : Cursors.Hand;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!IsMouseCaptured) return;
            UpdateDrag(e.GetPosition(this), true);

            int index = trimMoved ? draggedClip : -1;
            bool atStart = drag == DragMode.TrimStart;
            double seconds = draggedBoundary;
            EndDrag();
            ReleaseMouseCapture();

            var requested = TrimRequested;
            if (index >= 0 && requested != null) requested(index, atStart, seconds);
            InvalidateVisual();
            e.Handled = true;
        }

        void EndDrag()
        {
            drag = DragMode.None;
            draggedClip = -1;
            trimMoved = false;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            EndDrag();
            Cursor = Cursors.Arrow;
            InvalidateVisual();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (duration <= 0) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                double zoomFactor = e.Delta > 0 ? 1.5 : 1 / 1.5;
                ZoomAt(zoomFactor, TimeAtX(e.GetPosition(this).X));
            }
            else
            {
                double shift = Math.Sign(e.Delta) * viewDuration * .15;
                viewStart = Clamp(viewStart - shift, 0, duration - viewDuration);
                InvalidateVisual();
            }
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || clips.Count == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key != Key.Up && e.Key != Key.Down) return;

            int index = 0;
            if (selectedIndex >= 0)
            {
                int direction = e.Key == Key.Down ? 1 : -1;
                index = Math.Max(0, Math.Min(clips.Count - 1, selectedIndex + direction));
            }
            SelectClip(index);
            SetPosition(clips[index].Start);
            SeekTo(clips[index].Start, true);
            e.Handled = true;
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            SetValue(IsPointerFocusedPropertyKey, false);
        }

    }
}
