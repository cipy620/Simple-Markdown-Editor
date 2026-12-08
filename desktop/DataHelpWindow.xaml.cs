using System;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace MDFileEditor;

public partial class DataHelpWindow : Window
{
    internal DataHelpWindow(string profile)
    {
        InitializeComponent();
        var document = new FlowDocument { PagePadding = new Thickness(14), FontSize = 13 };
        var cacheOverride = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR");
        var isDefault = string.IsNullOrWhiteSpace(cacheOverride);
        var appName = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "MDFileEditor";
        var cachePath = Path.Combine(isDefault ? Path.Combine(Path.GetTempPath(), ".net") : cacheOverride!, appName);
        AddParagraph(document, "Locations for this copy", heading: true);
        AddParagraph(document, $"Desktop profile: {profile}\n.NET cache: {cachePath}\n.NET cache override: {(isDefault ? "Not set (using the default)" : "Set")}");
        AddParagraph(document, "This guide does not delete anything. Save your work and exit the app before removing its folders.");

        using var readme = new StringReader(EmbeddedText.Read("Help.Readme"));
        var inGuide = false;
        for (var line = readme.ReadLine(); line != null; line = readme.ReadLine())
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (inGuide) break;
                inGuide = line == "## Clear app data";
                continue;
            }
            if (!inGuide || line.Length == 0 || line.StartsWith("```", StringComparison.Ordinal)) continue;
            var heading = line.StartsWith("### ", StringComparison.Ordinal);
            var code = line.StartsWith("$env:", StringComparison.Ordinal);
            AddParagraph(document, (heading ? line[4..] : line).Replace("`", ""), heading, code);
        }
        Guide.Document = document;
    }

    private static void AddParagraph(FlowDocument document, string text, bool heading = false, bool code = false)
    {
        var paragraph = new Paragraph(new Run(text))
        {
            Margin = heading ? new Thickness(0, 9, 0, 5) : new Thickness(0, 0, 0, 8)
        };
        if (heading)
        {
            paragraph.FontSize = 15;
            paragraph.FontWeight = FontWeights.SemiBold;
        }
        if (code) paragraph.FontFamily = new FontFamily("Consolas");
        document.Blocks.Add(paragraph);
    }
}
