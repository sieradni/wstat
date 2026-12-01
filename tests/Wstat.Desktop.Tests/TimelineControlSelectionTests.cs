using System.Windows;
using System.Windows.Input;
using FluentAssertions;
using Xunit;
using Wstat.Desktop.Models;
using Wstat.Desktop.Views;

namespace Wstat.Desktop.Tests;

public class TimelineControlSelectionTests
{
    private static readonly DateTime Start = new(2026, 6, 15, 14, 37, 0);
    private static readonly DateTime End = Start.AddHours(2);

    // One per row is enough for cross-row spans; alpha has four bars across the window.
    private static List<TimelineEntry> Entries() =>
    [
        TimelineTestHarness.Entry(1, "alpha.exe", Start.AddMinutes(3), Start.AddMinutes(8)),
        TimelineTestHarness.Entry(2, "alpha.exe", Start.AddMinutes(18), Start.AddMinutes(23)),
        TimelineTestHarness.Entry(3, "alpha.exe", Start.AddMinutes(33), Start.AddMinutes(38)),
        TimelineTestHarness.Entry(4, "alpha.exe", Start.AddMinutes(48), Start.AddMinutes(53)),
        TimelineTestHarness.Entry(5, "beta.exe", Start.AddMinutes(5), Start.AddMinutes(13)),
        TimelineTestHarness.Entry(6, "gamma.exe", Start.AddMinutes(7), Start.AddMinutes(15)),
    ];

    private static TimelineControl Build(List<TimelineEntry> entries)
    {
        var control = new TimelineControl();
        control.Render(entries, Start, End);
        TimelineTestHarness.Draw(control);
        return control;
    }

    private static int[] SelectedIds(TimelineControl control) =>
        control.SelectedEntries.Select(e => e.Id).OrderBy(id => id).ToArray();

    [Fact]
    public void Click_selects_only_the_bar_under_the_cursor()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);

            SelectedIds(control).Should().Equal(1);
            control.HasSelection.Should().BeTrue();
        });
    }

    [Fact]
    public void Click_on_empty_space_clears_the_selection()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[1]), ModifierKeys.None);

            control.HandleLeftButtonDown(TimelineTestHarness.EmptySpot(control), ModifierKeys.None);

            control.HasSelection.Should().BeFalse();

            // Clearing drops the Shift anchor too: the next Shift+click selects only its own bar.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[2]), ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(3);
        });
    }

    [Fact]
    public void Ctrl_click_toggles_single_bars()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            SelectedIds(control).Should().Equal(1);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.Control);
            control.HasSelection.Should().BeFalse();

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[4]), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(5);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 5);
        });
    }

    [Fact]
    public void Shift_click_selects_the_span_from_the_anchor()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            // With no anchor yet, Shift behaves like a plain click.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[1]), ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(2);

            // Click bar 1, then Shift+click bar 3: bars 1, 2 and 3 fall between them.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[2]), ModifierKeys.Shift);

            SelectedIds(control).Should().Equal(1, 2, 3);

            // The anchor moved to bar 3, so the next Shift+click spans 3..4 and replaces the selection.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[3]), ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(3, 4);
        });
    }

    [Fact]
    public void Shift_click_spans_every_row_between_the_two_bars()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            // alpha row 0 bar 2 -> gamma row 2 bar 6: beta's row is included.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[1]), ModifierKeys.None);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[5]), ModifierKeys.Shift);

            SelectedIds(control).Should().Equal(2, 5, 6);

            // Bar 1 sits to the left of the band, bar 3 to the right.
            control.SelectedEntries.Should().NotContain(e => e.Id == 1 || e.Id == 3);
        });
    }

    [Fact]
    public void Ctrl_shift_click_adds_the_span_to_the_existing_selection()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[4]), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 5);

            // Anchor is bar 5; Ctrl+Shift+click bar 4 (entries[3]) extends from there without
            // dropping bar 1: bars 2, 3, 4 and 5 fall between the two bars.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[3]), ModifierKeys.Control | ModifierKeys.Shift);

            SelectedIds(control).Should().Equal(1, 2, 3, 4, 5);
        });
    }

    [Fact]
    public void Plain_drag_replaces_the_selection_with_the_band_contents()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[3]), ModifierKeys.None);
            SelectedIds(control).Should().Equal(4);

            var a1 = TimelineTestHarness.Center(control, entries[0]);
            var a2 = TimelineTestHarness.Center(control, entries[1]);

            // Start above the bar rows, drag across alpha's first two bars.
            control.HandleLeftButtonDown(new Point(2, 22), ModifierKeys.None);
            control.HandleDragMove(new Point(a2.X, a1.Y), ModifierKeys.None);
            control.HandleLeftButtonUp();

            SelectedIds(control).Should().Equal(1, 2);
        });
    }

    [Fact]
    public void Ctrl_drag_adds_and_ctrl_shift_drag_removes()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);
            var a1 = TimelineTestHarness.Center(control, entries[0]);
            var a2 = TimelineTestHarness.Center(control, entries[1]);

            control.HandleLeftButtonDown(a1, ModifierKeys.None);
            SelectedIds(control).Should().Equal(1);

            // Ctrl keeps the selection while dragging in bar 2.
            control.HandleLeftButtonDown(new Point(2, 22), ModifierKeys.Control);
            control.HandleDragMove(new Point(a2.X, a1.Y), ModifierKeys.Control);
            control.HandleLeftButtonUp();
            SelectedIds(control).Should().Equal(1, 2);

            // Ctrl+Shift removes bar 1 again.
            control.HandleLeftButtonDown(new Point(2, 22), ModifierKeys.Control | ModifierKeys.Shift);
            control.HandleDragMove(new Point(a1.X, a1.Y), ModifierKeys.Control | ModifierKeys.Shift);
            control.HandleLeftButtonUp();
            SelectedIds(control).Should().Equal(2);
        });
    }

    [Fact]
    public void Drag_stays_inert_below_the_threshold()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);
            var a1 = TimelineTestHarness.Center(control, entries[0]);

            control.HandleLeftButtonDown(new Point(2, 22), ModifierKeys.Control);
            control.HandleDragMove(new Point(2 + 2, 22 + 2), ModifierKeys.Control);
            control.HandleLeftButtonUp();

            control.HasSelection.Should().BeFalse();
        });
    }

    [Fact]
    public void Ctrl_a_selects_everything_and_escape_clears_it()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleKeyCommand(Key.A, ModifierKeys.Control).Should().BeTrue();
            SelectedIds(control).Should().Equal(1, 2, 3, 4, 5, 6);

            control.HandleKeyCommand(Key.Escape, ModifierKeys.None).Should().BeTrue();
            control.HasSelection.Should().BeFalse();

            // Nothing left to clear, and Ctrl+A without Ctrl is not a command.
            control.HandleKeyCommand(Key.Escape, ModifierKeys.None).Should().BeFalse();
            control.HandleKeyCommand(Key.A, ModifierKeys.None).Should().BeFalse();
        });
    }

    [Fact]
    public void Selection_survives_a_re_render_with_the_same_record_ids()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[1]), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 2);

            // The 5 second refresh hands the control brand new instances for the same records.
            var refreshed = Entries();
            control.Render(refreshed, Start, End);
            TimelineTestHarness.Draw(control);

            SelectedIds(control).Should().Equal(1, 2);
            control.SelectedEntries.Should().OnlyContain(e => refreshed.Contains(e));

            // The anchor survived too: Shift+click bar 3 spans 2..3, not just bar 3.
            var bar3 = refreshed.Single(e => e.Id == 3);
            var bar1 = refreshed.Single(e => e.Id == 1);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, bar3), ModifierKeys.Shift);
            SelectedIds(control).Should().Equal(2, 3);

            // The restored bars are clickable with the refreshed instances.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, bar1), ModifierKeys.None);
            SelectedIds(control).Should().Equal(1);
        });
    }

    [Fact]
    public void Selection_drops_records_that_are_gone_after_a_re_render()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            SelectedIds(control).Should().Equal(1);

            // Same app and window, but a different record keeps its identity only by Id.
            var refreshed = new List<TimelineEntry>
            {
                TimelineTestHarness.Entry(99, "alpha.exe", Start.AddMinutes(3), Start.AddMinutes(8)),
            };

            control.Render(refreshed, Start, End);
            TimelineTestHarness.Draw(control);

            control.HasSelection.Should().BeFalse();
        });
    }

    [Fact]
    public void Right_click_selects_only_an_unselected_bar()
    {
        StaRunner.Run(() =>
        {
            var entries = Entries();
            var control = Build(entries);

            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.None);
            SelectedIds(control).Should().Equal(1);

            control.HandleRightButtonDown(TimelineTestHarness.Center(control, entries[2]));
            SelectedIds(control).Should().Equal(3);

            // Right-clicking a bar that is already selected keeps the whole selection.
            control.HandleLeftButtonDown(TimelineTestHarness.Center(control, entries[0]), ModifierKeys.Control);
            SelectedIds(control).Should().Equal(1, 3);

            control.HandleRightButtonDown(TimelineTestHarness.Center(control, entries[2]));
            SelectedIds(control).Should().Equal(1, 3);
        });
    }
}
