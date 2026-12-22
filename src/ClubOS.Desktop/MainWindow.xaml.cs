using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ClubOS.Application.Services;
using ClubOS.Core.Interfaces;
using ClubOS.Core.Services;
using ClubOS.Desktop.Services;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Services;
using ClubOS.Infrastructure.Persistence;
using ClubOS.Infrastructure.Services;
using ClubOS.Migration.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ClubOS.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        var useDemoInMemory = Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--demo-inmemory", StringComparison.OrdinalIgnoreCase));
        var useLegacyBlazor = string.Equals(ResolveArgValue("--ui"), "blazor", StringComparison.OrdinalIgnoreCase);

        var services = new ServiceCollection();
        ConfigureServices(services, useDemoInMemory);

        var provider = services.BuildServiceProvider();
        Resources.Add("services", provider);

        InitializeComponent();
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/alpha-icon.ico"));
        }
        catch { }

        if (useLegacyBlazor)
        {
            ReactWebView.Visibility = Visibility.Collapsed;
            LegacyBlazorView.Visibility = Visibility.Visible;
        }

        SourceInitialized += (_, _) => EnableWindows11DarkTitleBar();
        Loaded += async (_, _) =>
        {
            try
            {
                await InitializeDatabaseSafelyAsync(provider, useDemoInMemory);
                var server = provider.GetRequiredService<EmbeddedMcpHttpServer>();
                server.TryStart();
                provider.GetRequiredService<AutoBackupScheduler>().Start();
                provider.GetRequiredService<BornaRealtimeSyncHostedService>().StartIfEnabled();
                if (!useDemoInMemory)
                {
                    provider.GetRequiredService<BornaBackupAutoSyncHostedService>().Start();
                }

                var hwOpts = provider.GetRequiredService<HardwareRuntimeOptions>();
                var coordinator = provider.GetRequiredService<TerminalScanCoordinator>();
                coordinator.Attach();
                if (hwOpts.EnableBackgroundTerminalListeners)
                {
                    var reader = provider.GetRequiredService<ResilientAccessTerminalListener>();
                    await reader.StartListeningAsync();
                }

                if (!useLegacyBlazor)
                {
                    var routeArg = ResolveArgValue("--route")?.Trim().TrimStart('/');
                    var mappedRoute = routeArg switch
                    {
                        "members/new" => "newmember",
                        "lockers" => "dashboard",
                        "" or null => "dashboard",
                        _ => routeArg
                    };
                    var targetUrl = $"http://127.0.0.1:{server.Config.Port}/?route={Uri.EscapeDataString(mappedRoute)}";
                    await ReactWebView.EnsureCoreWebView2Async();
                    ReactWebView.Source = new Uri(targetUrl);
                }
            }
            catch (Exception ex)
            {
                TryWriteStartupCrashLog(ex);
                MessageBox.Show(
                    $"خطا در راه‌اندازی سرویس پذیرش ClubOS:\n{ex.Message}\n\nجزئیات در پوشه logs ثبت شد.",
                    "خطای راه‌اندازی ClubOS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        };
        Closed += (_, _) =>
        {
            try
            {
                provider.GetRequiredService<BornaBackupAutoSyncHostedService>().Dispose();
                provider.GetRequiredService<BornaRealtimeSyncHostedService>().Dispose();
                provider.GetRequiredService<TerminalScanCoordinator>().Dispose();
                provider.GetRequiredService<ResilientAccessTerminalListener>().Dispose();
                provider.GetRequiredService<AutoBackupScheduler>().Dispose();
                provider.GetRequiredService<EmbeddedMcpHttpServer>().Dispose();
            }
            catch (Exception ex)
            {
                TryWriteStartupCrashLog(ex);
            }
        };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private void EnableWindows11DarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var useDark = 1;
            _ = DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions.
        }
    }

    private static void ConfigureServices(IServiceCollection services, bool useDemoInMemory)
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
            .Build();

        var connectionString = config.GetConnectionString("ClubOs")
            ?? "Server=127.0.0.1,49733;Database=ClubOS_Dev;Trusted_Connection=True;TrustServerCertificate=True;";
        var isolatedMaster = config.GetConnectionString("IsolatedMaster")
            ?? "Server=127.0.0.1,49733;Database=master;Trusted_Connection=True;TrustServerCertificate=True;";

        var safetyOptions = new DatabaseSafetyOptions
        {
            AllowProductionInstance = config.GetValue("Safety:AllowProductionInstance", false),
            ExpectedIsolatedInstance = config.GetValue("Safety:ExpectedIsolatedInstance", "BORNA_TEST") ?? "BORNA_TEST"
        };

        var hardwareOptions = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = config.GetValue("Safety:AllowNonLoopbackHardware", false),
            LocalBindIp = config.GetValue<string?>("Hardware:LocalBindIp"),
            ConnectTimeoutMs = config.GetValue("Hardware:ConnectTimeoutMs", 1500),
            ReceiveTimeoutMs = config.GetValue("Hardware:ReceiveTimeoutMs", 1500),
            PerBoardPacingDelayMs = config.GetValue("Hardware:PerBoardPacingDelayMs", 60),
            DuplicateDebounceMs = config.GetValue("Hardware:DuplicateDebounceMs", 1500),
            MaxAttemptsOnFailure = config.GetValue("Hardware:MaxAttemptsOnFailure", 3),
            RetryBackoffMs = config.GetValue("Hardware:RetryBackoffMs", 150),
            DefaultLockerBoardPort = config.GetValue("Hardware:DefaultLockerBoardPort", 80),
            DefaultLockerOpenDurationMs = config.GetValue("Hardware:DefaultLockerOpenDurationMs", 30000),
            AccessTerminal101Port = config.GetValue("Hardware:AccessTerminal101Port", 43101),
            AccessTerminal102Port = config.GetValue("Hardware:AccessTerminal102Port", 43102),
            EnableBackgroundTerminalListeners = config.GetValue("Hardware:EnableBackgroundTerminalListeners", true)
        };

        var checkInState = new LiveCheckInState();
        var previewMode = ResolveArgValue("--preview-checkin");
        if (string.Equals(previewMode, "allowed", StringComparison.OrdinalIgnoreCase))
        {
            checkInState.Show(LiveCheckInState.CreateSampleAllowed());
        }
        else if (string.Equals(previewMode, "expired", StringComparison.OrdinalIgnoreCase))
        {
            checkInState.Show(LiveCheckInState.CreateSampleExpired());
        }

        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton(safetyOptions);
        services.AddSingleton(hardwareOptions);
        services.AddSingleton(new StartupNavigationState(ResolveArgValue("--route")));
        services.AddSingleton(checkInState);
        services.AddSingleton<BrandStateNotifier>();
        services.AddSingleton<UiLayoutService>();
        services.AddSingleton<ClubOsMcpEngine>();
        services.AddSingleton<ClubOsWebApiRouter>();
        services.AddSingleton<ClubOsV1ApiRouter>();
        services.AddSingleton<IMobileDeviceTokenStore>(_ => new MobileDeviceTokenStore());
        services.AddSingleton<IMobileAuditLogService>(_ => new MobileAuditLogService());
        services.AddSingleton<IMobileEventBus, MobileEventBus>();
        services.AddSingleton<ISlidingWindowRateLimiter, SlidingWindowRateLimiter>();
        services.AddSingleton<ClubOsMobileApiRouter>();
        services.AddSingleton<ClubOsAlphaWallApiRouter>();
        services.AddSingleton<EmbeddedMcpHttpServer>();
        services.AddSingleton<AutoBackupScheduler>();
        services.AddSingleton<InAppAiAssistantService>();
        services.AddSingleton<IBuzzerService, ClubOS.Core.Services.BuzzerPatternService>();

        services.AddWpfBlazorWebView();
        services.AddMudServices();

        if (useDemoInMemory)
        {
            services.AddDbContextFactory<ClubOsDbContext>(opt =>
                opt.UseInMemoryDatabase("ClubOS_Hybrid_Preview"));
        }
        else
        {
            services.AddDbContextFactory<ClubOsDbContext>(opt =>
                opt.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(2)));
        }

        services.AddSingleton<ILockerController, ResilientWifiLockerController>();
        services.AddSingleton<ResilientAccessTerminalListener>();
        services.AddSingleton<IAccessReader>(sp => sp.GetRequiredService<ResilientAccessTerminalListener>());
        services.AddSingleton<TerminalScanCoordinator>();
        services.AddSingleton<FingerprintEnrollmentCoordinator>();
        services.AddSingleton<HardwareAutoConnectService>();
        services.AddSingleton<LiveBornaReadOnlyProbeService>();
        services.AddSingleton<BornaRealtimeSyncHostedService>();
        services.AddSingleton<BornaBackupAutoSyncHostedService>();
        services.AddSingleton<IWebcamService, PlaceholderWebcamService>();
        if (useDemoInMemory)
        {
            services.AddSingleton<IBackupService, InMemoryDemoBackupService>();
        }
        else
        {
            services.AddSingleton<IBackupService>(sp =>
                new SqlBackupService(
                    connectionString,
                    sp.GetRequiredService<IDbContextFactory<ClubOsDbContext>>(),
                    safetyOptions));
        }
        services.AddSingleton<LegacyBakMigrationService>(sp =>
            new LegacyBakMigrationService(
                isolatedMaster,
                sp.GetRequiredService<IDbContextFactory<ClubOsDbContext>>()));
        services.AddSingleton<ILegacyBakMigrator>(sp => sp.GetRequiredService<LegacyBakMigrationService>());

        services.AddScoped<IReceptionService, ReceptionService>();
        services.AddScoped<IBrandSettingsService, BrandSettingsService>();
        services.AddScoped<IReportsService, ReportsService>();
        services.AddScoped<UndoService>();
        services.AddScoped<ISubscriptionUpgradeService, SubscriptionUpgradeService>();
        services.AddScoped<IFinanceSplitService, FinanceSplitService>();
        services.AddSingleton<IHardwareBridgeAndBiometricsService>(sp =>
            new HardwareBridgeAndBiometricsService(
                sp.GetRequiredService<IDbContextFactory<ClubOsDbContext>>(),
                sp.GetRequiredService<ILockerController>(),
                hardwareOptions.SettingsCacheTtlSeconds,
                hardwareOptions.MappingCacheTtlSeconds));
    }

    private static string? ResolveArgValue(string flag)
    {
        var args = Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                return args[i + 1].Trim();
            }
        }
        return null;
    }

    private static async Task InitializeDatabaseSafelyAsync(IServiceProvider provider, bool useDemoInMemory)
    {
        try
        {
            if (!useDemoInMemory)
            {
                var config = provider.GetRequiredService<IConfiguration>();
                var safety = provider.GetRequiredService<DatabaseSafetyOptions>();
                var connectionString = config.GetConnectionString("ClubOs")!;

                await DatabaseSafetyGuard.VerifyTargetInstanceAsync(connectionString, safety);
            }

            var factory = provider.GetRequiredService<IDbContextFactory<ClubOsDbContext>>();
            await DatabaseInitializer.EnsureInitializedAsync(factory);
            provider.GetRequiredService<BrandStateNotifier>().NotifyChanged();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"خطا در راه‌اندازی دیتابیس ایزوله:\n{ex.Message}",
                "هشدار ایمنی ClubOS",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static void TryWriteStartupCrashLog(Exception ex)
    {
        try
        {
            var logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            var logFile = Path.Combine(logsDir, $"desktop-{DateTime.UtcNow:yyyy-MM-dd}.log");
            var entry = $"[{DateTime.UtcNow:O}] {ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex.StackTrace}{Environment.NewLine}";
            File.AppendAllText(logFile, entry);
        }
        catch
        {
            // Never throw while logging startup failure.
        }
    }
}

public sealed class StartupNavigationState(string? initialRoute)
{
    public string? InitialRoute { get; private set; } = initialRoute;
    public string? ConsumeInitialRoute()
    {
        var route = InitialRoute;
        InitialRoute = null;
        return route;
    }
}

public sealed class BrandStateNotifier
{
    public event Action? Changed;
    public void NotifyChanged() => Changed?.Invoke();
}
