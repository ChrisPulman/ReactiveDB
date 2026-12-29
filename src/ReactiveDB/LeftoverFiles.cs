// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Removes staged files that a terminated process left beside its database.</summary>
/// <remarks>
/// The caller owns the lock of the database. Every process that stages a checkpoint, a journal segment or a restored file holds this lock,
/// so a staged file with an exact generated name has no living owner. A backup does not hold the lock of its destination, and its staged
/// files have their own suffix.
/// </remarks>
internal static class LeftoverFiles
{
    /// <summary>Suffix of files that are staged under the lock of their database.</summary>
    internal const string Staged = ".tmp";

    /// <summary>Suffix of files that a backup stages without the lock of its destination.</summary>
    internal const string Backup = ".backup.tmp";

    /// <summary>Length of a generated identifier.</summary>
    private const int IdentifierLength = 32;

    /// <summary>Digits of a journal segment number.</summary>
    private const int SegmentDigits = 20;

    /// <summary>Characters of a generated identifier, which is always lowercase.</summary>
    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789abcdef");

    /// <summary>Finds staged files by name only. A link is never a staged file.</summary>
    private static readonly EnumerationOptions Files = new() { AttributesToSkip = FileAttributes.ReparsePoint };

    /// <summary>Removes the staged files of one database after it was recovered.</summary>
    /// <param name="path">Absolute checkpoint path.</param>
    /// <param name="published">Whether the checkpoint exists. A backup to an existing file cannot succeed, so its staged file has no use.</param>
    /// <param name="token">Stops before the next file.</param>
    internal static void Remove(string path, bool published, CancellationToken token)
    {
        var name = Path.GetFileName(path);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, $"*{Staged}", Files))
        {
            token.ThrowIfCancellationRequested();
            var candidate = Path.GetFileName(file.AsSpan());
            if (candidate.StartsWith(name, StringComparison.Ordinal)
                && (HasIdentifier(candidate[name.Length..], Staged) || (published && HasIdentifier(candidate[name.Length..], Backup))))
            {
                Discard(file);
            }
        }

        var journal = $"{path}.wal";
        if (!Directory.Exists(journal))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(journal, $"*{Staged}", Files))
        {
            token.ThrowIfCancellationRequested();
            if (IsSegment(Path.GetFileName(file.AsSpan())))
            {
                Discard(file);
            }
        }
    }

    /// <summary>Deletes a file that no process has open. A file in use, or one that this account cannot delete, stays.</summary>
    /// <param name="file">Staged file.</param>
    internal static void Discard(string file)
    {
        try
        {
            File.OpenHandle(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose).Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next open tries again. A leftover file does not change the recovered state.
        }
    }

    /// <summary>Checks for a separator, a generated identifier and a suffix.</summary>
    /// <param name="rest">Characters after the database or segment name.</param>
    /// <param name="suffix">Required ending.</param>
    /// <returns>Whether the engine generated this ending.</returns>
    private static bool HasIdentifier(ReadOnlySpan<char> rest, string suffix) =>
        rest.Length == 1 + IdentifierLength + suffix.Length
        && rest[0] == '.'
        && !rest.Slice(1, IdentifierLength).ContainsAnyExcept(Digits)
        && rest.EndsWith(suffix, StringComparison.Ordinal);

    /// <summary>Checks for the staged form of a journal segment name.</summary>
    /// <param name="name">File name in the journal directory.</param>
    /// <returns>Whether the engine generated this name.</returns>
    private static bool IsSegment(ReadOnlySpan<char> name)
    {
        const string extension = ".wal";
        return name.Length > SegmentDigits + extension.Length
            && !name[..SegmentDigits].ContainsAnyExceptInRange('0', '9')
            && name[SegmentDigits..].StartsWith(extension, StringComparison.Ordinal)
            && HasIdentifier(name[(SegmentDigits + extension.Length)..], Staged);
    }
}
