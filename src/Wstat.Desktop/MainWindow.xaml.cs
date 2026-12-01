using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Wstat.Desktop.Common;
using Wstat.Desktop.Native;
using Wstat.Desktop.ViewModels;

namespace Wstat.Desktop;

public partial class MainWindow : Window
{
    private readonly DashboardViewModel _viewModel;
    private double _hourWidth = 60;
    private double _fittedWindowHours = -1;
    private bool _syncingScroll;

    public MainWindow(DashboardViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        _viewModel.TimelineUpdated += OnTimelineUpdated;
        _viewModel.ApplicationsUpdated += OnApplicationsUpdated;
        OnTimelineUpdated();
        OnApplicationsUpdated();

        timelineControl.SelectionChanged += OnTimelineSelectionChanged;
        timelineLabels.ApplicationClicked += OnApplicationClicked;
        timelineLabels.EmptySpaceClicked += OnLabelEmptySpaceClicked;
        PreviewKeyDown += Window_PreviewKeyDown;

        ApplyThemeResources();
        ThemeManager.ThemeChanged += OnThemeChanged;
    }

    private void ApplyThemeResources()
    {
        Background = ThemeManager.GetBrush("WindowBackgroundBrush");
        Foreground = ThemeManager.GetBrush("WindowForegroundBrush");
    }

    private void OnThemeChanged()
    {
        Dispatcher.Invoke(ApplyThemeResources);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = PresentationSource.FromVisual(this) as HwndSource;
        source?.AddHook(WindowProc);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Api.WM_SHOW_APP)
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void OnTimelineUpdated()
    {
        var entries = _viewModel.TimelineEntries;
        FitTimelineZoom(_viewModel.TimelineWindowStart, _viewModel.TimelineWindowEnd);
        timelineControl.Render(entries, _viewModel.TimelineWindowStart, _viewModel.TimelineWindowEnd);
        timelineLabels.Render(entries);
        UpdateSelectionInfo();
        UpdateLabelSelection();
    }

    /// <summary>
    /// Fits a newly selected window to the pane so a 7- or 30-day window opens showing the whole span;
    /// a zoom the user set with Ctrl+wheel is kept until the window length changes again.
    /// </summary>
    private void FitTimelineZoom(DateTime windowStart, DateTime windowEnd)
    {
        var hours = Math.Max((windowEnd - windowStart).TotalHours, 0.25);
        if (Math.Abs(hours - _fittedWindowHours) < 0.01) return;

        _fittedWindowHours = hours;

        var available = barsScroller.ViewportWidth > 40 ? barsScroller.ViewportWidth - 24 : 760;
        _hourWidth = Math.Clamp(available / hours, 2, 60);
        timelineControl.HourWidth = _hourWidth;
        // Keep short ranges filling the pane instead of collapsing to their content width.
        timelineControl.MinWidth = available;
    }

    private void OnApplicationsUpdated()
    {
        appsBarControl.Render([.. _viewModel.Applications]);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        // Leave typing in the range inputs (DatePicker hosts a text box) alone.
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;

        if (timelineControl.IsVisible && timelineControl.HandleKeyCommand(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && timelineControl.HasSelection)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private void OnTimelineSelectionChanged()
    {
        UpdateSelectionInfo();
        UpdateLabelSelection();
    }

    private void OnApplicationClicked(string appName, ModifierKeys modifiers)
    {
        timelineControl.HandleApplicationClick(appName, modifiers);
    }

    private void OnLabelEmptySpaceClicked()
    {
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0)
            timelineControl.ClearSelection();
    }

    private void UpdateLabelSelection()
    {
        var selected = timelineControl.SelectedEntries;
        if (selected.Count == 0)
        {
            timelineLabels.SetSelectionState([], []);
            return;
        }

        var selectedPerApp = selected
            .GroupBy(e => e.AppName)
            .ToDictionary(g => g.Key, g => g.Count());

        var fullySelected = new List<string>();
        var partiallySelected = new List<string>();

        foreach (var group in _viewModel.TimelineEntries.GroupBy(e => e.AppName))
        {
            if (!selectedPerApp.TryGetValue(group.Key, out var selectedCount)) continue;

            if (selectedCount >= group.Count()) fullySelected.Add(group.Key);
            else partiallySelected.Add(group.Key);
        }

        timelineLabels.SetSelectionState(fullySelected, partiallySelected);
    }

    private void UpdateSelectionInfo()
    {
        if (!timelineControl.HasSelection)
        {
            selectionInfoBar.Visibility = Visibility.Collapsed;
            return;
        }

        selectionInfoBar.Visibility = Visibility.Visible;

        var count = timelineControl.SelectedEntries.Count;
        selectionCountText.Text = count == 1
            ? "1 entry selected"
            : $"{count} entries selected";

        var (total, active) = timelineControl.GetSelectionInfo();
        selectionTotalTimeValue.Text = FormatDurationLong(total);
        selectionActiveTimeValue.Text = FormatDurationLong(active);
    }

    private static string FormatDurationLong(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}h {ts.Minutes}m {ts.Seconds}s";
        if (ts.TotalMinutes >= 1)
            return $"{ts.Minutes}m {ts.Seconds}s";
        return $"{ts.Seconds}s";
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        timelineControl.ClearSelection();
    }

    private void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        DeleteSelected();
    }

    private void DeleteSelected()
    {
        if (!timelineControl.HasSelection) return;
        var selected = timelineControl.SelectedEntries.ToList();

        var count = selected.Count;
        var msg = count == 1
            ? "Delete the selected activity record?"
            : $"Delete {count} selected activity records?\n\nThis cannot be undone.";

        var result = System.Windows.MessageBox.Show(
            msg,
            "Delete Records",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        var ids = selected.Select(e => e.Id).ToList();
        _viewModel.DeleteEntries(ids);
    }

    private void BarsScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_syncingScroll) return;
        _syncingScroll = true;
        labelsScroller.ScrollToVerticalOffset(barsScroller.VerticalOffset);
        _syncingScroll = false;
    }

    private void BarsScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            var mousePos = e.GetPosition(timelineControl);
            var cursorHour = mousePos.X / _hourWidth;

            var delta = e.Delta > 0 ? _hourWidth * 0.12 : -_hourWidth * 0.12;
            var newWidth = Math.Max(5, _hourWidth + delta);

            if (newWidth != _hourWidth)
            {
                _hourWidth = newWidth;
                timelineControl.HourWidth = _hourWidth;

                var newCursorX = cursorHour * _hourWidth;
                Dispatcher.BeginInvoke(() =>
                {
                    barsScroller.ScrollToHorizontalOffset(
                        Math.Max(0, barsScroller.HorizontalOffset + (newCursorX - mousePos.X)));
                });
            }
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            var vStep = e.Delta > 0 ? -barsScroller.ViewportHeight / 6 : barsScroller.ViewportHeight / 6;
            barsScroller.ScrollToVerticalOffset(barsScroller.VerticalOffset + vStep);
            e.Handled = true;
        }
        else
        {
            var hStep = e.Delta > 0 ? -barsScroller.ViewportWidth / 8 : barsScroller.ViewportWidth / 8;
            barsScroller.ScrollToHorizontalOffset(barsScroller.HorizontalOffset + hStep);
            e.Handled = true;
        }
    }

    private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            Hide();
        }
        base.OnStateChanged(e);
    }
}
