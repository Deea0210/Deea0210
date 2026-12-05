using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using BladeBoost.Core;

namespace BladeBoost;

public partial class App : Application
{
    private Mutex? _singleInstance;

    public App()
    {
        // Registered before the XAML resources load, so even a startup failure is reported instead of silently exiting.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Write($"FATAL {args.ExceptionObject}");
            var message = (args.ExceptionObject as Exception)?.Message ?? args.ExceptionObject?.ToString() ?? "Unknown error";
            NativeMessageBox($"BladeBoost couldn't start:\n\n{message}\n\nDetails were saved to {AppPaths.LogFile}");
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Only one copy may talk to the fan controller at a time.
        _singleInstance = new Mutex(true, @"Global\BladeBoost.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("BladeBoost is already running. Look for its icon next to the clock.", "BladeBoost",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUiException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("background task", args.Exception);
            args.SetObserved();
        };

        // The tray icon is what keeps BladeBoost alive, so the app must not quit just
        // because no window is open - which is exactly the case when it starts with
        // --tray. MainWindow.ShutdownOnce() now ends the app explicitly instead.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // --tray: go straight to the notification area and never show the window.
        // This replaces the launcher's old trick of starting the exe with a minimised
        // STARTUPINFO and then hunting for its window to call ShowWindow on, which
        // left a minimised window WPF had never laid out - it drew blank when clicked.
        var startInTray = e.Args.Any(a =>
            a.Equals("--tray", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("-tray", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("/tray", StringComparison.OrdinalIgnoreCase));

        Log.Write(startInTray
            ? "BladeBoost started (--tray: straight to the notification area)"
            : "BladeBoost started");
        base.OnStartup(e);

        try
        {
            var window = new MainWindow();
            MainWindow = window;
            if (!startInTray)
            {
                window.Show();
            }
        }
        catch (Exception ex)
        {
            Log.Error("opening the window", ex);
            MessageBox.Show($"BladeBoost couldn't open its window:\n\n{ex.Message}\n\nDetails were saved to {AppPaths.LogFile}",
                "BladeBoost", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI", e.Exception);
        MessageBox.Show($"Something went wrong:\n\n{e.Exception.Message}\n\nDetails were saved to {AppPaths.LogFile}",
            "BladeBoost", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Write("BladeBoost closed");
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBoxNative(IntPtr owner, string text, string caption, uint type);

    /// <summary>Plain Windows message box that works even when WPF itself failed to load.</summary>
    private static void NativeMessageBox(string text)
    {
        try
        {
            MessageBoxNative(IntPtr.Zero, text, "BladeBoost", 0x10 /* MB_ICONERROR */);
        }
        catch
        {
            // Nothing else we can do.
        }
    }
}
