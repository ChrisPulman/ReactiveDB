// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Replaces files without exposing partial content.</summary>
internal static class AtomicFile
{
    /// <summary>Buffer of a new file.</summary>
    private const int BufferSize = 1 << 16;

    /// <summary>Attempts to move a file while another program holds it.</summary>
    private const int Attempts = 40;

    /// <summary>Rights of a file that only its owner can use.</summary>
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Rights of a folder that only its owner can use.</summary>
    private const UnixFileMode PrivateFolder = PrivateFile | UnixFileMode.UserExecute;

    /// <summary>Time between two attempts.</summary>
    private static readonly TimeSpan AttemptInterval = TimeSpan.FromMilliseconds(50);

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

    /// <summary>Moves a complete temporary file to its place and waits a moment for programs that hold one of the files.</summary>
    /// <param name="temporary">Temporary file in the same folder.</param>
    /// <param name="target">Final path, which is not a link.</param>
    /// <returns>Completion of the move.</returns>
    /// <exception cref="IOException">Another program keeps the file open.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task MoveAsync(string temporary, string target) => MoveAsync(temporary, target, Replace);

    /// <summary>Moves a file or folder and waits a moment for programs that hold it. Virus scanners read every new file, and Windows refuses to move it meanwhile.</summary>
    /// <param name="temporary">Present path.</param>
    /// <param name="target">Final path.</param>
    /// <param name="move">Moves from the first path to the second one.</param>
    /// <returns>Completion of the move.</returns>
    /// <exception cref="IOException">Another program keeps the file open.</exception>
    internal static async Task MoveAsync(string temporary, string target, Action<string, string> move)
    {
        using var timer = new PeriodicTimer(AttemptInterval);
        var attempt = 0;
        while (true)
        {
            attempt++;
            try
            {
                move(temporary, target);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The program may have closed the file since the attempt, so one more is worthwhile even when nothing holds it now.
                var isHeld = IsHeld(target) || IsHeld(temporary);
                if (attempt == Attempts && isHeld)
                {
                    throw new IOException($"'{Path.GetFileName(target)}' cannot be written, because another program has it open. Close it there, then try again.", error);
                }

                if (attempt > 1 && !isHeld)
                {
                    throw;
                }
            }

            _ = await timer.WaitForNextTickAsync().ConfigureAwait(false);
        }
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

    /// <summary>Reports whether a program has a file, or a file in a folder, open.</summary>
    /// <param name="path">File or folder, which may not exist.</param>
    /// <returns>Whether it is open.</returns>
    private static bool IsHeld(string path)
    {
        if (Directory.Exists(path))
        {
            return Array.Exists(Directory.GetFiles(path, "*", SearchOption.AllDirectories), IsHeld);
        }

        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error is IOException && File.Exists(path);
        }
    }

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
            await MoveAsync(temporary, target).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
