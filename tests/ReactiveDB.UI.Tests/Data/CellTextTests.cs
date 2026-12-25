// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using NpgsqlTypes;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks the text of every kind of value.</summary>
public sealed class CellTextTests
{
    /// <summary>Elements of a list that takes seconds to format completely.</summary>
    private const int ManyElements = 1_000_000;

    /// <summary>Bytes of a binary value that is too long to show.</summary>
    private const int ManyBytes = 2048;

    /// <summary>Side of a square array.</summary>
    private const int Side = 2;

    /// <summary>Exact text of values.</summary>
    private static readonly (object Value, string Text)[] Exact =
    [
        (new Interval(1, 2, 5_400_000_000), "1 month 2 days 01:30:00"),
        (new Interval(-14, 0, 0), "-1 year -2 months"),
        (new NpgsqlInterval(0, 1, -1_500_000), "1 day -00:00:01.5"),
        (new AvroDuration(1, 0, 1), "1 month 00:00:00.001"),
        (TimeSpan.Zero, "00:00:00"),
        (TimeSpan.FromHours(36), "1 day 12:00:00"),
        (TimeSpan.FromHours(-1), "-01:00:00"),
        (new TimeWithOffset(36_000_000_000, -5400), "10:00:00-01:30"),
        (new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1), "2024-02-03 04:05:06.0000001"),
        (new DateTimeOffset(2024, 2, 3, 0, 0, 0, TimeSpan.FromHours(1)), "2024-02-03 00:00:00+01:00"),
        (new DateOnly(1, 1, 1), "0001-01-01"),
        (new TimeOnly(1, 2, 3), "01:02:03"),
        (new NanosecondTimestamp(1_000_000_001, true), "1970-01-01 00:00:01.000000001+00:00"),
        (new NanosecondTimestamp(-1, false), "1969-12-31 23:59:59.999999999"),
        (new NanosecondTimestamp(Int128.MaxValue, false), "170141183460469231731687303715884105727 ns"),
        (new OrcTimestamp(-1, 5, false, null), "2014-12-31 23:59:59.000000005"),
        (new OrcTimestamp(long.MaxValue, 0, false, null), "9223372036854775807 s"),
        (new OrcTimestamp(long.MinValue, 0, false, null), "-9223372036854775808 s"),
        (1M / 3, "0.3333333333333333333333333333"),
        (new AvroDecimal(new BigInteger(-5), 2), "-0.05"),
        (new OrcDecimal(new BigInteger(12), -1), "120"),
        (new OrderedDictionary<string, object?> { ["a"] = 1, ["b"] = "x\"y\\\n" }, """{"a": 1, "b": "x\"y\\\n"}"""),
        (new KeyValuePair<object, object?>[] { new(1, null), new(2, true) }, "{1: null, 2: true}"),
        (new Dictionary<string, string?> { ["k"] = "v" }, """{"k": "v"}"""),
        (Array.CreateInstance(typeof(int), Side, Side), "[[0, 0], [0, 0]]"),
        (new AvroUnion(1, 5), "5"),
        (new OrcUnion(1, "x"), "x"),
        (new BitArray([true, false, true]), "101"),
        (Array.Empty<int>(), "[]"),
    ];

    /// <summary>Text shown in a cell.</summary>
    private static readonly (object? Value, string Text)[] Shown =
    [
        (null, string.Empty),
        (0.1F, "0.1"),
        (0.1 + 0.2, "0.30000000000000004"),
        (0.1500000000000000083266726847M, "0.15"),
        (-0.3000000000000000166533453694M, "-0.3"),
        (1234567890.1234567890M, "1234567890.1234567890"),
        (1.10M, "1.10"),
        (new byte[ManyBytes], "0x00000000000000000000000000000000… (2,048 bytes)"),
        (new byte[] { 1, 2 }, "0x0102"),
        ("a\r\nb\tc", "a  b c"),
        ("a\0b", "a b"),
    ];

    /// <summary>Complete text is exact and does not depend on the regional settings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsExactText()
    {
        foreach (var (value, text) in Exact)
        {
            await Assert.That(CellText.Format(value)).IsEqualTo(text);
        }
    }

    /// <summary>Cells hide only the noise of computations and shorten binary values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowsReadableText()
    {
        foreach (var (value, text) in Shown)
        {
            await Assert.That(CellText.Preview(value)).IsEqualTo(text);
        }

        await Assert.That(CellText.Preview(decimal.One / byte.MaxValue)).StartsWith("0.00392156862745098");
        await Assert.That(CellText.IsNumeric(new OrcDecimal(BigInteger.One, 0))).IsTrue();
        await Assert.That(CellText.IsNumeric(null)).IsFalse();
    }

    /// <summary>Values of the engine that have no public type are readable, whatever the regional settings are.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsEngineUnions()
    {
        await using var session = SourceFactory.CreateMemory(1);
        var row = await SessionReader.FirstAsync(session, "SELECT union_value(n := 1.5) AS u, MAP {'a': 1} AS m, union_value(n := [1]) AS l");
        var culture = CultureInfo.CurrentCulture;
        string[] texts;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            texts = Array.ConvertAll(row, CellText.Format);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        await Assert.That(string.Join('|', texts)).IsEqualTo("""1.5|{"a": 1}|(nested value)""");
    }

    /// <summary>A preview does no work for text that is not shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task PreviewsHugeValuesAtOnce()
    {
        var list = new object?[ManyElements];
        Array.Fill(list, new string('x', CellText.DisplayLength));
        object?[] nested = [new string('é', ManyElements), list];
        var before = GC.GetAllocatedBytesForCurrentThread();
        var time = Stopwatch.GetTimestamp();
        var text = CellText.Preview(list);
        var inner = CellText.Preview(nested);
        var elapsed = Stopwatch.GetElapsedTime(time);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(elapsed).IsLessThan(TimeSpan.FromSeconds(1));
        await Assert.That(allocated).IsLessThan(ManyElements);
        await Assert.That(text.Length).IsEqualTo(CellText.DisplayLength + 1);
        await Assert.That(inner).EndsWith("é…");
    }

    /// <summary>A cut never leaves half of a character.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CutsBetweenCharacters() => await Assert.That(CellText.Format("a\U0001F600b", 1 + 1)).IsEqualTo("a…");
}
