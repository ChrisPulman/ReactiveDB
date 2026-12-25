// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Replaces files without exposing partial content.</summary>
internal static class AtomicFile
{
    /// <summary>Buffer of a new file.</summary>
    private const int BufferSize = 1 << 16;

    /// <summary>Writes the content unless the file already holds it.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    internal static async Task<bool> WriteIfChangedAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var target = Resolve(path);
        if (new FileInfo(target) is { Exists: true } present && present.Length == content.Length)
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

        await ReplaceAsync(target, temporary => File.WriteAllBytesAsync(temporary, content, cancellationToken), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Replaces a file. An existing file stays as it is when the work fails or is canceled.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="write">Writes a temporary file, whose path it receives.</param>
    /// <param name="cancellationToken">Stops the work before the file is replaced.</param>
    /// <returns>Completion of the file.</returns>
    internal static async Task ReplaceAsync(string path, Func<string, Task> write, CancellationToken cancellationToken)
    {
        // The random name keeps two starting instances from sharing a temporary file.
        var target = Resolve(path);
        var temporary = $"{target}.{Path.GetRandomFileName()}.tmp";
        try
        {
            await write(temporary).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Replace(temporary, target);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Finds the file that a symbolic link leads to, because moving a file over the link would replace the link.</summary>
    /// <param name="path">File or link.</param>
    /// <returns>The file.</returns>
    internal static string Resolve(string path)
    {
        var link = new FileInfo(path);
        return link.LinkTarget is null ? path : link.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
    }

    /// <summary>Moves a complete temporary file to its place. The rights of a file that it replaces stay.</summary>
    /// <param name="temporary">Temporary file in the same folder.</param>
    /// <param name="target">Final path, which is not a link.</param>
    internal static void Replace(string temporary, string target)
    {
        if (File.Exists(target) && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
        }

        File.Move(temporary, target, overwrite: true);
    }

    /// <summary>Creates a file that nobody can read who cannot read another one, such as the copy of a private database.</summary>
    /// <param name="path">New file.</param>
    /// <param name="original">File with the rights, or null when there is none.</param>
    /// <returns>The open file.</returns>
    internal static FileStream CreateLike(string path, string? original)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = BufferSize, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows() && File.Exists(original))
        {
            options.UnixCreateMode = File.GetUnixFileMode(original) | UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new(path, options);
    }
}
