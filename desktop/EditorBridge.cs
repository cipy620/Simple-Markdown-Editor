using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MDFileEditor;

internal sealed class EditorBridge
{
    private readonly CoreWebView2 core;
    private readonly CoreWebView2Environment environment;
    private readonly Queue<LaunchBatch> waiting = new();
    private readonly HashSet<Guid> known = [];
    private readonly Queue<Guid> accepted = new();
    private LaunchBatch? inFlight;
    private int deliveryAttempts;
    private int deliveryVersion;
    private bool ready;
    private bool importsPaused;
    private TaskCompletionSource<string>? closeReply;
    private Guid closeId;
    internal bool HasPendingImports => waiting.Count != 0;

    internal EditorBridge(CoreWebView2 core, CoreWebView2Environment environment)
    {
        this.core = core;
        this.environment = environment;
        core.ContentLoading += (_, _) =>
        {
            ready = false;
            inFlight = null;
            deliveryAttempts = 0;
            closeReply?.TrySetResult("cancel");
        };
        core.WebMessageReceived += Receive;
    }

    internal bool Enqueue(LaunchBatch batch)
    {
        if (known.Contains(batch.Id))
            return true;
        if (waiting.Count >= 64)
            return false;
        if (batch.Paths.Length == 0 && batch.Skipped == 0)
            return true;
        waiting.Enqueue(batch);
        known.Add(batch.Id);
        DispatchNext();
        return true;
    }

    internal async Task<string> RequestCloseAsync(string action)
    {
        if (!ready || !EditorContent.IsEditorPage(core.Source))
            return "cancel";
        importsPaused = true;
        closeReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        closeId = Guid.NewGuid();
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "close", id = closeId, action }));
            return await closeReply.Task.WaitAsync(TimeSpan.FromSeconds(12));
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.Runtime.InteropServices.COMException)
        {
            return "cancel";
        }
        finally { closeReply = null; }
    }

    internal void ResumeImports()
    {
        importsPaused = false;
        DispatchNext();
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (!EditorContent.IsEditorPage(args.Source) || !EditorContent.IsEditorPage(core.Source))
            return;
        try
        {
            var json = args.WebMessageAsJson;
            if (json.Length > 512)
                return;
            using var message = JsonDocument.Parse(json);
            var body = message.RootElement;
            if (body.ValueKind != JsonValueKind.Object ||
                !body.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
                return;
            if (type.GetString() == "ready")
            {
                ready = true;
                DispatchNext();
                return;
            }
            if (!body.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var requestId))
                return;
            if (type.GetString() == "imported" && waiting.TryPeek(out var first) && first.Id == requestId && deliveryAttempts > 0)
            {
                if (!body.TryGetProperty("success", out var success) ||
                    success.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return;
                waiting.Dequeue();
                inFlight = null;
                deliveryAttempts = 0;
                accepted.Enqueue(requestId);
                if (accepted.Count > 128)
                    known.Remove(accepted.Dequeue());
                if (!success.GetBoolean())
                    ImportFailed?.Invoke("Some selected files could not be added. Open them from the editor instead.");
                DispatchNext();
            }
            else if (type.GetString() == "close-result" && requestId == closeId &&
                body.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.String &&
                result.GetString() is "clean" or "dirty" or "failed" or "cancel")
            {
                closeReply?.TrySetResult(result.GetString()!);
            }
        }
        catch (JsonException) { }
    }

    private void DispatchNext()
    {
        if (!ready || importsPaused || inFlight != null || !waiting.TryPeek(out var batch) ||
            !EditorContent.IsEditorPage(core.Source))
            return;

        var handles = new List<object>();
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = batch.Skipped;
        foreach (var argument in batch.Paths)
        {
            try
            {
                var extension = Path.GetExtension(argument);
                if (!Path.IsPathFullyQualified(argument) || argument.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                    argument.StartsWith(@"\\.\", StringComparison.Ordinal) ||
                    (!extension.Equals(".md", StringComparison.OrdinalIgnoreCase) &&
                     !extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase)))
                {
                    skipped++;
                    continue;
                }
                var path = Path.GetFullPath(argument);
                if (path.AsSpan(Path.GetPathRoot(path)?.Length ?? 0).Contains(':'))
                {
                    skipped++;
                    continue;
                }
                if (!seen.Add(path))
                    continue;
                if (!File.Exists(path))
                {
                    skipped++;
                    continue;
                }
                handles.Add(environment.CreateWebFileSystemFileHandle(path, CoreWebView2FileSystemHandlePermission.ReadWrite));
                paths.Add(path);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
                NotImplementedException or System.Runtime.InteropServices.COMException)
            {
                skipped++;
            }
        }

        if (!EditorContent.IsEditorPage(core.Source))
            return;
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "import", id = batch.Id, paths, skipped }), handles);
            inFlight = batch;
            deliveryAttempts++;
            _ = WatchDeliveryAsync(batch, ++deliveryVersion);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotImplementedException or System.Runtime.InteropServices.COMException)
        {
            FailDelivery(batch);
        }
    }

    private async Task WatchDeliveryAsync(LaunchBatch batch, int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        if (!ReferenceEquals(inFlight, batch) || deliveryVersion != version)
            return;
        inFlight = null;
        if (deliveryAttempts < 2)
            DispatchNext();
        else
            FailDelivery(batch);
    }

    private void FailDelivery(LaunchBatch batch)
    {
        waiting.Dequeue();
        inFlight = null;
        deliveryAttempts = 0;
        known.Remove(batch.Id);
        ImportFailed?.Invoke("Could not confirm the selected files were added. Open them from the editor instead.");
        DispatchNext();
    }

    internal event Action<string>? ImportFailed;
}
