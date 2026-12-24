// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks borrowed input lifetimes, output ownership, and demand-driven joins.</summary>
public sealed class IntegerJoinLifetimeTests
{
    /// <summary>First distinct input key.</summary>
    private const int FirstKey = 17;

    /// <summary>Second distinct input key.</summary>
    private const int SecondKey = 29;

    /// <summary>Output batch size used to expose suspension points.</summary>
    private const int SingleMatch = 1;

    /// <summary>Stable distinct keys for borrowed-memory tests.</summary>
    private static readonly int[] DistinctKeys = [FirstKey, SecondKey];

    /// <summary>Duplicate keys for output ownership tests.</summary>
    private static readonly int[] DuplicateKeys = [FirstKey, FirstKey];

    /// <summary>Checks build keys are copied before their producer reuses all backing buffers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReusedBuildBuffersPreserveEarlierKeys()
    {
        await using var right = new ReusingSource();
        var left = IntegerJoinFixture.Stream(new IntegerBatch(DistinctKeys, null, null));
        var matches = new List<IntegerJoinMatch>();
        await foreach (var batch in left.JoinIntegersAsync(right, IntegerJoinKind.Inner, SingleMatch, CancellationToken.None))
        {
            matches.AddRange(batch.ToArray());
        }

        await Assert.That(matches.SequenceEqual(new[] { new IntegerJoinMatch(0, 0), new IntegerJoinMatch(1, 1) })).IsTrue();
        await Assert.That(right.Disposed).IsTrue();
    }

    /// <summary>Checks probe values, validity, and selection are consumed before requesting another batch.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReusedProbeBuffersPreserveLogicalRows()
    {
        await using var left = new ReusingSource();
        var right = IntegerJoinFixture.Stream(new IntegerBatch(DistinctKeys, null, null));
        var matches = new List<IntegerJoinMatch>();
        await foreach (var batch in left.JoinIntegersAsync(right, IntegerJoinKind.Inner, SingleMatch, CancellationToken.None))
        {
            matches.AddRange(batch.ToArray());
        }

        await Assert.That(matches.SequenceEqual(new[] { new IntegerJoinMatch(0, 0), new IntegerJoinMatch(1, 1) })).IsTrue();
        await Assert.That(left.Disposed).IsTrue();
    }

    /// <summary>Checks retained result memory remains stable after later moves and disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RetainedOutputBatchesOwnTheirMemory()
    {
        var left = IntegerJoinFixture.Stream(new IntegerBatch(DuplicateKeys, null, null));
        var right = IntegerJoinFixture.Stream(new IntegerBatch(DuplicateKeys, null, null));
        var retained = new List<ReadOnlyMemory<IntegerJoinMatch>>();
        await foreach (var batch in left.JoinIntegersAsync(right, IntegerJoinKind.Inner, SingleMatch, CancellationToken.None))
        {
            retained.Add(batch);
        }

        var expected = new[]
        {
            new IntegerJoinMatch(0, 0),
            new IntegerJoinMatch(0, 1),
            new IntegerJoinMatch(1, 0),
            new IntegerJoinMatch(1, 1),
        };
        await Assert.That(retained.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(retained[index].Length).IsEqualTo(SingleMatch);
            await Assert.That(retained[index].Span[0]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks a full output batch suspends without reading another probe batch and disposal closes inputs.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EarlyDisposalDoesNotReadAhead()
    {
        await using var left = new ReusingSource();
        await using var right = new ReusingSource();
        var cursor = left.JoinIntegersAsync(right, IntegerJoinKind.Inner, SingleMatch, CancellationToken.None).GetAsyncEnumerator();
        try
        {
            await Assert.That(left.Moves).IsEqualTo(0);
            await Assert.That(right.Moves).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            IntegerJoinMatch expected = new(0, 0);
            await Assert.That(cursor.Current.Span[0]).IsEqualTo(expected);
            await Assert.That(left.Moves).IsEqualTo(SingleMatch);
            await Assert.That(right.Disposed).IsTrue();
        }
        finally
        {
            await cursor.DisposeAsync();
        }

        await Assert.That(left.Moves).IsEqualTo(SingleMatch);
        await Assert.That(left.Disposed).IsTrue();
        await Assert.That(right.Disposed).IsTrue();
    }

    /// <summary>A producer that overwrites values, validity, and selection on every move.</summary>
    private sealed class ReusingSource : IAsyncEnumerable<IntegerBatch>, IAsyncEnumerator<IntegerBatch>
    {
        /// <summary>Number of physical slots shared by the two yielded batches.</summary>
        private const int SlotCount = 2;

        /// <summary>Shared value storage.</summary>
        private readonly int[] _values = new int[SlotCount];

        /// <summary>Shared physical validity storage.</summary>
        private readonly ulong[] _validity = new ulong[SingleMatch];

        /// <summary>Shared selection storage.</summary>
        private readonly int[] _selection = new int[SingleMatch];

        /// <inheritdoc />
        public IntegerBatch Current => new(_values, _validity, _selection);

        /// <summary>Gets the number of move requests.</summary>
        internal int Moves { get; private set; }

        /// <summary>Gets a value indicating whether the cursor has been disposed.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc />
        public IAsyncEnumerator<IntegerBatch> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

        /// <inheritdoc />
        public ValueTask<bool> MoveNextAsync()
        {
            var index = Moves++;
            Array.Clear(_values);
            Array.Clear(_validity);
            Array.Clear(_selection);
            if (index >= SlotCount)
            {
                return ValueTask.FromResult(false);
            }

            _values[index] = index == 0 ? FirstKey : SecondKey;
            _validity[0] = 1UL << index;
            _selection[0] = index;
            return ValueTask.FromResult(true);
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            Disposed = true;
            Array.Clear(_values);
            Array.Clear(_validity);
            Array.Clear(_selection);
            return ValueTask.CompletedTask;
        }
    }
}
