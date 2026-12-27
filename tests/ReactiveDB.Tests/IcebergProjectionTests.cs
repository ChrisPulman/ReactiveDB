// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks how version 3 schemas read Parquet, Avro and ORC data files.</summary>
public sealed class IcebergProjectionTests
{
    /// <summary>Second field of a map entry.</summary>
    private const string ValueField = "value";

    /// <summary>Second identifier or element.</summary>
    private const int Second = 2;

    /// <summary>Third identifier or element.</summary>
    private const int Third = 3;

    /// <summary>Fourth identifier.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth identifier or element.</summary>
    private const int Fifth = 5;

    /// <summary>Sixth identifier.</summary>
    private const int Sixth = 6;

    /// <summary>Seventh identifier.</summary>
    private const int Seventh = 7;

    /// <summary>Digits of a small decimal.</summary>
    private const int Precision = 9;

    /// <summary>Digits of the widest decimal.</summary>
    private const int WidePrecision = 38;

    /// <summary>Stored column name.</summary>
    private const string Stored = "s";

    /// <summary>Changed data format entry.</summary>
    private const string Format = "file_format";

    /// <summary>One Avro array element.</summary>
    private static readonly object?[] OneElement = [1];

    /// <summary>Stored values are renamed and promoted.</summary>
    /// <param name="kind">Stored type.</param>
    /// <param name="type">Table type.</param>
    /// <param name="expected">Expected value, or null when the type does not match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("bool", "boolean", "true")]
    [Arguments("int", "int", "7")]
    [Arguments("int", "long", "7")]
    [Arguments("long", "long", "8")]
    [Arguments("float", "float", "1.5")]
    [Arguments("float", "double", "1.5")]
    [Arguments("double", "double", "2.5")]
    [Arguments("decimal", "decimal(9,2)", "1.25")]
    [Arguments("exact", "decimal(38,2)", "1234567890123456789012345678901234.56")]
    [Arguments("date", "date", "2024-02-29")]
    [Arguments("date", "timestamp", "2024-02-29T00:00:00.0000000")]
    [Arguments("time", "time", "01:02:03.0000000")]
    [Arguments("micros", "timestamp", "2024-02-29T01:02:03.0000000")]
    [Arguments("micros", "timestamp_ns", "2024-02-29T01:02:03.0000000")]
    [Arguments("nanos", "timestamp_ns", "1ns")]
    [Arguments("text", "string", "'x'")]
    [Arguments("uuid", "uuid", "00112233-4455-6677-8899-aabbccddeeff")]
    [Arguments("uuid", "binary", "x00112233445566778899AABBCCDDEEFF")]
    [Arguments("uuid", "fixed[16]", "x00112233445566778899AABBCCDDEEFF")]
    [Arguments("uuid", "fixed[15]", null)]
    [Arguments("text", "uuid", null)]
    [Arguments("text", "fixed[1]", null)]
    [Arguments("text", "binary", null)]
    [Arguments("text", "boolean", null)]
    [Arguments("text", "decimal(9,2)", null)]
    [Arguments("text", "date", null)]
    [Arguments("text", "time", null)]
    [Arguments("text", "timestamp", null)]
    [Arguments("text", "variant", null)]
    [Arguments("text", "unknown", null)]
    [Arguments("date", "timestamptz", null)]
    [Arguments("long", "int", null)]
    [Arguments("text", "long", null)]
    [Arguments("double", "float", null)]
    [Arguments("text", "double", null)]
    [Arguments("int", "string", null)]
    public async Task ReadsParquetValue(string kind, string type, string? expected)
    {
        var (field, value) = ParquetValue(kind);
        var table = new IcebergLineageFixture { Fields = $$"""{"id":1,"name":"v","required":true,"type":"{{type}}"}""" };
        table.AddData(await LakehouseFixture.ParquetAsync([field.WithFieldId(1)], new Dictionary<string, object?> { [Stored] = value }), 1);

        if (expected is null)
        {
            await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("'v'");
        }
        else
        {
            await Assert.That(await table.ReadAsync()).IsEquivalentTo([$"{{v:{expected}}}"]);
        }
    }

    /// <summary>Nested fields follow their identifiers through records, lists and maps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsNestedParquet()
    {
        const string fields = """
            {"id":1,"name":"r","required":false,"type":{"type":"struct","fields":[{"id":2,"name":"a","required":false,"type":"long"},{"id":9,"name":"added","required":true,"type":"int","initial-default":5}]}},
            {"id":3,"name":"l","required":false,"type":{"type":"list","element-id":4,"element-required":false,"element":"long"}},
            {"id":5,"name":"m","required":false,"type":{"type":"map","key-id":6,"key":"string","value-id":7,"value-required":false,"value":"long"}}
            """;
        var physical = new[]
        {
            ParquetField.Struct("x", [ParquetField.Scalar("y", typeof(int)).WithFieldId(Second)]).WithFieldId(1),
            ParquetField.List("z", ParquetField.Scalar("element", typeof(int)).WithFieldId(Fourth)).WithFieldId(Third),
            ParquetField.Map("w", ParquetField.Scalar("key", typeof(string)).WithFieldId(Sixth).AsRequired(), ParquetField.Scalar(ValueField, typeof(int)).WithFieldId(Seventh)).WithFieldId(Fifth),
        };
        var row = new Dictionary<string, object?>
        {
            ["x"] = new Dictionary<string, object?> { ["y"] = 1 },
            ["z"] = new object?[] { Second, null },
            ["w"] = new KeyValuePair<object, object?>[] { new("k", Third), new("n", null) },
        };
        var table = new IcebergLineageFixture { Fields = fields };
        table.AddData(await LakehouseFixture.ParquetAsync(physical, row), 1);
        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{r:{a:1,added:5},l:[2,null],m:<'k'=3,'n'=null>}"]);

        table.Fields = """{"id":2,"name":"moved","required":false,"type":"int"}""";
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("another record");
    }

    /// <summary>A scalar cannot be read as a nested type, and a required value cannot be null.</summary>
    /// <param name="type">Table type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"struct","fields":[]}""")]
    [Arguments("""{"type":"list","element-id":4,"element-required":false,"element":"long"}""")]
    [Arguments("""{"type":"map","key-id":6,"key":"string","value-id":7,"value-required":false,"value":"long"}""")]
    public async Task RejectsScalarAsNested(string type)
    {
        var table = new IcebergLineageFixture { Fields = $$"""{"id":1,"name":"v","required":true,"type":{{type}}}""" };
        await table.AddNumbersAsync(1);
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("'v'");

        var empty = new IcebergLineageFixture { Fields = table.Fields };
        empty.AddData(await LakehouseFixture.ParquetAsync([ParquetField.Scalar(Stored, typeof(int)).WithFieldId(1)], new Dictionary<string, object?> { [Stored] = null }), 1);
        await Assert.That(async () => await empty.ReadAsync()).Throws<FormatException>().WithMessageContaining("null in the required field");
    }

    /// <summary>Data files need distinct field identifiers.</summary>
    /// <param name="first">First identifier, or a negative value for none.</param>
    /// <param name="second">Second identifier, or a negative value for none.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1, -1, "Name mapping is unsupported")]
    [Arguments(1, 1, "repeats a field identifier")]
    public async Task RejectsInvalidIdentifiers(int first, int second, string message)
    {
        var fields = new[] { ParquetField.Scalar("a", typeof(int)), ParquetField.Scalar("b", typeof(int)) };
        fields[0] = first < 0 ? fields[0] : fields[0].WithFieldId(first);
        fields[1] = second < 0 ? fields[1] : fields[1].WithFieldId(second);
        var table = new IcebergLineageFixture();
        table.AddData(await LakehouseFixture.ParquetAsync(fields, new Dictionary<string, object?> { ["a"] = 1, ["b"] = Second }), 1);

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Avro logical values and nested identifiers use the table schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsAvro()
    {
        const string schema = """
            {"type":"record","name":"r","fields":[
            {"name":"d","field-id":1,"type":{"type":"bytes","logicalType":"decimal","precision":9,"scale":2}},
            {"name":"t","field-id":2,"type":["null",{"type":"long","logicalType":"timestamp-nanos"}]},
            {"name":"m","field-id":3,"type":{"type":"map","values":"int","key-id":4,"value-id":5}},
            {"name":"e","field-id":6,"type":{"type":"array","items":{"type":"record","name":"kv","fields":[{"name":"key","field-id":7,"type":"int"},{"name":"value","field-id":8,"type":["null","string"]}]}}},
            {"name":"u","type":"int"}]}
            """;
        const string fields = """
            {"id":1,"name":"d","required":true,"type":"decimal(9,2)"},{"id":2,"name":"t","required":false,"type":"timestamptz_ns"},
            {"id":3,"name":"m","required":true,"type":{"type":"map","key-id":4,"key":"string","value-id":5,"value-required":true,"value":"long"}},
            {"id":6,"name":"e","required":true,"type":{"type":"map","key-id":7,"key":"int","value-id":8,"value-required":false,"value":"string"}}
            """;
        var row = new Dictionary<string, object?>
        {
            ["d"] = Convert.FromHexString("7D"),
            ["t"] = 1L,
            ["m"] = new Dictionary<string, object?> { ["k"] = Fifth },
            ["e"] = new object?[] { new Dictionary<string, object?> { ["key"] = 1, [ValueField] = "a" }, new Dictionary<string, object?> { ["key"] = Second, [ValueField] = null } },
            ["u"] = 0,
        };
        var table = new IcebergLineageFixture { Fields = fields };
        table.AddData(await AvroAsync(schema, row), 1, (Format, "AVRO"));

        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{d:1.25,t:1ns,m:<'k'=5>,e:<1='a',2=null>}"]);
    }

    /// <summary>Lists that are not key and value records, and oversized decimals, are errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidAvro()
    {
        const string map = """{"id":1,"name":"v","required":true,"type":{"type":"map","key-id":2,"key":"int","value-id":3,"value-required":false,"value":"int"}}""";
        await RejectAvroAsync(map, """{"type":"array","items":"int"}""", OneElement, "cannot be read as Map");
        const string entries = """{"type":"array","items":{"type":"record","name":"kv","fields":[{"name":"key","type":["null","int"]}]}}""";
        object?[] withoutKey = [new Dictionary<string, object?> { ["key"] = null }];
        await RejectAvroAsync(map, entries, withoutKey, "cannot be read as Map");
        const string number = """{"id":1,"name":"v","required":true,"type":"decimal(38,0)"}""";
        const string stored = """{"type":"bytes","logicalType":"decimal","precision":60,"scale":0}""";
        foreach (var digits in new[] { '4', '1' })
        {
            var value = System.Numerics.BigInteger.Parse($"{digits}{new string('0', digits == '4' ? WidePrecision + Seventh : WidePrecision)}", System.Globalization.CultureInfo.InvariantCulture);
            await RejectAvroAsync(number, stored, value.ToByteArray(isBigEndian: true), "outside the supported range");
        }
    }

    /// <summary>ORC identifiers come from the column attributes.</summary>
    /// <param name="identifier">Attribute value.</param>
    /// <param name="expected">Expected row, or null for an invalid identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1", "{n:1}")]
    [Arguments("x", null)]
    [Arguments("", null)]
    public async Task ReadsOrc(string identifier, string? expected)
    {
        const int structKind = 12;
        const int integerKind = 3;
        byte[][] types = [OrcFixture.EncodeType(structKind, [1], ["v"]), OrcFixture.EncodeType(integerKind, [], [], identifier)];
        await using var content = OrcFixture.CreateEncoded(1, types, [(1, 1, [0xff, 0x02])], [(0, 0), (0, 0)]);
        var table = new IcebergLineageFixture();
        table.AddData(content.ToArray(), 1, (Format, "ORC"));

        if (expected is null)
        {
            await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("field identifier");
        }
        else
        {
            await Assert.That(await table.ReadAsync()).IsEquivalentTo([expected]);
        }
    }

    /// <summary>ORC decimals and timestamps become engine values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsOrcLogicalValues()
    {
        const int structKind = 12;
        const int timestampKind = 9;
        const int decimalKind = 14;
        await using var content = OrcFixture.CreateEncoded(
            1,
            [OrcFixture.EncodeType(structKind, [1, Second], ["d", "t"]), OrcFixture.EncodeType(decimalKind, [], [], "1"), OrcFixture.EncodeType(timestampKind, [], [], "2")],
            [(1, 1, [0xfa, 0x01]), (1, Fifth, [0xff, 0x04]), (Second, 1, [0xff, 0x00]), (Second, Fifth, [0xff, 0x08])],
            [(0, 0), (0, 0), (0, 0)],
            zone: "UTC");
        var table = new IcebergLineageFixture { Fields = """{"id":1,"name":"d","required":true,"type":"decimal(9,2)"},{"id":2,"name":"t","required":true,"type":"timestamp_ns"}""" };
        table.AddData(content.ToArray(), 1, (Format, "ORC"));

        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{d:1.25,t:1420070400000000001ns}"]);
    }

    /// <summary>Checks that one Avro value is an error.</summary>
    /// <param name="field">Table field.</param>
    /// <param name="type">Avro type.</param>
    /// <param name="value">Stored value.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Completion.</returns>
    private static async Task RejectAvroAsync(string field, string type, object value, string message)
    {
        var table = new IcebergLineageFixture { Fields = field };
        var schema = $$"""{"type":"record","name":"r","fields":[{"name":"s","field-id":1,"type":{{type}}}]}""";
        table.AddData(await AvroAsync(schema, new Dictionary<string, object?> { [Stored] = value }), 1, (Format, "AVRO"));
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Encodes one Avro record.</summary>
    /// <param name="schema">Writer schema.</param>
    /// <param name="row">Record.</param>
    /// <returns>File content.</returns>
    private static async Task<byte[]> AvroAsync(string schema, IReadOnlyDictionary<string, object?> row)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, new[] { row }.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Creates one stored field and its value.</summary>
    /// <param name="kind">Stored type.</param>
    /// <returns>The field and value.</returns>
    private static (ParquetField Field, object Value) ParquetValue(string kind)
    {
        const long wide = 8;
        const float single = 1.5F;
        const double number = 2.5;
        const decimal exact = 1.25M;
        var date = DateOnly.Parse("2024-02-29", System.Globalization.CultureInfo.InvariantCulture);
        var time = TimeOnly.Parse("01:02:03", System.Globalization.CultureInfo.InvariantCulture);
        return kind switch
        {
            "bool" => (ParquetField.Scalar(Stored, typeof(bool)), true),
            "int" => (ParquetField.Scalar(Stored, typeof(int)), Seventh),
            "long" => (ParquetField.Scalar(Stored, typeof(long)), wide),
            "float" => (ParquetField.Scalar(Stored, typeof(float)), single),
            "double" => (ParquetField.Scalar(Stored, typeof(double)), number),
            "decimal" => (ParquetField.Decimal(Stored, Precision, Second), exact),
            "exact" => (ParquetField.Decimal(Stored, WidePrecision, Second), ExactDecimal.Parse("1234567890123456789012345678901234.56")),
            "date" => (ParquetField.Scalar(Stored, typeof(DateOnly)), date),
            "time" => (ParquetField.Time(Stored, ParquetTimeUnit.Microseconds), time),
            "micros" => (ParquetField.Timestamp(Stored, ParquetTimeUnit.Microseconds, false), date.ToDateTime(time)),
            "nanos" => (ParquetField.Timestamp(Stored, ParquetTimeUnit.Nanoseconds, false), new NanosecondTimestamp(1, false)),
            "uuid" => (ParquetField.Scalar(Stored, typeof(byte[])), Convert.FromHexString("00112233445566778899AABBCCDDEEFF")),
            _ => (ParquetField.Scalar(Stored, typeof(string)), "x"),
        };
    }
}
