// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the managed envelope hierarchy against an independent scan.</summary>
[System.Diagnostics.DebuggerDisplay("Envelope index tests")]
public sealed class SpatialEnvelopeIndexTests
{
    /// <summary>Second key.</summary>
    private const int Two = 2;

    /// <summary>Checks packing, boundary contacts, empty searches and snapshot ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MatchesScan()
    {
        const int size = 101;
        var source = new KeyValuePair<int, SpatialEnvelope>[size];
        for (var i = 0; i < size; i++)
        {
            source[i] = new(i, new(i, i, i + 1, i + 1));
        }

        var index = new SpatialEnvelopeIndex<int>(source, CancellationToken.None);
        await Assert.That(index.Count).IsEqualTo(size);
        for (var i = -1; i <= size; i++)
        {
            var query = new SpatialEnvelope(i, i, i, i);
            var expected = new List<int>();
            foreach (var pair in source)
            {
                if (pair.Value.MinX <= i && pair.Value.MaxX >= i && pair.Value.MinY <= i && pair.Value.MaxY >= i)
                {
                    expected.Add(pair.Key);
                }
            }

            await Assert.That(index.Search(query, CancellationToken.None).SequenceEqual(expected)).IsTrue();
        }

        var origin = default(SpatialEnvelope);
        await Assert.That(origin.Intersects(new(-1, 1, 1, 1))).IsFalse();
        await Assert.That(origin.Intersects(new(-1, -1, 1, -1))).IsFalse();
        var empty = new SpatialEnvelopeIndex<int>([], CancellationToken.None);
        await Assert.That(empty.Search(default, CancellationToken.None).Count).IsEqualTo(0);
        var identical = new SpatialEnvelopeIndex<int>([new(1, default), new(Two, default)], CancellationToken.None);
        await Assert.That(identical.Search(default, CancellationToken.None).SequenceEqual(Enumerable.Range(1, Two))).IsTrue();
    }

    /// <summary>Rejects invalid coordinates, keys, sources and cancelled operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesInputs()
    {
        await Assert.That(static () => new SpatialEnvelope(1, 0, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SpatialEnvelope(0, 1, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new SpatialEnvelope(double.NaN, 0, 0, 0)).Throws<ArgumentException>();
        await Assert.That(static () => new SpatialEnvelope(0, double.NaN, 0, 0)).Throws<ArgumentException>();
        await Assert.That(static () => new SpatialEnvelope(0, 0, double.PositiveInfinity, 0)).Throws<ArgumentException>();
        await Assert.That(static () => new SpatialEnvelope(0, 0, 0, double.PositiveInfinity)).Throws<ArgumentException>();
        await Assert.That(static () => new SpatialEnvelopeIndex<int>(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SpatialEnvelopeIndex<string>([new(null!, default)], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SpatialEnvelopeIndex<int>([new(1, default), new(1, default)], CancellationToken.None)).Throws<ArgumentException>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => new SpatialEnvelopeIndex<int>([], cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => new SpatialEnvelopeIndex<int>([new(1, default)], cancelled.Token)).Throws<OperationCanceledException>();
        var index = new SpatialEnvelopeIndex<int>([], CancellationToken.None);
        await Assert.That(() => index.Search(default, cancelled.Token)).Throws<OperationCanceledException>();
    }
}
