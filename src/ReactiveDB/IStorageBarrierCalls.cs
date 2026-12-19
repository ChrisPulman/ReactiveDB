// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Platform system calls behind a <see cref="StorageBarrier"/>.</summary>
/// <remarks>Implementations capture the platform error immediately after each call and contain no recovery logic. An invalid handle is -1.</remarks>
internal interface IStorageBarrierCalls
{
    /// <summary>Determines whether a directory barrier error means the barrier is unsupported and may be skipped.</summary>
    /// <param name="error">Platform error from opening, flushing, or closing a directory.</param>
    /// <returns>Whether the error is ignored.</returns>
    bool IgnoresDirectoryError(int error);

    /// <summary>Opens an existing file or directory for flushing.</summary>
    /// <param name="path">Existing file or directory.</param>
    /// <returns>A raw handle owned by the caller, or -1, and the platform error captured after the call.</returns>
    (nint Handle, int Error) Open(string path);

    /// <summary>Flushes one open file or directory to stable storage.</summary>
    /// <param name="handle">Open handle.</param>
    /// <returns>Whether the platform reported success, and the platform error captured after the call.</returns>
    (bool Succeeded, int Error) Flush(nint handle);

    /// <summary>Closes a handle returned by <see cref="Open"/>.</summary>
    /// <param name="handle">Open handle.</param>
    /// <returns>Whether the platform reported success, and the platform error captured after the call.</returns>
    (bool Succeeded, int Error) Close(nint handle);
}
