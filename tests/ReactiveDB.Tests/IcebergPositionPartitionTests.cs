// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Partition identity for positional delete matching.</summary>
public sealed class IcebergPositionPartitionTests
{
    /// <summary>A scalar fixture value.</summary>
    private const string ScalarValue = "value";

    /// <summary>The binary fixture field.</summary>
    private const string BinaryField = "binary";

    /// <summary>A distinct fixture value.</summary>
    private const byte SecondValue = 2;

    /// <summary>A mutated binary fixture value.</summary>
    private const byte MutatedByte = 9;

    /// <summary>Field order and dictionary comparers do not affect ordinal identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ComparesFieldsInOrdinalOrder()
    {
        var first = new IcebergPartition(1, new Dictionary<string, object?> { ["a"] = 1, ["b"] = ScalarValue });
        var second = new IcebergPartition(1, new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["b"] = ScalarValue, ["a"] = 1 });
        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.Equals((object)second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals(new(SecondValue, new Dictionary<string, object?> { ["a"] = 1, ["b"] = ScalarValue }))).IsFalse();
        await Assert.That(first.Equals(new(1, new Dictionary<string, object?> { ["A"] = 1, ["b"] = ScalarValue }))).IsFalse();
        await Assert.That(first.Equals(new(1, new Dictionary<string, object?> { ["a"] = SecondValue, ["b"] = ScalarValue }))).IsFalse();
        await Assert.That(first.Equals(new(1, new Dictionary<string, object?> { ["a"] = 1 }))).IsFalse();
        await Assert.That(first.Equals((object?)null)).IsFalse();
        await Assert.That(first.Equals(ScalarValue)).IsFalse();
    }

    /// <summary>Null and empty dictionaries share identity, including the default struct.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NormalizesEmptyPartitions()
    {
        var empty = new IcebergPartition(0, new Dictionary<string, object?>());
        var missing = new IcebergPartition(0, null);
        var defaultValue = default(IcebergPartition);
        await Assert.That(empty.Equals(missing)).IsTrue();
        await Assert.That(defaultValue.Equals(empty)).IsTrue();
        await Assert.That(defaultValue.GetHashCode()).IsEqualTo(empty.GetHashCode());
        await Assert.That(missing.GetHashCode()).IsEqualTo(empty.GetHashCode());
        await Assert.That(missing.Equals(new(1, null))).IsFalse();
    }

    /// <summary>Binary values compare structurally and construction snapshots mutable input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ComparesAndSnapshotsBinaryValues()
    {
        var bytes = new byte[] { 1, SecondValue };
        var values = new Dictionary<string, object?> { [BinaryField] = bytes };
        var first = new IcebergPartition(1, values);
        var second = new IcebergPartition(1, new Dictionary<string, object?> { [BinaryField] = new byte[] { 1, SecondValue } });
        bytes[0] = MutatedByte;
        values[BinaryField] = null;
        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals(new(1, new Dictionary<string, object?> { [BinaryField] = new byte[] { 1 } }))).IsFalse();
        await Assert.That(first.Equals(new(1, values))).IsFalse();
        await Assert.That(new IcebergPartition(1, values).Equals(first)).IsFalse();
    }

    /// <summary>Nulls and floating-point special values obey scalar equality and hashing.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ComparesSpecialScalarValues()
    {
        var first = new IcebergPartition(1, new Dictionary<string, object?> { ["null"] = null, ["single"] = float.NaN, ["double"] = double.NaN, ["zero"] = -0.0 });
        var second = new IcebergPartition(1, new Dictionary<string, object?> { ["zero"] = 0.0, ["double"] = double.NaN, ["single"] = float.NaN, ["null"] = null });
        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(new IcebergPartition(1, new Dictionary<string, object?> { ["n"] = 1 }).Equals(new(1, new Dictionary<string, object?> { ["n"] = 1L }))).IsFalse();
        var emptyBinary = new IcebergPartition(1, new Dictionary<string, object?> { ["b"] = Array.Empty<byte>() });
        await Assert.That(emptyBinary.Equals(new(1, new Dictionary<string, object?> { ["b"] = Array.Empty<byte>() }))).IsTrue();
        await Assert.That(emptyBinary.GetHashCode()).IsEqualTo(new IcebergPartition(1, new Dictionary<string, object?> { ["b"] = Array.Empty<byte>() }).GetHashCode());
    }
}
