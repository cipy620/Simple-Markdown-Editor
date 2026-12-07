using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace MDFileEditor;

public partial class App : Application
{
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
