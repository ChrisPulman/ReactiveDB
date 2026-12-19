// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Writes DECIMAL, TIMESTAMP and TIME columns and reads them back exactly.</summary>
public sealed class ParquetWriteTypesTests
{
    /// <summary>Second schema position or unit.</summary>
    private const int Two = 2;

    /// <summary>Third schema position or unit.</summary>
    private const int Three = 3;

    /// <summary>Legacy TIME_MICROS converted type.</summary>
    private const int TimeMicros = 8;

    /// <summary>Smallest INT32 decimal used by the fixture.</summary>
    private const decimal Narrowest = -9_999_999.99M;

    /// <summary>Positive fraction.</summary>
    private const decimal Half = 0.5M;

    /// <summary>Negative fraction.</summary>
    private const decimal NegativeHalves = -1.5M;

    /// <summary>Value needing rounding at scale two.</summary>
    private const decimal Rounded = 1.005M;

    /// <summary>Value exceeding DECIMAL(9,2).</summary>
    private const decimal TooWide = 10_000_000M;

    /// <summary>Wall-clock column name.</summary>
    private const string Local = "local";

    /// <summary>Schema SQL type column.</summary>
    private const string SqlType = "sql_type";

    /// <summary>Decimal radix and TIME logical field.</summary>
    private const int Ten = 10;

    /// <summary>Largest INT32 decimal precision.</summary>
    private const int Int32Digits = 9;

    /// <summary>Largest INT64 decimal precision.</summary>
    private const int Int64Digits = 18;

    /// <summary>Smallest fixed-width decimal precision.</summary>
    private const int FixedDigits = 19;

    /// <summary>Largest decimal precision.</summary>
    private const int MaximumDigits = 38;

    /// <summary>Byte width of a 19-digit decimal.</summary>
    private const int FixedWidth = 9;

    /// <summary>Byte width of a 38-digit decimal.</summary>
    private const int MaximumWidth = 16;

    /// <summary>Scale used by the wide decimal columns.</summary>
    private const int WideScale = 10;

    /// <summary>Scale used by the narrow decimal columns.</summary>
    private const int NarrowScale = 2;

    /// <summary>Physical FIXED_LEN_BYTE_ARRAY identifier.</summary>
    private const long FixedType = 7;

    /// <summary>Converted DECIMAL identifier.</summary>
    private const long DecimalConverted = 5;

    /// <summary>Converted TIMESTAMP_MICROS identifier.</summary>
    private const long MicrosConverted = 10;

    /// <summary>Logical TIMESTAMP identifier.</summary>
    private const int TimestampLogical = 8;

    /// <summary>Logical TIME identifier.</summary>
    private const int TimeLogical = 7;

    /// <summary>Gets the schema of every scalar logical type the writer adds.</summary>
    private static ParquetField[] Schema =>
    [
        ParquetField.Decimal("d9", Int32Digits, NarrowScale),
        ParquetField.Decimal("d18", Int64Digits, NarrowScale),
        ParquetField.Decimal("d19", FixedDigits, WideScale),
        ParquetField.Decimal("d38", MaximumDigits, WideScale),
        ParquetField.Timestamp("utc", ParquetTimeUnit.Microseconds, true),
        ParquetField.Timestamp(Local, ParquetTimeUnit.Microseconds, false),
        ParquetField.Timestamp("ms", ParquetTimeUnit.Milliseconds, true),
        ParquetField.Timestamp("ns", ParquetTimeUnit.Nanoseconds, false),
        ParquetField.Time("tms", ParquetTimeUnit.Milliseconds),
        ParquetField.Time("tus", ParquetTimeUnit.Microseconds),
        ParquetField.Time("tns", ParquetTimeUnit.Nanoseconds),
    ];

    /// <summary>Round trips extreme, negative, zero and null values in every column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripsExtremes()
    {
        var limit18 = (decimal)(BigInteger.Pow(Ten, Int64Digits) - 1) / (decimal)BigInteger.Pow(Ten, NarrowScale);
        var widest = new SqlExactDecimal((Int128)(BigInteger.Pow(Ten, MaximumDigits) - 1), WideScale);
        var minimum = new DateTime(DateTime.MinValue.Ticks, DateTimeKind.Utc);
        var maximum = new DateTime(DateTime.MaxValue.Ticks - (DateTime.MaxValue.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Unspecified);
        var exact = new NanosecondTimestamp(long.MinValue, false);
        Dictionary<string, object?>[] rows =
        [
            new()
            {
                ["d9"] = Narrowest, ["d18"] = limit18, ["d19"] = Half, ["d38"] = widest, ["utc"] = minimum, [Local] = maximum,
                ["ms"] = new DateTimeOffset(maximum, TimeSpan.Zero), ["ns"] = exact, ["tms"] = new TimeOnly(TimeSpan.TicksPerMillisecond),
                ["tus"] = new TimeOnly(TimeSpan.TicksPerDay - Ten), ["tns"] = TimeOnly.MaxValue,
            },
            new() { ["d9"] = 0M, ["d18"] = -limit18, ["d19"] = NegativeHalves, ["d38"] = new SqlExactDecimal(-widest.Coefficient, WideScale), ["ns"] = new NanosecondTimestamp(long.MaxValue, false) },
            [],
        ];
        await using var output = new MemoryStream();
        await Assert.That(await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), Schema, output, CancellationToken.None)).IsEqualTo((long)Three);
        output.Position = 0;
        var actual = await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual[0]["d9"]).IsEqualTo(Narrowest);
        await Assert.That(actual[0]["d18"]).IsEqualTo(limit18);
        await Assert.That(actual[0]["d19"]).IsEqualTo(Half);
        await Assert.That(actual[0]["d38"]).IsEqualTo(widest);
        await Assert.That(actual[0]["utc"]).IsEqualTo(minimum);
        await Assert.That(((DateTime)actual[0]["utc"]!).Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(actual[0][Local]).IsEqualTo(maximum);
        await Assert.That(((DateTime)actual[0][Local]!).Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(actual[0]["ms"]).IsEqualTo(new DateTime(maximum.Ticks, DateTimeKind.Utc));
        await Assert.That(actual[0]["ns"]).IsEqualTo(exact);
        await Assert.That(actual[0]["tms"]).IsEqualTo(new TimeOnly(TimeSpan.TicksPerMillisecond));
        await Assert.That(actual[0]["tus"]).IsEqualTo(new TimeOnly(TimeSpan.TicksPerDay - Ten));
        await Assert.That(actual[0]["tns"]).IsEqualTo(TimeOnly.MaxValue);
        await Assert.That(actual[1]["d18"]).IsEqualTo(-limit18);
        await Assert.That(actual[1]["d19"]).IsEqualTo(NegativeHalves);
        await Assert.That(actual[1]["d38"]).IsEqualTo(new SqlExactDecimal(-widest.Coefficient, WideScale));
        await Assert.That(actual[1]["ns"]).IsEqualTo(new NanosecondTimestamp(long.MaxValue, false));
        await Assert.That(actual[1]["utc"]).IsNull();
        foreach (var value in actual[2].Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Publishes physical storage, precision, scale and temporal annotations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesSchema()
    {
        await using var output = new MemoryStream();
        await Assert.That(await Parquet.WriteFieldsAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), Schema, output, CancellationToken.None)).IsEqualTo(0L);
        output.Position = 0;
        var schema = await Parquet.ReadSchemaAsync(output, CancellationToken.None);
        await Assert.That(schema[1].PhysicalType).IsEqualTo(1L);
        await Assert.That(schema[2].PhysicalType).IsEqualTo((long)Two);
        await Assert.That(schema[3].PhysicalType).IsEqualTo(FixedType);
        await Assert.That(schema[3].TypeLength).IsEqualTo((long)FixedWidth);
        await Assert.That(schema[4].TypeLength).IsEqualTo((long)MaximumWidth);
        await Assert.That(schema[4].Precision).IsEqualTo((long)MaximumDigits);
        await Assert.That(schema[4].Scale).IsEqualTo((long)WideScale);
        await Assert.That(schema[4].ConvertedType).IsEqualTo(DecimalConverted);
        await Assert.That(schema[5].ConvertedType).IsEqualTo(MicrosConverted);
        await Assert.That(schema[5].LogicalType).IsEqualTo(TimestampLogical);
        await Assert.That(schema[6].ConvertedType).IsNull();
        await Assert.That(schema[8].ConvertedType).IsNull();
        await Assert.That(schema[9].PhysicalType).IsEqualTo(1L);
        await Assert.That(schema[9].LogicalType).IsEqualTo(TimeLogical);
        await Assert.That(schema[10].PhysicalType).IsEqualTo((long)Two);
        output.Position = 0;
        const string sql = "SELECT sql_type FROM parquet_schema('input') ORDER BY column_id";
        var labels = await output.QuerySchemaAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(labels[4][SqlType]).IsEqualTo("DECIMAL(38,10)");
        await Assert.That(labels[5][SqlType]).IsEqualTo("TIMESTAMP WITH TIME ZONE");
        await Assert.That(labels[6][SqlType]).IsEqualTo("TIMESTAMP");
        await Assert.That(labels[9][SqlType]).IsEqualTo("TIME");
    }

    /// <summary>Rejects values that need rounding, exceed their column or use the wrong clock.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidValues()
    {
        var narrow = ParquetField.Decimal("v", Int32Digits, NarrowScale);
        var utc = ParquetField.Timestamp("v", ParquetTimeUnit.Microseconds, true);
        var nanos = ParquetField.Timestamp("v", ParquetTimeUnit.Nanoseconds, true);
        await RejectAsync(narrow, Rounded);
        await RejectAsync(narrow, TooWide);
        await RejectAsync(narrow, 1D);
        await RejectAsync(utc, new DateTime(1, DateTimeKind.Utc));
        await RejectAsync(utc, new DateTime(0, DateTimeKind.Unspecified));
        await RejectAsync(utc, new DateTime(0, DateTimeKind.Local));
        await RejectAsync(utc, "2020-01-01");
        await RejectAsync(nanos, DateTime.MaxValue.ToUniversalTime());
        await RejectAsync(ParquetField.Time("v", ParquetTimeUnit.Microseconds), TimeOnly.MaxValue);
        await RejectAsync(ParquetField.Time("v", ParquetTimeUnit.Microseconds), 1L);
        await Assert.That(static () => ParquetField.Decimal("v", 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetField.Decimal("v", MaximumDigits + 1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetField.Decimal("v", 1, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetField.Decimal("v", 1, NarrowScale)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetField.Time("v", (ParquetTimeUnit)Ten)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetField.Timestamp("v", (ParquetTimeUnit)(-1), true)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Validates TIME metadata and values from independent files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTimeAnnotations()
    {
        const int converted = 6;
        object?[] values = [1, null];
        Parquet.ReadUuidOrConvert(Time(1), 1, 0, values);
        await Assert.That(values[0]).IsEqualTo(new TimeOnly(TimeSpan.TicksPerMillisecond));
        await Assert.That(values[1]).IsNull();
        var legacy = Time(Two);
        legacy[converted] = TimeMicros;
        values = [(long)Ten];
        Parquet.ReadUuidOrConvert(legacy, Two, 0, values);
        await Assert.That(values[0]).IsEqualTo(new TimeOnly(Ten * Ten));
        legacy[converted] = TimeLogical;
        await Assert.That(() => Parquet.ReadUuidOrConvert(legacy, Two, 0, [])).Throws<FormatException>();
        var nanos = Time(Three);
        await Assert.That(() => Parquet.ReadUuidOrConvert(nanos, Two, 0, [1L])).Throws<FormatException>();
        await Assert.That(() => Parquet.ReadUuidOrConvert(nanos, 1, 0, [])).Throws<FormatException>();
        nanos[converted] = TimeLogical + Two;
        await Assert.That(() => Parquet.ReadUuidOrConvert(nanos, Two, 0, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUuidOrConvert(Time(Two), Two, 0, [-1L])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUuidOrConvert(Time(Two), Two, 0, [TimeSpan.TicksPerDay])).Throws<FormatException>();
    }

    /// <summary>Creates TIME column metadata.</summary>
    /// <param name="unit">Unit union identifier.</param>
    /// <returns>Schema metadata.</returns>
    private static Dictionary<int, object> Time(int unit)
    {
        var temporal = new Dictionary<int, object> { [1] = false, [Two] = new Dictionary<int, object> { [unit] = new Dictionary<int, object>() } };
        return new() { [Ten] = new Dictionary<int, object> { [TimeLogical] = temporal } };
    }

    /// <summary>Writes one value and expects an argument error.</summary>
    /// <param name="field">Field declaration.</param>
    /// <param name="value">Invalid value.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(ParquetField field, object value)
    {
        await using var output = new MemoryStream();
        var rows = new[] { new Dictionary<string, object?> { ["v"] = value } }.ToAsyncEnumerable();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(rows, [field], output, CancellationToken.None)).Throws<ArgumentException>();
    }
}
