// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Differential checks of grouped integer aggregation.</summary>
public sealed class VectorGroupedAggregateTests
{
    /// <summary>Grouped results agree between paths and with an independent reference for every key encoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Equivalence()
    {
        const int Offset = 3;
        string? failure = null;
        foreach (var size in VectorFixture.Sizes)
        {
            var keys = VectorFixture.Integers(size, VectorFixture.Seed);
            var values = VectorFixture.Integers(size, ~VectorFixture.Seed);
            for (var index = 0; index < keys.Count; index++)
            {
                var (keyName, key) = keys[index];
                foreach (var (valueName, value) in new[] { values[index], values[(index + Offset) % values.Count] })
                {
                    if (key.Count != value.Count)
                    {
                        continue;
                    }

                    var scalar = Group(VectorExecution.Scalar, (key, value), (key, value));
                    var vector = Group(VectorExecution.Vector, (key, value), (key, value));
                    var expected = Reference((key, value), (key, value));
                    if (!scalar.SequenceEqual(vector) || !scalar.SequenceEqual(expected))
                    {
                        failure ??= $"seed {VectorFixture.Seed:X}, keys {keyName}, values {valueName}, count {key.Count}";
                    }
                }
            }
        }

        await Assert.That(failure).IsNull();
    }

    /// <summary>Groups exist for keys whose values are all null, null keys group together and empty constants add nothing.</summary>
    /// <param name="vector">Whether to use the vector path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullGroupsAndEmptyBatches(bool vector)
    {
        const int Rows = 2;
        const long Key = 7;
        const long Unused = 9;
        const int Pairs = 2;
        var mode = VectorFixture.Mode(vector);
        var nulls = new VectorBatch<long>(VectorColumns.Constant(0L, true, Rows), null);
        var sevens = new VectorBatch<long>(VectorColumns.Constant(Key, false, Rows), null);
        var empty = new VectorBatch<long>(VectorColumns.Constant(Unused, false, 0), null);
        var groups = Group(mode, (sevens, nulls), (nulls, sevens), (empty, empty), (nulls, sevens));
        (long?, Int64Reduction)[] expected = [(Key, default), (null, new(Key * Rows * Pairs, Rows * Pairs, Key, Key))];
        await Assert.That(groups.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects misaligned key and value batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMisalignedBatches()
    {
        const int Rows = 2;
        var aggregate = new Int64GroupedAggregate();
        var keys = new VectorBatch<long>(VectorColumns.Sequence(0, 1, Rows), null);
        var values = new VectorBatch<long>(VectorColumns.Sequence(0, 1, Rows + 1), null);
        await Assert.That(() => aggregate.Add(keys, values, VectorExecution.Vector, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(aggregate.Count).IsEqualTo(0);
    }

    /// <summary>Aggregates batch pairs into groups.</summary>
    /// <param name="mode">Implementation.</param>
    /// <param name="pairs">Aligned key and value batches.</param>
    /// <returns>Groups in first-appearance order.</returns>
    internal static (long? Key, Int64Reduction Reduction)[] Group(VectorExecution mode, params (VectorBatch<long> Keys, VectorBatch<long> Values)[] pairs)
    {
        var aggregate = new Int64GroupedAggregate();
        foreach (var (keys, values) in pairs)
        {
            aggregate.Add(keys, values, mode, CancellationToken.None);
        }

        return aggregate.ToArray();
    }

    /// <summary>Adds one value to a reference state.</summary>
    /// <param name="state">Reference state.</param>
    /// <param name="value">Value.</param>
    /// <returns>Updated state.</returns>
    private static (Int128 Sum, long Count, long? Minimum, long? Maximum) Add((Int128 Sum, long Count, long? Minimum, long? Maximum) state, long value) =>
        (state.Sum + value, state.Count + 1, Math.Min(state.Minimum ?? value, value), Math.Max(state.Maximum ?? value, value));

    /// <summary>Independent row-by-row grouping reference.</summary>
    /// <param name="pairs">Aligned key and value batches.</param>
    /// <returns>Groups in first-appearance order.</returns>
    private static (long? Key, Int64Reduction Reduction)[] Reference(params (VectorBatch<long> Keys, VectorBatch<long> Values)[] pairs)
    {
        var order = new List<long?>();
        var states = new Dictionary<string, (Int128 Sum, long Count, long? Minimum, long? Maximum)>(StringComparer.Ordinal);
        foreach (var (keys, values) in pairs)
        {
            for (var row = 0; row < keys.Count; row++)
            {
                long? key = keys.TryRead(row, out var present) ? present : null;
                var name = key?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null";
                if (!states.TryGetValue(name, out var state))
                {
                    order.Add(key);
                }

                states[name] = values.TryRead(row, out var value) ? Add(state, value) : state;
            }
        }

        var results = new (long? Key, Int64Reduction Reduction)[order.Count];
        for (var index = 0; index < results.Length; index++)
        {
            var key = order[index];
            var (sum, count, minimum, maximum) = states[key?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"];
            results[index] = (key, new(sum, count, minimum, maximum));
        }

        return results;
    }
}
