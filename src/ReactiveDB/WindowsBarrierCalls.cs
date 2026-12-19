// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Flushes files and directories with FlushFileBuffers on a handle opened with GENERIC_WRITE and FILE_FLAG_BACKUP_SEMANTICS.</summary>
/// <remarks>A directory that cannot be opened for writing or whose file system rejects the flush fails the barrier; it is never skipped.</remarks>
internal sealed class WindowsBarrierCalls : IStorageBarrierCalls
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (nint Handle, int Error) Open(string path) => NativeMethods.OpenWindows(path);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Succeeded, int Error) Flush(nint handle) => NativeMethods.SyncWindows(handle);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (bool Succeeded, int Error) Close(nint handle) => NativeMethods.CloseWindows(handle);
}
