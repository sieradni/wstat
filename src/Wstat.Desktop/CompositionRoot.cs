using Microsoft.Extensions.DependencyInjection;
using Wstat.Desktop.Common;
using Wstat.Desktop.Models;
using Wstat.Desktop.Native;
using Wstat.Desktop.Services;
using Wstat.Desktop.ViewModels;

namespace Wstat.Desktop;

internal sealed class CompositionRoot : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IWindowTrackerService _tracker;
    private readonly ILocalHttpServer _httpServer;
    private readonly DashboardViewModel _viewModel;
    private readonly SettingsModel _settings;
    private bool _disposed;

    public DashboardViewModel ViewModel => _viewModel;
    public SettingsModel Settings => _settings;
    public IWindowTrackerService Tracker => _tracker;

    private CompositionRoot(ServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _settings = serviceProvider.GetRequiredService<SettingsModel>();
        _tracker = serviceProvider.GetRequiredService<IWindowTrackerService>();
        _httpServer = serviceProvider.GetRequiredService<ILocalHttpServer>();
        _viewModel = serviceProvider.GetRequiredService<DashboardViewModel>();
    }

    public static CompositionRoot Build()
    {
        var settings = SettingsManager.Load();

        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IWin32Api, Win32ApiService>();
        services.AddSingleton<IDatabaseService, DatabaseService>();
        services.AddSingleton<IWindowTrackerService, WindowTrackerService>();
        services.AddSingleton<ILocalHttpServer, LocalHttpServer>();
        services.AddSingleton<IIconService, IconService>();
        services.AddSingleton<DashboardViewModel>();

        var sp = services.BuildServiceProvider();
        return new CompositionRoot(sp);
    }

    public void StartServices()
    {
        _tracker.Start();
        _httpServer.Start();

        if (!_httpServer.IsRunning)
        {
            LogWriter.Write("[App] HTTP server failed to start on port " + _settings.HttpPort);
        }

        ApplyRetentionPolicy();
    }

    public void ApplyRetentionPolicy()
    {
        if (_settings.RetentionDays <= 0) return;

        try
        {
            var db = _serviceProvider.GetRequiredService<IDatabaseService>();
            var deleted = db.DeleteRecordsOlderThan(_settings.RetentionDays);
            if (deleted > 0)
                LogWriter.Write($"[Retention] Purged {deleted} records older than {_settings.RetentionDays} days");
        }
        catch (Exception ex)
        {
            LogWriter.Write("[Retention] Error: " + ex.Message);
        }
    }

    public MainWindow CreateMainWindow()
    {
        return new MainWindow(_viewModel);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _httpServer?.Stop();
        _tracker?.Stop();
        _serviceProvider?.Dispose();
    }
}
