using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using WinSize = System.Windows.Size;
using Wstat.Desktop.Common;

namespace Wstat.Desktop.Views;

public class TimelineLabelsControl : Canvas
{
    private const double TopMargin = 32;
    private const double RowHeight = 34;
    private const double LabelWidth = 140;
    private const double PartialMarkerWidth = 3;

    private static readonly Typeface _typeface = new("Segoe UI");

    private List<IGrouping<string, Models.TimelineEntry>> _groups = [];
    private readonly HashSet<string> _fullySelected = [];
    private readonly HashSet<string> _partiallySelected = [];
    private int _hoveredRow = -1;

    private readonly System.Windows.Controls.ToolTip _toolTip = new()
    {
        Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
    };

    /// <summary>Raised when an app row is clicked; the modifier keys come from the click.</summary>
    public event Action<string, ModifierKeys>? ApplicationClicked;

    /// <summary>Raised when the empty area under the app rows is clicked.</summary>
    public event Action? EmptySpaceClicked;

    public TimelineLabelsControl()
    {
        _toolTip.PlacementTarget = this;

        ThemeManager.ThemeChanged += () =>
        {
            if (IsVisible) InvalidateVisual();
        };
    }

    public void Render(List<Models.TimelineEntry> entries)
    {
        _groups = entries.GroupBy(e => e.AppName).ToList();
        InvalidateVisual();
        InvalidateMeasure();
    }

    /// <summary>Marks rows whose entries are all (or only partly) selected.</summary>
    public void SetSelectionState(IEnumerable<string> fullySelected, IEnumerable<string> partiallySelected)
    {
        _fullySelected.Clear();
        foreach (var app in fullySelected) _fullySelected.Add(app);

        _partiallySelected.Clear();
        foreach (var app in partiallySelected) _partiallySelected.Add(app);

        InvalidateVisual();
    }

    protected override WinSize MeasureOverride(WinSize constraint)
    {
        var count = _groups.Count;
        var h = TopMargin + count * RowHeight + 8;
        return new WinSize(LabelWidth, h);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        try { RenderCore(dc); }
        catch (Exception ex) { LogWriter.Write("[TimelineLabels] Render error: " + ex.Message); }
    }

    internal void RenderCore(DrawingContext dc)
    {
        var textBrush = ThemeManager.GetBrush("TextPrimaryBrush");
        var zebraBrush = ThemeManager.GetBrush("ZebraBrush");
        var selectOverlayBrush = BrushCache.Get(ThemeManager.GetColor("TimelineSelectOverlay"));
        var partialBrush = BrushCache.Get(ThemeManager.GetColor("TimelineSelectRect"));

        var row = 0;
        foreach (var group in _groups)
        {
            var y = TopMargin + row * RowHeight;

            if (row % 2 == 1)
            {
                dc.DrawRectangle(zebraBrush,
                    null, new System.Windows.Rect(0, y, LabelWidth, RowHeight));
            }

            if (_fullySelected.Contains(group.Key))
            {
                dc.DrawRectangle(selectOverlayBrush,
                    null, new System.Windows.Rect(0, y, LabelWidth, RowHeight));
            }
            else if (_partiallySelected.Contains(group.Key))
            {
                dc.DrawRectangle(partialBrush,
                    null, new System.Windows.Rect(0, y + 3, PartialMarkerWidth, RowHeight - 6));
            }

            DrawAppLabel(dc, group.Key, y, group.ToList(), textBrush);
            row++;
        }
    }

    private void DrawAppLabel(DrawingContext dc, string appName, double y, List<Models.TimelineEntry> groupEntries, MediaBrush textBrush)
    {
        var name = appName;
        var textX = 4.0;

        var icon = groupEntries
            .Select(e => e.Icon)
            .FirstOrDefault(i => i != null);

        if (icon != null)
        {
            dc.DrawImage(icon, new System.Windows.Rect(4, y + (RowHeight - 16) / 2, 16, 16));
            textX = 24;
        }

        var availableWidth = LabelWidth - textX - 4;
        if (availableWidth <= 0) return;

        var ft = TextHelper.BuildTruncatedText(name, availableWidth, _typeface, 11, textBrush, 1.25);
        var textY = y + (RowHeight - ft.Height) / 2;

        dc.DrawText(ft, new System.Windows.Point(textX, textY));
    }

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        HandleLeftButtonDown(e.GetPosition(this), Keyboard.Modifiers);
    }

    /// <summary>Row hit-testing behind a left click; the position and modifiers are passed in.</summary>
    internal void HandleLeftButtonDown(System.Windows.Point pos, ModifierKeys mods)
    {
        var row = GetRowAt(pos);
        if (row >= 0 && row < _groups.Count)
            ApplicationClicked?.Invoke(_groups[row].Key, mods);
        else
            EmptySpaceClicked?.Invoke();
    }

    /// <summary>Sets the hover cursor for a position and returns the app row under it (-1 when none).</summary>
    internal int HandleMouseMove(System.Windows.Point pos)
    {
        var row = GetRowAt(pos);

        Cursor = row >= 0
            ? System.Windows.Input.Cursors.Hand
            : System.Windows.Input.Cursors.Arrow;

        return row;
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var row = HandleMouseMove(e.GetPosition(this));

        if (row != _hoveredRow)
        {
            _hoveredRow = row;
            if (row >= 0 && row < _groups.Count)
            {
                var key = _groups[row].Key;
                var name = Path.GetFileNameWithoutExtension(key);
                if (string.IsNullOrEmpty(name)) name = key;
                _toolTip.Content = $"{name}\nClick: select all · Ctrl+click: toggle · Shift+click: select rows";
                _toolTip.IsOpen = false;
                _toolTip.IsOpen = true;
            }
            else
            {
                _toolTip.IsOpen = false;
            }
        }
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hoveredRow = -1;
        Cursor = System.Windows.Input.Cursors.Arrow;
        _toolTip.IsOpen = false;
    }

    private int GetRowAt(System.Windows.Point pos)
    {
        if (pos.Y < TopMargin) return -1;
        var row = (int)((pos.Y - TopMargin) / RowHeight);
        if (row < 0 || row >= _groups.Count) return -1;
        return row;
    }
}
