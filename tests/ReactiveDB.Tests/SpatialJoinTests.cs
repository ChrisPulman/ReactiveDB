// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks spatial candidate refinement and streaming.</summary>
public sealed class SpatialJoinTests
{
    /// <summary>Second coordinate.</summary>
    private const int Two = 2;

    /// <summary>Third key.</summary>
    private const int Three = 3;

    /// <summary>Separated coordinate.</summary>
    private const int Nine = 9;

    /// <summary>Outer coordinate.</summary>
    private const int Ten = 10;

    /// <summary>Interleaved scans must keep independent candidates and clear them for empty probes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IndependentEnumerators()
    {
        KeyValuePair<int, SpatialEnvelope>[] rows = [new(Two, new(1, 1, Two, Two)), new(1, new(0, 0, 1, 1))];
        var index = new SpatialEnvelopeIndex<int>(rows, CancellationToken.None);
        KeyValuePair<int, SpatialEnvelope>[] probes = [new(Three, new(0, 0, Two, Two)), new(Nine, new(Nine, Nine, Ten, Ten))];
        var pairs = SpatialJoin.Execute(probes, index, static (_, _) => true, CancellationToken.None);
        using var first = pairs.GetEnumerator();
        await Assert.That(first.MoveNext()).IsTrue();
        await Assert.That(first.Current).IsEqualTo((Three, 1));
        await Assert.That(pairs.Collect().Count).IsEqualTo(Two);
        await Assert.That(first.MoveNext()).IsTrue();
        await Assert.That(first.Current).IsEqualTo((Three, Two));
        await Assert.That(first.MoveNext()).IsFalse();
    }

    /// <summary>Checks scan equivalence, boundary contact and false positives.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MatchesScan()
    {
        KeyValuePair<int, SpatialEnvelope>[] rows = [new(Two, new(1, 1, Two, Two)), new(1, new(0, 0, 1, 1)), new(Three, new(Nine, Nine, Ten, Ten))];
        var index = new SpatialEnvelopeIndex<int>(rows, CancellationToken.None);
        var actual = SpatialJoin.Execute(rows, index, static (left, right) => left != right, CancellationToken.None).Collect();
        var expected = new List<(int, int)>();
        KeyValuePair<int, SpatialEnvelope>[] sorted = [rows[1], rows[0], rows[2]];
        foreach (var left in rows)
        {
            foreach (var right in sorted)
            {
                if (left.Value.Intersects(right.Value) && left.Key != right.Key)
                {
                    expected.Add((left.Key, right.Key));
                }
            }
        }

        await Assert.That(actual).IsEquivalentTo(expected);
        await Assert.That(actual.Count).IsEqualTo(Two);
        await Assert.That(SpatialJoin.Execute(Array.Empty<KeyValuePair<int, SpatialEnvelope>>(), index, static (_, _) => true, CancellationToken.None).Collect().Count).IsEqualTo(0);
        await Assert.That(SpatialJoin.Execute(rows, new SpatialEnvelopeIndex<int>([], CancellationToken.None), static (_, _) => true, CancellationToken.None).Collect().Count).IsEqualTo(0);
    }

    /// <summary>Checks arguments, lazy enumeration and cancellation during exact evaluation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Guards()
    {
        var index = new SpatialEnvelopeIndex<string>([new("a", default)], CancellationToken.None);
        KeyValuePair<string, SpatialEnvelope>[] rows = [new("a", default)];
        await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => SpatialJoin.Execute<string, string>(null!, index, static (_, _) => true, CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => SpatialJoin.Execute(rows, (SpatialEnvelopeIndex<string>)null!, static (_, _) => true, CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => SpatialJoin.Execute(rows, index, null!, CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => SpatialJoin.Execute(
                [new KeyValuePair<string, SpatialEnvelope>(null!, default)],
                index,
                static (_, _) => true,
                CancellationToken.None).Collect()));
        using var cancellation = new CancellationTokenSource();
        var result = SpatialJoin.Execute(
            rows,
            index,
            (_, _) =>
            {
                cancellation.Cancel();
                return true;
            },
            cancellation.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Task.Run(() => result.Collect()));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Task.Run(() => SpatialJoin.Execute(rows, index, static (_, _) => true, cancellation.Token).Collect()));
    }
}
