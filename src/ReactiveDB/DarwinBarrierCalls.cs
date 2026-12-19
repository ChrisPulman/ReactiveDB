// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Flushes with fcntl(F_FULLFSYNC), because Darwin fsync(2) does not flush the drive write cache.</summary>
/// <param name="openFlags">Additional open flags, such as close-on-exec.</param>
internal sealed class DarwinBarrierCalls(int openFlags) : IStorageBarrierCalls
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IgnoresDirectoryError(int error) => false;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (nint Handle, int Error) Open(string path) => NativeMethods.OpenPosix(path, openFlags);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Succeeded, int Error) Flush(nint handle) => NativeMethods.SyncDarwin(handle);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Succeeded, int Error) Close(nint handle) => NativeMethods.ClosePosix(handle);
}
