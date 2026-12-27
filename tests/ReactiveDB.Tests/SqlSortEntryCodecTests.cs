// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies transient sort values retain their CLR domains and reject corrupt framing.</summary>
public sealed class SqlSortEntryCodecTests
{
    /// <summary>Offset of the key tuple tag.</summary>
    private const int TupleTagOffset = sizeof(long);

    /// <summary>Offset of the key tuple item count.</summary>
    private const int TupleCountOffset = TupleTagOffset + sizeof(byte);

    /// <summary>Text inside compound values.</summary>
    private const string Nested = "nested";

    /// <summary>Every supported scalar survives with its precise runtime type and value.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ScalarDomainsRoundTrip()
    {
        object?[] values =
        [
            null, true, byte.MaxValue, sbyte.MinValue, short.MinValue, ushort.MaxValue,
            int.MinValue, uint.MaxValue, long.MinValue, ulong.MaxValue,
            float.NegativeInfinity, double.NaN, decimal.MaxValue, "a\0\ud800z",
            new DateTime(DateTime.MinValue.Ticks, DateTimeKind.Utc),
            new DateTimeOffset(DateTime.UnixEpoch).ToOffset(TimeSpan.FromHours(1)),
            DateOnly.MaxValue, TimeOnly.MaxValue, TimeSpan.MinValue, Guid.Empty,
            Int128.MinValue, UInt128.MaxValue, new ExactDecimal(-1, 1),
            new Interval(int.MinValue, int.MaxValue, long.MinValue), '\ud800',
            BigInteger.Pow(int.MaxValue, sizeof(long)), BigInteger.MinusOne, BigInteger.Zero,
        ];
        var entry = new SqlSortEntry(long.MaxValue, values, long.MinValue);
        var bytes = SqlSortEntryCodec.Encode(entry);
        var restored = SqlSortEntryCodec.Decode(bytes);
        await Assert.That(bytes.Length).IsEqualTo(SqlSortEntryCodec.GetEncodedSize(entry));
        using var meter = new SqlSortEntryCodec.Meter();
        _ = meter.Measure(entry);
        await Assert.That(meter.Measure(entry)).IsEqualTo(bytes.Length);
        await Assert.That(restored.Position).IsEqualTo(entry.Position);
        await Assert.That(restored.Payload).IsEqualTo(entry.Payload);
        await Assert.That(restored.Keys.Length).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(restored.Keys[index]?.GetType()).IsEqualTo(values[index]?.GetType());
            await Assert.That(restored.Keys[index]).IsEqualTo(values[index]);
        }
    }

    /// <summary>Owned binary, nested tuple, record identity and derived-row values survive serialization.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompoundPayloadsRoundTrip()
    {
        byte[] binary = [byte.MinValue, byte.MaxValue];
        object?[] values = [new Blob(binary), binary, BitString.Parse("10001"), new object?[] { null, Nested }];
        var record = new SqlRecord(new SqlCompositeKey(["identity", 1L]), values);
        var dictionary = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Row"] = record };
        var entry = new SqlSortEntry(0, [], dictionary);
        var bytes = SqlSortEntryCodec.Encode(entry);
        var restored = SqlSortEntryCodec.Decode(bytes);
        var decoded = (Dictionary<string, object?>)restored.Payload!;
        var row = (SqlRecord)decoded["row"]!;
        await Assert.That(row.Key).IsEqualTo(record.Key);
        await Assert.That(((Blob)row.Values[0]!).Bytes.SequenceEqual(binary)).IsTrue();
        await Assert.That(((byte[])row.Values[1]!).AsSpan().SequenceEqual(binary)).IsTrue();
        await Assert.That(row.Values[2]).IsEqualTo(values[2]);
        await Assert.That(((object?[])row.Values[3]!)[1]).IsEqualTo(Nested);
        await Assert.That(SqlSortEntryCodec.Encode(restored).AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>List values keep their immutable type and nested items, and their cyclic form is rejected.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ListValuesRoundTrip()
    {
        var list = Array.AsReadOnly<object?>([1, null, Array.AsReadOnly<object?>([Nested])]);
        var restored = (System.Collections.ObjectModel.ReadOnlyCollection<object?>)SqlSortEntryCodec.Decode(SqlSortEntryCodec.Encode(new(0, [], list))).Payload!;
        await Assert.That(restored.Count).IsEqualTo(list.Count);
        await Assert.That(restored[0]).IsEqualTo(1);
        await Assert.That(restored[1]).IsNull();
        await Assert.That(((IReadOnlyList<object?>)restored[^1]!)[0]).IsEqualTo(Nested);
        object?[] items = [null];
        var cycle = Array.AsReadOnly(items);
        items[0] = cycle;
        await Assert.That(() => SqlSortEntryCodec.GetEncodedSize(new(0, [], cycle))).Throws<InvalidOperationException>();
    }

    /// <summary>Every truncation of a valid entry is rejected before it can become a partial row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TruncatedEntriesAreRejected()
    {
        var bytes = SqlSortEntryCodec.Encode(new(0, ["key"], new SqlRecord(1L, ["payload"])));
        for (var length = 0; length < bytes.Length; length++)
        {
            var truncated = bytes[..length];
            await Assert.That(() => SqlSortEntryCodec.Decode(truncated)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Unknown tags, impossible lengths and trailing data fail as corrupt spill records.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidFramingIsRejected()
    {
        var bytes = SqlSortEntryCodec.Encode(new(0, [], null));
        var unknownTag = (byte[])bytes.Clone();
        unknownTag[TupleTagOffset] = byte.MaxValue;
        await Assert.That(() => SqlSortEntryCodec.Decode(unknownTag)).Throws<InvalidDataException>();
        var impossibleLength = (byte[])bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(impossibleLength.AsSpan(TupleCountOffset), int.MaxValue);
        await Assert.That(() => SqlSortEntryCodec.Decode(impossibleLength)).Throws<InvalidDataException>();
        BinaryPrimitives.WriteInt32LittleEndian(impossibleLength.AsSpan(TupleCountOffset), -1);
        await Assert.That(() => SqlSortEntryCodec.Decode(impossibleLength)).Throws<InvalidDataException>();
        byte[] trailing = [.. bytes, 0];
        await Assert.That(() => SqlSortEntryCodec.Decode(trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Unsupported values and cycles fail deterministically during the allocation-free size pass.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task UnsupportedAndCyclicValuesAreRejected()
    {
        await Assert.That(static () => SqlSortEntryCodec.GetEncodedSize(new(0, [], new object()))).Throws<InvalidOperationException>();
        object?[] cycle = [null];
        cycle[0] = cycle;
        await Assert.That(() => SqlSortEntryCodec.GetEncodedSize(new(0, [], cycle))).Throws<InvalidOperationException>();
    }
}
