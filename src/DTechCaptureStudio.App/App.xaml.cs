using System.Net.Http;
using DTechCaptureStudio.Audio;
using DTechCaptureStudio.Recording;
using DTechCaptureStudio.App.Capture;
using DTechCaptureStudio.Capture;
using System.Windows;
using System.Windows.Threading;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.App.ViewModels;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Infrastructure;
using DTechCaptureStudio.Infrastructure.Data;
using DTechCaptureStudio.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace DTechCaptureStudio.App;

/// <summary>
/// Composition root. Builds the generic host (DI, configuration, logging), prepares settings and the
/// database, then shows the main window and tray icon.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "WPF Application is not disposable; the mutex, signal and host are released in OnExit.")]
public partial class App : Application
{
    private const string InstanceName = @"Local\DTechSoftwares.DTechCaptureStudio";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activationSignal;
    private RegisteredWaitHandle? _activationWait;
    private IHost? _host;
    private MainWindow? _window;
    private ILogger<App>? _logger;
    private bool _trayHintShown;

    /// <summary>
    /// Set by the UI tests, which create the application only for its resources. WPF raises Startup on the
    /// first dispatcher pump after the constructor, and the full start-up (host, settings, tray, theme from
    /// settings) must not run there.
    /// </summary>
    internal static bool ResourcesOnly { get; set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (ResourcesOnly)
        {
            return;
        }

        if (!TryBecomePrimaryInstance())
        {
            Shutdown(0);
            return;
        }

        var appInfo = new AppInfo();
        var paths = new AppPaths();

        try
        {
            paths.EnsureCreated();
            Log.Logger = LoggingSetup.CreateLogger(paths, appInfo.Version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"DTECH CAPTURE STUDIO could not create its data folder:\n{paths.DataFolder}\n\n{ex.Message}",
                appInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        RegisterGlobalExceptionHandlers();

        try
        {
            _host = BuildHost(paths, appInfo);
            await _host.StartAsync();
            _logger = _host.Services.GetRequiredService<ILogger<App>>();
            LogStarting(_logger, appInfo.Version, appInfo.OperatingSystem, appInfo.Runtime);

            var settings = _host.Services.GetRequiredService<ISettingsService>();
            await settings.LoadAsync();
            await _host.Services.GetRequiredService<IDatabaseMigrator>().MigrateAsync();

            _host.Services.GetRequiredService<IThemeService>().Apply(settings.Current.General.Theme);
            ShowShell(settings, startHidden: e.Args.Contains(DTechCaptureStudio.Platform.Windows.Interop.StartupRegistration.StartupArgument));
            ReportUpdateOutcome(e.Args);
            await RecoverAfterCrashAsync(paths);
            _ = _host.Services.GetRequiredService<UpdateCoordinator>().CheckInBackgroundAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Start-up failed");
            MessageBox.Show($"DTECH CAPTURE STUDIO could not start.\n\n{ex.Message}\n\nDetails were written to:\n{paths.LogsFolder}",
                appInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activationWait?.Unregister(null);
        _activationSignal?.Dispose();

        if (_host is not null)
        {
            if (_logger is not null)
            {
                LogExiting(_logger, e.ApplicationExitCode);
            }


            // Stop synchronously: OnExit cannot be awaited. Five seconds bounds a hung shutdown.
            _host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        Log.CloseAndFlush();

        if (_instanceMutex is not null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    private static IHost BuildHost(AppPaths paths, AppInfo appInfo)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: false);
        builder.Services.AddSerilog(Log.Logger, dispose: false);
        builder.Services.AddDTechInfrastructure(paths);

        builder.Services.AddSingleton(appInfo);
        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<TrayIconService>();
        builder.Services.AddSingleton<PageFactory>();
        builder.Services.AddDTechCapture();
        builder.Services.AddDTechRecording();
        builder.Services.AddDTechAudio();
        builder.Services.AddSingleton<IRegionSelector, RegionSelector>();
        builder.Services.AddSingleton<HotkeyService>();
        builder.Services.AddSingleton<ScreenshotService>();
        builder.Services.AddSingleton<WebcamService>();
        builder.Services.AddSingleton<StudioController>();
        builder.Services.AddSingleton<LibraryService>();
        builder.Services.AddSingleton<DTechCaptureStudio.Editor.VideoExporter>();
        var updaterOptions = new DTechCaptureStudio.Updater.UpdaterOptions();
        builder.Configuration.GetSection(DTechCaptureStudio.Updater.UpdaterOptions.SectionName).Bind(updaterOptions);
        builder.Services.AddSingleton(updaterOptions);
        builder.Services.AddSingleton(_ =>
        {
            var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"DTechCaptureStudio/{appInfo.Version}");
            return http;
        });
        builder.Services.AddSingleton<DTechCaptureStudio.Updater.IReleaseSource, DTechCaptureStudio.Updater.GitHubReleaseSource>();
        builder.Services.AddSingleton<DTechCaptureStudio.Updater.UpdateService>();
        builder.Services.AddSingleton<UpdateCoordinator>();
        builder.Services.AddSingleton<INavigationService>(sp =>
            new NavigationService(sp.GetRequiredService<PageFactory>().Create));

        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<AboutViewModel>();
        builder.Services.AddTransient<ScreenshotsViewModel>();
        builder.Services.AddTransient<WebcamViewModel>();
        builder.Services.AddTransient<LibraryViewModel>();
        builder.Services.AddTransient<EditorViewModel>();
        builder.Services.AddTransient<UpdatesViewModel>();

        return builder.Build();
    }

    private void ShowShell(ISettingsService settings, bool startHidden)
    {
        var services = _host!.Services;
        var mainViewModel = services.GetRequiredService<MainViewModel>();
        // While recording, closing the window always keeps the app (and the recording) running in the tray.
        _window = new MainWindow(mainViewModel, () => settings.Current.General.MinimizeToTray || services.GetRequiredService<StudioController>().IsRecording);
        MainWindow = _window;
        mainViewModel.Initialize();

        var tray = services.GetRequiredService<TrayIconService>();
        tray.Initialize("DTECH CAPTURE STUDIO");
        tray.ShowRequested += (_, _) => _window.BringToFront();
        tray.ExitRequested += (_, _) => _ = ExitApplicationAsync();

        var studio = services.GetRequiredService<StudioController>();
        studio.Initialize();
        tray.RecordRequested += (_, _) => _ = studio.StartOrStopAsync();
        tray.ScreenshotRequested += (_, _) => _ = studio.TakeScreenshotAsync();
        tray.LibraryRequested += (_, _) =>
        {
            services.GetRequiredService<INavigationService>().NavigateTo(PageKey.Library);
            _window.BringToFront();
        };

        _window.HiddenToTray += (_, _) =>
        {
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                tray.Notify("DTECH CAPTURE STUDIO is still running", "It keeps running in the tray. Right-click the icon to exit.");
            }
        };

        // Closing the window exits the app when tray mode is off.
        _window.Closed += (_, _) => ExitApplication();

        if (!startHidden && !settings.Current.General.StartMinimized)
        {
            _window.Show();
        }
    }

    /// <summary>Adds a recording cut short by a crash to the library, and clears old temporary files.</summary>
    private async Task RecoverAfterCrashAsync(AppPaths paths)
    {
        var services = _host!.Services;
        try
        {
            var recovered = await services.GetRequiredService<RecordingJournal>().RecoverAsync();
            if (recovered is not null)
            {
                services.GetRequiredService<TrayIconService>().Notify(
                    "Recording recovered",
                    $"The app closed unexpectedly while recording. {Path.GetFileName(recovered.FilePath)} was kept and added to the library.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Log.Warning(ex, "Recording recovery failed");
        }

        var logger = services.GetRequiredService<ILogger<App>>();
        _ = Task.Run(() =>
        {
            try
            {
                int removed = TempCleaner.Clean(paths.TempFolder, DateTime.UtcNow.AddDays(-2), logger);
                Log.Debug("Removed {Count} old temporary items", removed);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Temporary folder cleanup failed");
            }
        });
    }

    /// <summary>Tells the user how an update went when the update helper restarted the app.</summary>
    private void ReportUpdateOutcome(string[] args)
    {
        if (args.Length < 2)
        {
            return;
        }

        var tray = _host!.Services.GetRequiredService<TrayIconService>();
        string version = _host.Services.GetRequiredService<AppInfo>().Version;
        if (args[0] is "--after-update" or "--update-failed" or "--rolled-back")
        {
            try
            {
                // Keep "Installed apps" in Windows Settings showing the version that is actually installed.
                DTechCaptureStudio.Platform.Windows.Interop.InstalledAppRegistration.UpdateDisplayVersion(version);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Log.Warning(ex, "Could not update the installed version shown in Windows Settings");
            }
        }

        switch (args[0])
        {
            case "--after-update":
                tray.Notify("Update installed", $"DTECH CAPTURE STUDIO was updated from {args[1]} to {version}.");
                break;
            case "--update-failed":
                MessageBox.Show($"The update to {args[1]} could not be completed, so version {version} is still in use. Your settings and recordings are unchanged.\n\nDetails are in Updates > Update history.",
                    "DTECH CAPTURE STUDIO", MessageBoxButton.OK, MessageBoxImage.Warning);
                break;
            case "--rolled-back":
                tray.Notify("Previous version restored", $"DTECH CAPTURE STUDIO went back from {args[1]} to {version}.");
                break;
        }
    }

    /// <summary>Exit from the tray: a recording in progress is stopped and saved first, after asking.</summary>
    private async Task ExitApplicationAsync()
    {
        var studio = _host?.Services.GetRequiredService<StudioController>();
        if (studio is { IsRecording: true })
        {
            var answer = MessageBox.Show(
                "A recording is in progress. Stop it, save it and exit?",
                "DTECH CAPTURE STUDIO", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            if (!await studio.StopAndWaitAsync(TimeSpan.FromSeconds(15)))
            {
                Log.Warning("Recording did not finish within 15 seconds of exit");
            }
        }

        ExitApplication();
    }

    private void ExitApplication()
    {
        if (_window is not null)
        {
            _window.IsExiting = true;
        }

        Shutdown(0);
    }

    /// <summary>
    /// Holds a named mutex so only one copy runs. A second launch signals the first copy to come to the
    /// front, then exits.
    /// </summary>
    private bool TryBecomePrimaryInstance()
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceName, out bool createdNew);
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Activate");

        if (!createdNew)
        {
            signal.Set();
            signal.Dispose();
            _instanceMutex.Dispose();
            _instanceMutex = null;
            return false;
        }

        _activationSignal = signal;
        _activationWait = ThreadPool.RegisterWaitForSingleObject(
            signal,
            (_, _) => Dispatcher.BeginInvoke(() => _window?.BringToFront()),
            state: null,
            Timeout.Infinite,
            executeOnlyOnce: false);
        return true;
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception; the application will terminate");
            Log.CloseAndFlush();
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Unobserved task exception");
            args.SetObserved();
        };
    }

    private bool _errorDialogOpen;
    private string? _lastErrorMessage;
    private DateTime _lastErrorShownUtc;

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI exception");
        e.Handled = true;

        // One dialog at a time, and the same error at most once a minute, so a repeating failure (for example
        // a page that fails on every layout pass) cannot bury the screen in message boxes. Every occurrence is logged.
        string message = e.Exception.Message;
        if (_errorDialogOpen || (message == _lastErrorMessage && DateTime.UtcNow - _lastErrorShownUtc < TimeSpan.FromMinutes(1)))
        {
            return;
        }

        _errorDialogOpen = true;
        _lastErrorMessage = message;
        _lastErrorShownUtc = DateTime.UtcNow;
        try
        {
            MessageBox.Show(
                $"Something went wrong:\n\n{message}\n\nThe error was logged. You can keep working, but if problems continue please restart the app.",
                "DTECH CAPTURE STUDIO",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _errorDialogOpen = false;
            _lastErrorShownUtc = DateTime.UtcNow;
        }
    }

    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Information, Message = "DTECH CAPTURE STUDIO {Version} starting on {OperatingSystem}, {Runtime}")]
    private static partial void LogStarting(Microsoft.Extensions.Logging.ILogger logger, string version, string operatingSystem, string runtime);

    [LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Information, Message = "Exiting with code {ExitCode}")]
    private static partial void LogExiting(Microsoft.Extensions.Logging.ILogger logger, int exitCode);
}
