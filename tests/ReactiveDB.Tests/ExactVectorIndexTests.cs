// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact vector reference search.</summary>
public sealed class ExactVectorIndexTests
{
    /// <summary>Width and nearest tie count.</summary>
    private const int Dimension = 2;

    /// <summary>Mutation sentinel.</summary>
    private const int Mutation = 100;

    /// <summary>Limit beyond corpus size.</summary>
    private const int LargeLimit = 10;

    /// <summary>Undefined metric.</summary>
    private const VectorSearchMetric InvalidMetric = (VectorSearchMetric)99;

    /// <summary>Checks metric rankings, stable ties, filtering, and snapshots.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Rankings()
    {
        float[] original = [1, 0];
        var index = new ExactVectorIndex<string>([new("a", original), new("b", [0, 1]), new("c", [1, 0])], Dimension);
        original[0] = Mutation;
        foreach (var metric in Enum.GetValues<VectorSearchMetric>())
        {
            var result = index.Search([1, 0], Dimension, metric, static _ => true, CancellationToken.None);
            await Assert.That(result[0].Key).IsEqualTo("a");
            await Assert.That(result[1].Key).IsEqualTo("c");
            await Assert.That(result[0].Distance).IsEqualTo(metric == VectorSearchMetric.InnerProduct ? -1D : 0D);
        }

        await Assert.That(index.Search([1, 0], LargeLimit, VectorSearchMetric.Euclidean, static key => key == "b", CancellationToken.None)[0].Distance).IsEqualTo(Math.Sqrt(Dimension));
        await Assert.That(index.Search([1, 0], 1, VectorSearchMetric.Euclidean, static _ => false, CancellationToken.None).Length).IsEqualTo(0);
    }

    /// <summary>Rejects malformed inputs and observes cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Validation()
    {
        await Assert.That(static () => new ExactVectorIndex<string>(null!, Dimension)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ExactVectorIndex<string>([], 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new ExactVectorIndex<string>([new("a", null!)], Dimension)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ExactVectorIndex<string>([new(null!, [1, 0])], Dimension)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ExactVectorIndex<string>([new("a", [1])], Dimension)).Throws<ArgumentException>();
        await Assert.That(static () => new ExactVectorIndex<string>([new("a", [float.NaN, 0])], Dimension)).Throws<ArgumentException>();
        await Assert.That(static () => new ExactVectorIndex<string>([new("a", [1, 0]), new("a", [0, 1])], Dimension)).Throws<ArgumentException>();
        var index = new ExactVectorIndex<string>([new("zero", [0, 0]), new("one", [1, 0])], Dimension);
        await Assert.That(() => index.Search([1, 0], 0, VectorSearchMetric.Cosine, static _ => true, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search([1, 0], 1, InvalidMetric, static _ => true, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search([1, 0], 1, VectorSearchMetric.Cosine, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search([1, 0], 1, VectorSearchMetric.Cosine, static _ => true, new(true))).Throws<OperationCanceledException>();
        await Assert.That(() => index.Search([1, 0], 1, VectorSearchMetric.Cosine, static _ => true, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => index.Search([0, 0], 1, VectorSearchMetric.Cosine, static key => key == "one", CancellationToken.None)).Throws<ArgumentException>();
        using var source = new CancellationTokenSource();
        Func<string, bool> cancel = _ =>
        {
            source.Cancel();
            return true;
        };
        await Assert.That(() => index.Search([1, 0], 1, VectorSearchMetric.Euclidean, cancel, source.Token)).Throws<OperationCanceledException>();
    }
}
