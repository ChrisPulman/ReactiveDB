// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks that values of managed file formats become values of the declared SQL types.</summary>
public sealed class ManagedSqlValueTests
{
    /// <summary>Name of the only column.</summary>
    private const string Column = "v";

    /// <summary>Fractional digits of the sample numbers.</summary>
    private const int Scale = 2;

    /// <summary>Total digits of the sample numbers.</summary>
    private const int Precision = 8;

    /// <summary>Digits of the sample numbers without their decimal point.</summary>
    private const int Unscaled = 12_345;

    /// <summary>Base of decimal numbers.</summary>
    private const int Radix = 10;

    /// <summary>Days of the sample duration.</summary>
    private const int Days = 2;

    /// <summary>Milliseconds of the sample duration.</summary>
    private const int Milliseconds = 3;

    /// <summary>First scale that a SQL number cannot have.</summary>
    private const int ExcessiveScale = 39;

    /// <summary>Row count of the table tests.</summary>
    private const int RowCount = 1;

    /// <summary>One second before the Unix epoch, counted from the ORC epoch.</summary>
    private const long BeforeEpoch = -1_420_070_401;

    /// <summary>Half a second.</summary>
    private const int HalfSecond = 500_000_000;

    /// <summary>Avro schema of an exact number.</summary>
    private const string DecimalType = """{"type":"bytes","logicalType":"decimal","precision":8,"scale":2}""";

    /// <summary>Avro schema of a number that stores its own scale.</summary>
    private const string BigDecimalType = """{"type":"bytes","logicalType":"big-decimal"}""";

    /// <summary>Avro schema of a duration.</summary>
    private const string DurationType = """{"type":"fixed","name":"d","size":12,"logicalType":"duration"}""";

    /// <summary>Exact sample number, 123.45.</summary>
    private static readonly AvroDecimal Number = new(Unscaled, Scale);

    /// <summary>Converts each Avro value type, also inside containers and unions.</summary>
    /// <param name="name">Case name.</param>
    /// <param name="declaration">Declared SQL type.</param>
    /// <param name="expected">Described value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("decimal", "DECIMAL(8,2)", "123.45")]
    [Arguments("decimal", "VARCHAR", "'123.45'")]
    [Arguments("decimals", "DECIMAL(8,2)[]", "[123.45,null]")]
    [Arguments("nullable-decimals", "DECIMAL(8,2)[]", "[123.45,null]")]
    [Arguments("map", "MAP(VARCHAR, DECIMAL(8,2))", "<'k'=123.45>")]
    [Arguments("nullable-map", "MAP(VARCHAR, DECIMAL(8,2))", "<'k'=123.45>")]
    [Arguments("record", "STRUCT(a DECIMAL(8,2))", "{a:123.45}")]
    [Arguments("union", "VARCHAR", "'123.45'")]
    [Arguments("instant", "VARCHAR", "'2023-11-14 22:13:20.123456789+00:00'")]
    [Arguments("nullable-instant", "TIMESTAMP_NS", "2023-11-14 22:13:20.123456789")]
    [Arguments("clock", "VARCHAR", "'2023-11-14 22:13:20.123456789'")]
    [Arguments("duration", "INTERVAL", "1 months 2 days 3000 microseconds")]
    public async Task ConvertsAvroValues(string name, string declaration, string expected)
    {
        const long nanoseconds = 1_700_000_000_123_456_789;
        const string map = $$"""{"type":"map","values":{{DecimalType}}}""";
        const string list = $$"""{"type":"array","items":["null",{{DecimalType}}]}""";
        const string instant = """{"type":"long","logicalType":"timestamp-nanos"}""";
        var record = new Dictionary<string, object?> { ["a"] = Number };
        var entries = new Dictionary<string, object?> { ["k"] = Number };
        var (type, value) = name switch
        {
            "decimal" => (DecimalType, (object)Number),
            "decimals" => (list, new object?[] { Number, null }),
            "nullable-decimals" => ($"""["null",{list}]""", new object?[] { Number, null }),
            "map" => (map, entries),
            "nullable-map" => ($"""[{map},"null"]""", entries),
            "record" => ($$"""{"type":"record","name":"s","fields":[{"name":"a","type":{{DecimalType}}}]}""", record),
            "union" => ($"""["null","int",{DecimalType}]""", new AvroUnion(Scale, Number)),
            "instant" => (instant, new AvroNanoseconds(nanoseconds)),
            "nullable-instant" => ($"""["null",{instant}]""", new AvroNanoseconds(nanoseconds)),
            "clock" => ("""{"type":"long","logicalType":"local-timestamp-nanos"}""", new AvroNanoseconds(nanoseconds)),
            _ => (DurationType, new AvroDuration(1, Days, Milliseconds)),
        };

        await Assert.That(await ReadAvroAsync(type, value, declaration)).IsEqualTo(expected);
    }

    /// <summary>Rejects Avro values outside the SQL range instead of changing them.</summary>
    /// <param name="scale">Scale of a number, or null for a duration.</param>
    /// <param name="digits">Decimal digits of a number.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(-1, 1)]
    [Arguments(ExcessiveScale, 1)]
    [Arguments(0, ExcessiveScale)]
    [Arguments(null, 0)]
    public async Task RejectsAvroValuesOutsideTheSqlRange(int? scale, int digits)
    {
        var value = scale is { } places ? (object)new AvroDecimal(BigInteger.Pow(Radix, digits), places) : new AvroDuration(uint.MaxValue, 0, 0);

        await Assert.That(async () => await ReadAvroAsync(scale is null ? DurationType : BigDecimalType, value, "VARCHAR")).Throws<FormatException>();
    }

    /// <summary>Converts exact numbers, timestamps and maps of an ORC file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConvertsOrcValues()
    {
        using var root = new TransferRoot();
        await using (var output = File.Create(root.Combine("data.orc")))
        {
            OrcColumn[] columns =
            [
                new("d", OrcColumnKind.Decimal) { Precision = Precision, Scale = Scale }, new("t", OrcColumnKind.Timestamp), new("i", OrcColumnKind.TimestampInstant),
                new("m", OrcColumnKind.Map) { Children = [new("key", OrcColumnKind.String), new("value", OrcColumnKind.Int)] },
            ];
            var map = new Dictionary<object, object?> { ["k"] = 1 };
            object?[] row = [new OrcDecimal(Unscaled, Scale), new OrcTimestamp(1, HalfSecond, false, "UTC"), new OrcTimestamp(1, HalfSecond, true, null), map];
            object?[][] rows = [row];
            await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), CancellationToken.None);
        }

        var reader = OrcFile.CreateSqlReader(new Dictionary<string, string> { ["d"] = "DECIMAL(8,2)", ["t"] = "TIMESTAMP", ["i"] = "TIMESTAMPTZ", ["m"] = "MAP(VARCHAR, INTEGER)" });
        var actual = await QueryAsync(root, "read_orc", reader, "SELECT d, t, i, m FROM read_orc('data.orc')");

        await Assert.That(string.Concat(actual)).IsEqualTo("{d:123.45,t:2015-01-01T00:00:01.5000000,i:2015-01-01T00:00:01.5000000+00:00,m:<'k'=1>}");
    }

    /// <summary>Stops a scan after the first row, and reports damage and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OrcScansStopEarly()
    {
        await using var content = new MemoryStream();
        object?[][] rows = [[1], [Days]];
        await OrcFile.WriteAsync(content, [new(Column, OrcColumnKind.Int)], rows.ToAsyncEnumerable(), CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();

        content.Position = 0;
        var row = await OrcFile.ReadSqlAsync(content, CancellationToken.None).FirstAsync(cancellation.Token);
        await Assert.That(row[Column]).IsEqualTo(1);

        content.Position = 0;
        await Assert.That(await OrcFile.ReadSqlAsync(content, cancellation.Token).CountAsync(consumer.Token)).IsEqualTo(rows.Length);

        content.Position = 0;
        await using var scan = OrcFile.ReadSqlAsync(content, cancellation.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await scan.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await scan.MoveNextAsync()).Throws<OperationCanceledException>();

        await using var damaged = new MemoryStream(new byte[Days]);
        await Assert.That(async () => await OrcFile.ReadSqlAsync(damaged, CancellationToken.None).FirstAsync()).Throws<FormatException>();
    }

    /// <summary>Converts nested ORC containers and unions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConvertsNestedOrcValues()
    {
        var number = new OrcDecimal(Unscaled, Scale);
        var value = new Dictionary<string, object?> { ["a"] = new object?[] { number, null }, ["u"] = new OrcUnion(0, number) };

        await Assert.That(LakehouseFixture.Describe(OrcFile.SqlValue(value))).IsEqualTo("{a:[123.45,null],u:123.45}");
    }

    /// <summary>Keeps the instant of ORC timestamps around the Unix epoch.</summary>
    /// <param name="seconds">Seconds since the ORC epoch.</param>
    /// <param name="nanoseconds">Fraction of the second.</param>
    /// <param name="zone">Writer time zone, or null for an instant.</param>
    /// <param name="expected">Nanoseconds since the Unix epoch.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(BeforeEpoch, HalfSecond, null, -1_500_000_000L)]
    [Arguments(BeforeEpoch, 0, "UTC", -1_000_000_000L)]
    [Arguments(BeforeEpoch + 1, HalfSecond, "Etc/UTC", 500_000_000L)]
    [Arguments(BeforeEpoch + 1, 0, "GMT", 0L)]
    public async Task ConvertsOrcTimestamps(long seconds, int nanoseconds, string? zone, long expected) =>
        await Assert.That(OrcFile.SqlValue(new OrcTimestamp(seconds, nanoseconds, zone is null, zone))).IsEqualTo(new NanosecondTimestamp(expected, zone is null));

    /// <summary>Rejects ORC values that SQL cannot represent exactly.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsOrcValuesOutsideTheSqlRange()
    {
        await Assert.That(static () => OrcFile.SqlValue(new OrcDecimal(1, -1))).Throws<FormatException>();
        await Assert.That(static () => OrcFile.SqlValue(new OrcDecimal(1, ExcessiveScale))).Throws<FormatException>();
        await Assert.That(static () => OrcFile.SqlValue(new OrcDecimal(BigInteger.Pow(Radix, ExcessiveScale), 0))).Throws<FormatException>();
        await Assert.That(static () => OrcFile.SqlValue(new OrcTimestamp(0, 0, false, "America/New_York"))).Throws<NotSupportedException>();
    }

    /// <summary>Converts the Avro and ORC data files of a version 2 Iceberg table.</summary>
    /// <param name="format">Data file format.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("AVRO")]
    [Arguments("ORC")]
    public async Task ConvertsIcebergDataFiles(string format)
    {
        await using var content = new MemoryStream();
        if (format == "ORC")
        {
            object?[][] rows = [[new OrcDecimal(Unscaled, Scale)]];
            await OrcFile.WriteAsync(content, [new(Column, OrcColumnKind.Decimal) { Precision = Precision, Scale = Scale }], rows.ToAsyncEnumerable(), CancellationToken.None);
        }
        else
        {
            await WriteAvroAsync(content, DecimalType, Number);
        }

        using var root = new TransferRoot();
        foreach (var file in await IcebergMixedFixture.FilesAsync(("data.bin", format, content.ToArray(), RowCount)))
        {
            await File.WriteAllBytesAsync(root.Combine(file.Key), file.Value);
        }

        await File.WriteAllTextAsync(root.Combine("metadata.json"), """{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""");
        var reader = IcebergTable.CreateSqlReader(new Dictionary<string, string> { [Column] = "DECIMAL(8,2)" });
        var actual = await QueryAsync(root, "iceberg_scan", reader, "SELECT v FROM iceberg_scan('metadata.json')");

        await Assert.That(string.Concat(actual)).IsEqualTo("{v:123.45}");
    }

    /// <summary>Reads one Avro value as described text.</summary>
    /// <param name="type">Avro type.</param>
    /// <param name="value">Logical value.</param>
    /// <param name="declaration">Declared SQL type.</param>
    /// <returns>Described value.</returns>
    private static async Task<string> ReadAvroAsync(string type, object? value, string declaration)
    {
        using var root = new TransferRoot();
        await using (var output = File.Create(root.Combine("data.avro")))
        {
            await WriteAvroAsync(output, type, value);
        }

        var reader = AvroFile.CreateSqlReader(new Dictionary<string, string> { [Column] = declaration });
        var rows = await QueryAsync(root, "read_avro", reader, "SELECT v FROM read_avro('data.avro')");
        return rows[0]["{v:".Length..^1];
    }

    /// <summary>Writes one logical Avro value.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="type">Avro type.</param>
    /// <param name="value">Logical value.</param>
    /// <returns>Completion.</returns>
    private static Task WriteAvroAsync(Stream output, string type, object? value)
    {
        const int blockSize = 1024;
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Column] = value }];
        var schema = $$"""{"type":"record","name":"r","fields":[{"name":"v","type":{{type}}}]}""";
        return AvroFile.WriteLogicalAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, blockSize, CancellationToken.None);
    }

    /// <summary>Runs a query with one registered reader.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="function">SQL function.</param>
    /// <param name="reader">Registered reader.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Described rows.</returns>
    private static Task<string[]> QueryAsync(TransferRoot root, string function, SqlFileReader reader, string sql)
    {
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { [function] = reader } };
        return LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None));
    }
}
