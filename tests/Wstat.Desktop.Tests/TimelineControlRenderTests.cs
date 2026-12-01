using System.Windows;
using System.Windows.Input;
using FluentAssertions;
using Xunit;
using Wstat.Desktop.Views;

namespace Wstat.Desktop.Tests;

public class TimelineControlRenderTests
{
    // An awkward start: the window does not begin on a clock boundary.
    private static readonly DateTime OddStart = new(2026, 6, 15, 14, 37, 0);

    private static double HourPxOf(TimelineControl control, double totalHours) =>
        TimelineControl.HourPxFor(control.ActualWidth, totalHours, control.HourWidth);

    [Fact]
    public void Two_hour_range_draws_bars_at_exact_window_offsets()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(2);
            var first = TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(15), start.AddMinutes(30));
            var second = TimelineTestHarness.Entry(2, "beta.exe", start.AddMinutes(83), start.AddMinutes(113));

            var control = new TimelineControl();
            control.Render([first, second], start, end);
            var drawing = TimelineTestHarness.Draw(control);

            control.ActualWidth.Should().Be(TimelineTestHarness.PaneWidth);
            HourPxOf(control, 2).Should().Be(400);

            var bars = TimelineTestHarness.Bars(drawing);
            bars.Should().HaveCount(2);

            // 15 minutes into the window = 0.25h * 400px/h = 100px, and 15 minutes wide.
            bars[0].Should().Be(new Rect(100, 36, 100, 26));

            // 83 minutes in = 1.3833h; 30 minutes wide = 200px; the second app row sits 34px lower.
            bars[1].X.Should().BeApproximately(400 * 83 / 60.0, 0.01);
            bars[1].Width.Should().BeApproximately(200, 0.01);
            bars[1].Y.Should().Be(36 + 34);
        });
    }

    [Fact]
    public void Two_hour_range_labels_are_clock_times_and_land_on_quarter_hours()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(2);
            var control = new TimelineControl();
            control.Render(
                [TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(15), start.AddMinutes(30))],
                start, end);

            var drawing = TimelineTestHarness.Draw(control);
            var hourPx = HourPxOf(control, 2);

            TimelineControl.ChooseTickStepHours(hourPx).Should().Be(0.25);

            var ticks = TimelineControl.TickTimes(start, end, 0.25).ToList();
            ticks.Select(t => TimelineControl.FormatTickLabel(t, 0.25)).Should().Equal(
                "14:45", "15:00", "15:15", "15:30", "15:45", "16:00", "16:15", "16:30");

            // The labels really are drawn: one text run per tick, in tick order.
            TimelineTestHarness.Texts(drawing, maxBaselineY: 20).Select(t => t.Text).Should().Equal(
                "14:45", "15:00", "15:15", "15:30", "15:45", "16:00", "16:15", "16:30");

            // Major tick lines sit exactly on those clock times (0.5px pen, no minor ticks at this step).
            var tickLines = TimelineTestHarness.VerticalLines(drawing)
                .Where(l => Math.Abs(l.Thickness - 0.5) < 0.001)
                .Select(l => l.X)
                .ToList();

            tickLines.Should().HaveCount(ticks.Count);
            for (var i = 0; i < ticks.Count; i++)
                tickLines[i].Should().BeApproximately(400 * (ticks[i] - start).TotalHours, 0.01);
        });
    }

    [Fact]
    public void Rolling_24_hour_window_labels_clock_hours_and_names_the_midnight()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(24);
            var midnight = start.Date.AddDays(1);

            var control = new TimelineControl { HourWidth = TimelineTestHarness.PaneWidth / 24 };
            control.Render(
                [TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(20), start.AddHours(3))],
                start, end);

            var drawing = TimelineTestHarness.Draw(control);
            var hourPx = HourPxOf(control, 24);

            TimelineControl.ChooseTickStepHours(hourPx).Should().Be(2);

            var ticks = TimelineControl.TickTimes(start, end, 2).ToList();
            ticks.Should().HaveCount(12);
            ticks[0].Should().Be(start.Date.AddHours(16));
            ticks[^1].Should().Be(start.Date.AddHours(38));

            var labels = ticks.Select(t => TimelineControl.FormatTickLabel(t, 2)).ToList();
            labels[0].Should().Be("16:00");
            labels[1].Should().Be("18:00");

            var midnightIndex = ticks.IndexOf(midnight);
            midnightIndex.Should().Be(4);
            labels[midnightIndex].Should().NotBe("00:00");
            labels[midnightIndex].Should().Be(midnight.ToString("ddd d"));

            TimelineTestHarness.Texts(drawing, maxBaselineY: 20).Select(t => t.Text).Should().Equal(labels);

            // Exactly one midnight separator, drawn at the midnight's real offset.
            var separators = TimelineTestHarness.VerticalLines(drawing)
                .Where(l => Math.Abs(l.Thickness - 1) < 0.001)
                .Select(l => l.X)
                .ToList();

            separators.Should().ContainSingle();
            separators[0].Should().BeApproximately((midnight - start).TotalHours * hourPx, 0.01);

            // The finer ladder is hourly and clock-aligned too: 24 distinct positions, hourPx apart.
            TimelineControl.ChooseMinorStepHours(2, hourPx).Should().Be(1);

            var fineTicks = TimelineTestHarness.VerticalLines(drawing)
                .Where(l => Math.Abs(l.Thickness - 0.5) < 0.001)
                .Select(l => l.X)
                .Distinct()
                .OrderBy(x => x)
                .ToList();

            fineTicks.Should().HaveCount(24);
            fineTicks[0].Should().BeApproximately((start.Date.AddHours(15) - start).TotalHours * hourPx, 0.01);
            for (var i = 1; i < fineTicks.Count; i++)
                (fineTicks[i] - fineTicks[i - 1]).Should().BeApproximately(hourPx, 0.01);
        });
    }

    [Fact]
    public void Week_window_uses_day_labels_and_one_separator_per_midnight()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddDays(7);

            var control = new TimelineControl { HourWidth = TimelineTestHarness.PaneWidth / 168 };
            control.Render(
                [TimelineTestHarness.Entry(1, "alpha.exe", start.AddHours(2), start.AddHours(5))],
                start, end);

            var drawing = TimelineTestHarness.Draw(control);
            var hourPx = HourPxOf(control, 168);

            TimelineControl.ChooseTickStepHours(hourPx).Should().Be(24);

            var ticks = TimelineControl.TickTimes(start, end, 24).ToList();
            ticks.Should().HaveCount(7);
            ticks.Should().AllSatisfy(t => t.TimeOfDay.Should().Be(TimeSpan.Zero));

            var labels = ticks.Select(t => TimelineControl.FormatTickLabel(t, 24)).ToList();
            for (var i = 0; i < ticks.Count; i++)
                labels[i].Should().Be(ticks[i].ToString("ddd d MMM"));

            TimelineTestHarness.Texts(drawing, maxBaselineY: 20).Select(t => t.Text).Should().Equal(labels);

            var separators = TimelineTestHarness.VerticalLines(drawing)
                .Where(l => Math.Abs(l.Thickness - 1) < 0.001)
                .Select(l => l.X)
                .ToList();

            separators.Should().HaveCount(7);
            for (var i = 0; i < ticks.Count; i++)
                separators[i].Should().BeApproximately((ticks[i] - start).TotalHours * hourPx, 0.01);

            // A week of bars stays inside the drawn window.
            var bar = TimelineTestHarness.Bars(drawing).Single();
            bar.X.Should().BeApproximately(2 * hourPx, 0.01);
            bar.Width.Should().BeApproximately(3 * hourPx, 0.01);
            (bar.X + bar.Width).Should().BeLessThanOrEqualTo(control.ActualWidth);
        });
    }

    [Fact]
    public void Bars_are_clipped_to_the_window_edges()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(2);
            // Starts 37 minutes before the window and ends 23 minutes into it.
            var entry = TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(-37), start.AddMinutes(23));

            var control = new TimelineControl();
            control.Render([entry], start, end);
            var drawing = TimelineTestHarness.Draw(control);

            var bar = TimelineTestHarness.Bars(drawing).Single();
            bar.X.Should().Be(0);
            bar.Width.Should().BeApproximately(400 * 23 / 60.0, 0.01);
        });
    }

    [Fact]
    public void Records_outside_the_window_are_not_drawn()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(2);
            var before = TimelineTestHarness.Entry(1, "alpha.exe", start.AddHours(-3), start.AddHours(-2));
            var after = TimelineTestHarness.Entry(2, "beta.exe", start.AddHours(3), start.AddHours(4));

            var control = new TimelineControl();
            control.Render([before, after], start, end);
            var drawing = TimelineTestHarness.Draw(control);

            TimelineTestHarness.Bars(drawing).Should().BeEmpty();
            control.EntryRects.Should().BeEmpty();

            // The axis still spans the whole selected window even when there is nothing to draw.
            TimelineTestHarness.Texts(drawing, maxBaselineY: 20)
                .Select(t => t.Text)
                .Should().Equal("14:45", "15:00", "15:15", "15:30", "15:45", "16:00", "16:15", "16:30");
        });
    }

    [Fact]
    public void Selected_bars_get_a_highlight_overlay()
    {
        StaRunner.Run(() =>
        {
            var start = OddStart;
            var end = start.AddHours(2);
            var first = TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(15), start.AddMinutes(30));
            var second = TimelineTestHarness.Entry(2, "beta.exe", start.AddMinutes(83), start.AddMinutes(113));

            var control = new TimelineControl();
            control.Render([first, second], start, end);
            TimelineTestHarness.Bars(TimelineTestHarness.Draw(control)).Should().HaveCount(2);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, first), ModifierKeys.None);
            var bars = TimelineTestHarness.Bars(TimelineTestHarness.Draw(control));

            // The selected bar is painted twice (bar + selection overlay); the unselected one once.
            bars.Should().HaveCount(3);
            bars.Count(r => r == new Rect(100, 36, 100, 26)).Should().Be(2);
            bars.Count(r => Math.Abs(r.X - 400 * 83 / 60.0) < 0.01).Should().Be(1);
        });
    }

    [Fact]
    public void Now_line_is_drawn_at_the_end_of_a_rolling_24_hour_window()
    {
        StaRunner.Run(() =>
        {
            var start = DateTime.Now.AddHours(-24);
            var end = DateTime.Now;

            var control = new TimelineControl { HourWidth = TimelineTestHarness.PaneWidth / 24 };
            control.Render(
                [TimelineTestHarness.Entry(1, "alpha.exe", start.AddMinutes(30), start.AddHours(2))],
                start, end);

            var drawing = TimelineTestHarness.Draw(control);
            var hourPx = HourPxOf(control, 24);

            var nowLines = TimelineTestHarness.VerticalLines(drawing)
                .Where(l => Math.Abs(l.Thickness - 1.5) < 0.001)
                .ToList();

            nowLines.Should().ContainSingle();
            var expected = Math.Min((DateTime.Now - start).TotalHours * hourPx, 24 * hourPx);
            nowLines[0].X.Should().BeApproximately(expected, 2);
        });
    }
}
