// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Data.SqlTypes;
using System.Net;
using System.Numerics;
using NpgsqlTypes;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Tests.Data.Results;

/// <summary>Checks that values survive being stored in a page.</summary>
public sealed class CellCodecTests
{
    /// <summary>Nesting beyond the supported depth.</summary>
    private const int DeepNesting = 50;

    /// <summary>Side of a square array.</summary>
    private const int Side = 2;

    /// <summary>Value after the tested one, which shows that each value uses exactly its own bytes.</summary>
    private const string End = "end";

    /// <summary>Bytes with every bit pattern at the ends.</summary>
    private static readonly byte[] Bytes = [0, 1, 127, 255];

    /// <summary>Values that keep their type and content.</summary>
    private static readonly object[] Exact =
    [
        true, false, sbyte.MinValue, byte.MaxValue, short.MinValue, ushort.MaxValue, int.MinValue, int.MaxValue, 0, -1, uint.MaxValue, long.MinValue, long.MaxValue,
        ulong.MaxValue, Int128.MinValue, UInt128.MaxValue, Half.Epsilon, float.NaN, float.MaxValue, double.NegativeInfinity, double.Epsilon, -0.0, decimal.MinValue, 1.10M,
        BigInteger.Pow(new(10), 60), 'x', string.Empty, "text \U0001F600 é", "\ud800 half", Guid.Empty, new Guid("00112233-4455-6677-8899-aabbccddeeff"),
        DateOnly.MinValue, DateOnly.MaxValue, TimeOnly.MaxValue, new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc), DateTime.MaxValue,
        new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromMinutes(-90)), TimeSpan.MinValue, new ExactDecimal(Int128.MaxValue / 10, 3), new Interval(-1, 2, 3),
        new TimeWithOffset(1, -3600), new NanosecondTimestamp(Int128.One, true), new NpgsqlInterval(1, 2, 3), new AvroDecimal(new(-123), 2), new OrcDecimal(new(123), 2),
        new AvroNanoseconds(long.MaxValue), new AvroDuration(1, 2, 3), new OrcTimestamp(-1, 2, true, "UTC"), new OrcTimestamp(-1, 2, false, null),
        new StoredText("point", "(1,2)", false), new AvroUnion(2, 7), new OrcUnion(2, 7),
    ];

    /// <summary>Values that keep their text, alignment and structure.</summary>
    private static readonly (object Value, string Text)[] Similar =
    [
        (new BitArray([true, false, true]), "101"),
        (BitString.FromBytes([0xA0], 3), "101"),
        (new object?[] { 1, new object?[] { "x", null }, 2.5 }, "[1, [\"x\", null], 2.5]"),
        (new List<int?> { 1, null }, "[1, null]"),
        (Array.CreateInstance(typeof(int), Side, Side), "[[0, 0], [0, 0]]"),
        (new Dictionary<string, string?> { ["k"] = "v" }, """{"k": "v"}"""),
        (new KeyValuePair<object, object?>[] { new(1, 2) }, "{1: 2}"),
        (new OrderedDictionary<string, object?> { ["b"] = 1, ["a"] = null }, """{"b": 1, "a": null}"""),
        (Variant.Create(5), "5"),
        (IPAddress.Loopback, "127.0.0.1"),
        (new NpgsqlPoint(1, 2), "(1,2)"),
        (new NpgsqlRange<int>(1, 5), "[1,5]"),
        (new SqlDecimal(1.5M), "1.5"),
    ];

    /// <summary>A value is equal after it was stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsExactValues()
    {
        foreach (var value in Exact)
        {
            var copy = Copy(value);
            await Assert.That(copy!.GetType()).IsEqualTo(value.GetType());
            await Assert.That(copy).IsEqualTo(value);
            await Assert.That(CellText.Format(copy)).IsEqualTo(CellText.Format(value));
        }

        await Assert.That(Copy(null)).IsNull();
        await Assert.That((byte[])Copy(Bytes)!).IsEquivalentTo(Bytes);
        await Assert.That((Copy(Variant.Create(Bytes).Value) as Blob)!.Bytes.ToArray()).IsEquivalentTo(Bytes);
    }

    /// <summary>Collections and values without a public constructor keep their text and alignment.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsReadableText()
    {
        foreach (var (value, text) in Similar)
        {
            var copy = Copy(value);
            await Assert.That(CellText.Format(value)).IsEqualTo(text);
            await Assert.That(CellText.Format(copy)).IsEqualTo(text);
            await Assert.That(CellText.IsNumeric(copy)).IsEqualTo(CellText.IsNumeric(value));
        }

        object? nested = 1;
        for (var level = 0; level < DeepNesting; level++)
        {
            nested = new[] { nested };
        }

        await Assert.That(CellText.Format(Copy(nested))).StartsWith("[[[");
    }

    /// <summary>Every value type that the engine returns reads the same after it was stored.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1, 2, NULL]")]
    [Arguments("{'a': 1, 'b': [1.5]}")]
    [Arguments("MAP {'a': 1}")]
    [Arguments("union_value(n := 1)")]
    [Arguments("INTERVAL '1 month 2 days'")]
    [Arguments("CAST('infinity' AS TIMESTAMP)")]
    [Arguments("CAST('10:00:00+02:00' AS TIMETZ)")]
    [Arguments("CAST('\\x01\\xFF' AS BLOB)")]
    [Arguments("CAST(99999999999999999999999999999999999999 AS HUGEINT)")]
    [Arguments("CAST('1010' AS BIT)")]
    [Arguments("CAST(12345678901234567890123456789012.345 AS DECIMAL(38, 3))")]
    [Arguments("CAST('2024-01-02 03:04:05.123456789' AS TIMESTAMP_NS)")]
    [Arguments("uuid()")]
    public async Task KeepsEngineValues(string expression)
    {
        await using var session = SourceFactory.CreateMemory(1);
        var row = await SessionReader.FirstAsync(session, $"SELECT {expression} AS x");
        var copy = Copy(row[0]);
        await Assert.That(CellText.Format(copy)).IsEqualTo(CellText.Format(row[0]));
        await Assert.That(CellText.IsNumeric(copy)).IsEqualTo(CellText.IsNumeric(row[0]));
    }

    /// <summary>Stores and reads one value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The value that a page returns.</returns>
    /// <exception cref="InvalidDataException">The value was read with bytes of its neighbor.</exception>
    private static object? Copy(object? value)
    {
        var writer = new CellWriter();
        CellCodec.Write(writer, [value, End]);
        var reader = new CellReader(writer.Written);
        var row = CellCodec.Read(ref reader);
        return row is [_, End] ? row[0] : throw new InvalidDataException("The value did not use its own bytes.");
    }
}
