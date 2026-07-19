using System.Windows;
using Microsoft.Win32;
using Wstat.Desktop.Common;
using Wstat.Desktop.Native;
using Wstat.Desktop.Services;

namespace Wstat.Desktop;

public partial class App : System.Windows.Application
{
    private static Mutex? _instanceMutex;
    internal static CompositionRoot? Root { get; private set; }
    private MainWindow? _mainWindow;
    private TrayService? _trayService;
    private bool _quitRequested;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        LogWriter.Initialize();

        bool createdNew;
        _instanceMutex = new Mutex(true, Constants.MutexName, out createdNew);

        if (!createdNew)
        {
            _instanceMutex = null;
            Native.Win32Api.ActivateExistingInstance();
            Current.Shutdown();
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            var ex = args.ExceptionObject as Exception;
            LogWriter.Write("[FATAL] Unhandled: " + ex?.GetType().Name + ": " + ex?.Message);
            if (ex != null)
            {
                try { System.IO.File.AppendAllText(AppPaths.LogPath, ex.StackTrace + "\n"); }
                catch { }
            }
        };

        DispatcherUnhandledException += (_, args) =>
        {
            LogWriter.Write("[FATAL] Dispatcher: " + args.Exception.GetType().Name + ": " + args.Exception.Message);
            try { System.IO.File.AppendAllText(AppPaths.LogPath, args.Exception.StackTrace + "\n"); }
            catch { }
            args.Handled = true;
        };

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnded += OnSessionEnded;

        Root = CompositionRoot.Build();

        if (Root.Settings.AutoStartup)
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
                AutoStartupService.Enable(exePath);
        }

        if (Root.Settings.UseDarkTheme)
        {
            ThemeManager.SetTheme(true);
        }

        Root.StartServices();

        _mainWindow = Root.CreateMainWindow();

        Root.Tracker.RecordUpdated += _ =>
        {
            Dispatcher.Invoke(() => Root?.ViewModel?.RefreshSummary());
        };

        _trayService = new TrayService(_mainWindow, ShowMainWindow, ShowSettingsWindow, QuitApp);
        ThemeManager.ThemeChanged += OnThemeChanged;

        _mainWindow.Show();
    }

    private void OnThemeChanged()
    {
        if (_mainWindow != null)
        {
            var bg = ThemeManager.GetBrush("WindowBackgroundBrush");
            var fg = ThemeManager.GetBrush("WindowForegroundBrush");
            _mainWindow.Background = bg;
            _mainWindow.Foreground = fg;
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                LogWriter.Write("[App] System suspend detected");
                Root?.Tracker?.ForceCloseCurrentRecord();
                break;
            case PowerModes.Resume:
                LogWriter.Write("[App] System resume detected");
                break;
        }
    }

    private void OnSessionEnded(object sender, SessionEndedEventArgs e)
    {
        LogWriter.Write("[App] Session ended (shutdown/logoff): " + e.Reason);
        Root?.Tracker?.ForceCloseCurrentRecord();
    }

    private void ShowMainWindow()
    {
        if (_mainWindow == null) return;
        _mainWindow.Show();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ShowSettingsWindow()
    {
        ShowMainWindow();
        Root?.ViewModel?.ShowSettingsCommand?.Execute(null);
    }

    private void QuitApp()
    {
        _quitRequested = true;
        _trayService?.Dispose();
        Root?.Dispose();
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_quitRequested)
        {
            _trayService?.Dispose();
            Root?.Dispose();
        }
        LogWriter.Shutdown();
        if (_instanceMutex != null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
            _instanceMutex = null;
        }
        base.OnExit(e);
    }
}
