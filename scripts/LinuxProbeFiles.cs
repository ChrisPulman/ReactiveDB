// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Owned scratch-file operations used by the Linux publication barrier probe.</summary>
internal static class LinuxProbeFiles
{
    /// <summary>Lists every entry left by a failed run, before cleanup, so pruning and staging state can be inspected.</summary>
    /// <param name="root">Owned probe directory.</param>
    /// <returns>Completion of console output.</returns>
    internal static async Task ReportInventoryAsync(string root)
    {
        var entries = new List<string>();
        foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, entry);
            entries.Add(Directory.Exists(entry) ? $"{relative}/" : $"{relative} ({new FileInfo(entry).Length} bytes, {Label(entry)})");
        }

        entries.Sort(StringComparer.Ordinal);
        await Console.Out.WriteLineAsync("  remaining before cleanup:");
        foreach (var entry in entries)
        {
            await Console.Out.WriteLineAsync($"    {entry}");
        }
    }

    /// <summary>Reads the label of a probe payload so an inventory shows which version a name holds.</summary>
    /// <param name="path">Probe file.</param>
    /// <returns>Payload label, or "unlabelled".</returns>
    internal static string Label(string path)
    {
        var content = File.ReadAllBytes(path);
        if (content.Length <= SHA256.HashSizeInBytes)
        {
            return "unlabelled";
        }

        var body = Encoding.UTF8.GetString(content, SHA256.HashSizeInBytes, content.Length - SHA256.HashSizeInBytes);
        var separator = body.IndexOf(':', StringComparison.Ordinal);
        return separator > 0 ? body[..separator] : "unlabelled";
    }

    /// <summary>Requires a file to hold exactly the expected bytes.</summary>
    /// <param name="path">File to read.</param>
    /// <param name="expected">Expected content.</param>
    /// <param name="message">Failure description.</param>
    /// <exception cref="IOException">Content differs.</exception>
    internal static void Require(string path, byte[] expected, string message)
    {
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
        {
            throw new IOException($"FAIL: {message}.");
        }
    }

    /// <summary>Writes a unique sibling, forces its data with fsync, then publishes it with File.Move.</summary>
    /// <param name="destination">Published name.</param>
    /// <param name="payload">Content.</param>
    /// <param name="overwrite">Whether File.Move may replace an existing name.</param>
    internal static void Stage(string destination, byte[] payload, bool overwrite)
    {
        var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            WriteFlushed(temporary, payload);
            File.Move(temporary, destination, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Creates a new file and forces its data with one direct fsync before any rename.</summary>
    /// <param name="path">New file.</param>
    /// <param name="payload">Content.</param>
    /// <exception cref="IOException">fsync failed; nothing was published and nothing is retried.</exception>
    /// <remarks>FileStream.Flush(true) is not used: it ignores EINVAL, EROFS and ENOTSUP, and .NET 10 was observed to ignore EIO.</remarks>
    internal static void WriteFlushed(string path, byte[] payload)
    {
        const int BufferSize = 4096;
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize);
        stream.Write(payload);
        stream.Flush();
        var errno = LinuxDirectoryBarrier.SyncFile(stream.SafeFileHandle);
        if (errno == 0)
        {
            return;
        }

        var kind = LinuxDirectoryBarrier.IsUnsupported(errno) ? "UNSUPPORTED" : "FAIL";
        throw new IOException($"{kind}: fsync failed with errno {errno} ({Marshal.GetPInvokeErrorMessage(errno)}) on staged data before rename. Nothing was published. No retry was attempted.");
    }

    /// <summary>Creates distinguishable content prefixed by its SHA-256 digest.</summary>
    /// <param name="label">Content label.</param>
    /// <returns>Digest followed by the labelled body.</returns>
    internal static byte[] Payload(string label)
    {
        var body = Encoding.UTF8.GetBytes($"{label}:{Guid.NewGuid():N}");
        return [.. SHA256.HashData(body), .. body];
    }

    /// <summary>Confirms the published namespace state from a fresh read.</summary>
    /// <param name="root">Owned probe directory.</param>
    /// <param name="checkpoint">Published checkpoint.</param>
    /// <param name="expected">Replacement content.</param>
    /// <param name="journal">Journal directory that must be empty.</param>
    /// <exception cref="IOException">Content or namespace state differs.</exception>
    internal static void Verify(string root, string checkpoint, byte[] expected, string journal)
    {
        var actual = File.ReadAllBytes(checkpoint);
        var digest = SHA256.HashData(actual.AsSpan(SHA256.HashSizeInBytes));
        if (!actual.AsSpan().SequenceEqual(expected) || !digest.AsSpan().SequenceEqual(actual.AsSpan(0, SHA256.HashSizeInBytes)))
        {
            throw new IOException("FAIL: checkpoint readback differs from the replacement payload.");
        }

        using var entries = Directory.EnumerateFileSystemEntries(journal).GetEnumerator();
        using var staging = Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).GetEnumerator();
        if (entries.MoveNext() || staging.MoveNext())
        {
            throw new IOException("FAIL: unexpected journal or staging entries remain.");
        }
    }
}
