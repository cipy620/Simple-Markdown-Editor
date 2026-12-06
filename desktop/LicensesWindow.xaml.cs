using System.Windows;
using System.Windows.Controls;

namespace MDFileEditor;

public partial class LicensesWindow : Window
{
    private sealed record LicenseDocument(string Title, string Resource)
    {
        public override string ToString() => Title;
    }

    private static readonly LicenseDocument[] Documents =
    [
        new("MD File Editor - Apache-2.0", "App"),
        new(".NET app host - MIT", "AppHost"),
        new(".NET app host - third-party notices", "AppHostNotices"),
        new("WebView2 SDK - license", "WebView2"),
        new("WebView2 SDK - third-party notices", "WebView2Notices"),
        new("CodeMirror 5 - MIT", "CodeMirror"),
        new("GitHub Markdown CSS - MIT", "GitHubMarkdown"),
        new("Highlight.js - BSD-3-Clause", "Highlight"),
        new("Primer syntax themes - MIT", "Primer"),
        new("Marked and Markdown - licenses", "Marked"),
        new("DOMPurify - Apache-2.0", "DOMPurify"),
    ];

    public LicensesWindow()
    {
        InitializeComponent();
        Component.ItemsSource = Documents;
        Component.SelectedIndex = 0;
    }

    private void SelectLicense(object sender, SelectionChangedEventArgs e)
    {
        if (Component.SelectedItem is LicenseDocument document)
        {
            LicenseText.Text = EmbeddedText.Read($"Licenses.{document.Resource}");
            LicenseText.Select(0, 0);
            LicenseText.ScrollToHome();
        }
    }
}
