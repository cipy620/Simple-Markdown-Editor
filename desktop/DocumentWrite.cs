using System;
using System.IO;
using System.Security.Cryptography;

namespace MDFileEditor;

internal static class DocumentWrite
{
    internal const int MaxEncodedLength = 24 * 1024 * 1024;

    internal static void Check(string path)
    {
        // Opening the existing file in write mode does not create or truncate it.
        using var file = Open(path);
        using var staged = Stage(path);
        staged.Dispose();
        File.Delete(staged.Name);
    }

    internal static string? Save(string path, string fingerprint, byte[] content)
    {
        using var original = Open(path);
        if (!Matches(original, fingerprint))
            return "conflict";
        using var staged = Stage(path);
        var temporary = staged.Name;
        try
        {
            staged.Write(content);
            staged.Flush(flushToDisk: true);
            staged.Dispose();
            // The first handle blocks ordinary writes; check again in case another editor replaced the path.
            using var current = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (!Matches(current, fingerprint))
                return "conflict";
            File.Replace(temporary, path, null);
            return null;
        }
        finally
        {
            staged.Dispose();
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static FileStream Open(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new UnauthorizedAccessException();
        return new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
    }

    private static FileStream Stage(string path) =>
        new(Path.Combine(Path.GetDirectoryName(path)!, $".md-editor-{Guid.NewGuid():N}.tmp"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None);

    private static bool Matches(Stream file, string fingerprint) =>
        Convert.ToHexString(SHA256.HashData(file)).Equals(fingerprint, StringComparison.OrdinalIgnoreCase);
}
