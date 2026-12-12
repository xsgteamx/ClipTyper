using System.Globalization;
using System.Windows;
using ClipTyper.Views;

namespace ClipTyper;

public sealed record CliStartupOptions(
    double? DelaySeconds,
    bool? AutoClearClipboard,
    bool TriggerImmediately,
    bool StartMinimized);

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "Local\\ClipTyper_SingleInstance_Mutex", out var isNew);
        if (!isNew)
        {
            System.Windows.MessageBox.Show(
                "ClipTyper 已在运行中，请检查任务栏或系统托盘。",
                "ClipTyper",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            System.Windows.MessageBox.Show(
                $"发生未处理异常：{args.Exception.Message}",
                "ClipTyper 错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        var cli = ParseCliArgs(e.Args);
        var mainWindow = new MainWindow(cli);
        MainWindow = mainWindow;
        mainWindow.Show();

        if (cli.StartMinimized)
        {
            mainWindow.HideToTray();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static CliStartupOptions ParseCliArgs(string[] args)
    {
        double? delay = null;
        bool? autoClear = null;
        var triggerNow = false;
        var minimized = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i].Trim();
            if (arg.Equals("--delay", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                {
                    delay = Math.Clamp(d, 0, 60);
                }
                i++;
            }
            else if (arg.Equals("--auto-clear", StringComparison.OrdinalIgnoreCase))
            {
                autoClear = true;
            }
            else if (arg.Equals("--trigger", StringComparison.OrdinalIgnoreCase))
            {
                triggerNow = true;
            }
            else if (arg.Equals("--minimized", StringComparison.OrdinalIgnoreCase))
            {
                minimized = true;
            }
        }

        return new CliStartupOptions(delay, autoClear, triggerNow, minimized);
    }
}
