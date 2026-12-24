using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace ClubOS.Desktop;

public partial class App : System.Windows.Application
{
    private static Mutex? _singleInstance;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    protected override void OnStartup(StartupEventArgs e)
    {
        // دو نسخه هم‌زمان یعنی دو WebView2 روی رم ۱۵.۷ گیگ، دو سینک برنا و جنگ بر سر پورت‌های 43880/43101/43102.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\ClubOS.Desktop.SingleInstance", out var isFirstInstance);
        if (!isFirstInstance)
        {
            var existing = FindWindow(null, "ALPHA FITNESS GYM | باشگاه بدنسازی آلفا");
            if (existing != IntPtr.Zero)
            {
                ShowWindow(existing, 9); // SW_RESTORE
                SetForegroundWindow(existing);
            }
            Environment.Exit(0);
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        var persianCulture = new CultureInfo("fa-IR");
        CultureInfo.DefaultThreadCurrentCulture = persianCulture;
        CultureInfo.DefaultThreadCurrentUICulture = persianCulture;

        base.OnStartup(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryWriteCrashLog("Dispatcher", e.Exception);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            TryWriteCrashLog("AppDomain", ex);
        }
    }

    private static void TryWriteCrashLog(string source, Exception ex)
    {
        try
        {
            var logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            var logFile = Path.Combine(logsDir, $"desktop-{DateTime.UtcNow:yyyy-MM-dd}.log");
            var entry = $"[{DateTime.UtcNow:O}] [{source}] {ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex.StackTrace}{Environment.NewLine}";
            File.AppendAllText(logFile, entry);
        }
        catch
        {
            // Never throw while logging fatal exceptions.
        }
    }
}
