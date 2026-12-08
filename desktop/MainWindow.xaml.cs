using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace MDFileEditor;

public partial class MainWindow : Window
{
    private readonly Queue<LaunchBatch> pendingLaunches = new();
    private EditorBridge? bridge;
    private bool closeApproved;
    private bool checkingClose;
    private bool startupFailed;
    private static string DefaultProfilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MDFileEditor", "WebView2");

    public MainWindow()
    {
        ((App)Application.Current).ApplyEditorTheme(dark: true);
        InitializeComponent();
    }

    internal bool AcceptLaunch(LaunchBatch batch)
    {
        if (closeApproved || checkingClose || startupFailed)
            return false;
        if (bridge != null)
        {
            if (!bridge.Enqueue(batch))
                return false;
        }
        else
        {
            if (pendingLaunches.Count >= 64)
                return false;
            pendingLaunches.Enqueue(batch);
        }
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        if (IsVisible)
            Activate();
        return true;
    }

    private async void InitializePreview(object? sender, EventArgs e)
    {
        ContentRendered -= InitializePreview;

        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: DefaultProfilePath);
            if (!IsLoaded)
                return;

            await Preview.EnsureCoreWebView2Async(environment);
            if (!IsLoaded)
                return;

            var core = Preview.CoreWebView2;
            var content = new EditorContent(environment);
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            content.Attach(core);
            bridge = new EditorBridge(core, environment, this);
            bridge.ImportFailed += ShowRuntimeStatus;
            bridge.EditorReady += CommandManager.InvalidateRequerySuggested;
            bridge.ThemeChanged += ((App)Application.Current).ApplyEditorTheme;
            while (pendingLaunches.TryDequeue(out var request))
                bridge.Enqueue(request);
            core.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess)
                {
                    if (RuntimeStatus.Text == "Starting WebView2...")
                        RuntimeStatus.Visibility = Visibility.Collapsed;
                    Preview.Visibility = Visibility.Visible;
                }
                else if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                {
                    ShowStartupError($"The editor could not be displayed ({args.WebErrorStatus}).");
                }
            };
            core.Navigate(EditorContent.Page);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowStartupError("Microsoft Edge WebView2 Runtime is required. Install the Evergreen runtime from Microsoft and reopen MD File Editor.");
        }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            if (IsLoaded)
                ShowStartupError($"The editor could not start (0x{ex.HResult:X8}).");
        }
    }

    private void ShowStartupError(string message)
    {
        startupFailed = true;
        RuntimeStatus.Visibility = Visibility.Collapsed;
        CommandManager.InvalidateRequerySuggested();
        Preview.Visibility = Visibility.Hidden;
        StartupError.Text = message;
        StartupError.Visibility = Visibility.Visible;
    }

    private void ShowRuntimeStatus(string message)
    {
        RuntimeStatus.Text = message;
        RuntimeStatus.Visibility = Visibility.Visible;
    }

    private void CanOpenFromMenu(object sender, CanExecuteRoutedEventArgs e) =>
        e.CanExecute = !startupFailed && bridge?.CanOpenFromMenu == true;

    private void OpenFromMenu(object sender, ExecutedRoutedEventArgs e) => bridge?.OpenFromMenu();

    private void ExitFromMenu(object sender, RoutedEventArgs e) => Close();

    private void ShowLicenses(object sender, RoutedEventArgs e) => new LicensesWindow { Owner = this }.ShowDialog();

    private void ShowDataHelp(object sender, RoutedEventArgs e)
    {
        var profile = Preview.CoreWebView2?.Environment.UserDataFolder ?? DefaultProfilePath;
        new DataHelpWindow(profile) { Owner = this }.ShowDialog();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || closeApproved || startupFailed)
            return;
        if (pendingLaunches.Count != 0 || bridge?.HasPendingImports == true)
        {
            e.Cancel = true;
            ShowRuntimeStatus("Adding selected files. Try closing again in a moment.");
            return;
        }
        if (bridge == null)
            return;
        e.Cancel = true;
        if (checkingClose)
            return;
        checkingClose = true;
        try
        {
            var result = await bridge.RequestCloseAsync("check");
            if (result == "dirty")
            {
                var choice = MessageBox.Show(this, "Save your changes before closing?\n\nYes: save. No: discard. Cancel: keep editing.",
                    "MD File Editor", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
                if (choice == MessageBoxResult.No)
                    result = "clean";
                else if (choice == MessageBoxResult.Yes)
                    result = await bridge.RequestCloseAsync("save");
            }
            if (result == "clean")
            {
                closeApproved = true;
                _ = Dispatcher.BeginInvoke(Close);
            }
            else if (result == "failed")
                MessageBox.Show(this, "The file could not be saved. Your edits are still open.", "MD File Editor",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            else if (result == "cancel")
                ShowRuntimeStatus("The editor did not confirm it was safe to close. Try again.");
        }
        finally
        {
            checkingClose = false;
            if (!closeApproved)
                bridge.ResumeImports();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Preview.Dispose();
        base.OnClosed(e);
    }
}
