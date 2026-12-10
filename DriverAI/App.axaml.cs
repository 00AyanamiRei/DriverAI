    using Avalonia;
    using Avalonia.Controls.ApplicationLifetimes;
    using Avalonia.Markup.Xaml;
    using DriverAI.Core.Interfaces;
    using DriverAI.Core.Ipc;
    using DriverAI.Core.Security;
    using DriverAI.Core.Services;
    using DriverAI.Core.Services.Ai;
    using DriverAI.Services;
    using DriverAI.Services.Proxies;
    using DriverAI.ViewModels;
    using DriverAI.Views;
    using Microsoft.Extensions.DependencyInjection;
    using Serilog;

    namespace DriverAI;

    public partial class App : Application
    {
        public IServiceProvider? Services { get; private set; }

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

    public override void OnFrameworkInitializationCompleted()
    {
        ConfigureLogging();

        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainViewModel>()
            };
            desktop.MainWindow = mainWindow;

            mainWindow.Opened += async (_, _) =>
            {
                var settingsVm = Services.GetRequiredService<SettingsViewModel>();
                await settingsVm.InitializeAsync();
            };

            desktop.Exit += (_, _) =>
            {
                Log.Information("DriverAI.App shutting down.");
                Log.CloseAndFlush();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ConfigureLogging()
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DriverAI",
                "logs");

            Directory.CreateDirectory(logDirectory);

            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    path: Path.Combine(logDirectory, "app-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            Log.Information("DriverAI.App started.");
        }

        private static void ConfigureServices(IServiceCollection services)
        {
            services.AddLogging(builder => builder.AddSerilog(dispose: true));

            // Core services
            services.AddSingleton<IDriverScanner, WmiDriverScanner>();
            services.AddSingleton<IFileSecurityReader, WindowsFileSecurityReader>();
            services.AddSingleton<PathSecurityValidator>();

            services.AddSingleton(_ =>
            {
                var elevatedPath = Path.Combine(AppContext.BaseDirectory, "DriverAI.Elevated.exe");
                return new ElevatedIpcClient(elevatedPath);
            });

            services.AddSingleton<BackupService>();
            services.AddSingleton<IBackupService, ElevatedBackupProxy>();
            services.AddSingleton<ElevatedPnpUtilProxy>();
            services.AddSingleton<ElevatedRestorePointProxy>();

            services.AddSingleton<IRestorePointService, ElevatedRestorePointProxy>();
            services.AddSingleton<IHistoryService, JsonHistoryService>();
            services.AddSingleton<IPrinterDependencyChecker, WmiPrinterDependencyChecker>();
            services.AddSingleton<IConfirmationService, AvaloniaConfirmationService>();
            services.AddSingleton<DriverRemovalPipeline>();
            services.AddSingleton<HistoryViewModel>();

            services.AddSingleton<IDriverUpdateService, ElevatedDriverUpdateService>();
            services.AddSingleton<IIgnoreListService, JsonIgnoreListService>();
            services.AddSingleton<UpdatesViewModel>();

            services.AddSingleton<ISettingsService, JsonSettingsService>();
            services.AddSingleton<DriverStoreService>();
            services.AddSingleton<DriverStoreViewModel>();
            services.AddSingleton<SettingsViewModel>();

            services.AddSingleton<HardwareIdsDatabase>();
            services.AddSingleton<DriverDiagnosticPromptBuilder>();
            services.AddSingleton<AiChatClientManager>();
            services.AddSingleton<AiDiagnosticViewModel>();

            services.AddSingleton<InventoryExportService>();

            // ViewModels
            services.AddTransient<MainViewModel>();
            services.AddTransient<BackupsViewModel>();
        }

        private void OnTrayIconClicked(object? sender, EventArgs e) => ShowMainWindow();

        private void OnTrayOpenClicked(object? sender, EventArgs e) => ShowMainWindow();

        private void OnTrayExitClicked(object? sender, EventArgs e)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (desktop.MainWindow is MainWindow mainWindow)
                {
                    mainWindow.ForceClose();
                }

                desktop.Shutdown();
            }
        }

        private void ShowMainWindow()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow is { } window)
            {
                window.Show();
                window.WindowState = Avalonia.Controls.WindowState.Normal;
                window.Activate();
            }
        }
    }