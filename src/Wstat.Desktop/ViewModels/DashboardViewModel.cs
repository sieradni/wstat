using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Wstat.Desktop.Common;
using Wstat.Desktop.Models;
using Wstat.Desktop.Services;
using Wstat.Desktop.Views;

namespace Wstat.Desktop.ViewModels;

public class DashboardViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IDatabaseService _db;
    private readonly IIconService _iconService;
    private readonly SettingsModel _settings;
    private readonly DispatcherTimer _refreshTimer;
    private DateFilter _selectedFilter = DateFilter.Today;
    private DateTime _specificDate = DateTime.Now.AddDays(-1);
    private DateTime _rangeFrom = DateTime.Today.AddDays(-1);
    private DateTime _rangeTo = DateTime.Today.AddHours(23).AddMinutes(59);
    private DateTime? _rangeStartDate = DateTime.Today.AddDays(-1);
    private DateTime? _rangeEndDate = DateTime.Today;
    private string _rangeStartTime = "00:00";
    private string _rangeEndTime = "23:59";
    private DateTime _timelineWindowStart = DateTime.Today;
    private DateTime _timelineWindowEnd = DateTime.Now;
    private bool _disposed;

    public ObservableCollection<AppSummary> Applications { get; } = new();
    public ObservableCollection<UrlSummary> TopUrls { get; } = new();
    public List<TimelineEntry> TimelineEntries { get; private set; } = [];

    public DateFilter SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (_selectedFilter != value)
            {
                _selectedFilter = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsTodaySelected));
                OnPropertyChanged(nameof(IsYesterdaySelected));
                OnPropertyChanged(nameof(IsLast7DaysSelected));
                OnPropertyChanged(nameof(IsLast30DaysSelected));
                OnPropertyChanged(nameof(IsSpecificSelected));
                OnPropertyChanged(nameof(IsNotSpecificSelected));
                OnPropertyChanged(nameof(IsRangeSelected));
                LoadAll();
            }
        }
    }

    public DateTime SpecificDate
    {
        get => _specificDate;
        set
        {
            if (_specificDate != value)
            {
                _specificDate = value;
                OnPropertyChanged();
            }
        }
    }

    public DateTime? RangeStartDate
    {
        get => _rangeStartDate;
        set
        {
            if (_rangeStartDate != value)
            {
                _rangeStartDate = value;
                OnPropertyChanged();
            }
        }
    }

    public DateTime? RangeEndDate
    {
        get => _rangeEndDate;
        set
        {
            if (_rangeEndDate != value)
            {
                _rangeEndDate = value;
                OnPropertyChanged();
            }
        }
    }

    public string RangeStartTime
    {
        get => _rangeStartTime;
        set
        {
            if (_rangeStartTime != value)
            {
                _rangeStartTime = value;
                OnPropertyChanged();
            }
        }
    }

    public string RangeEndTime
    {
        get => _rangeEndTime;
        set
        {
            if (_rangeEndTime != value)
            {
                _rangeEndTime = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Window the timeline currently draws, derived from the active filter.</summary>
    public DateTime TimelineWindowStart => _timelineWindowStart;

    public DateTime TimelineWindowEnd => _timelineWindowEnd;

    public string TimelineWindowText =>
        $"Window: {_timelineWindowStart.ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture)} \u2192 " +
        $"{_timelineWindowEnd.ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture)}";

    public bool IsTodaySelected => _selectedFilter == DateFilter.Today;
    public bool IsYesterdaySelected => _selectedFilter == DateFilter.Yesterday;
    public bool IsLast7DaysSelected => _selectedFilter == DateFilter.Last7Days;
    public bool IsLast30DaysSelected => _selectedFilter == DateFilter.Last30Days;
    public bool IsSpecificSelected => _selectedFilter == DateFilter.Specific;
    public bool IsRangeSelected => _selectedFilter == DateFilter.Range;
    public bool IsNotSpecificSelected => _selectedFilter != DateFilter.Specific;

    public RelayCommand FilterTodayCommand { get; }
    public RelayCommand FilterYesterdayCommand { get; }
    public RelayCommand FilterLast7DaysCommand { get; }
    public RelayCommand FilterLast30DaysCommand { get; }
    public RelayCommand FilterSpecificCommand { get; }
    public RelayCommand FilterRangeCommand { get; }
    public RelayCommand ClearDayCommand { get; }
    public RelayCommand ClearProblematicCommand { get; }
    public RelayCommand ExportCsvCommand { get; }
    public RelayCommand ShowSettingsCommand { get; }

    public event Action? TimelineUpdated;
    public event Action? ApplicationsUpdated;

    public DashboardViewModel(IDatabaseService db, IIconService iconService, SettingsModel settings)
    {
        _db = db;
        _iconService = iconService;
        _settings = settings;

        FilterTodayCommand = new RelayCommand(() => SelectedFilter = DateFilter.Today);
        FilterYesterdayCommand = new RelayCommand(() => SelectedFilter = DateFilter.Yesterday);
        FilterLast7DaysCommand = new RelayCommand(() => SelectedFilter = DateFilter.Last7Days);
        FilterLast30DaysCommand = new RelayCommand(() => SelectedFilter = DateFilter.Last30Days);
        FilterSpecificCommand = new RelayCommand(() => SelectedFilter = DateFilter.Specific);
        FilterRangeCommand = new RelayCommand(ApplyRange);
        ClearDayCommand = new RelayCommand(ClearDay);
        ClearProblematicCommand = new RelayCommand(ClearProblematic);
        ExportCsvCommand = new RelayCommand(ExportCsv);
        ShowSettingsCommand = new RelayCommand(ShowSettings);

        BindingOperations.EnableCollectionSynchronization(Applications, new object());
        BindingOperations.EnableCollectionSynchronization(TopUrls, new object());

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _refreshTimer.Tick += (_, _) => RefreshSummary();
        _refreshTimer.Start();

        LoadAll();
    }

    public void LoadAll()
    {
        LoadApps();
        LoadUrls();
        LoadTimeline();
    }

    public void RefreshSummary()
    {
        LoadApps();
        LoadUrls();
        // Everything except Yesterday ends at "now", so its bars and window keep moving.
        if (_selectedFilter != DateFilter.Yesterday)
            LoadTimeline();
    }

    private DateTime? SpecificDateOrNull => _selectedFilter == DateFilter.Specific ? _specificDate : null;

    private (DateTime? start, DateTime? end) RangeBounds =>
        _selectedFilter == DateFilter.Range ? (_rangeFrom, _rangeTo) : (null, null);

    private void LoadApps()
    {
        var (rangeStart, rangeEnd) = RangeBounds;
        var apps = _db.GetAppSummary(_selectedFilter, SpecificDateOrNull, rangeStart, rangeEnd);
        Applications.Clear();
        foreach (var app in apps)
        {
            app.Icon = _iconService.GetIcon(app.ProcessPath);
            Applications.Add(app);
        }
        ApplicationsUpdated?.Invoke();
    }

    private void LoadUrls()
    {
        var (rangeStart, rangeEnd) = RangeBounds;
        var urls = _db.GetUrlSummary(_selectedFilter, SpecificDateOrNull, rangeStart, rangeEnd);
        TopUrls.Clear();
        foreach (var url in urls)
            TopUrls.Add(url);
    }

    private void LoadTimeline()
    {
        var (rangeStart, rangeEnd) = RangeBounds;
        var (windowStart, windowEnd) =
            _db.GetDateRange(_selectedFilter, SpecificDateOrNull, rangeStart, rangeEnd);
        var raw = _db.GetTimeline(_selectedFilter, SpecificDateOrNull, rangeStart, rangeEnd);

        _timelineWindowStart = windowStart;
        _timelineWindowEnd = windowEnd ?? DateTime.Now;
        OnPropertyChanged(nameof(TimelineWindowStart));
        OnPropertyChanged(nameof(TimelineWindowEnd));
        OnPropertyChanged(nameof(TimelineWindowText));

        foreach (var entry in raw)
        {
            entry.AppColor = _iconService.GetOrAssignAppColor(entry.AppName);
            entry.TitleColor = entry.AppColor;
            if (!string.IsNullOrEmpty(entry.ProcessPath))
                entry.Icon = _iconService.GetIcon(entry.ProcessPath);
        }

        TimelineEntries = raw;
        TimelineUpdated?.Invoke();
    }

    public void DeleteEntries(List<int> ids)
    {
        if (ids.Count == 0) return;
        var count = _db.DeleteRecordsByIds(ids);
        LogWriter.Write($"[Delete] Deleted {count} records by Ids");
        LoadAll();
    }

    private void ApplyRange()
    {
        if (!TryParseTimeOfDay(_rangeStartTime, out var startTime) ||
            !TryParseTimeOfDay(_rangeEndTime, out var endTime))
        {
            System.Windows.MessageBox.Show(
                "Times must use HH:mm format, for example 09:30.",
                "Invalid Time",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var from = (_rangeStartDate ?? DateTime.Today.AddDays(-1)).Date + startTime;
        var to = (_rangeEndDate ?? DateTime.Today).Date + endTime;

        if (to < from) (from, to) = (to, from);
        if (to == from) to = from.AddMinutes(1);

        _rangeFrom = from;
        _rangeTo = to;

        if (_selectedFilter == DateFilter.Range)
            LoadAll();
        else
            SelectedFilter = DateFilter.Range;
    }

    private static bool TryParseTimeOfDay(string? text, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!DateTime.TryParseExact(text.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsed))
            return false;

        time = parsed.TimeOfDay;
        return true;
    }

    private void ClearDay()
    {
        if (_selectedFilter != DateFilter.Specific) return;

        var result = System.Windows.MessageBox.Show(
            $"Delete ALL activity records for {_specificDate:yyyy-MM-dd}?\nThis cannot be undone.",
            "Clear Day",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        var count = _db.DeleteRecordsForDay(_specificDate);
        LogWriter.Write($"[Clear] Deleted {count} records for {_specificDate:yyyy-MM-dd}");
        LoadAll();
    }

    private void ClearProblematic()
    {
        if (_selectedFilter != DateFilter.Specific) return;

        var result = System.Windows.MessageBox.Show(
            $"Delete problematic records (DurationSeconds <= 0 or orphaned) for {_specificDate:yyyy-MM-dd}?",
            "Clear Problematic Records",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes) return;

        var count = _db.DeleteProblematicRecordsForDay(_specificDate);
        LogWriter.Write($"[Clear] Deleted {count} problematic records for {_specificDate:yyyy-MM-dd}");
        LoadAll();
    }

    private void ShowSettings()
    {
        var vm = new SettingsViewModel(_settings);
        var window = new SettingsWindow(vm);
        window.Owner = System.Windows.Application.Current.MainWindow;
        window.ShowDialog();

        if (vm.RestartRequired)
        {
            System.Windows.MessageBox.Show(
                "Changed settings (HTTP port, poll interval, idle threshold) will take effect after restarting wstat.",
                "Restart Required",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void ExportCsv()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
            DefaultExt = ".csv",
            FileName = $"wstat-export-{DateTime.Now:yyyy-MM-dd}.csv"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("Type,Name,TimeSeconds,DisplayTime,Details,StartTime,EndTime,ProcessPath");

            foreach (var app in Applications)
            {
                var name = CsvEscape(app.AppName);
                sb.AppendLine($"App,{name},{app.TotalSeconds},{app.DisplayTime},,,");
            }

            foreach (var url in TopUrls)
            {
                var urlVal = CsvEscape(url.Url);
                var titleVal = CsvEscape(url.Title);
                sb.AppendLine($"Url,{urlVal},{url.TotalSeconds},{url.DisplayTime},{titleVal},,");
            }

            foreach (var entry in TimelineEntries)
            {
                var appName = CsvEscape(entry.AppName);
                var windowTitle = CsvEscape(entry.WindowTitle);
                var processPath = CsvEscape(entry.ProcessPath ?? "");
                var displayTime = Formatting.FormatDuration(entry.DurationSeconds);
                sb.AppendLine($"Timeline,{appName},{entry.DurationSeconds},{displayTime},{windowTitle},{entry.StartTime:O},{entry.EndTime:O},{processPath}");
            }

            File.WriteAllText(dialog.FileName, sb.ToString());
            LogWriter.Write("[Export] Saved CSV to " + dialog.FileName);
        }
        catch (Exception ex)
        {
            LogWriter.Write("[Export] Error: " + ex.Message);
        }
    }

    private static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshTimer?.Stop();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
