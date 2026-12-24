// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks logical values within composite equality-delete keys.</summary>
public sealed class IcebergLogicalCompositeTests
{
    /// <summary>Binary key suffix.</summary>
    private const byte Suffix = 2;

    /// <summary>Decimal key value.</summary>
    private const decimal Amount = 12.5M;

    /// <summary>Indexed sequence.</summary>
    private const long Sequence = 42;

    /// <summary>ORC epoch year.</summary>
    private const int EpochYear = 2015;

    /// <summary>Scale of the Avro decimal fixture.</summary>
    private const int DecimalScale = 2;

    /// <summary>Unscaled coefficient of the decimal fixture.</summary>
    private const int DecimalCoefficient = 1250;

    /// <summary>Compares a composite tuple across physical formats and probes the same dictionary repeatedly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeLogicalValuesSupportRepeatedDictionaryProbes()
    {
        var timestamp = new DateTime(EpochYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var stored = new IcebergEqualityKey([1L, new byte[] { 1, Suffix }, null, Amount, timestamp]);
        object?[] cells = [1, new byte[] { 1, Suffix }, null, new AvroDecimal(new BigInteger(DecimalCoefficient), DecimalScale), new OrcTimestamp(0, 0, true, null)];
        var probe = new IcebergEqualityKey(cells);
        var index = new Dictionary<IcebergEqualityKey, long> { [stored] = Sequence };

        await Assert.That(stored.Equals(probe)).IsTrue();
        await Assert.That(probe.Equals(stored)).IsTrue();
        await Assert.That(probe.GetHashCode()).IsEqualTo(stored.GetHashCode());
        await Assert.That(index.TryGetValue(probe, out var sequence)).IsTrue();
        await Assert.That(sequence).IsEqualTo(Sequence);

        cells[3] = new AvroDecimal(new BigInteger(DecimalCoefficient + 1), DecimalScale);
        await Assert.That(index.ContainsKey(probe)).IsFalse();
        cells[3] = new AvroDecimal(new BigInteger(DecimalCoefficient), DecimalScale);
        cells[4] = null;
        await Assert.That(index.ContainsKey(probe)).IsFalse();
        cells[4] = new OrcTimestamp(0, 0, true, null);
        await Assert.That(index.ContainsKey(probe)).IsTrue();
    }

    /// <summary>Distinguishes logical decimals and timestamps from other value categories in both directions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeLogicalValuesRemainDistinctFromOtherTypes()
    {
        var timestamp = new OrcTimestamp(0, 0, true, null);
        object?[][] pairs =
        [
            [Amount, timestamp],
            [new AvroDecimal(new BigInteger(DecimalCoefficient), DecimalScale), timestamp],
            [1M, 1],
            [new AvroDecimal(BigInteger.One, 0), 1L],
            [timestamp, 0L],
            [timestamp, null],
            [timestamp, "2015-01-01T00:00:00Z"],
        ];

        foreach (var pair in pairs)
        {
            var left = new IcebergEqualityKey([1, new byte[] { 1, Suffix }, null, pair[0]]);
            var right = new IcebergEqualityKey([1L, new byte[] { 1, Suffix }, null, pair[1]]);
            await Assert.That(left.Equals(right)).IsFalse();
            await Assert.That(right.Equals(left)).IsFalse();
            await Assert.That(new Dictionary<IcebergEqualityKey, long> { [left] = 1 }.ContainsKey(right)).IsFalse();
        }
    }
}
