// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Paged;

/// <summary>One running read of a page, shared by all its readers. The cache changes the state under its lock.</summary>
/// <param name="number">Physical page.</param>
[System.Diagnostics.DebuggerDisplay("Number = {Number}, Readers = {Readers}")]
internal sealed class PageLoad(long number) : IDisposable
{
    /// <summary>Stops the read after its last reader has left.</summary>
    private readonly CancellationTokenSource _cancellation = new();

    /// <summary>Gets the physical page.</summary>
    internal long Number { get; } = number;

    /// <summary>Gets or sets the number of waiting readers. Zero means that the read was abandoned.</summary>
    internal int Readers { get; set; } = 1;

    /// <summary>Gets the cancellation of the read.</summary>
    internal CancellationToken Token => _cancellation.Token;

    /// <summary>Gets the delivery to the readers that joined, or null while only the first reader waits.</summary>
    /// <remarks>These readers must not run on the thread that completes the read, because each would delay the next one.</remarks>
    internal TaskCompletionSource<(byte[] Data, Exception? Failure)>? Joined { get; private set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _cancellation.Dispose();

    /// <summary>Stops a read that nobody waits for.</summary>
    internal void Abandon()
    {
        _cancellation.Cancel();
        Dispose();
    }

    /// <summary>Adds a reader.</summary>
    /// <returns>Delivery of the page or the failure.</returns>
    internal Task<(byte[] Data, Exception? Failure)> Join()
    {
        Readers++;
        Joined ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
        return Joined.Task;
    }
}
