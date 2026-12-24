// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks supported equality-delete cell values and rejected representations.</summary>
public sealed class IcebergEqualityKeyTests
{
    /// <summary>Second tuple value and calendar day.</summary>
    private const int Second = 2;

    /// <summary>Promoted matching probe value.</summary>
    private const long MatchingLong = 2L;

    /// <summary>Calendar year.</summary>
    private const int Year = 2026;

    /// <summary>Clock hour.</summary>
    private const int Hour = 3;

    /// <summary>Clock minute.</summary>
    private const int Minute = 4;

    /// <summary>Clock second.</summary>
    private const int SecondOfMinute = 5;

    /// <summary>Duration ticks.</summary>
    private const long DurationTicks = 123;

    /// <summary>Largest binary cell byte.</summary>
    private const byte LastByte = byte.MaxValue;

    /// <summary>Compares every supported cell type and preserves equal hash codes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SupportedCellsCompareByValue()
    {
        object?[] values =
        [
            null, "ordinal", new byte[] { 1, Second }, 17, 18L, true, 12.50M,
            new DateTime(Year, 1, Second, Hour, Minute, SecondOfMinute, DateTimeKind.Utc),
            new DateTimeOffset(Year, 1, Second, Hour, Minute, SecondOfMinute, TimeSpan.Zero),
            new DateOnly(Year, 1, Second), new TimeOnly(Hour, Minute, SecondOfMinute), TimeSpan.FromTicks(DurationTicks),
            Guid.Parse("8b27fe15-cdee-4d9c-82ae-7c8a8432f929"),
        ];
        foreach (var value in values)
        {
            var left = new IcebergEqualityKey([value]);
            var right = new IcebergEqualityKey([value is byte[] bytes ? (byte[])bytes.Clone() : value]);
            await Assert.That(left.Equals(right)).IsTrue();
            await Assert.That(left.GetHashCode()).IsEqualTo(right.GetHashCode());
            await Assert.That(left.Equals(new(["different"]))).IsFalse();
        }
    }

    /// <summary>Normalizes both integer representations in composite binary keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeysNormalizeIntegersAndBinaryValues()
    {
        var left = new IcebergEqualityKey([int.MinValue, int.MaxValue, new byte[] { 0, LastByte }, null]);
        var right = new IcebergEqualityKey([(long)int.MinValue, (long)int.MaxValue, new byte[] { 0, LastByte }, null]);
        await Assert.That(left.Equals(right)).IsTrue();
        await Assert.That(right.Equals(left)).IsTrue();
        await Assert.That(left.GetHashCode()).IsEqualTo(right.GetHashCode());
        await Assert.That(new HashSet<IcebergEqualityKey> { left }.Contains(right)).IsTrue();
        await Assert.That(new IcebergEqualityKey([long.MaxValue]).Equals(new([-1]))).IsFalse();
    }

    /// <summary>Distinguishes ordering, arity, case, nulls, binary cells and scalar types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentKeysRemainDistinct()
    {
        await Assert.That(new IcebergEqualityKey([1, Second]).Equals(new([Second, 1]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([1]).Equals(new([1, null]))).IsFalse();
        await Assert.That(new IcebergEqualityKey(["A"]).Equals(new(["a"]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([null]).Equals(new([string.Empty]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([new byte[] { 1 }]).Equals(new([new byte[] { Second }]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([new byte[] { 1 }]).Equals(new([new byte[] { 1, 0 }]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([1]).Equals(new([1M]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([1L]).Equals(new([1M]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([new byte[] { 1 }]).Equals(new(["x"]))).IsFalse();
        await Assert.That(new IcebergEqualityKey([Array.Empty<byte>()]).GetHashCode()).IsEqualTo(new IcebergEqualityKey([Array.Empty<byte>()]).GetHashCode());
        await Assert.That(new IcebergEqualityKey([1]).Equals((object?)null)).IsFalse();
        await Assert.That(new IcebergEqualityKey([1]).Equals((object)1)).IsFalse();
        await Assert.That(new IcebergEqualityKey([1]).Equals((object)new IcebergEqualityKey([1L]))).IsTrue();
    }

    /// <summary>Gives default keys safe empty-tuple semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultKeyEqualsEmptyKey()
    {
        var empty = new IcebergEqualityKey([]);
        var key = default(IcebergEqualityKey);
        await Assert.That(key.Equals(default(IcebergEqualityKey))).IsTrue();
        await Assert.That(key.Equals(empty)).IsTrue();
        await Assert.That(empty.Equals(key)).IsTrue();
        await Assert.That(key.GetHashCode()).IsEqualTo(empty.GetHashCode());
        await Assert.That(key.Equals(new([null]))).IsFalse();
    }

    /// <summary>Rejects unsupported types before the first hash-set insertion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedCellsFailDuringConstruction()
    {
        object[] values = [1F, 1D, float.NaN, double.NaN, (short)1, (byte)1, 1U, 1UL, 'a', new object(), new[] { 1 }];
        foreach (var value in values)
        {
            await Assert.That(() => new IcebergEqualityKey([null, value])).Throws<NotSupportedException>();
        }

        await Assert.That(static () => new IcebergEqualityKey(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Allows temporary probes to use caller-owned arrays without copying.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProbeReadsCurrentArrayContents()
    {
        var stored = new HashSet<IcebergEqualityKey> { new([MatchingLong]) };
        object?[] cells = [1];
        var probe = new IcebergEqualityKey(cells);
        await Assert.That(stored.Contains(probe)).IsFalse();
        cells[0] = Second;
        await Assert.That(stored.Contains(probe)).IsTrue();
    }
}
