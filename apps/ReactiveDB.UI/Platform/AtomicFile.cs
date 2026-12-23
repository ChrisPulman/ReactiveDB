// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Replaces small files without exposing partial content.</summary>
internal static class AtomicFile
{
    /// <summary>Writes the content unless the file already holds it.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    internal static async Task<bool> WriteIfChangedAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var link = new FileInfo(path);
        var target = link.LinkTarget is null ? path : link.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
        var exists = File.Exists(target);
        if (exists && new FileInfo(target).Length == content.Length)
        {
            var current = await File.ReadAllBytesAsync(target, cancellationToken).ConfigureAwait(false);
            if (content.AsSpan().SequenceEqual(current))
            {
                return false;
            }
        }

        if (Path.GetDirectoryName(target) is { Length: > 0 } directory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        // The random name keeps two starting instances from sharing a temporary file.
        var temporary = $"{target}.{Path.GetRandomFileName()}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
            if (exists && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        return true;
    }
}
