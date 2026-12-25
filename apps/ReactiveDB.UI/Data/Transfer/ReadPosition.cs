// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Tells how far a file was read. The reader writes it and the progress display reads it.</summary>
internal sealed class ReadPosition
{
    /// <summary>Bytes that were read.</summary>
    private long _bytes;

    /// <summary>Bytes of files that were read completely.</summary>
    private long _earlier;

    /// <summary>Gets the size of all files, or zero when it is not known.</summary>
    internal long Total { get; init; }

    /// <summary>Gets the bytes that were read.</summary>
    internal long Bytes => Interlocked.Read(ref _bytes);

    /// <summary>Remembers the position in the current file.</summary>
    /// <param name="bytes">Bytes read from the current file.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void MoveTo(long bytes) => _ = Interlocked.Exchange(ref _bytes, _earlier + bytes);

    /// <summary>Starts the next file.</summary>
    /// <param name="size">Size of the completed file.</param>
    internal void Complete(long size)
    {
        _earlier += size;
        MoveTo(0);
    }
}
