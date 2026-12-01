using FluentAssertions;
using NSubstitute;
using Xunit;
using Wstat.Desktop.Models;
using Wstat.Desktop.Services;
using Wstat.Desktop.ViewModels;

namespace Wstat.Desktop.Tests;

public class DashboardViewModelTests
{
    private readonly IDatabaseService _db = Substitute.For<IDatabaseService>();
    private readonly IIconService _iconService = Substitute.For<IIconService>();
    private readonly SettingsModel _settings = new();

    public DashboardViewModelTests()
    {
        _db.GetAppSummary(Arg.Any<DateFilter>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>())
            .Returns([]);
        _db.GetUrlSummary(Arg.Any<DateFilter>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>())
            .Returns([]);
        _db.GetTimeline(Arg.Any<DateFilter>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>())
            .Returns([]);
        _db.GetDateRange(Arg.Any<DateFilter>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>())
            .Returns(_ => (DateTime.Today, (DateTime?)DateTime.Today.AddDays(1)));
    }

    [Fact]
    public void Constructor_loads_today_data()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
        });

        _db.Received(1).GetAppSummary(DateFilter.Today, Arg.Any<DateTime?>());
        _db.Received(1).GetUrlSummary(DateFilter.Today, Arg.Any<DateTime?>());
        _db.Received(1).GetTimeline(DateFilter.Today, Arg.Any<DateTime?>());
    }

    [Fact]
    public void FilterTodayCommand_loads_today()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            vm.FilterYesterdayCommand.Execute(null);
            _db.ClearReceivedCalls();
            vm.FilterTodayCommand.Execute(null);
        });

        _db.Received(1).GetAppSummary(DateFilter.Today, Arg.Any<DateTime?>());
    }

    [Fact]
    public void FilterYesterdayCommand_loads_yesterday()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            _db.ClearReceivedCalls();
            vm.FilterYesterdayCommand.Execute(null);
        });

        _db.Received(1).GetAppSummary(DateFilter.Yesterday, Arg.Any<DateTime?>());
    }

    [Fact]
    public void FilterLast7DaysCommand_loads_last7()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            _db.ClearReceivedCalls();
            vm.FilterLast7DaysCommand.Execute(null);
        });

        _db.Received(1).GetAppSummary(DateFilter.Last7Days, Arg.Any<DateTime?>());
    }

    [Fact]
    public void FilterLast30DaysCommand_loads_last30()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            _db.ClearReceivedCalls();
            vm.FilterLast30DaysCommand.Execute(null);
        });

        _db.Received(1).GetAppSummary(DateFilter.Last30Days, Arg.Any<DateTime?>());
    }

    [Fact]
    public void FilterSpecificCommand_loads_with_specific_date()
    {
        var specificDate = new DateTime(2026, 6, 15);
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            vm.SpecificDate = specificDate;
            _db.ClearReceivedCalls();
            vm.FilterSpecificCommand.Execute(null);
        });

        _db.Received(1).GetAppSummary(DateFilter.Specific, specificDate);
    }

    [Fact]
    public void FilterRangeCommand_loads_the_selected_range()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            vm.RangeStartDate = new DateTime(2026, 6, 15);
            vm.RangeStartTime = "09:00";
            vm.RangeEndDate = new DateTime(2026, 6, 16);
            vm.RangeEndTime = "17:30";
            _db.ClearReceivedCalls();
            vm.FilterRangeCommand.Execute(null);
        });

        vm.IsRangeSelected.Should().BeTrue();
        _db.Received(1).GetAppSummary(DateFilter.Range, null,
            new DateTime(2026, 6, 15, 9, 0, 0), new DateTime(2026, 6, 16, 17, 30, 0));
    }

    [Fact]
    public void IsTodaySelected_initial_state()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
        });

        vm.IsTodaySelected.Should().BeTrue();
        vm.IsYesterdaySelected.Should().BeFalse();
        vm.IsLast7DaysSelected.Should().BeFalse();
        vm.IsLast30DaysSelected.Should().BeFalse();
        vm.IsSpecificSelected.Should().BeFalse();
    }

    [Fact]
    public void RefreshSummary_loads_apps_and_urls()
    {
        DashboardViewModel vm = null!;
        StaRunner.Run(() =>
        {
            vm = new DashboardViewModel(_db, _iconService, _settings);
            _db.ClearReceivedCalls();
            vm.RefreshSummary();
        });

        _db.Received(1).GetAppSummary(Arg.Any<DateFilter>(), Arg.Any<DateTime?>());
        _db.Received(1).GetUrlSummary(Arg.Any<DateFilter>(), Arg.Any<DateTime?>());
    }
}
