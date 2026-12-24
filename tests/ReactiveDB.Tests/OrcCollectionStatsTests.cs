// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.OrcMetadataFixture;

namespace ReactiveDB.Tests;

/// <summary>Checks collection length and Boolean bucket statistics from independent protobuf fields.</summary>
public sealed class OrcCollectionStatsTests
{
    /// <summary>The collection statistics field number.</summary>
    private const int CollectionField = 12;

    /// <summary>The Boolean bucket statistics field number.</summary>
    private const int BucketField = 5;

    /// <summary>The minimum child count.</summary>
    private const ulong Minimum = 1;

    /// <summary>The maximum child count.</summary>
    private const ulong Maximum = 2;

    /// <summary>The total child count.</summary>
    private const ulong Total = 3;

    /// <summary>The first repeated Boolean bucket count.</summary>
    private const ulong TrueCount = 7;

    /// <summary>The second bucket, which must not replace the first.</summary>
    private const ulong LaterCount = 9;

    /// <summary>Collection statistics preserve unsigned minimum, maximum and total values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollectionUnsignedValues()
    {
        const int maximumField = 2;
        const int totalField = 3;
        var metadata = Read(stats: Blob(CollectionField, [.. Int(1, Minimum), .. Int(maximumField, Maximum), .. Int(totalField, Total)]));
        var collection = metadata.Statistics[0].Collection!;
        await Assert.That(collection.Minimum).IsEqualTo((ulong?)Minimum);
        await Assert.That(collection.Maximum).IsEqualTo((ulong?)Maximum);
        await Assert.That(collection.Sum).IsEqualTo((ulong?)Total);
        var wide = Read(stats: Blob(CollectionField, Int(totalField, ulong.MaxValue))).Statistics[0].Collection!;
        await Assert.That(wide.Minimum).IsNull();
        await Assert.That(wide.Maximum).IsNull();
        await Assert.That(wide.Sum).IsEqualTo((ulong?)ulong.MaxValue);
    }

    /// <summary>Absent and empty collection statistics remain distinguishable from explicitly stored zero values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCollectionAndZeroValues()
    {
        await Assert.That(Read(stats: []).Statistics[0].Collection).IsNull();
        var empty = Read(stats: Blob(CollectionField, [])).Statistics[0].Collection!;
        await Assert.That(empty.Minimum).IsNull();
        await Assert.That(empty.Maximum).IsNull();
        await Assert.That(empty.Sum).IsNull();
        var zero = Read(stats: Blob(CollectionField, Int(1, 0))).Statistics[0].Collection!;
        await Assert.That(zero.Minimum).IsEqualTo((ulong?)0);
    }

    /// <summary>Both legal repeated-unsigned encodings expose the first Boolean bucket count.</summary>
    /// <param name="packed">Whether bucket counts use a packed length-delimited payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BooleanFirstBucket(bool packed)
    {
        var payload = packed ? Blob(1, [(byte)TrueCount, (byte)LaterCount]) : [.. Int(1, TrueCount), .. Int(1, LaterCount)];
        var statistics = Read(stats: Blob(BucketField, payload)).Statistics[0];
        await Assert.That(statistics.TrueCount).IsEqualTo((ulong?)TrueCount);
    }

    /// <summary>Missing, empty packed and explicit zero Boolean buckets preserve null-versus-zero semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndZeroBuckets()
    {
        await Assert.That(Read(stats: []).Statistics[0].TrueCount).IsNull();
        await Assert.That(Read(stats: Blob(BucketField, [])).Statistics[0].TrueCount).IsNull();
        await Assert.That(Read(stats: Blob(BucketField, Blob(1, []))).Statistics[0].TrueCount).IsNull();
        await Assert.That(Read(stats: Blob(BucketField, Int(1, 0))).Statistics[0].TrueCount).IsEqualTo((ulong?)0);
        await Assert.That(Read(stats: Blob(BucketField, Blob(1, [0]))).Statistics[0].TrueCount).IsEqualTo((ulong?)0);
    }

    /// <summary>Truncated packed varints are rejected instead of becoming a missing bucket count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TruncatedPackedBucketFails()
    {
        var stats = Blob(BucketField, Blob(1, [0x80]));
        await Assert.That(() => Read(stats: stats)).Throws<FormatException>();
    }
}
