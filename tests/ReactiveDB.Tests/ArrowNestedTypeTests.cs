// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested schema factories and scalar leaf serialization.</summary>
public sealed class ArrowNestedTypeTests
{
    /// <summary>The maximum supported schema depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>The maximum number of schema nodes.</summary>
    private const int MaximumNodes = 65_536;

    /// <summary>The decimal precision under test.</summary>
    private const int DecimalPrecision = 18;

    /// <summary>The decimal fractional scale.</summary>
    private const int DecimalScale = 2;

    /// <summary>The decimal storage width.</summary>
    private const int DecimalWidth = 64;

    /// <summary>The decimal column name.</summary>
    private const string DecimalColumn = "decimal";

    /// <summary>Rejects null and unsupported factory arguments.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FactoriesRejectInvalidArguments()
    {
        var scalar = ArrowNestedType.Scalar(typeof(int));
        await Assert.That(static () => ArrowNestedType.Scalar(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.Scalar(typeof(object))).Throws<ArgumentException>();
        await Assert.That(static () => ArrowNestedType.Scalar(typeof(decimal))).Throws<ArgumentException>();
        await Assert.That(static () => ArrowNestedType.Scalar(typeof(ArrowDecimalValue))).Throws<ArgumentException>();
        await Assert.That(static () => ArrowNestedType.Decimal(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.List(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.LargeList(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.FixedSizeList(null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowNestedType.FixedSizeList(scalar, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ArrowNestedType.Struct(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType> { ["invalid"] = null! })).Throws<ArgumentException>();
        await Assert.That(ArrowNestedType.FixedSizeList(scalar, 0)).IsNotNull();
        await Assert.That(ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType>())).IsNotNull();
    }

    /// <summary>Rejects unsupported dictionary index widths and a second encoding on the same value.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DictionaryRejectsInvalidArguments()
    {
        var scalar = ArrowNestedType.Scalar(typeof(int));
        var encoded = ArrowNestedType.Dictionary(scalar, 0);
        await Assert.That(static () => ArrowNestedType.Dictionary(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowNestedType.Dictionary(scalar, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ArrowNestedType.Dictionary(encoded, 0)).Throws<ArgumentException>();
    }

    /// <summary>Accepts the depth boundary and rejects one additional level.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FactoryEnforcesDepthLimit()
    {
        var type = ArrowNestedType.Scalar(typeof(int));
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            type = ArrowNestedType.List(type);
        }

        await Assert.That(type).IsNotNull();
        await Assert.That(() => ArrowNestedType.List(type)).Throws<ArgumentException>();
    }

    /// <summary>Counts the struct and all its children toward the schema node limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FactoryEnforcesNodeLimit()
    {
        var scalar = ArrowNestedType.Scalar(typeof(int));
        var fields = new Dictionary<string, ArrowNestedType>();
        for (var index = 0; index < MaximumNodes - 1; index++)
        {
            fields.Add(index.ToString(System.Globalization.CultureInfo.InvariantCulture), scalar);
        }

        var root = ArrowNestedType.Struct(fields);
        await Assert.That(() => ArrowNestedType.List(root)).Throws<ArgumentException>();
        fields.Add("overflow", scalar);
        await Assert.That(() => ArrowNestedType.Struct(fields)).Throws<ArgumentException>();
    }

    /// <summary>Round trips scalar leaves, including temporal and exact decimal values, with nulls.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ScalarLeavesRoundTrip()
    {
        var decimalType = new ArrowDecimalType(DecimalPrecision, DecimalScale, DecimalWidth);
        var values = new Dictionary<string, object?>
        {
            ["sbyte"] = sbyte.MinValue, ["byte"] = byte.MaxValue,
            ["short"] = short.MinValue, ["ushort"] = ushort.MaxValue,
            ["int"] = int.MinValue, ["uint"] = uint.MaxValue,
            ["long"] = long.MinValue, ["ulong"] = ulong.MaxValue,
            ["half"] = (Half)1, ["float"] = -1F, ["double"] = 1D,
            ["bool"] = true, ["text"] = "nested λ", ["binary"] = new byte[] { 0, 1, byte.MaxValue },
            ["date"] = DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1), ["time"] = TimeOnly.MinValue.AddHours(1),
            ["datetime"] = DateTime.SpecifyKind(DateTime.UnixEpoch.AddSeconds(-1), DateTimeKind.Unspecified),
            ["offset"] = DateTimeOffset.UnixEpoch, ["duration"] = TimeSpan.FromSeconds(-1),
            ["yearmonth"] = new ArrowYearMonthInterval(-1), ["daytime"] = new ArrowDayTimeInterval(-1, 1),
            ["monthdaynano"] = new ArrowMonthDayNanosecondInterval(1, -1, 1),
            [DecimalColumn] = new ArrowDecimalValue(-1, DecimalScale),
            ["null"] = null,
        };
        var schema = new Dictionary<string, ArrowNestedType>();
        foreach (var (name, value) in values)
        {
            schema.Add(name, name == DecimalColumn ? ArrowNestedType.Decimal(decimalType) : ArrowNestedType.Scalar(value?.GetType() ?? typeof(DBNull)));
        }

        IReadOnlyDictionary<string, object?>[] rows = [values, new Dictionary<string, object?>()];
        await using var stream = new MemoryStream();
        var written = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)rows.Length);
        stream.Position = 0;
        var actual = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(actual[0].Keys.SequenceEqual(schema.Keys)).IsTrue();
        foreach (var (name, expected) in values)
        {
            if (expected is byte[] bytes)
            {
                await Assert.That(((byte[])actual[0][name]!).SequenceEqual(bytes)).IsTrue();
            }
            else
            {
                await Assert.That(actual[0][name]).IsEqualTo(expected);
            }

            await Assert.That(actual[1][name]).IsNull();
        }

        stream.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        var decimalIndex = 0;
        foreach (var name in schema.Keys)
        {
            if (name == DecimalColumn)
            {
                break;
            }

            decimalIndex++;
        }

        await Assert.That(batch.GetDecimalType(decimalIndex)).IsEqualTo(decimalType);
    }
}
