// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed bounded joins against a logical nested-loop reference.</summary>
public sealed class VectorHashJoinTests
{
    /// <summary>Repeated matching key.</summary>
    private const long MatchKey = 7;

    /// <summary>Replacement key used to check snapshot ownership.</summary>
    private const long ChangedKey = 9;

    /// <summary>Rows in a duplicate cancellation fixture.</summary>
    private const int DuplicateRows = 3;

    /// <summary>Rows in a constant or sequence encoding.</summary>
    private const int EncodedRows = 4;

    /// <summary>Number of matches in the ownership fixture.</summary>
    private const int PairCount = 2;

    /// <summary>Flat keys with duplicate and extreme values.</summary>
    private static readonly long[] FlatKeys = [long.MinValue, MatchKey, MatchKey, long.MaxValue, 0];

    /// <summary>Keys with nulls between matches.</summary>
    private static readonly long[] MaskedKeys = [MatchKey, 0, MatchKey, long.MaxValue];

    /// <summary>Validity for the first and third physical row.</summary>
    private static readonly ulong[] Validity = [5];

    /// <summary>Dictionary entries.</summary>
    private static readonly long[] Entries = [MatchKey, long.MinValue];

    /// <summary>Dictionary row codes.</summary>
    private static readonly int[] Codes = [0, 1, 0, 1];

    /// <summary>A repeated selection.</summary>
    private static readonly int[] Selection = [2, 1, 2];

    /// <summary>Output boundaries within, at and beyond duplicate groups.</summary>
    private static readonly int[] Capacities = [1, 2, 3, 16, 17];

    /// <summary>Every supported encoding and empty input.</summary>
    private static readonly VectorBatch<long>[] Batches =
    [
        default,
        new(VectorColumns.Flat<long>(FlatKeys, null), null),
        new(VectorColumns.Flat<long>(MaskedKeys, Validity), null),
        new(VectorColumns.Dictionary<long>(Entries, Codes, null), Selection),
        new(VectorColumns.Constant(MatchKey, false, EncodedRows), null),
        new(VectorColumns.Constant(MatchKey, true, EncodedRows), null),
        new(VectorColumns.Sequence(-1, 1, EncodedRows), null),
    ];

    /// <summary>All encodings, selections, nulls, duplicate groups and output boundaries agree.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Differential()
    {
        foreach (var build in Batches)
        {
            foreach (var probe in Batches)
            {
                var expected = Reference(build, probe);
                foreach (var capacity in Capacities)
                {
                    var join = new VectorHashJoin(build, probe, CancellationToken.None);
                    var output = new VectorJoinMatch[capacity];
                    var actual = new List<VectorJoinMatch>();
                    int count;
                    while ((count = join.Read(output, CancellationToken.None)) != 0)
                    {
                        for (var index = 0; index < count; index++)
                        {
                            actual.Add(output[index]);
                        }
                    }

                    await Assert.That(actual.SequenceEqual(expected)).IsTrue();
                    await Assert.That(join.Read(output, CancellationToken.None)).IsEqualTo(0);
                }
            }
        }
    }

    /// <summary>Pre-cancelled build and probe fail; a cancelled read does not advance the cursor.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationAndValidation()
    {
        var batch = new VectorBatch<long>(VectorColumns.Constant(MatchKey, false, DuplicateRows), null);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => new VectorHashJoin(batch, batch, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => new VectorHashJoin(default, default, cancellation.Token)).Throws<OperationCanceledException>();
        var join = new VectorHashJoin(batch, batch, CancellationToken.None);
        var output = new VectorJoinMatch[1];
        await Assert.That(() => join.Read([], CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(join.Read(output, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(output[0]).IsEqualTo(new(0, 0));
        await Assert.That(output[0].BuildRow).IsEqualTo(0);
        await Assert.That(output[0].ProbeRow).IsEqualTo(0);
        await Assert.That(() => join.Read(output, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(join.Read(output, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(output[0]).IsEqualTo(new(1, 0));
    }

    /// <summary>Build keys are snapshotted; output tail is never overwritten.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Ownership()
    {
        long[] values = [MatchKey, MatchKey];
        var build = new VectorBatch<long>(VectorColumns.Flat<long>(values, null), null);
        var probe = new VectorBatch<long>(VectorColumns.Constant(MatchKey, false, 1), null);
        var join = new VectorHashJoin(build, probe, CancellationToken.None);
        values[0] = ChangedKey;
        values[1] = ChangedKey;
        VectorJoinMatch[] output = [default, default, new(-1, -1)];
        await Assert.That(join.Read(output, CancellationToken.None)).IsEqualTo(PairCount);
        await Assert.That(output[0]).IsEqualTo(new(0, 0));
        await Assert.That(output[0].BuildRow).IsEqualTo(0);
        await Assert.That(output[0].ProbeRow).IsEqualTo(0);
        await Assert.That(output[1]).IsEqualTo(new(1, 0));
        await Assert.That(output[2]).IsEqualTo(new(-1, -1));
    }

    /// <summary>Computes the independent inner join in logical order.</summary>
    /// <param name="build">Build rows.</param>
    /// <param name="probe">Probe rows.</param>
    /// <returns>Expected row pairs.</returns>
    private static List<VectorJoinMatch> Reference(in VectorBatch<long> build, in VectorBatch<long> probe)
    {
        var result = new List<VectorJoinMatch>();
        for (var right = 0; right < probe.Count; right++)
        {
            for (var left = 0; left < build.Count; left++)
            {
                if (build.TryRead(left, out var first) && probe.TryRead(right, out var second) && first == second)
                {
                    result.Add(new(left, right));
                }
            }
        }

        return result;
    }
}
