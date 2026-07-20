using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using WinSize = System.Windows.Size;
using Wstat.Desktop.Common;

namespace Wstat.Desktop.Views;

public class TimelineLabelsControl : Canvas
{
    private const double TopMargin = 32;
    private const double RowHeight = 34;
    private const double LabelWidth = 140;

    private static readonly Typeface _typeface = new("Segoe UI");

    private List<Models.TimelineEntry> _entries = [];
    private List<IGrouping<string, Models.TimelineEntry>> _groups = [];
    private int _hoveredRow = -1;

    private readonly System.Windows.Controls.ToolTip _toolTip = new()
    {
        Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
    };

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
        _entries = entries;
        _groups = entries.GroupBy(e => e.AppName).ToList();
        InvalidateVisual();
        InvalidateMeasure();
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

    private void RenderCore(DrawingContext dc)
    {
        var textBrush = ThemeManager.GetBrush("TextPrimaryBrush");
        var zebraBrush = ThemeManager.GetBrush("ZebraBrush");

        var row = 0;
        foreach (var group in _groups)
        {
            var y = TopMargin + row * RowHeight;

            if (row % 2 == 1)
            {
                dc.DrawRectangle(zebraBrush,
                    null, new System.Windows.Rect(0, y, LabelWidth, RowHeight));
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

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        var row = GetRowAt(pos);

        if (row != _hoveredRow)
        {
            _hoveredRow = row;
            if (row >= 0 && row < _groups.Count)
            {
                var key = _groups[row].Key;
                var name = Path.GetFileNameWithoutExtension(key);
                if (string.IsNullOrEmpty(name)) name = key;
                _toolTip.Content = name;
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
