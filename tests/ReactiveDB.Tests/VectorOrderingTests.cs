// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Stable integer ordering differential and boundary tests.</summary>
public sealed class VectorOrderingTests
{
    /// <summary>Checks seeded encodings, selections, repeated keys, nulls and integer boundaries against scalar ordering with logical tie breakers.</summary>
    /// <param name="descending">Sort direction.</param>
    /// <param name="nullsFirst">Null placement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ScalarEquivalence(bool descending, bool nullsFirst)
    {
        foreach (var size in VectorFixture.Sizes)
        {
            foreach (var (_, batch) in VectorFixture.Integers(size, VectorFixture.Seed))
            {
                var expected = new int[batch.Count];
                for (var row = 0; row < expected.Length; row++)
                {
                    expected[row] = row;
                }

                Array.Sort(expected, (left, right) =>
                {
                    var leftValid = batch.TryRead(left, out var leftValue);
                    var rightValid = batch.TryRead(right, out var rightValue);
                    var nullOrder = (leftValid == nullsFirst).CompareTo(rightValid == nullsFirst);
                    var valueOrder = descending ? rightValue.CompareTo(leftValue) : leftValue.CompareTo(rightValue);
                    var order = nullOrder == 0 ? valueOrder : nullOrder;
                    return order == 0 ? left.CompareTo(right) : order;
                });
                for (var row = 0; row < expected.Length; row++)
                {
                    expected[row] = batch.Physical(expected[row]);
                }

                var actual = new int[batch.Count + 1];
                Array.Fill(actual, -1);
                var written = VectorOrdering.Sort(batch, descending, nullsFirst, actual, CancellationToken.None);
                await Assert.That(written).IsEqualTo(batch.Count);
                await Assert.That(actual.AsSpan(0, written).SequenceEqual(expected)).IsTrue();
                await Assert.That(actual[written]).IsEqualTo(-1);
                const int Halves = 2;
                int[] limits = [0, 1, batch.Count / Halves, batch.Count, int.MaxValue];
                foreach (var limit in limits)
                {
                    written = VectorOrdering.Top(batch, limit, descending, nullsFirst, actual, CancellationToken.None);
                    await Assert.That(written).IsEqualTo(Math.Min(limit, batch.Count));
                    await Assert.That(actual.AsSpan(0, written).SequenceEqual(expected.AsSpan(0, written))).IsTrue();
                }
            }
        }
    }

    /// <summary>Rejects invalid limits and output capacity, including through the full sort wrapper.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        const int Rows = 3;
        const int Limit = 2;
        var batch = new VectorBatch<long>(VectorColumns.Sequence(0, 1, Rows), null);
        await Assert.That(() => VectorOrdering.Top(batch, -1, false, false, new int[Rows], CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => VectorOrdering.Top(batch, Limit, false, false, new int[1], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => VectorOrdering.Sort(batch, false, false, new int[Limit], CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Cancellation is honored before work for empty, zero-limit and populated inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Cancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        const int BeyondChunk = 2049;
        foreach (var size in new[] { 0, 1, BeyondChunk })
        {
            var batch = new VectorBatch<long>(VectorColumns.Constant(1L, false, size), null);
            await Assert.That(() => VectorOrdering.Sort(batch, false, false, new int[size], source.Token)).Throws<OperationCanceledException>();
            await Assert.That(() => VectorOrdering.Top(batch, 0, false, false, [], source.Token)).Throws<OperationCanceledException>();
        }
    }
}
