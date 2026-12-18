// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Deterministic graph recall checks.</summary>
public sealed class ApproximateVectorGraphTests
{
    /// <summary>Undefined metric.</summary>
    private const VectorSearchMetric InvalidMetric = (VectorSearchMetric)99;

    /// <summary>Fixture parameter 100.</summary>
    private const int Value100 = 100;

    /// <summary>Fixture parameter 64.</summary>
    private const int Value64 = 64;

    /// <summary>Fixture parameter 16.</summary>
    private const int Value16 = 16;

    /// <summary>Fixture parameter 8.</summary>
    private const int Value8 = 8;

    /// <summary>Fixture parameter 5.</summary>
    private const int Value5 = 5;

    /// <summary>Fixture parameter 4.</summary>
    private const int Value4 = 4;

    /// <summary>Fixture parameter 3.</summary>
    private const int Value3 = 3;

    /// <summary>Fixture parameter 2.</summary>
    private const int Value2 = 2;

    /// <summary>Checks full breadth against the exact baseline for every metric.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FullBreadthRecall()
    {
        KeyValuePair<int, float[]>[] entries = [new(0, [1, 0]), new(1, [0, 1]), new(Value2, [1, 1])];
        foreach (var metric in Enum.GetValues<VectorSearchMetric>())
        {
            var graph = new ApproximateVectorGraph<int>(entries, Value2, Value2, metric, 0, CancellationToken.None);
            var exact = new ExactVectorIndex<int>(entries, Value2);
            var expected = exact.Search([1, 0], Value2, metric, static _ => true, CancellationToken.None);
            var actual = graph.Search([1, 0], Value2, Value3, CancellationToken.None);
            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var hit = 0; hit < expected.Length; hit++)
            {
                await Assert.That(actual[hit].Key).IsEqualTo(expected[hit].Key);
            }

            await Assert.That(graph.Search([1, 0], Value2, 1, CancellationToken.None).Length).IsEqualTo(1);
        }
    }

    /// <summary>Checks disconnected clusters, empty input and argument guards.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ValidationAndConnectivity()
    {
        KeyValuePair<int, float[]>[] entries = [new(0, [1, 0]), new(1, [1, 0]), new(Value2, [Value100, 1]), new(Value3, [Value100, 1])];
        var graph = new ApproximateVectorGraph<int>(entries, Value2, 1, VectorSearchMetric.Euclidean, -1, CancellationToken.None);
        await Assert.That(graph.Search([1, 0], Value4, Value4, CancellationToken.None).Length).IsEqualTo(Value4);
        await Assert.That(graph.Search([1, 0], Value4, Value4, CancellationToken.None)[0].Key).IsEqualTo(0);
        var empty = new ApproximateVectorGraph<int>([], Value2, 1, VectorSearchMetric.Euclidean, 0, CancellationToken.None);
        await Assert.That(empty.Search([1, 0], 1, 1, CancellationToken.None).Length).IsEqualTo(0);
        await Assert.That(() => graph.Search(null!, 1, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => graph.Search([1, 0], 0, 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => graph.Search([1, 0], 1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => graph.Search([1, 0], 1, 1, new(true))).Throws<OperationCanceledException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>(null!, Value2, 1, VectorSearchMetric.Euclidean, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>([], Value2, 0, VectorSearchMetric.Euclidean, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>([], Value2, 1, InvalidMetric, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>([], Value2, 1, VectorSearchMetric.Euclidean, 0, new(true))).Throws<OperationCanceledException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>([new(0, null!)], Value2, 1, VectorSearchMetric.Euclidean, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApproximateVectorGraph<int>([new(0, [0, 0])], Value2, 1, VectorSearchMetric.Cosine, 0, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Validates query dimensions and preserves snapshot ownership with an oversized budget.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GraphOwnsInputAndValidatesQuery()
    {
        float[] source = [1, 0];
        var graph = new ApproximateVectorGraph<int>([new(0, source)], Value2, 1, VectorSearchMetric.Euclidean, 0, CancellationToken.None);
        source[0] = float.NaN;
        var hits = graph.Search([1, 0], 1, int.MaxValue, CancellationToken.None);
        await Assert.That(hits[0].Distance).IsEqualTo(0D);
        await Assert.That(() => graph.Search([1], 1, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => graph.Search([1, float.NaN], 1, 1, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Requires perfect recall on the documented bounded fixture.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FixtureRecall()
    {
        const int count = 256;
        const int limit = Value5;
        var entries = new KeyValuePair<int, float[]>[count];
        for (var index = 0; index < count; index++)
        {
            entries[index] = new(index, [index + 1, 1]);
        }

        var graph = new ApproximateVectorGraph<int>(entries, Value2, Value8, VectorSearchMetric.Euclidean, 0, CancellationToken.None);
        var exact = new ExactVectorIndex<int>(entries, Value2);
        var expected = exact.Search([Value16, 1], limit, VectorSearchMetric.Euclidean, static _ => true, CancellationToken.None);
        var actual = graph.Search([Value16, 1], limit, Value64, CancellationToken.None);
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var hit = 0; hit < expected.Length; hit++)
        {
            await Assert.That(actual[hit].Key).IsEqualTo(expected[hit].Key);
        }
    }
}
