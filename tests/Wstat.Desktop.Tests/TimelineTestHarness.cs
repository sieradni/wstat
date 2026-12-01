using System.Windows;
using System.Windows.Media;
using Wstat.Desktop.Models;
using Wstat.Desktop.Views;

namespace Wstat.Desktop.Tests;

/// <summary>
/// Drives the real controls headlessly: lays them out like the scroller does and records the
/// drawing instructions produced by <see cref="TimelineControl.RenderCore"/>.
/// </summary>
internal static class TimelineTestHarness
{
    internal const double PaneWidth = 800;

    internal static TimelineEntry Entry(int id, string app, DateTime start, DateTime end)
        => new()
        {
            Id = id,
            AppName = app,
            WindowTitle = app + " window",
            StartTime = start,
            EndTime = end,
            DurationSeconds = Math.Max(0, (int)(end - start).TotalSeconds),
            AppColor = Colors.SteelBlue,
            TitleColor = Colors.SteelBlue,
        };

    /// <summary>
    /// Measures and arranges at a pane width (growing to the desired width like a scroller does),
    /// then records the control's real render pass into a DrawingGroup.
    /// </summary>
    internal static DrawingGroup Draw(TimelineControl control, double paneWidth = PaneWidth)
    {
        control.Measure(new Size(paneWidth, 4000));

        var height = Math.Max(control.DesiredSize.Height, 1);
        var width = Math.Max(paneWidth, control.DesiredSize.Width);
        control.Arrange(new Rect(0, 0, width, height));

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            control.RenderCore(dc);

        return visual.Drawing;
    }

    internal static IEnumerable<Drawing> Flatten(Drawing? drawing)
    {
        if (drawing is DrawingGroup group)
        {
            foreach (var child in group.Children)
            {
                foreach (var item in Flatten(child))
                    yield return item;
            }
        }
        else if (drawing != null)
        {
            yield return drawing;
        }
    }

    /// <summary>Every rectangle drawn by the render pass, in drawing order.</summary>
    internal static List<Rect> Rectangles(Drawing drawing) => Flatten(drawing)
        .OfType<GeometryDrawing>()
        .Where(d => d.Geometry is RectangleGeometry)
        .Select(d => ((RectangleGeometry)d.Geometry).Rect)
        .ToList();

    /// <summary>Bar rectangles (height = one bar row), ordered top-to-bottom then left-to-right.</summary>
    internal static List<Rect> Bars(Drawing drawing) => Rectangles(drawing)
        .Where(r => Math.Abs(r.Height - 26) < 0.001)
        .OrderBy(r => r.Y)
        .ThenBy(r => r.X)
        .ToList();

    /// <summary>Lays the app-label column out and records its real render pass.</summary>
    internal static DrawingGroup DrawLabels(TimelineLabelsControl labels)
    {
        labels.Measure(new Size(140, 4000));
        var height = Math.Max(labels.DesiredSize.Height, 1);
        labels.Arrange(new Rect(0, 0, 140, height));

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            labels.RenderCore(dc);

        return visual.Drawing;
    }

    /// <summary>Vertical lines with their pen thickness, top and bottom.</summary>
    internal static List<(double X, double Thickness, double Top, double Bottom)> VerticalLines(Drawing drawing)
        => Flatten(drawing)
            .OfType<GeometryDrawing>()
            .Where(d => d.Geometry is LineGeometry line && Math.Abs(line.StartPoint.X - line.EndPoint.X) < 0.001)
            .Select(d =>
            {
                var line = (LineGeometry)d.Geometry;
                return (line.StartPoint.X, d.Pen?.Thickness ?? 0, line.StartPoint.Y, line.EndPoint.Y);
            })
            .ToList();

    /// <summary>
    /// Text drawn by the render pass, read back from the recorded glyph runs. Pass a baseline limit to
    /// keep only the axis labels in the top margin (bar titles sit inside the rows).
    /// </summary>
    internal static List<(string Text, double X)> Texts(Drawing drawing, double maxBaselineY = double.MaxValue)
    {
        var result = new List<(string, double)>();

        foreach (var item in Flatten(drawing))
        {
            if (item is GlyphRunDrawing { GlyphRun: { } run })
            {
                var characters = run.Characters;
                if (characters == null || characters.Count == 0) continue;
                if (run.BaselineOrigin.Y > maxBaselineY) continue;

                result.Add((new string(characters.ToArray()), run.BaselineOrigin.X));
            }
        }

        return result;
    }

    internal static Point Center(TimelineControl control, TimelineEntry entry)
    {
        var hit = control.EntryRects.Single(r => ReferenceEquals(r.Entry, entry));
        return new Point(
            hit.Bounds.X + hit.Bounds.Width / 2,
            hit.Bounds.Y + hit.Bounds.Height / 2);
    }

    /// <summary>A canvas point below every bar row, so a click there hits no record.</summary>
    internal static Point EmptySpot(TimelineControl control) => new(2, Math.Max(1, control.ActualHeight - 2));
}
