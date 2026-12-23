// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and demand-driven enumeration of indexed joins.</summary>
public sealed class SqlIndexedJoinCancellationTests
{
    /// <summary>Inner join kind.</summary>
    private const string Inner = "INNER";

    /// <summary>Second key.</summary>
    private const int SecondKey = 2;

    /// <summary>Third key.</summary>
    private const int ThirdKey = 3;

    /// <summary>Cancellation is observed before either input is read.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreCancelledDoesNotReadSources()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var left = new Probe<object>([1]);
        var right = new Probe<Row>([MakeRow(1)]);
        await using var iterator = Join(left, right, Inner, cancellation.Token).GetAsyncEnumerator();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await iterator.MoveNextAsync());
        await Assert.That(left.Reads).IsEqualTo(0);
        await Assert.That(right.Reads).IsEqualTo(0);
    }

    /// <summary>Cancellation interrupts an already buffered duplicate bucket.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationStopsDuplicateOutput()
    {
        using var cancellation = new CancellationTokenSource();
        var left = new Probe<object>([1, 1]);
        var right = new Probe<Row>([MakeRow(1), MakeRow(1), MakeRow(1)]);
        await using var iterator = Join(left, right, Inner, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await iterator.MoveNextAsync());
        await Assert.That(left.Reads).IsEqualTo(1);
    }

    /// <summary>Cancellation interrupts the buffered unmatched-right suffix.</summary>
    /// <param name="kind">Outer join kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task CancellationStopsUnmatchedRightDrain(string kind)
    {
        using var cancellation = new CancellationTokenSource();
        var left = new Probe<object>([]);
        var right = new Probe<Row>([MakeRow(null), MakeRow(SecondKey), MakeRow(ThirdKey)]);
        await using var iterator = Join(left, right, kind, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await iterator.MoveNextAsync());
    }

    /// <summary>Right-key cancellation stops construction and disposes its input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationDuringRightBuildDisposesSource()
    {
        using var cancellation = new CancellationTokenSource();
        var left = new Probe<object>([1]);
        var right = new Probe<Row>([MakeRow(1), MakeRow(SecondKey), MakeRow(ThirdKey)]);
        var query = SqlIndexedJoin.Execute(
            left,
            right,
            static value => value,
            row =>
            {
                cancellation.Cancel();
                return row["key"]!;
            },
            Inner,
            EqualityComparer<object>.Default,
            cancellation.Token);
        await using var iterator = query.GetAsyncEnumerator();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await iterator.MoveNextAsync());
        await Assert.That(right.Reads).IsEqualTo(1);
        await Assert.That(right.Disposals).IsEqualTo(1);
        await Assert.That(left.Reads).IsEqualTo(0);
    }

    /// <summary>Disposing after one output does not fetch another left row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyDisposeDoesNotReadAhead()
    {
        var left = new Probe<object>([1, SecondKey, ThirdKey]);
        var right = new Probe<Row>([MakeRow(1), MakeRow(1), MakeRow(SecondKey)]);
        var iterator = Join(left, right, Inner, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(left.Reads).IsEqualTo(1);
        await iterator.DisposeAsync();
        await Assert.That(left.Reads).IsEqualTo(1);
        await Assert.That(left.Disposals).IsEqualTo(1);
        await Assert.That(right.Disposals).IsEqualTo(1);
    }

    /// <summary>Releases the combined cancellation source on normal completion and early tail disposal.</summary>
    /// <param name="drain">Whether to request the end of the tail.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task LinkedCancellationDuringTail(bool drain)
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var left = new Probe<object>([]);
        var right = new Probe<Row>([MakeRow(1)]);
        await using var iterator = Join(left, right, "RIGHT", query.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        if (drain)
        {
            await Assert.That(await iterator.MoveNextAsync()).IsFalse();
        }
    }

    /// <summary>Creates a join over instrumented inputs.</summary>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <param name="kind">Join kind.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Joined pairs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<SqlJoinPair> Join(Probe<object> left, Probe<Row> right, string kind, CancellationToken token) =>
        SqlIndexedJoin.Execute(left, right, static value => value, static row => row["key"]!, kind, EqualityComparer<object>.Default, token);

    /// <summary>Creates a keyed row.</summary>
    /// <param name="key">Row key.</param>
    /// <returns>Row values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> MakeRow(object? key) => new() { ["key"] = key };

    /// <summary>Tracks source demand without observing cancellation.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="rows">Input values.</param>
    private sealed class Probe<T>(T[] rows) : IAsyncEnumerable<T>
    {
        /// <summary>Gets the number of move requests.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets the number of enumerator disposals.</summary>
        public int Disposals { get; private set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => new Enumerator(this, rows);

        /// <summary>Enumerates the supplied values while recording demand.</summary>
        /// <param name="owner">Owning probe.</param>
        /// <param name="values">Input values.</param>
        private sealed class Enumerator(Probe<T> owner, T[] values) : IAsyncEnumerator<T>
        {
            /// <summary>Current source position.</summary>
            private int _index = -1;

            /// <inheritdoc/>
            public T Current => values[_index];

            /// <inheritdoc/>
            public ValueTask<bool> MoveNextAsync()
            {
                owner.Reads++;
                _index++;
                return ValueTask.FromResult(_index < values.Length);
            }

            /// <inheritdoc/>
            public ValueTask DisposeAsync()
            {
                owner.Disposals++;
                return ValueTask.CompletedTask;
            }
        }
    }
}
