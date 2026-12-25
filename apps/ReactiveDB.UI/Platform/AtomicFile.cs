// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Replaces files without exposing partial content.</summary>
internal static class AtomicFile
{
    /// <summary>Buffer of a new file.</summary>
    private const int BufferSize = 1 << 16;

    /// <summary>Rights of a file that only its owner can use.</summary>
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Rights of a folder that only its owner can use.</summary>
    private const UnixFileMode PrivateFolder = PrivateFile | UnixFileMode.UserExecute;

    /// <summary>Writes the content unless the file already holds it.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<bool> WriteIfChangedAsync(string path, byte[] content, CancellationToken cancellationToken) => WriteIfChangedAsync(path, content, false, cancellationToken);

    /// <summary>Writes a file of the profile, which other users of the computer cannot read. Its folder is created for this user only.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<bool> WritePrivateAsync(string path, byte[] content, CancellationToken cancellationToken) => WriteIfChangedAsync(path, content, true, cancellationToken);

    /// <summary>Replaces a file. An existing file stays as it is when the work fails or is canceled.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="write">Writes a temporary file, whose path it receives. The file is empty and has the rights of the one that it replaces.</param>
    /// <param name="cancellationToken">Stops the work before the file is replaced.</param>
    /// <returns>Completion of the file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ReplaceAsync(string path, Func<string, Task> write, CancellationToken cancellationToken) => ReplaceAsync(path, write, false, cancellationToken);

    /// <summary>Creates a folder of the profile, which other users of the computer cannot open. The profile of a Windows user is already closed to them.</summary>
    /// <param name="folder">Folder. One that exists keeps its rights.</param>
    internal static void CreatePrivateFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(folder);
        }
        else
        {
            _ = Directory.CreateDirectory(folder, PrivateFolder);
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
        CopyRights(target, temporary);
        File.Move(temporary, target, overwrite: true);
    }

    /// <summary>Gives a file the rights of another one. On Windows, files have the rights of their folder.</summary>
    /// <param name="original">File with the rights. Nothing happens when it does not exist.</param>
    /// <param name="path">File that receives them.</param>
    internal static void CopyRights(string original, string path)
    {
        if (File.Exists(original) && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, File.GetUnixFileMode(original));
        }
    }

    /// <summary>Creates a file that nobody can read who cannot read another one, such as the copy of a private database.</summary>
    /// <param name="path">New file.</param>
    /// <param name="original">File with the rights, or null when there is none.</param>
    /// <returns>The open file.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FileStream CreateLike(string path, string? original) => Create(path, original, false);

    /// <summary>Creates a file with the rights of another one.</summary>
    /// <param name="path">New file.</param>
    /// <param name="original">File with the rights, or null when there is none.</param>
    /// <param name="isPrivate">Whether only this user can read the file when there is no other one.</param>
    /// <returns>The open file.</returns>
    private static FileStream Create(string path, string? original, bool isPrivate)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = BufferSize, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows() && (isPrivate || File.Exists(original)))
        {
            options.UnixCreateMode = File.Exists(original) ? File.GetUnixFileMode(original) | PrivateFile : PrivateFile;
        }

        return new(path, options);
    }

    /// <summary>Writes the content unless the file already holds it.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="isPrivate">Whether only this user can read a new file and a new folder.</param>
    /// <param name="cancellationToken">Stops before the file is replaced.</param>
    /// <returns>Whether the file changed.</returns>
    private static async Task<bool> WriteIfChangedAsync(string path, byte[] content, bool isPrivate, CancellationToken cancellationToken)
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
            if (isPrivate)
            {
                CreatePrivateFolder(directory);
            }
            else
            {
                _ = Directory.CreateDirectory(directory);
            }
        }

        await ReplaceAsync(target, temporary => File.WriteAllBytesAsync(temporary, content, cancellationToken), isPrivate, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Replaces a file. An existing file stays as it is when the work fails or is canceled.</summary>
    /// <param name="path">The file. A symbolic link is kept and its target is replaced.</param>
    /// <param name="write">Writes a temporary file, whose path it receives.</param>
    /// <param name="isPrivate">Whether only this user can read a new file.</param>
    /// <param name="cancellationToken">Stops the work before the file is replaced.</param>
    /// <returns>Completion of the file.</returns>
    private static async Task ReplaceAsync(string path, Func<string, Task> write, bool isPrivate, CancellationToken cancellationToken)
    {
        // The random name keeps two starting instances from sharing a temporary file.
        var target = Resolve(path);
        var temporary = $"{target}.{Path.GetRandomFileName()}.tmp";
        try
        {
            // Nobody can read the content while it is written who cannot read the finished file.
            await Create(temporary, target, isPrivate).DisposeAsync().ConfigureAwait(false);
            await write(temporary).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Replace(temporary, target);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
