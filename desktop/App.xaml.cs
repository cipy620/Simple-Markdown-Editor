using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace MDFileEditor;

public partial class App : Application
{
    internal void ApplyEditorTheme(bool dark)
    {
#pragma warning disable WPF0001
        ThemeMode = SystemParameters.HighContrast ? ThemeMode.System : dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        Resources["ShellBackground"] = ShellBrush(dark, 0x0B0D13, 0xF2F4FB, SystemColors.WindowBrush);
        Resources["ShellSurface"] = ShellBrush(dark, 0x10131E, 0xFFFFFF, SystemColors.WindowBrush);
        Resources["ShellBorder"] = ShellBrush(dark, 0x212540, 0xD0D6EA, SystemColors.WindowTextBrush);
        Resources["ShellText"] = ShellBrush(dark, 0xD8E0F5, 0x131828, SystemColors.WindowTextBrush);
        Resources["ShellMuted"] = ShellBrush(dark, 0x8894B2, 0x5D6782, SystemColors.WindowTextBrush);
        Resources["ShellHover"] = ShellBrush(dark, 0x1D2236, 0xDDE2F5, SystemColors.ControlBrush);
    }

    private static Brush ShellBrush(bool dark, int night, int day, Brush highContrast)
    {
        if (SystemParameters.HighContrast)
            return highContrast;
        var rgb = dark ? night : day;
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();
        return brush;
    }

    private InstanceChannel? instance;
    private readonly CancellationTokenSource stopping = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            instance = new InstanceChannel();
            var batch = LaunchBatch.FromArguments(e.Args);
            if (!instance.IsPrimary)
            {
                if (!await instance.ForwardAsync(batch))
                {
                    MessageBox.Show("The open editor did not accept the files. Try again or open them in the editor.",
                        "MD File Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                    Shutdown(1);
                    return;
                }
                Shutdown();
                return;
            }

            var window = new MainWindow();
            MainWindow = window;
            if (e.Args.Length != 0)
                window.AcceptLaunch(batch);
            window.Closed += (_, _) => Shutdown();
            var token = stopping.Token;
            _ = instance.ListenAsync(request => Dispatcher.InvokeAsync(() => window.AcceptLaunch(request),
                System.Windows.Threading.DispatcherPriority.Normal, token).Task, token);
            window.Show();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show($"Could not start MD File Editor: {ex.Message}", "MD File Editor",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        stopping.Cancel();
        instance?.Dispose();
        stopping.Dispose();
        base.OnExit(e);
    }
}
