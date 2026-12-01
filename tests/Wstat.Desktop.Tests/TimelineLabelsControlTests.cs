using System.Windows;
using System.Windows.Input;
using FluentAssertions;
using Xunit;
using Wstat.Desktop.Models;
using Wstat.Desktop.Views;

namespace Wstat.Desktop.Tests;

public class TimelineLabelsControlTests
{
    private static readonly DateTime Start = new(2026, 6, 15, 14, 37, 0);
    private static readonly DateTime End = Start.AddHours(2);

    // TopMargin 32 + row * RowHeight 34, centre of the 34px row.
    private static double RowCenterY(int row) => 32 + 34 * row + 17;

    private static List<TimelineEntry> Entries() =>
    [
        TimelineTestHarness.Entry(1, "alpha.exe", Start.AddMinutes(3), Start.AddMinutes(8)),
        TimelineTestHarness.Entry(2, "alpha.exe", Start.AddMinutes(30), Start.AddMinutes(35)),
        TimelineTestHarness.Entry(3, "beta.exe", Start.AddMinutes(10), Start.AddMinutes(20)),
        TimelineTestHarness.Entry(4, "gamma.exe", Start.AddMinutes(12), Start.AddMinutes(22)),
    ];

    [Fact]
    public void Clicking_a_row_reports_that_app()
    {
        StaRunner.Run(() =>
        {
            var labels = new TimelineLabelsControl();
            labels.Render(Entries());

            (string App, ModifierKeys Mods)? received = null;
            labels.ApplicationClicked += (app, mods) => received = (app, mods);

            labels.HandleLeftButtonDown(new Point(20, RowCenterY(1)), ModifierKeys.None);

            received.Should().NotBeNull();
            received!.Value.App.Should().Be("beta.exe");
            received.Value.Mods.Should().Be(ModifierKeys.None);
        });
    }

    [Fact]
    public void Ctrl_and_shift_clicks_are_reported_with_their_modifiers()
    {
        StaRunner.Run(() =>
        {
            var labels = new TimelineLabelsControl();
            labels.Render(Entries());

            var received = new List<(string App, ModifierKeys Mods)>();
            labels.ApplicationClicked += (app, mods) => received.Add((app, mods));

            labels.HandleLeftButtonDown(new Point(20, RowCenterY(0)), ModifierKeys.Control);
            labels.HandleLeftButtonDown(new Point(20, RowCenterY(2)), ModifierKeys.Shift);
            labels.HandleLeftButtonDown(new Point(20, RowCenterY(0)), ModifierKeys.Control | ModifierKeys.Shift);

            received.Should().Equal(
                ("alpha.exe", ModifierKeys.Control),
                ("gamma.exe", ModifierKeys.Shift),
                ("alpha.exe", ModifierKeys.Control | ModifierKeys.Shift));
        });
    }

    [Fact]
    public void Clicking_below_the_rows_raises_the_empty_space_event()
    {
        StaRunner.Run(() =>
        {
            var labels = new TimelineLabelsControl();
            labels.Render(Entries());

            var empty = 0;
            var rows = 0;
            labels.EmptySpaceClicked += () => empty++;
            labels.ApplicationClicked += (_, _) => rows++;

            labels.HandleLeftButtonDown(new Point(20, 32 + 3 * 34 + 4), ModifierKeys.None);

            empty.Should().Be(1);
            rows.Should().Be(0);
        });
    }

    [Fact]
    public void Hovering_a_row_sets_a_hand_cursor()
    {
        StaRunner.Run(() =>
        {
            var labels = new TimelineLabelsControl();
            labels.Render(Entries());

            labels.HandleMouseMove(new Point(20, RowCenterY(2))).Should().Be(2);
            labels.Cursor.Should().Be(Cursors.Hand);

            labels.HandleMouseMove(new Point(20, 32 + 3 * 34 + 4)).Should().Be(-1);
            labels.Cursor.Should().Be(Cursors.Arrow);
        });
    }

    [Fact]
    public void Selected_rows_are_highlighted_by_full_tint_or_edge_marker()
    {
        StaRunner.Run(() =>
        {
            var labels = new TimelineLabelsControl();
            labels.Render(Entries());
            labels.SetSelectionState(["alpha.exe"], ["beta.exe"]);

            var rects = TimelineTestHarness.Rectangles(TimelineTestHarness.DrawLabels(labels));

            // alpha (row 0) is fully selected: a full-width tint over the row.
            rects.Should().Contain(r => r == new Rect(0, 32, 140, 34));

            // beta (row 1) is partly selected: the thin marker inside the row.
            rects.Should().Contain(r => r == new Rect(0, 32 + 34 + 3, 3, 34 - 6));

            // gamma (row 2) is untouched: no rectangle on its row (it is not a zebra row either).
            rects.Should().NotContain(r => Math.Abs(r.Y - (32 + 68)) < 0.001 || Math.Abs(r.Y - (32 + 68 + 3)) < 0.001);
        });
    }

    [Fact]
    public void App_column_drives_the_timeline_selection()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = new TimelineControl();
            control.Render(entries, Start, End);
            TimelineTestHarness.Draw(control);

            var labels = new TimelineLabelsControl();
            labels.Render(entries);

            // Same wiring MainWindow uses.
            labels.ApplicationClicked += control.HandleApplicationClick;
            labels.EmptySpaceClicked += control.ClearSelection;

            labels.HandleLeftButtonDown(new Point(20, RowCenterY(0)), ModifierKeys.None);
            SelectedIds(control).Should().Equal(1, 2);

            labels.HandleLeftButtonDown(new Point(20, RowCenterY(1)), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 2, 3);

            // Ctrl+click again removes that app's bars.
            labels.HandleLeftButtonDown(new Point(20, RowCenterY(1)), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 2);

            // Shift+click spans app rows from the anchor (beta) to the clicked row (gamma).
            labels.HandleLeftButtonDown(new Point(20, RowCenterY(2)), ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(3, 4);

            // Ctrl+Shift keeps the existing selection and adds the spanned rows back.
            labels.HandleLeftButtonDown(new Point(20, RowCenterY(0)), ModifierKeys.Control | ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(1, 2, 3, 4);

            labels.HandleLeftButtonDown(new Point(20, 32 + 3 * 34 + 4), ModifierKeys.None);
            control.HasSelection.Should().BeFalse();
        });
    }

    private static int[] SelectedIds(TimelineControl control) =>
        control.SelectedEntries.Select(e => e.Id).OrderBy(id => id).ToArray();
}
