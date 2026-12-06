using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Web.WebView2.Core;

namespace MDFileEditor;

internal sealed class EditorContent(CoreWebView2Environment environment)
{
    internal const string Origin = "https://md-file-editor.invalid";
    internal const string Page = Origin + "/index.html";
    private const string Csp = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src data: blob:; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";

    private readonly Dictionary<string, (string Name, string Mime)> assets = new(StringComparer.Ordinal);

    internal void Attach(CoreWebView2 core)
    {
        foreach (var resource in typeof(EditorContent).Assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith("Web.", StringComparison.Ordinal))
                continue;
            var mime = Path.GetExtension(resource) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                _ => throw new InvalidOperationException($"Unknown editor asset type: {resource}"),
            };
            assets.Add(Origin + "/" + resource[4..], (resource, mime));
        }

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += ServeAsset;
        core.NavigationStarting += (_, args) =>
        {
            if (IsEditorPage(args.Uri))
                return;
            args.Cancel = true;
            if (args.IsUserInitiated && IsEditorPage(core.Source))
                OpenInBrowser(args.Uri);
        };
        core.FrameNavigationStarting += (_, args) => args.Cancel = true;
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (args.IsUserInitiated && args.OriginalSourceFrameInfo is { ParentFrameInfo: null } frame &&
                IsEditorPage(frame.Source) && IsEditorPage(core.Source))
                OpenInBrowser(args.Uri);
        };
        core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
        core.PermissionRequested += (_, args) =>
        {
            if (args.IsUserInitiated && IsEditorPage(core.Source) &&
                (IsEditorPage(args.Uri) || args.Uri == Origin || args.Uri == Origin + "/") &&
                args.PermissionKind is CoreWebView2PermissionKind.FileReadWrite or CoreWebView2PermissionKind.ClipboardRead)
                return;
            args.State = CoreWebView2PermissionState.Deny;
        };
    }

    private void ServeAsset(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        if (args.Request.Method == "GET" && assets.TryGetValue(args.Request.Uri, out var asset))
        {
            var content = typeof(EditorContent).Assembly.GetManifestResourceStream(asset.Name);
            args.Response = environment.CreateWebResourceResponse(content, 200, "OK",
                $"Content-Type: {asset.Mime}\r\nContent-Security-Policy: {Csp}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store");
        }
        else
        {
            args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
        }
    }

    internal static bool IsEditorPage(string? url) => url == Page || url?.StartsWith(Page + "#", StringComparison.Ordinal) == true;

    private static void OpenInBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            string.Equals(uri.Host, "md-file-editor.invalid", StringComparison.OrdinalIgnoreCase))
            return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceError(ex.ToString()); }
    }
}
