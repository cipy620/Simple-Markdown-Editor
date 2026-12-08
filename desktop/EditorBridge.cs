using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;

namespace MDFileEditor;

internal sealed class EditorBridge
{
    private readonly CoreWebView2 core;
    private readonly CoreWebView2Environment environment;
    private readonly Window owner;
    private readonly RememberedFiles remembered;
    private readonly RememberedFiles rememberedDirectories;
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
    private bool pickerOpen;
    private readonly Dictionary<Guid, string> reselectedFiles = new();
    internal bool HasPendingImports => waiting.Count != 0;
    internal bool CanOpenFromMenu => ready && !importsPaused && !pickerOpen && EditorContent.IsEditorPage(core.Source);

    internal EditorBridge(CoreWebView2 core, CoreWebView2Environment environment, Window owner)
    {
        this.core = core;
        this.environment = environment;
        this.owner = owner;
        remembered = new RememberedFiles(environment.UserDataFolder);
        rememberedDirectories = new RememberedFiles(environment.UserDataFolder, directories: true);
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

    internal void OpenFromMenu()
    {
        if (CanOpenFromMenu)
            core.PostWebMessageAsJson("""{"type":"open-dialog"}""");
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (!EditorContent.IsEditorPage(args.Source) || !EditorContent.IsEditorPage(core.Source))
            return;
        try
        {
            var json = args.WebMessageAsJson;
            if (json.Length > DocumentWrite.MaxEncodedLength + 512)
                return;
            using var message = JsonDocument.Parse(json);
            var body = message.RootElement;
            if (body.ValueKind != JsonValueKind.Object ||
                !body.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
                return;
            if (type.GetString() == "ready")
            {
                ready = true;
                EditorReady?.Invoke();
                DispatchNext();
                return;
            }
            if (type.GetString() == "theme" && body.TryGetProperty("dark", out var dark) &&
                dark.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                ThemeChanged?.Invoke(dark.GetBoolean());
                return;
            }
            if (!body.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var requestId))
                return;
            var operation = type.GetString();
            if (operation is "check-write" or "save-file")
                WriteDocument(requestId, body, operation == "save-file");
            else if (json.Length > 512)
                return;
            else if (operation == "restore-file" && TryGetFileId(body, out var restoreId))
                RestoreFile(requestId, restoreId);
            else if (type.GetString() == "resolve-drop")
                ResolveDrop(requestId, args);
            else if (type.GetString() == "restore-directory" && TryGetFileId(body, out var directoryId))
                RestoreDirectory(requestId, directoryId);
            else if (type.GetString() == "forget-file" && ready && TryGetFileId(body, out var forgetId))
            {
                remembered.Forget(forgetId);
                reselectedFiles.Remove(forgetId);
            }
            else if (type.GetString() == "forget-directory" && ready && TryGetFileId(body, out var forgetDirectoryId))
                rememberedDirectories.Forget(forgetDirectoryId);
            else if (type.GetString() == "pick-directory")
            {
                if (CanOpenFromMenu)
                {
                    pickerOpen = true;
                    var folder = TryGetFileId(body, out var folderId) ? rememberedDirectories.Find(folderId) : null;
                    var recovering = body.TryGetProperty("locate", out var locate) && locate.ValueKind == JsonValueKind.True;
                    _ = owner.Dispatcher.BeginInvoke(() => PickDirectory(requestId, folder, recovering));
                }
                else
                    PostFileReply("picked-directory", requestId, [], [], [], "The folder picker is busy. Try again.");
            }
            else if (type.GetString() == "pick-files" && ready && !importsPaused && !pickerOpen)
            {
                pickerOpen = true;
                var path = TryGetFileId(body, out var locateId) ? remembered.Find(locateId) : null;
                var locating = body.TryGetProperty("locate", out var locate) && locate.ValueKind == JsonValueKind.True;
                var restoringWrite = body.TryGetProperty("restoreWrite", out var write) && write.ValueKind == JsonValueKind.True;
                // WebView2 callbacks must return before a native modal dialog is shown.
                _ = owner.Dispatcher.BeginInvoke(() => PickFiles(requestId, path, locating, restoringWrite));
            }
            else if (type.GetString() == "pick-files")
            {
                PostFileReply("picked-files", requestId, [], [], [], "The file picker is busy. Try again.");
            }
            else if (type.GetString() == "imported" && waiting.TryPeek(out var first) && first.Id == requestId && deliveryAttempts > 0)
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

    private static bool TryGetFileId(JsonElement body, out Guid id)
    {
        id = Guid.Empty;
        return body.TryGetProperty("fileId", out var value) && value.ValueKind == JsonValueKind.String &&
            value.TryGetGuid(out id) && id != Guid.Empty;
    }

    private string? ResolveWritePath(JsonElement body)
    {
        if (TryGetFileId(body, out var id))
        {
            var path = remembered.Find(id);
            if (path != null)
                return path;
            if (reselectedFiles.TryGetValue(id, out var selected))
                return selected;
        }
        if (!body.TryGetProperty("directoryId", out var dir) || dir.ValueKind != JsonValueKind.String ||
            !dir.TryGetGuid(out var directoryId) || rememberedDirectories.Find(directoryId) is not { } folder ||
            !body.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
            name.GetString() is not { Length: > 0 and <= 255 } filename ||
            filename.EndsWith(' ') || filename.EndsWith('.') ||
            filename.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        return RememberedFiles.Normalize(Path.Combine(folder, filename), allowText: false);
    }

    private void WriteDocument(Guid requestId, JsonElement body, bool save)
    {
        var result = "unknown";
        try
        {
            if (ready && !pickerOpen && ResolveWritePath(body) is { } path)
            {
                if (!save)
                {
                    DocumentWrite.Check(path);
                    result = "ok";
                }
                else if (body.TryGetProperty("baseline", out var baseline) && baseline.ValueKind == JsonValueKind.String &&
                    baseline.GetString() is { Length: 64 } hash && body.TryGetProperty("content", out var content) &&
                    content.ValueKind == JsonValueKind.String && content.GetString() is { Length: <= DocumentWrite.MaxEncodedLength } encoded)
                    result = DocumentWrite.Save(path, hash, Convert.FromBase64String(encoded)) ?? "ok";
                else
                    result = "size";
            }
        }
        catch (Exception ex) when (IsHandleError(ex) || ex is FormatException)
        {
            result = ex is FileNotFoundException or DirectoryNotFoundException ? "missing" :
                ex is UnauthorizedAccessException ? "read-only" : "io";
        }
        if (EditorContent.IsEditorPage(core.Source))
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "write-result", id = requestId, result }));
    }

    private CoreWebView2FileSystemHandle OpenHandle(string path) =>
        environment.CreateWebFileSystemFileHandle(path, CoreWebView2FileSystemHandlePermission.ReadWrite);

    private void PostFileReply(string type, Guid id, List<object> handles, List<string> paths, List<Guid> fileIds,
        string? error = null, string? errorCode = null, List<int>? indexes = null)
    {
        if (!EditorContent.IsEditorPage(core.Source))
            return;
        try
        {
            var json = JsonSerializer.Serialize(new { type, id, paths, fileIds, error, errorCode, indexes });
            if (handles.Count == 0)
                core.PostWebMessageAsJson(json);
            else
                core.PostWebMessageAsJson(json, handles);
        }
        catch (Exception ex) when (IsHandleError(ex)) { }
    }

    private void ResolveDrop(Guid requestId, CoreWebView2WebMessageReceivedEventArgs args)
    {
        var handles = new List<object>();
        var paths = new List<string>();
        var ids = new List<Guid>();
        var indexes = new List<int>();
        if (!importsPaused && !pickerOpen && EditorContent.IsEditorPage(core.Source))
        {
            var objects = args.AdditionalObjects;
            if (objects != null && objects.Count <= LaunchBatch.MaxFiles)
            {
                for (var i = 0; i < objects.Count; i++)
                {
                    try
                    {
                        // Only WebView2's native file objects can supply a path here.
                        if (objects[i] is not CoreWebView2File file)
                            continue;
                        var path = RememberedFiles.NormalizeDirectory(file.Path);
                        if (path == null)
                            continue;
                        var directory = Directory.Exists(path);
                        if (!directory && (RememberedFiles.Normalize(path, allowText: false) == null || !File.Exists(path)))
                            continue;
                        var handle = directory ? OpenDirectoryHandle(path) : OpenHandle(path);
                        var id = (directory ? rememberedDirectories : remembered).Add(path);
                        handles.Add(handle);
                        paths.Add(path);
                        ids.Add(id);
                        indexes.Add(i);
                    }
                    catch (Exception ex) when (IsHandleError(ex)) { }
                }
            }
        }
        PostFileReply("resolved-drop", requestId, handles, paths, ids, indexes: indexes);
    }

    private void RestoreFile(Guid requestId, Guid fileId)
    {
        var path = remembered.Find(fileId);
        if (path == null)
        {
            PostFileReply("restored-file", requestId, [], [], [], "This file is no longer remembered. Locate it to open it again.");
            return;
        }
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                throw new FileNotFoundException();
            PostFileReply("restored-file", requestId, [OpenHandle(path)], [path], [fileId]);
        }
        catch (Exception ex) when (IsHandleError(ex))
        {
            var message = ex is FileNotFoundException or DirectoryNotFoundException
                ? "The file was moved or is no longer at its saved location."
                : "Windows could not open the file at its saved location.";
            PostFileReply("restored-file", requestId, [], [], [], message);
        }
    }

    private CoreWebView2FileSystemHandle OpenDirectoryHandle(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.Directory) == 0)
            throw new DirectoryNotFoundException();
        return environment.CreateWebFileSystemDirectoryHandle(path, CoreWebView2FileSystemHandlePermission.ReadWrite);
    }

    private void RestoreDirectory(Guid requestId, Guid directoryId)
    {
        var path = rememberedDirectories.Find(directoryId);
        if (path == null)
        {
            PostFileReply("restored-directory", requestId, [], [], [], "This folder is no longer remembered.", "access");
            return;
        }
        try
        {
            PostFileReply("restored-directory", requestId, [OpenDirectoryHandle(path)], [path], [directoryId]);
        }
        catch (Exception ex) when (IsHandleError(ex))
        {
            var missing = ex is FileNotFoundException or DirectoryNotFoundException;
            var message = missing
                ? "The folder was moved or is no longer at its saved location."
                : "Windows could not open the folder at its saved location.";
            PostFileReply("restored-directory", requestId, [], [], [], message,
                missing ? "missing" : ex is UnauthorizedAccessException ? "access" : "error");
        }
    }

    private void PickDirectory(Guid requestId, string? locatedPath, bool recovering)
    {
        try
        {
            if (!ready || importsPaused || !owner.IsLoaded || !EditorContent.IsEditorPage(core.Source))
                return;
            var dialog = new OpenFolderDialog
            {
                Title = recovering ? "Reselect Markdown folder" : "Add Markdown folder",
                AddToRecent = false
            };
            if (locatedPath != null && Directory.Exists(locatedPath))
                dialog.InitialDirectory = locatedPath;
            if (dialog.ShowDialog(owner) != true)
            {
                PostFileReply("picked-directory", requestId, [], [], []);
                return;
            }
            var path = RememberedFiles.NormalizeDirectory(dialog.FolderName);
            if (path == null)
                throw new InvalidOperationException();
            if (recovering && locatedPath != null && !string.Equals(path, locatedPath, StringComparison.Ordinal))
            {
                PostFileReply("picked-directory", requestId, [], [], [],
                    "Select the same folder, or use Add directory to add a different folder.", "different");
                return;
            }
            var handle = OpenDirectoryHandle(path);
            // Legacy handles have no native ID to match. Do not remember a replacement on their behalf.
            var directoryId = recovering && locatedPath == null ? Guid.Empty : rememberedDirectories.Add(path);
            PostFileReply("picked-directory", requestId, [handle], [path], [directoryId]);
        }
        catch (Exception ex) when (IsHandleError(ex))
        {
            PostFileReply("picked-directory", requestId, [], [], [], "Windows could not open the folder. Check that it exists and you have access.");
        }
        finally { pickerOpen = false; }
    }

    private void PickFiles(Guid requestId, string? locatedPath, bool locating, bool restoringWrite)
    {
        try
        {
            if (!ready || importsPaused || !owner.IsLoaded || !EditorContent.IsEditorPage(core.Source))
                return;
            var dialog = new OpenFileDialog
            {
                Title = restoringWrite ? "Reselect file for editing" : locating ? "Locate Markdown file" : "Open Markdown files",
                Filter = "Markdown and text (*.md;*.markdown;*.txt)|*.md;*.markdown;*.txt",
                CheckFileExists = true,
                Multiselect = !locating,
                AddToRecent = false,
            };
            if (locatedPath != null)
            {
                var directory = Path.GetDirectoryName(locatedPath);
                if (Directory.Exists(directory))
                    dialog.InitialDirectory = directory!;
                dialog.FileName = Path.GetFileName(locatedPath);
            }
            if (dialog.ShowDialog(owner) != true)
            {
                PostFileReply("picked-files", requestId, [], [], []);
                return;
            }
            var handles = new List<object>();
            var paths = new List<string>();
            var fileIds = new List<Guid>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var selection in dialog.FileNames)
            {
                var path = RememberedFiles.Normalize(selection, allowText: true);
                if (path == null || paths.Count >= LaunchBatch.MaxFiles || !seen.Add(path) || !File.Exists(path))
                    continue;
                if (restoringWrite && locatedPath != null && !string.Equals(path, locatedPath, StringComparison.Ordinal))
                {
                    PostFileReply("picked-files", requestId, [], [], [],
                        "Select the same file to restore write access. Use Open to select a different file.");
                    return;
                }
                try
                {
                    handles.Add(OpenHandle(path));
                    paths.Add(path);
                    if (restoringWrite && locatedPath == null)
                    {
                        var grant = Guid.NewGuid();
                        reselectedFiles.Add(grant, path);
                        fileIds.Add(grant);
                    }
                    else
                        fileIds.Add(remembered.Add(path));
                }
                catch (Exception ex) when (IsHandleError(ex)) { }
            }
            PostFileReply("picked-files", requestId, handles, paths, fileIds,
                paths.Count == 0 ? "The selected files could not be opened." : null);
        }
        catch (Exception ex) when (IsHandleError(ex))
        {
            PostFileReply("picked-files", requestId, [], [], [], "The Windows file picker could not be opened.");
        }
        finally { pickerOpen = false; }
    }

    private static bool IsHandleError(Exception ex) =>
        ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException or
            NotImplementedException or System.Runtime.InteropServices.COMException;

    private void DispatchNext()
    {
        if (!ready || importsPaused || inFlight != null || !waiting.TryPeek(out var batch) ||
            !EditorContent.IsEditorPage(core.Source))
            return;

        var handles = new List<object>();
        var paths = new List<string>();
        var fileIds = new List<Guid>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = batch.Skipped;
        foreach (var argument in batch.Paths)
        {
            try
            {
                var path = RememberedFiles.Normalize(argument, allowText: false);
                if (path == null)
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
                handles.Add(OpenHandle(path));
                paths.Add(path);
                fileIds.Add(remembered.Add(path));
            }
            catch (Exception ex) when (IsHandleError(ex))
            {
                skipped++;
            }
        }

        if (!EditorContent.IsEditorPage(core.Source))
            return;
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "import", id = batch.Id, paths, fileIds, skipped }), handles);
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
    internal event Action? EditorReady;
    internal event Action<bool>? ThemeChanged;
}
