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
    internal static StorageBarrier Platform { get; } = Select(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), OperatingSystem.IsLinux());

    /// <summary>Selects the system calls for a platform.</summary>
    /// <param name="windows">Whether the process runs on Windows.</param>
    /// <param name="macOS">Whether the process runs on macOS.</param>
    /// <param name="linux">Whether the process runs on Linux.</param>
    /// <returns>A barrier bound to the platform calls. Other POSIX systems use fsync(2) without close-on-exec.</returns>
    internal static StorageBarrier Select(bool windows, bool macOS, bool linux)
    {
        if (windows)
        {
            return new(new WindowsBarrierCalls());
        }

        if (macOS)
        {
            return new(new DarwinBarrierCalls(DarwinCloseOnExec));
        }

        return new(new PosixBarrierCalls(linux ? LinuxCloseOnExec : 0));
    }

    /// <summary>Flushes a closed, fully written file to stable storage.</summary>
    /// <param name="path">Unpublished staged file.</param>
    /// <exception cref="IOException">The platform reported a failed open, flush, or close.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncFile(string path) => Sync(path, directory: false);

    /// <summary>Flushes the entries of a directory to stable storage after a create, rename, or delete.</summary>
    /// <param name="directory">Directory whose entries changed.</param>
    /// <exception cref="IOException">The platform reported a failed directory barrier.</exception>
    /// <remarks>Windows directory flushing is best effort: unsupported or denied directory flushes are skipped. POSIX failures always throw.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncDirectory(string directory) => Sync(directory, directory: true);

    /// <summary>Describes a failed barrier without retrying it.</summary>
    /// <param name="operation">Failed system call.</param>
    /// <param name="path">Affected path.</param>
    /// <param name="error">Reported platform error.</param>
    /// <returns>The exception to throw.</returns>
    private static IOException Failure(string operation, string path, int error) =>
        new($"ReactiveDB could not {operation} '{path}' while forcing it to stable storage (platform error {error}). The barrier was not retried.");

    /// <summary>Opens, flushes once, and closes one path.</summary>
    /// <param name="path">File or directory.</param>
    /// <param name="directory">Whether the path is a directory, whose unsupported barrier errors the platform may ignore.</param>
    private void Sync(string path, bool directory)
    {
        var (handle, openError) = calls.Open(path);
        if (handle == Invalid)
        {
            Check("open", path, openError, directory);
            return;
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
            Check("flush", path, flushed.Error, directory);
        }

        if (!closed.Succeeded)
        {
            Check("close", path, closed.Error, directory);
        }
    }

    /// <summary>Throws unless the platform reports a directory barrier error as unsupported.</summary>
    /// <param name="operation">Failed system call.</param>
    /// <param name="path">Affected path.</param>
    /// <param name="error">Reported platform error.</param>
    /// <param name="directory">Whether the path is a directory.</param>
    /// <exception cref="IOException">The error is a barrier failure.</exception>
    private void Check(string operation, string path, int error, bool directory)
    {
        if (!directory || !calls.IgnoresDirectoryError(error))
        {
            throw Failure(operation, path, error);
        }
    }
}
