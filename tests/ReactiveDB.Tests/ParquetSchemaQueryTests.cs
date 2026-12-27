// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests schema SQL on independent empty nested fixtures.</summary>
public sealed class ParquetSchemaQueryTests
{
    /// <summary>Complete metadata projection.</summary>
    private const string SchemaSql = "SELECT * FROM parquet_schema('input')";

    /// <summary>Logical type output column.</summary>
    private const string LogicalColumn = "logical_type";

    /// <summary>Derived type output column.</summary>
    private const string SqlColumn = "sql_type";

    /// <summary>Rejects contradictory and invalid decimal annotations.</summary>
    /// <param name="annotation">Compact annotation bytes.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("6C5C15041500000000")]
    [Arguments("6C5C15031512000000")]
    [Arguments("6C5C15141512000000")]
    [Arguments("250A1506151215541C5C15041512000000")]
    [Arguments("25001504151215541C5C15041512000000")]
    [Arguments("250A4C1C000000")]
    [Arguments("6C5C15041550000000")]
    public async Task RejectsInvalidDecimal(string annotation)
    {
        var footer = Convert.FromHexString($"1502192C480172150200150E15201502180178{annotation}1600190C00");
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        await Assert.That(async () => await Parquet.ReadSchemaAsync(stream, default)).Throws<FormatException>();
    }

    /// <summary>Checks preorder, nulls, typed filters and aggregation.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesNestedEmptySchema()
    {
        var footer = Convert.FromHexString("1502193C48017215020048016715020015022502180178001600190C00");
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in stream.QuerySchemaAsync(SchemaSql, default))
        {
            rows.Add(row);
        }

        const int rowCount = 3;
        using var firstToken = new CancellationTokenSource();
        using var secondToken = new CancellationTokenSource();
        await using (var iterator = stream.QuerySchemaAsync(SchemaSql, firstToken.Token).GetAsyncEnumerator(secondToken.Token))
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        await Assert.That(rows.Count).IsEqualTo(rowCount);
        await Assert.That(rows[0]["name"]).IsEqualTo("r");
        await Assert.That(rows[0]["type"]).IsNull();
        await Assert.That(rows[2]["type"]).IsEqualTo("INT32");
        await Assert.That(rows[2]["num_children"]).IsNull();
        await foreach (var row in stream.QuerySchemaAsync("SELECT COUNT(*) AS total FROM parquet_schema('input') WHERE type = 'INT32'", default))
        {
            await Assert.That(row["total"]).IsEqualTo(1L);
        }

        rows.Clear();
        await foreach (var row in stream.QuerySchemaAsync("SELECT name, 'literal' AS label FROM parquet_schema('input') ORDER BY name DESC", default))
        {
            rows.Add(row);
        }

        await Assert.That(rows[0]["name"]).IsEqualTo("x");
        await Assert.That(rows[0]["label"]).IsEqualTo("literal");
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(static () => Parquet.QuerySchemaAsync(null!, SchemaSql, default)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QuerySchemaAsync(null!, default)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QuerySchemaAsync("SELECT 1 FROM \"parquet_schema('input')\"", default)).Throws<FormatException>();
        await Assert.That(() => stream.QuerySchemaAsync("SELECT 'parquet_schema(''input'')' FROM input", default)).Throws<FormatException>();
    }

    /// <summary>Projects exact schema paths even when leaf names or dotted spellings collide.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ProjectsExactFieldPaths()
    {
        await using var stream = SchemaFixture("1502196C480172150600150225021803612E7800480161150200150225021801780048016215020015022502180178001600190C00");
        var expected = new string[][] { [], ["a.x"], ["a"], ["a", "x"], ["b"], ["b", "x"] };
        var index = 0;
        const string sql = "SELECT field_path AS path, LIST_EXTRACT(field_path, 1) AS first_segment FROM parquet_schema('input') ORDER BY column_id";
        await foreach (var row in stream.QuerySchemaAsync(sql, default))
        {
            var path = (IReadOnlyList<string>)row["path"]!;
            await Assert.That(path).IsEquivalentTo(expected[index], TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(row["first_segment"]).IsEqualTo(index == 0 ? null : expected[index][0]);
            index++;
        }

        await Assert.That(index).IsEqualTo(expected.Length);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks decimal annotation formatting independently.</summary>
    /// <param name="annotation">Compact annotation bytes.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("250A1504151215541C5C15041512000000")]
    [Arguments("6C5C15041512000000")]
    public async Task QueriesDecimalAnnotation(string annotation)
    {
        var footer = Convert.FromHexString($"1502192C480172150200150E15201502180178{annotation}1600190C00");
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        await foreach (var row in stream.QuerySchemaAsync("SELECT logical_type, sql_type FROM parquet_schema('input') WHERE name = 'x'", default))
        {
            await Assert.That(row[LogicalColumn]).IsEqualTo("DecimalType(scale=2, precision=9)");
            await Assert.That(row[SqlColumn]).IsEqualTo("DECIMAL(9,2)");
        }
    }

    /// <summary>Checks signed integer and timestamp annotation parameters.</summary>
    /// <param name="annotation">Independent compact logical union bytes.</param>
    /// <param name="label">Expected complete label.</param>
    /// <param name="sqlType">Expected SQL type.</param>
    /// <returns>The verification task.</returns>
    [Test]
        [Arguments("1C0000", "StringType()", "VARCHAR")]
    [Arguments("4C0000", "EnumType()", "VARCHAR")]
    [Arguments("6C0000", "DateType()", "DATE")]
    [Arguments("BC0000", "NullType()", "NULL")]
    [Arguments("CC0000", "JsonType()", "JSON")]
    [Arguments("DC0000", "BsonType()", "INTEGER")]
    [Arguments("EC0000", "UUIDType()", "UUID")]
    [Arguments("FC0000", "Float16Type()", "FLOAT")]
    [Arguments("0C200000", "VariantType()", "INTEGER")]
    [Arguments("AC1308110000", "IntType(bitWidth=8, isSigned=true)", "TINYINT")]
    [Arguments("AC1308120000", "IntType(bitWidth=8, isSigned=false)", "UTINYINT")]
    [Arguments("AC1310110000", "IntType(bitWidth=16, isSigned=true)", "SMALLINT")]
    [Arguments("AC1310120000", "IntType(bitWidth=16, isSigned=false)", "USMALLINT")]
    [Arguments("AC1340110000", "IntType(bitWidth=64, isSigned=true)", "BIGINT")]
    [Arguments("AC1340120000", "IntType(bitWidth=64, isSigned=false)", "UBIGINT")]
    [Arguments("7C111C1C00000000", "TimeType(isAdjustedToUTC=true, unit=TimeUnit(MILLIS=MilliSeconds()))", "TIME WITH TIME ZONE")]
    [Arguments("7C121C2C00000000", "TimeType(isAdjustedToUTC=false, unit=TimeUnit(MICROS=MicroSeconds()))", "TIME")]
    [Arguments("8C121C1C00000000", "TimestampType(isAdjustedToUTC=false, unit=TimeUnit(MILLIS=MilliSeconds()))", "TIMESTAMP_MS")]
    [Arguments("8C121C2C00000000", "TimestampType(isAdjustedToUTC=false, unit=TimeUnit(MICROS=MicroSeconds()))", "TIMESTAMP")]
    [Arguments("8C121C3C00000000", "TimestampType(isAdjustedToUTC=false, unit=TimeUnit(NANOS=NanoSeconds()))", "TIMESTAMP_NS")]
    [Arguments("AC1320110000", "IntType(bitWidth=32, isSigned=true)", "INTEGER")]
    [Arguments("AC1320120000", "IntType(bitWidth=32, isSigned=false)", "UINTEGER")]
    [Arguments("8C111C1C00000000", "TimestampType(isAdjustedToUTC=true, unit=TimeUnit(MILLIS=MilliSeconds()))", "TIMESTAMP WITH TIME ZONE")]
    public async Task QueriesParameterizedAnnotation(string annotation, string label, string sqlType)
    {
        var footer = Convert.FromHexString($"1502192C480172150200150225021801786C{annotation}001600190C00");
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        await foreach (var row in stream.QuerySchemaAsync("SELECT logical_type, sql_type FROM parquet_schema('input') WHERE name = 'x'", default))
        {
            await Assert.That(row[LogicalColumn]).IsEqualTo(label);
            await Assert.That(row[SqlColumn]).IsEqualTo(sqlType);
        }
    }

    /// <summary>Propagates cancellation and rejects unreadable sources.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CancelsAndValidates()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var stream = new MemoryStream();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in stream.QuerySchemaAsync(SchemaSql, cancellation.Token))
            {
                _ = row;
            }
        });
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await foreach (var row in closed.QuerySchemaAsync(SchemaSql, default))
            {
                _ = row;
            }
        });
    }

    /// <summary>Checks legacy converted labels and unknown numeric labels.</summary>
    /// <param name="value">Encoded enum value.</param>
    /// <param name="expected">The expected label.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("00", "UTF8")]
    [Arguments("08", "ENUM")]
    [Arguments("0C", "DATE")]
    [Arguments("26", "JSON")]
    [Arguments("0E", "TIME_MILLIS")]
    [Arguments("14", "TIMESTAMP_MICROS")]
    [Arguments("16", "UINT_8")]
    [Arguments("24", "INT_64")]
    [Arguments("01", "-1")]
    [Arguments("2C", "22")]
    public async Task QueriesConvertedType(string value, string expected)
    {
        await using var stream = SchemaFixture($"1502192C4801721502001502250218017825{value}001600190C00");
        await foreach (var row in stream.QuerySchemaAsync("SELECT converted_type FROM parquet_schema('input') WHERE name = 'x'", default))
        {
            await Assert.That(row["converted_type"]).IsEqualTo(expected);
        }
    }

    /// <summary>Rejects malformed logical unions.</summary>
    /// <param name="annotation">The malformed logical type.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("0C220000")]
    [Arguments("8C111C000000")]
    [Arguments("8C111C4C00000000")]
    public async Task RejectsMalformedLogicalType(string annotation)
    {
        await using var stream = SchemaFixture($"1502192C480172150200150225021801786C{annotation}001600190C00");
        await Assert.ThrowsAsync<FormatException>(async () =>
        {
            await foreach (var row in stream.QuerySchemaAsync(SchemaSql, default))
            {
                _ = row;
            }
        });
    }

    /// <summary>Preserves annotated group labels.</summary>
    /// <param name="annotation">The group annotation.</param>
    /// <param name="expected">Its label.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("2C", "MapType()")]
    [Arguments("3C", "ListType()")]
    public async Task QueriesGroupAnnotation(string annotation, string expected)
    {
        await using var stream = SchemaFixture($"1502193C48017215020048016715025C{annotation}00000015022502180178001600190C00");
        await foreach (var row in stream.QuerySchemaAsync("SELECT logical_type FROM parquet_schema('input') WHERE name = 'g'", default))
        {
            await Assert.That(row[LogicalColumn]).IsEqualTo(expected);
        }
    }

    /// <summary>Preserves legacy decimal metadata and fixed length text.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesLegacyDecimal()
    {
        await using var stream = SchemaFixture("1502192C480172150200150E15201502180178250A150415121554001600190C00");
        await foreach (var row in stream.QuerySchemaAsync("SELECT sql_type, type_length FROM parquet_schema('input') WHERE name = 'x'", default))
        {
            await Assert.That(row[SqlColumn]).IsEqualTo("DECIMAL(9,2)");
            await Assert.That(row["type_length"]).IsEqualTo("16");
        }
    }

    /// <summary>Wraps an independent compact metadata footer.</summary>
    /// <param name="hex">The footer.</param>
    /// <returns>The stream.</returns>
    private static MemoryStream SchemaFixture(string hex)
    {
        var footer = Convert.FromHexString(hex);
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        return stream;
    }
}
