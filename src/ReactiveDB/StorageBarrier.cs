// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Forces staged file contents and directory entries to stable storage before a commit is acknowledged.</summary>
/// <param name="calls">Platform system calls.</param>
/// <remarks>Each barrier is attempted exactly once. A failure is never retried, because a repeated flush may succeed after the kernel has discarded the failed state.</remarks>
internal sealed class StorageBarrier(IStorageBarrierCalls calls)
{
    /// <summary>Linux O_CLOEXEC, identical on every supported architecture.</summary>
    private const int LinuxCloseOnExec = 0x80000;

    /// <summary>Darwin O_CLOEXEC.</summary>
    private const int DarwinCloseOnExec = 0x1000000;

    /// <summary>Raw value of an invalid handle on every platform.</summary>
    private const nint Invalid = -1;

    /// <summary>Gets the barrier for the current operating system.</summary>
    internal static StorageBarrier Platform { get; } = new(SelectCalls(
        OperatingSystem.IsWindows(),
        OperatingSystem.IsMacOS(),
        OperatingSystem.IsLinux(),
        OperatingSystem.IsAndroid(),
        OperatingSystem.IsIOS(),
        OperatingSystem.IsMacCatalyst()));

    /// <summary>Selects the system calls for a platform.</summary>
    /// <param name="windows">Whether the process runs on Windows.</param>
    /// <param name="macOS">Whether the process runs on macOS.</param>
    /// <param name="linux">Whether the process runs on Linux.</param>
    /// <param name="android">Whether the process runs on Android.</param>
    /// <param name="ios">Whether the process runs on iOS.</param>
    /// <param name="macCatalyst">Whether the process runs on Mac Catalyst.</param>
    /// <returns>The platform calls. Other POSIX systems use fsync(2) without close-on-exec.</returns>
    internal static IStorageBarrierCalls SelectCalls(bool windows, bool macOS, bool linux, bool android, bool ios, bool macCatalyst)
    {
        if (windows)
        {
            return new WindowsBarrierCalls();
        }

        if (macOS || ios || macCatalyst)
        {
            return new DarwinBarrierCalls(DarwinCloseOnExec);
        }

        return new PosixBarrierCalls(linux || android ? LinuxCloseOnExec : 0);
    }

    /// <summary>Flushes a closed, fully written file to stable storage.</summary>
    /// <param name="path">Unpublished staged file.</param>
    /// <exception cref="IOException">The platform reported a failed open, flush, or close.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncFile(string path) => Sync(path);

    /// <summary>Flushes the entries of a directory to stable storage after a create, rename, or delete.</summary>
    /// <param name="directory">Directory whose entries changed.</param>
    /// <exception cref="IOException">The platform reported a failed directory barrier, including a directory that cannot be opened for flushing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncDirectory(string directory) => Sync(directory);

    /// <summary>Durably publishes a closed, fully written staged file under its final name in the same directory.</summary>
    /// <param name="staged">Unpublished staged file.</param>
    /// <param name="destination">Final name in the same directory.</param>
    /// <param name="overwrite">Whether an existing destination is replaced.</param>
    /// <param name="token">Cancels publication before the file is renamed.</param>
    /// <exception cref="IOException">
    /// The staged file could not be flushed, so nothing was published; or the rename failed; or the directory barrier failed after the rename,
    /// so the destination is visible but its survival after power loss is indeterminate. No barrier is retried.
    /// </exception>
    internal void Publish(string staged, string destination, bool overwrite, CancellationToken token = default)
    {
        SyncFile(staged);
        FileReplacement.Move(staged, destination, overwrite, token);
        try
        {
            SyncDirectory(Path.GetDirectoryName(destination)!);
        }
        catch (IOException error)
        {
            throw new IOException($"'{destination}' was published, but the directory barrier failed, so it may not survive power loss. The outcome is indeterminate and was not retried.", error);
        }
    }

    /// <summary>Describes a failed barrier without retrying it.</summary>
    /// <param name="operation">Failed system call.</param>
    /// <param name="path">Affected path.</param>
    /// <param name="error">Reported platform error.</param>
    /// <returns>The exception to throw.</returns>
    private static IOException Failure(string operation, string path, int error) =>
        new($"ReactiveDB could not {operation} '{path}' while forcing it to stable storage (platform error {error}). The barrier was not retried.");

    /// <summary>Opens, flushes once, and closes one path.</summary>
    /// <param name="path">File or directory.</param>
    /// <exception cref="IOException">Any reported open, flush, or close failure.</exception>
    private void Sync(string path)
    {
        var (handle, openError) = calls.Open(path);
        if (handle == Invalid)
        {
            throw Failure("open", path, openError);
        }

        (bool Succeeded, int Error) flushed;
        (bool Succeeded, int Error) closed;
        try
        {
            flushed = calls.Flush(handle);
        }
        finally
        {
            closed = calls.Close(handle);
        }

        if (!flushed.Succeeded)
        {
            throw Failure("flush", path, flushed.Error);
        }

        if (!closed.Succeeded)
        {
            throw Failure("close", path, closed.Error);
        }
    }
}
