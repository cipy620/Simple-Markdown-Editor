using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace MDFileEditor;

internal sealed class RememberedFiles
{
    private readonly string file;
    private readonly Dictionary<Guid, string> paths = new();
    private readonly Dictionary<string, Guid> ids = new(StringComparer.Ordinal);

    internal RememberedFiles(string profile, bool directories = false)
    {
        file = Path.Combine(profile, directories ? "remembered-directories.json" : "remembered-files.json");
        try
        {
            if (!File.Exists(file))
                return;
            using var stream = File.OpenRead(file);
            foreach (var (id, path) in JsonSerializer.Deserialize<Dictionary<Guid, string>>(stream) ?? [])
            {
                if (id != Guid.Empty && path != null &&
                    (directories ? NormalizeDirectory(path) : Normalize(path, allowText: true)) == path &&
                    ids.TryAdd(path, id))
                    paths.Add(id, path);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Remembered files: {0}", ex.Message);
        }
    }

    internal string? Find(Guid id) => paths.GetValueOrDefault(id);

    internal Guid Add(string path)
    {
        if (ids.TryGetValue(path, out var id))
            return id;
        id = Guid.NewGuid();
        ids.Add(path, id);
        paths.Add(id, path);
        Save();
        return id;
    }

    internal void Forget(Guid id)
    {
        if (paths.Remove(id, out var path))
        {
            ids.Remove(path);
            Save();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(paths));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not persist remembered files: {0}", ex.Message);
        }
    }

    internal static string? Normalize(string? argument, bool allowText)
    {
        var path = NormalizePath(argument);
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".md", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".markdown", StringComparison.OrdinalIgnoreCase) ||
               (allowText && string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase)) ? path : null;
    }

    internal static string? NormalizeDirectory(string? argument)
    {
        var path = NormalizePath(argument);
        return path == null ? null : Path.TrimEndingDirectorySeparator(path);
    }

    private static string? NormalizePath(string? argument)
    {
        if (string.IsNullOrEmpty(argument) || !Path.IsPathFullyQualified(argument) ||
            argument.StartsWith(@"\\?\", StringComparison.Ordinal) || argument.StartsWith(@"\\.\", StringComparison.Ordinal))
            return null;
        try
        {
            var path = Path.GetFullPath(argument);
            return path.AsSpan(Path.GetPathRoot(path)?.Length ?? 0).Contains(':') ? null : path;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
