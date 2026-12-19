// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Flushes with FlushFileBuffers and skips directory flushing where the file system or permissions do not support it.</summary>
internal sealed class WindowsBarrierCalls : IStorageBarrierCalls
{
    /// <summary>ERROR_INVALID_FUNCTION, returned by file systems that cannot flush a directory.</summary>
    private const int InvalidFunction = 1;

    /// <summary>ERROR_ACCESS_DENIED, returned when the directory cannot be opened for writing.</summary>
    private const int AccessDenied = 5;

    /// <summary>ERROR_NOT_SUPPORTED, returned when the request is not supported.</summary>
    private const int NotSupported = 50;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IgnoresDirectoryError(int error) => error is InvalidFunction or AccessDenied or NotSupported;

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
