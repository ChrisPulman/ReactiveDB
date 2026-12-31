// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Remembers the leases of the results that a caller is reading, so that the caller never waits for its own memory.</summary>
/// <remarks>
/// A cursor enters its flow synchronously, in the execution context of its reader. A statement that the reader starts before it closes
/// the cursor finds the lease there. Unrelated callers do not see it.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("Depth = {Depth}")]
internal sealed class MemoryFlow
{
    /// <summary>Innermost open result of the caller.</summary>
    private static readonly AsyncLocal<MemoryFlow?> Current = new();

    /// <summary>Result of an asynchronous layer whose inner cursor provides the lease, or null for the flow of a reader.</summary>
    private readonly MemoryFlow? _target;

    /// <summary>Result that was open before. Closed results are taken out of the chain.</summary>
    private volatile MemoryFlow? _outer;

    /// <summary>Lease of the result, set by its first step.</summary>
    private volatile MemoryLease? _lease;

    /// <summary>Whether the result was closed.</summary>
    private volatile bool _closed;

    /// <summary>Initializes a new instance of the <see cref="MemoryFlow"/> class.</summary>
    /// <param name="outer">Result that was open before.</param>
    /// <param name="target">Result of the layer that this flow serves, or null.</param>
    private MemoryFlow(MemoryFlow? outer, MemoryFlow? target)
    {
        _outer = outer;
        _target = target;
    }

    /// <summary>Gets the number of results that this flow keeps alive, including its own.</summary>
    internal int Depth => 1 + (_outer?.Depth ?? 0);

    /// <summary>Opens a result in the context of the caller. The calling method must not be asynchronous.</summary>
    /// <returns>Flow that the cursor closes.</returns>
    internal static MemoryFlow Enter()
    {
        var outer = SkipClosed(Current.Value);

        // Results that overlap without nesting would otherwise keep every earlier one alive.
        for (var open = outer; open is not null; open = open._outer)
        {
            open._outer = SkipClosed(open._outer);
        }

        var flow = new MemoryFlow(outer, null);
        Current.Value = flow;
        return flow;
    }

    /// <summary>Finds a lease that the caller already holds.</summary>
    /// <returns>Joined lease, or null when the caller holds none.</returns>
    internal static MemoryLease? Join()
    {
        for (var flow = Current.Value; flow is not null; flow = flow._outer)
        {
            if (flow._lease is { } lease && lease.TryJoin())
            {
                return lease;
            }
        }

        return null;
    }

    /// <summary>Starts the first step of a layer in a context of its own, so that only its cursor provides the lease of this result.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="inner">Rows of the layer.</param>
    /// <returns>Pending step. The reader continues in the context of this result.</returns>
    internal ValueTask<bool> Relay<T>(IAsyncEnumerator<T> inner)
    {
        Current.Value = new(this, this);

        // The layers are asynchronous, so a failure is in the step and this method always continues.
        var step = inner.MoveNextAsync();
        Current.Value = this;
        return step;
    }

    /// <summary>Shows the lease to statements that the reader of this result starts, also when layers lie between them.</summary>
    /// <param name="lease">Lease of the statement.</param>
    internal void Use(MemoryLease lease)
    {
        _lease = lease;
        for (var flow = _outer; flow?._target is { } reader; flow = reader._outer)
        {
            reader._lease = lease;
        }
    }

    /// <summary>Marks the result as closed, so that later flows drop it.</summary>
    internal void Close() => _closed = true;

    /// <summary>Finds the innermost result that is still open.</summary>
    /// <param name="flow">First candidate.</param>
    /// <returns>Open result, or null.</returns>
    private static MemoryFlow? SkipClosed(MemoryFlow? flow)
    {
        while (flow is { _closed: true })
        {
            flow = flow._outer;
        }

        return flow;
    }
}
