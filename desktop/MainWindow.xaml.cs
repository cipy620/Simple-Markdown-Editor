using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace MDFileEditor;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private async void InitializePreview(object? sender, EventArgs e)
    {
        ContentRendered -= InitializePreview;

        try
        {
            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MDFileEditor", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (!IsLoaded)
                return;

            await Preview.EnsureCoreWebView2Async(environment);
            if (!IsLoaded)
                return;

            var core = Preview.CoreWebView2;
            var content = new EditorContent(environment);
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            content.Attach(core);
            core.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess)
                {
                    RuntimeStatus.Text = $"WebView2 {environment.BrowserVersionString}";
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
        RuntimeStatus.Text = "Editor unavailable";
        Preview.Visibility = Visibility.Hidden;
        StartupError.Text = message;
        StartupError.Visibility = Visibility.Visible;
    }

    private void ShowLicenses(object sender, RoutedEventArgs e) => new LicensesWindow { Owner = this }.ShowDialog();

    protected override void OnClosed(EventArgs e)
    {
        Preview.Dispose();
        base.OnClosed(e);
    }
}
