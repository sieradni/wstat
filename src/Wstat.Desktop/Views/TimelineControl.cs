using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaPen = System.Windows.Media.Pen;
using WinSize = System.Windows.Size;
using Wstat.Desktop.Common;

namespace Wstat.Desktop.Views;

public class TimelineControl : Canvas
{
    private const double TopMargin = 32;
    private const double RowHeight = 34;
    private const double BarHeight = 26;
    private const double DragThreshold = 4;

    private static readonly Typeface _typeface = new("Segoe UI");

    /// <summary>Tick spacing candidates in hours, finest first.</summary>
    private static readonly double[] TickStepHours = [0.25, 0.5, 1, 2, 3, 6, 12, 24, 48, 168];

    private List<Models.TimelineEntry> _entries = [];
    private List<IGrouping<string, Models.TimelineEntry>> _groups = [];
    private double _hourWidth = 60;
    private DateTime _windowStart = DateTime.Today;
    private DateTime _windowEnd = DateTime.Today.AddDays(1);
    private double _totalHours = 24;
    private List<(Rect Bounds, Models.TimelineEntry Entry)> _entryRects = [];

    private readonly HashSet<Models.TimelineEntry> _selectedEntries = [];
    private readonly HashSet<int> _selectedIds = [];
    private Models.TimelineEntry? _anchorEntry;
    private string? _anchorApp;

    private bool _isDragging;
    private System.Windows.Point _dragStartPoint;
    private System.Windows.Point _dragEndPoint;
    private bool _hasMovedPastThreshold;

    private readonly System.Windows.Controls.ToolTip _toolTip = new()
    {
        Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
    };
    private string? _lastTooltipText;

    public bool IsDragging => _isDragging;

    public IReadOnlyCollection<Models.TimelineEntry> SelectedEntries => _selectedEntries;

    public bool HasSelection => _selectedEntries.Count > 0;

    /// <summary>Bar geometry produced by the last render, in drawing order.</summary>
    internal IReadOnlyList<(Rect Bounds, Models.TimelineEntry Entry)> EntryRects => _entryRects;

    /// <summary>App row that Shift+click on the app column extends from.</summary>
    public string? AnchorApplication => _anchorApp;

    public event Action? SelectionChanged;

    public Models.TimelineEntry? GetEntryAt(System.Windows.Point pos)
    {
        foreach (var (bounds, entry) in _entryRects)
        {
            if (bounds.Contains(pos)) return entry;
        }
        return null;
    }

    public List<Models.TimelineEntry> GetEntriesInRect(System.Windows.Rect rect)
    {
        var result = new List<Models.TimelineEntry>();
        foreach (var (bounds, entry) in _entryRects)
        {
            if (bounds.IntersectsWith(rect))
                result.Add(entry);
        }
        return result;
    }

    public void ClearSelection()
    {
        if (_selectedEntries.Count == 0) return;
        _selectedEntries.Clear();
        _selectedIds.Clear();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void SelectOnly(IEnumerable<Models.TimelineEntry> entries)
    {
        _selectedEntries.Clear();
        foreach (var entry in entries)
            _selectedEntries.Add(entry);
        SyncSelectionIds();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void AddToSelection(IEnumerable<Models.TimelineEntry> entries)
    {
        var changed = false;
        foreach (var entry in entries)
            changed |= _selectedEntries.Add(entry);
        if (!changed) return;
        SyncSelectionIds();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void RemoveFromSelection(IEnumerable<Models.TimelineEntry> entries)
    {
        var changed = false;
        foreach (var entry in entries)
            changed |= _selectedEntries.Remove(entry);
        if (!changed) return;
        SyncSelectionIds();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void ToggleSelection(IEnumerable<Models.TimelineEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (!_selectedEntries.Remove(entry))
                _selectedEntries.Add(entry);
        }
        SyncSelectionIds();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void SelectAll() => SelectOnly(_entries);

    public void SelectApplication(string appName)
    {
        SelectOnly(EntriesOf(appName));
        _anchorApp = appName;
        _anchorEntry = _selectedEntries.FirstOrDefault();
    }

    public void ToggleApplication(string appName)
    {
        ToggleSelection(EntriesOf(appName));
        _anchorApp = appName;
    }

    public void SelectApplicationRange(string fromApp, string toApp, bool additive)
    {
        var fromIndex = _groups.FindIndex(g => g.Key == fromApp);
        var toIndex = _groups.FindIndex(g => g.Key == toApp);
        _anchorApp = toApp;

        if (fromIndex < 0 || toIndex < 0)
        {
            SelectApplication(toApp);
            return;
        }

        if (fromIndex > toIndex)
            (fromIndex, toIndex) = (toIndex, fromIndex);

        var picked = new List<Models.TimelineEntry>();
        for (var i = fromIndex; i <= toIndex; i++)
            picked.AddRange(_groups[i]);

        if (additive) AddToSelection(picked);
        else SelectOnly(picked);
    }

    /// <summary>Click on an app row in the left column: selects that app's bars.</summary>
    internal void HandleApplicationClick(string appName, ModifierKeys mods)
    {
        var ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (mods & ModifierKeys.Shift) == ModifierKeys.Shift;

        if (shift)
        {
            SelectApplicationRange(_anchorApp ?? appName, appName, additive: ctrl);
        }
        else if (ctrl)
        {
            ToggleApplication(appName);
        }
        else
        {
            SelectApplication(appName);
        }
    }

    /// <summary>Ctrl+A / Escape handling. Returns true when the key was consumed.</summary>
    internal bool HandleKeyCommand(Key key, ModifierKeys mods)
    {
        if (key == Key.A && mods == ModifierKeys.Control)
        {
            SelectAll();
            return true;
        }

        if (key == Key.Escape && HasSelection)
        {
            ClearSelection();
            return true;
        }

        return false;
    }

    public (TimeSpan totalTime, TimeSpan activeTime) GetSelectionInfo()
    {
        if (_selectedEntries.Count == 0)
            return (TimeSpan.Zero, TimeSpan.Zero);

        var minStart = _selectedEntries.Min(e => e.StartTime);
        var maxEnd = _selectedEntries.Max(e => e.EndTime);
        var total = maxEnd - minStart;
        var active = TimeSpan.FromSeconds(_selectedEntries.Sum(e => e.DurationSeconds));
        return (total, active);
    }

    public TimelineControl()
    {
        Background = System.Windows.Media.Brushes.Transparent;
        Focusable = true;
        _toolTip.PlacementTarget = this;

        ThemeManager.ThemeChanged += () =>
        {
            if (IsVisible)
            {
                InvalidateVisual();
                InvalidateMeasure();
            }
        };
    }

    public double HourWidth
    {
        get => _hourWidth;
        set
        {
            if (Math.Abs(_hourWidth - value) > 0.5)
            {
                _hourWidth = value;
                InvalidateVisual();
                InvalidateMeasure();
            }
        }
    }

    public List<IGrouping<string, Models.TimelineEntry>>? GetGroups() => _groups;

    /// <summary>
    /// Draws the given entries across an explicit window. The window comes from the active date filter,
    /// so a rolling 24h filter starts 24 hours ago rather than at midnight.
    /// </summary>
    public void Render(List<Models.TimelineEntry> entries, DateTime windowStart, DateTime windowEnd)
    {
        if (windowEnd <= windowStart)
            windowEnd = windowStart.AddHours(1);

        _entries = entries;
        _groups = entries.GroupBy(e => e.AppName).ToList();
        _windowStart = windowStart;
        _windowEnd = windowEnd;
        _totalHours = Math.Max((windowEnd - windowStart).TotalHours, 0.05);

        RestoreSelection();

        _toolTip.IsOpen = false;
        _lastTooltipText = null;
        InvalidateVisual();
        InvalidateMeasure();
    }

    private void RestoreSelection()
    {
        if (_selectedIds.Count == 0 && _anchorEntry == null) return;

        var byId = new Dictionary<int, Models.TimelineEntry>();
        foreach (var entry in _entries)
            byId[entry.Id] = entry;

        _selectedEntries.Clear();
        foreach (var id in _selectedIds.ToList())
        {
            if (byId.TryGetValue(id, out var entry))
                _selectedEntries.Add(entry);
        }

        SyncSelectionIds();

        if (_anchorEntry != null)
            _anchorEntry = byId.TryGetValue(_anchorEntry.Id, out var anchor) ? anchor : null;
    }

    private void SyncSelectionIds()
    {
        _selectedIds.Clear();
        foreach (var entry in _selectedEntries)
            _selectedIds.Add(entry.Id);
    }

    private IEnumerable<Models.TimelineEntry> EntriesOf(string appName) =>
        _entries.Where(e => e.AppName == appName);

    /// <summary>Pixels per hour for a window drawn into <paramref name="actualWidth"/>.</summary>
    internal static double HourPxFor(double actualWidth, double totalHours, double hourWidth)
    {
        if (totalHours <= 0) return 0;
        return Math.Max(actualWidth, totalHours * hourWidth) / totalHours;
    }

    internal static double HourOffset(DateTime time, DateTime windowStart) =>
        (time - windowStart).TotalHours;

    /// <summary>Rectangle a record covers inside the window, or null when it falls outside it.</summary>
    internal static System.Windows.Rect? BarRect(DateTime start, DateTime end, DateTime windowStart,
        double totalHours, double hourPx, double barY)
    {
        var startOff = HourOffset(start, windowStart);
        var endOff = HourOffset(end, windowStart);

        if (endOff < 0 || startOff > totalHours) return null;

        if (startOff < 0) startOff = 0;
        if (endOff > totalHours) endOff = totalHours;

        var left = startOff * hourPx;
        var width = Math.Max((endOff - startOff) * hourPx, 2);

        if (width <= 0) return null;

        return new System.Windows.Rect(left, barY, width, BarHeight);
    }

    /// <summary>Midnights strictly inside the window, i.e. where a day separator is drawn.</summary>
    internal static IEnumerable<DateTime> MidnightSeparators(DateTime windowStart, DateTime windowEnd)
    {
        var midnight = windowStart.Date.AddDays(1);
        while (midnight < windowEnd)
        {
            yield return midnight;
            midnight = midnight.AddDays(1);
        }
    }

    protected override WinSize MeasureOverride(WinSize constraint)
    {
        var count = _groups.Count;
        var desiredW = _totalHours * _hourWidth + 16;
        var w = double.IsInfinity(constraint.Width) ? desiredW : Math.Max(constraint.Width, desiredW);
        var h = TopMargin + count * RowHeight + 8;
        return new WinSize(w, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        try
        {
            RenderCore(dc);
        }
        catch (Exception ex)
        {
            LogWriter.Write("[TimelineControl] ERROR: " + ex);
        }
    }

    internal void RenderCore(DrawingContext dc)
    {
        var totalHoursNum = Math.Max(_totalHours, 0.01);
        var hourPx = HourPxFor(ActualWidth, totalHoursNum, _hourWidth);

        if (hourPx <= 0) return;

        var labelCache = new Dictionary<string, FormattedText>();

        var markerPen = new MediaPen(ThemeManager.GetBrush("TimelineMarker"), 0.5);
        markerPen.Freeze();

        var minorPen = new MediaPen(ThemeManager.GetBrush("TimelineMinor"), 0.5);
        minorPen.Freeze();

        var daySepPen = new MediaPen(ThemeManager.GetBrush("TimelineDaySep"), 1);
        daySepPen.Freeze();

        var nowLinePen = new MediaPen(ThemeManager.GetBrush("TimelineNowLine"), 1.5);
        nowLinePen.Freeze();

        var textBrush = ThemeManager.GetBrush("TextMutedBrush");
        var zebraBrush = ThemeManager.GetBrush("ZebraBrush");

        var selectOverlayColor = ThemeManager.GetColor("TimelineSelectOverlay");
        var selectOverlayBrush = BrushCache.Get(selectOverlayColor);

        DrawBackground(dc, _groups.Count, zebraBrush);
        DrawDaySeparators(dc, hourPx, daySepPen);
        DrawTicks(dc, hourPx, totalHoursNum, labelCache, markerPen, minorPen, textBrush);
        DrawNowLine(dc, hourPx, nowLinePen);

        _entryRects.Clear();
        var row = 0;
        foreach (var group in _groups)
        {
            var y = TopMargin + row * RowHeight;
            var barY = y + (RowHeight - BarHeight) / 2;

            foreach (var entry in group)
            {
                var barRect = BarRect(entry.StartTime, entry.EndTime, _windowStart,
                    totalHoursNum, hourPx, barY);
                if (barRect == null) continue;

                var rect = barRect.Value;
                dc.DrawRectangle(BrushCache.Get(entry.TitleColor), null, rect);
                _entryRects.Add((rect, entry));

                if (_selectedEntries.Contains(entry))
                {
                    dc.DrawRectangle(selectOverlayBrush, null, rect);
                }

                if (rect.Width > 20)
                    DrawWindowTitle(dc, entry, rect.X, barY, rect.Width);
            }

            row++;
        }

        if (_isDragging && _hasMovedPastThreshold)
        {
            DrawSelectionRect(dc);
        }
    }

    private void DrawSelectionRect(DrawingContext dc)
    {
        var rect = NormalizeDragRect();

        if (rect.Width < 1 && rect.Height < 1) return;

        var selectFillColor = ThemeManager.GetColor("TimelineSelectFill");
        var selectRectColor = ThemeManager.GetColor("TimelineSelectRect");
        var fillBrush = BrushCache.Get(selectFillColor);
        var rectPen = new MediaPen(BrushCache.Get(selectRectColor), 1);
        rectPen.Freeze();

        dc.DrawRectangle(fillBrush, rectPen, rect);
    }

    private System.Windows.Rect NormalizeDragRect()
    {
        var x = Math.Min(_dragStartPoint.X, _dragEndPoint.X);
        var y = Math.Min(_dragStartPoint.Y, _dragEndPoint.Y);
        var w = Math.Abs(_dragEndPoint.X - _dragStartPoint.X);
        var h = Math.Abs(_dragEndPoint.Y - _dragStartPoint.Y);

        if (w < 1) w = 1;
        if (h < 1)
        {
            y -= BarHeight / 2;
            h = BarHeight;
        }

        return new System.Windows.Rect(x, y, w, h);
    }

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        HandleLeftButtonDown(e.GetPosition(this), Keyboard.Modifiers);
    }

    /// <summary>Selection logic behind a left click; the position and modifiers are passed in.</summary>
    internal void HandleLeftButtonDown(System.Windows.Point pos, ModifierKeys mods)
    {
        _dragStartPoint = pos;
        _dragEndPoint = pos;
        _isDragging = true;
        _hasMovedPastThreshold = false;

        var ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
        var shift = (mods & ModifierKeys.Shift) == ModifierKeys.Shift;

        var clickedEntry = GetEntryAt(pos);

        if (clickedEntry != null)
        {
            _anchorApp = clickedEntry.AppName;

            if (shift && _anchorEntry != null)
            {
                SelectBetween(_anchorEntry, clickedEntry, additive: ctrl);
            }
            else if (ctrl)
            {
                ToggleSelection([clickedEntry]);
            }
            else if (_selectedEntries.Count != 1 || !_selectedEntries.Contains(clickedEntry))
            {
                SelectOnly([clickedEntry]);
            }

            _anchorEntry = clickedEntry;
            InvalidateVisual();
            return;
        }

        _anchorEntry = null;

        if (!ctrl && !shift)
        {
            ClearSelection();
            InvalidateVisual();
        }
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (!_isDragging)
        {
            UpdateTooltip(e);
            return;
        }

        HandleDragMove(e.GetPosition(this), Keyboard.Modifiers);
    }

    /// <summary>Rubber-band update while the left button is held; the drag point and modifiers are passed in.</summary>
    internal void HandleDragMove(System.Windows.Point pos, ModifierKeys mods)
    {
        if (!_isDragging) return;

        _dragEndPoint = pos;

        var dx = _dragEndPoint.X - _dragStartPoint.X;
        var dy = _dragEndPoint.Y - _dragStartPoint.Y;
        var distSq = dx * dx + dy * dy;

        if (!_hasMovedPastThreshold && distSq > DragThreshold * DragThreshold)
        {
            _hasMovedPastThreshold = true;
        }

        if (_hasMovedPastThreshold)
        {
            UpdateRubberBandSelection(mods);
        }

        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        HandleLeftButtonUp();
    }

    internal void HandleLeftButtonUp()
    {
        _isDragging = false;
        _hasMovedPastThreshold = false;
        InvalidateVisual();
    }

    protected override void OnMouseRightButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Focus();
        HandleRightButtonDown(e.GetPosition(this));
    }

    /// <summary>Right click selects the bar under the cursor unless it is already selected.</summary>
    internal void HandleRightButtonDown(System.Windows.Point pos)
    {
        var clickedEntry = GetEntryAt(pos);

        if (clickedEntry != null && !_selectedEntries.Contains(clickedEntry))
        {
            _selectedEntries.Clear();
            _selectedEntries.Add(clickedEntry);
            SyncSelectionIds();
            _anchorEntry = clickedEntry;
            _anchorApp = clickedEntry.AppName;
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _toolTip.IsOpen = false;
        _lastTooltipText = null;
    }

    private void SelectBetween(Models.TimelineEntry anchor, Models.TimelineEntry target, bool additive)
    {
        var anchorBounds = FindBounds(anchor);
        var targetBounds = FindBounds(target);

        if (anchorBounds == null || targetBounds == null)
        {
            if (additive) AddToSelection([target]);
            else SelectOnly([target]);
            return;
        }

        var picked = GetEntriesInRect(BandBetween(anchorBounds.Value, targetBounds.Value));
        if (!picked.Contains(anchor)) picked.Add(anchor);
        if (!picked.Contains(target)) picked.Add(target);

        if (additive) AddToSelection(picked);
        else SelectOnly(picked);
    }

    private System.Windows.Rect? FindBounds(Models.TimelineEntry entry)
    {
        foreach (var (bounds, candidate) in _entryRects)
        {
            if (ReferenceEquals(candidate, entry)) return bounds;
        }
        return null;
    }

    /// <summary>Rectangle spanning the centres of two bars, used for Shift+click ranges.</summary>
    private static System.Windows.Rect BandBetween(System.Windows.Rect a, System.Windows.Rect b)
    {
        var x1 = a.X + a.Width / 2;
        var x2 = b.X + b.Width / 2;
        var y1 = a.Y + a.Height / 2;
        var y2 = b.Y + b.Height / 2;

        var rect = new System.Windows.Rect(
            Math.Min(x1, x2), Math.Min(y1, y2),
            Math.Abs(x2 - x1), Math.Abs(y2 - y1));

        rect.Inflate(1, BarHeight / 2);
        return rect;
    }

    private void UpdateTooltip(System.Windows.Input.MouseEventArgs e)
    {
        var pos = e.GetPosition(this);

        if (pos.X < 0 || pos.X >= ActualWidth || pos.Y < TopMargin)
        {
            _toolTip.IsOpen = false;
            _lastTooltipText = null;
            return;
        }

        var entry = GetEntryAt(pos);
        if (entry != null)
        {
            var endStr = entry.EndTime == DateTime.MinValue ? "now" : entry.EndTime.ToString("HH:mm");
            var range = $"{entry.StartTime:HH:mm} - {endStr}";
            var dur = entry.DurationSeconds >= 3600
                ? $"{entry.DurationSeconds / 3600}h {(entry.DurationSeconds % 3600) / 60}m"
                : $"{entry.DurationSeconds / 60}m {entry.DurationSeconds % 60}s";
            var name = Path.GetFileNameWithoutExtension(entry.AppName);
            if (string.IsNullOrEmpty(name)) name = entry.AppName;

            var text = $"{name}\n{entry.WindowTitle}\n{range}  ({dur})";
            if (text != _lastTooltipText)
            {
                _lastTooltipText = text;
                _toolTip.Content = text;
                _toolTip.IsOpen = false;
            }
            if (!_toolTip.IsOpen)
                _toolTip.IsOpen = true;
        }
        else
        {
            _toolTip.IsOpen = false;
            _lastTooltipText = null;
        }
    }

    private void UpdateRubberBandSelection(ModifierKeys mods)
    {
        var ctrl = (mods & ModifierKeys.Control) == ModifierKeys.Control;
        var subtract = ctrl && (mods & ModifierKeys.Shift) == ModifierKeys.Shift;

        var intersecting = GetEntriesInRect(NormalizeDragRect());

        if (subtract)
        {
            RemoveFromSelection(intersecting);
        }
        else if (ctrl)
        {
            AddToSelection(intersecting);
        }
        else
        {
            if (_selectedEntries.Count != intersecting.Count ||
                !intersecting.All(_selectedEntries.Contains))
            {
                SelectOnly(intersecting);
            }
        }
    }

    private void DrawBackground(DrawingContext dc, int rowCount, MediaBrush zebraBrush)
    {
        for (int i = 0; i < rowCount; i++)
        {
            if (i % 2 == 1)
            {
                var y = TopMargin + i * RowHeight;
                dc.DrawRectangle(zebraBrush,
                    null, new System.Windows.Rect(0, y, 50000, RowHeight));
            }
        }
    }

    /// <summary>Vertical line at every midnight that falls inside the window.</summary>
    private void DrawDaySeparators(DrawingContext dc, double hourPx, MediaPen daySepPen)
    {
        var bottom = ActualHeight > 0 ? ActualHeight : TopMargin + 8;

        foreach (var midnight in MidnightSeparators(_windowStart, _windowEnd))
        {
            var x = HourOffset(midnight, _windowStart) * hourPx;
            dc.DrawLine(daySepPen, new System.Windows.Point(x, TopMargin - 4), new System.Windows.Point(x, bottom));
        }
    }

    /// <summary>Label spacing for the current zoom, in hours.</summary>
    internal static double ChooseTickStepHours(double hourPx)
    {
        foreach (var hours in TickStepHours)
        {
            if (hours * hourPx >= 60) return hours;
        }
        return TickStepHours[^1];
    }

    /// <summary>Spacing of the unlabeled ticks between labels, or 0 when they would be too dense.</summary>
    internal static double ChooseMinorStepHours(double majorHours, double hourPx)
    {
        if (majorHours < 1 || majorHours > 12) return 0;
        return majorHours * hourPx / 2 >= 20 ? majorHours / 2 : 0;
    }

    /// <summary>Clock-aligned timestamps inside the window, at the given spacing in hours.</summary>
    internal static IEnumerable<DateTime> TickTimes(DateTime start, DateTime end, double stepHours)
    {
        var interval = TimeSpan.FromHours(stepHours);
        if (interval <= TimeSpan.Zero) yield break;

        var step = interval.Ticks;
        var first = (start.Ticks / step) * step;
        if (first < start.Ticks) first += step;

        for (var ticks = first; ticks <= end.Ticks; ticks += step)
            yield return new DateTime(ticks, start.Kind);
    }

    internal static string FormatTickLabel(DateTime time, double stepHours)
    {
        if (stepHours >= 24) return time.ToString("ddd d MMM");
        if (time.TimeOfDay == TimeSpan.Zero) return time.ToString("ddd d");
        return time.ToString("HH:mm");
    }

    private void DrawTicks(DrawingContext dc, double hourPx, double totalHoursNum,
        Dictionary<string, FormattedText> cache, MediaPen markerPen, MediaPen minorPen, MediaBrush textBrush)
    {
        var bottom = ActualHeight > 0 ? ActualHeight : TopMargin + 8;
        var maxX = totalHoursNum * hourPx;

        var majorHours = ChooseTickStepHours(hourPx);
        var minorHours = ChooseMinorStepHours(majorHours, hourPx);

        if (minorHours > 0)
        {
            foreach (var tick in TickTimes(_windowStart, _windowEnd, minorHours))
            {
                var mx = (tick - _windowStart).TotalHours * hourPx;
                if (mx < 0 || mx > maxX) continue;

                dc.DrawLine(minorPen, new System.Windows.Point(mx, TopMargin - 4), new System.Windows.Point(mx, bottom));
            }
        }

        foreach (var tick in TickTimes(_windowStart, _windowEnd, majorHours))
        {
            var x = (tick - _windowStart).TotalHours * hourPx;
            if (x < 0 || x > maxX) continue;

            dc.DrawLine(markerPen, new System.Windows.Point(x, TopMargin - 4), new System.Windows.Point(x, bottom));

            var label = FormatTickLabel(tick, majorHours);
            if (!cache.TryGetValue(label, out var ft))
            {
                ft = new FormattedText(label, CultureInfo.CurrentCulture,
                    System.Windows.FlowDirection.LeftToRight, _typeface, 10, textBrush, 1.25);
                cache[label] = ft;
            }

            dc.DrawText(ft, new System.Windows.Point(x - ft.Width / 2, 4));
        }
    }

    private void DrawNowLine(DrawingContext dc, double hourPx, MediaPen nowLinePen)
    {
        var now = DateTime.Now;
        if (now < _windowStart) return;

        // Rolling windows are rendered from a snapshot of "now", so allow a little clock drift past the edge.
        if ((now - _windowEnd).TotalMinutes > 5) return;

        var totalHoursNum = Math.Max(_totalHours, 0.01);
        var maxX = totalHoursNum * hourPx;
        var x = Math.Min((now - _windowStart).TotalHours * hourPx, maxX);
        if (x < 0) return;

        var bottom = ActualHeight > 0 ? ActualHeight : TopMargin + 8;
        dc.DrawLine(nowLinePen, new System.Windows.Point(x, TopMargin - 4), new System.Windows.Point(x, bottom));
    }

    private static void DrawWindowTitle(DrawingContext dc, Models.TimelineEntry entry, double left, double barY, double barWidth)
    {
        var title = entry.WindowTitle;
        if (string.IsNullOrEmpty(title)) return;

        var fontSize = Math.Min(11, Math.Max(7, barWidth / (title.Length * 0.6)));
        if (fontSize < 7) return;

        var textBrush = BrushCache.Get(Colors.White);
        var availableWidth = barWidth - 6;

        if (availableWidth <= 0) return;

        var ft = TextHelper.BuildTruncatedText(title, availableWidth, _typeface, fontSize, textBrush, 1.25);

        if (ft.Width > availableWidth) return;

        dc.DrawText(ft, new System.Windows.Point(left + 3, barY + (BarHeight - ft.Height) / 2));
    }
}
