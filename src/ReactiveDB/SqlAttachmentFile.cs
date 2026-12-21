// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Opens attached database files within a host-granted directory.</summary>
internal static class SqlAttachmentFile
{
    /// <summary>Validates the checkpoint and recovery sidecars before opening an attachment.</summary>
    /// <param name="grant">Host directory grant.</param>
    /// <param name="path">Local checkpoint path.</param>
    /// <param name="readOnly">Whether an existing checkpoint is required.</param>
    /// <param name="token">Opening cancellation.</param>
    /// <returns>The owned database file.</returns>
    /// <exception cref="UnauthorizedAccessException">The host did not grant access.</exception>
    /// <exception cref="ArgumentException">Invalid extension.</exception>
    /// <exception cref="FileNotFoundException">Read-only database does not exist.</exception>
    internal static async ValueTask<DatabaseFile> OpenAsync(SqlFileAccess? grant, string path, bool readOnly, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (grant is null)
        {
            throw new UnauthorizedAccessException("Attachment file access has not been granted.");
        }

        ArgumentNullException.ThrowIfNull(path);
        var full = grant.Resolve(path);
        if (!string.Equals(Path.GetExtension(full), DatabaseFile.FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Attachments require a .dbrx file.", nameof(path));
        }

        _ = grant.Resolve($"{full}.lock");
        var journal = grant.Resolve($"{full}.wal");
        var exists = File.Exists(full);
        if (Directory.Exists(journal))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(journal))
            {
                token.ThrowIfCancellationRequested();
                _ = grant.Resolve(entry);
                exists |= entry.EndsWith(".wal", StringComparison.Ordinal) && File.Exists(entry);
            }
        }

        if (readOnly && !exists)
        {
            throw new FileNotFoundException("The read-only attachment does not exist.");
        }

        return await DatabaseFile.OpenAsync(full, new(), token).ConfigureAwait(false);
    }
}
