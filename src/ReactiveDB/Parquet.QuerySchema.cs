// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries schema metadata in caller-owned streams.</summary>
public static partial class Parquet
{
    /// <summary>Integer logical union field.</summary>
    private const int SchemaInteger = 10;

    /// <summary>Null logical union field.</summary>
    private const int SchemaNull = 11;

    /// <summary>JSON logical union field.</summary>
    private const int SchemaJson = 12;

    /// <summary>BSON logical union field.</summary>
    private const int SchemaBson = 13;

    /// <summary>UUID logical union field.</summary>
    private const int SchemaUuid = 14;

    /// <summary>Half precision logical union field.</summary>
    private const int SchemaHalf = 15;

    /// <summary>Variant logical union field.</summary>
    private const int SchemaVariant = 16;

    /// <summary>JSON converted type identifier.</summary>
    private const int SchemaConvertedJson = 19;

    /// <summary>Legacy millisecond timestamp annotation.</summary>
    private const int SchemaTimestampMillis = 9;

    /// <summary>Integer SQL label.</summary>
    private const string SchemaSqlInteger = "INTEGER";

    /// <summary>Big integer SQL label.</summary>
    private const string SchemaSqlBigInt = "BIGINT";

    /// <summary>Timestamp SQL label.</summary>
    private const string SchemaTimestamp = "TIMESTAMP";

    /// <summary>Floating point SQL and physical label.</summary>
    private const string SchemaFloat = "FLOAT";

    /// <summary>Queries preorder schema metadata with parquet_schema('input'), leaving the stream open.</summary>
    /// <param name="source">The readable seekable stream.</param>
    /// <param name="sql">The SELECT statement.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected metadata rows.</returns>
    /// <exception cref="FormatException">No schema function reference is present.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySchemaAsync(Stream source, string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sql);
        var (bound, function) = BindParquetSource(sql);
        if (!string.Equals(function, "parquet_schema", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Expected parquet_schema('input').");
        }

        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[]
        {
            "file_name", "name", "type", "type_length", "repetition_type", "num_children",
            "converted_type", "scale", "precision", "field_id", "logical_type", "sql_type", "column_id", "field_path",
        })
        {
            columns.Add(name, row => row[name]);
        }

        return SqlScope.Execute(bound, BindSchema, cancellationToken).Rows;

        SqlResult BindSchema(Match statement)
        {
            if (statement.Groups["right"].Success)
            {
                throw new FormatException("JOIN requires a database catalog.");
            }

            return SqlExtensions.Bind(SchemaQueryRows(source, cancellationToken), statement, columns, cancellationToken);
        }
    }

    /// <summary>Materializes schema rows without reading pages.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The metadata rows.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SchemaQueryRows(Stream source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var rows = await ReadSchemaAsync(source, cancellationToken).ConfigureAwait(false);
        long index = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new Dictionary<string, object?>
            {
                ["file_name"] = "input",
                ["name"] = row.Name,
                ["type"] = SchemaLabel(row.PhysicalType, ["BOOLEAN", "INT32", "INT64", "INT96", SchemaFloat, "DOUBLE", "BYTE_ARRAY", "FIXED_LEN_BYTE_ARRAY"]),
                ["type_length"] = row.TypeLength?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["repetition_type"] = SchemaLabel(row.Repetition, ["REQUIRED", "OPTIONAL", "REPEATED"]),
                ["num_children"] = row.QueryChildCount,
                ["converted_type"] = SchemaLabel(row.ConvertedType, ["UTF8", "MAP", "MAP_KEY_VALUE", "LIST", "ENUM",
                    "DECIMAL", "DATE", "TIME_MILLIS", "TIME_MICROS", "TIMESTAMP_MILLIS", "TIMESTAMP_MICROS", "UINT_8",
                    "UINT_16", "UINT_32", "UINT_64", "INT_8", "INT_16", "INT_32", "INT_64", "JSON", "BSON", "INTERVAL"]),
                ["scale"] = row.Scale,
                ["precision"] = row.Precision,
                ["field_id"] = row.FieldId,
                ["logical_type"] = row.QueryLogicalType,
                ["sql_type"] = SchemaSqlType(row),
                ["column_id"] = index,
                ["field_path"] = row.Path,
            };
            index++;
        }
    }

    /// <summary>Maps an optional format identifier.</summary>
    /// <param name="value">The identifier.</param>
    /// <param name="labels">The format labels.</param>
    /// <returns>The label or null.</returns>
    private static string? SchemaLabel(long? value, string[] labels)
    {
        if (value is not { } number)
        {
            return null;
        }

        return number >= 0 && number < labels.Length ? labels[number] : number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a complete logical annotation.</summary>
    /// <param name="element">The schema element.</param>
    /// <returns>The label.</returns>
    /// <exception cref="FormatException">The logical annotation is unsupported.</exception>
    private static string? SchemaLogicalLabel(Dictionary<int, object> element)
    {
        const int logicalField = 10;
        if (!element.TryGetValue(logicalField, out var annotation))
        {
            return null;
        }

        var union = ReadStruct(annotation);
        var entry = SchemaSingleEntry(union);
        var fields = ReadStruct(entry.Value);
        return entry.Key switch
        {
            1 => "StringType()",
            ReadValue2 => "MapType()",
            ReadValue3 => "ListType()",
            ReadValue4 => "EnumType()",
            ReadValue5 => $"DecimalType(scale={ReadNumber(fields, 1)}, precision={ReadNumber(fields, ReadValue2)})",
            ReadValue6 => "DateType()",
            ReadValue7 => SchemaTemporalLabel("TimeType", fields),
            ReadValue8 => SchemaTemporalLabel("TimestampType", fields),
            SchemaInteger => $"IntType(bitWidth={ReadNumber(fields, 1)}, isSigned={fields[ReadValue2].ToString()!.ToLowerInvariant()})",
            SchemaNull => "NullType()",
            SchemaJson => "JsonType()",
            SchemaBson => "BsonType()",
            SchemaUuid => "UUIDType()",
            SchemaHalf => "Float16Type()",
            SchemaVariant => "VariantType()",
            SchemaFile => "FileType()",
            SchemaFiniteVector => $"FiniteVectorType(num_elements={ReadNumber(fields, 1)})",
            _ => throw new FormatException("Unsupported logical schema annotation.")
        };
    }

    /// <summary>Formats time annotations.</summary>
    /// <param name="name">The type name.</param>
    /// <param name="fields">Annotation fields.</param>
    /// <returns>The complete label.</returns>
    /// <exception cref="FormatException">The time unit is invalid.</exception>
    private static string SchemaTemporalLabel(string name, Dictionary<int, object> fields)
    {
        var unit = SchemaSingleEntry(ReadStruct(fields[ReadValue2])).Key;
        var label = unit switch { 1 => "MILLIS=MilliSeconds()", ReadValue2 => "MICROS=MicroSeconds()", ReadValue3 => "NANOS=NanoSeconds()", _ => throw new FormatException("Invalid time unit.") };
        return $"{name}(isAdjustedToUTC={fields[1].ToString()!.ToLowerInvariant()}, unit=TimeUnit({label}))";
    }

    /// <summary>Maps primitive storage and annotations to SQL type labels.</summary>
    /// <param name="row">The schema row.</param>
    /// <returns>The SQL type or null for groups.</returns>
    private static string? SchemaSqlType(ParquetSchemaRow row)
    {
        if (row.LogicalType is ReadValue7 or ReadValue8)
        {
            return SchemaTemporalSqlType(row);
        }

        var annotationType = SchemaSimpleSqlType(row);
        if (annotationType is not null)
        {
            return annotationType;
        }

        return row.LogicalType == SchemaInteger
            ? SchemaIntegerSqlType(row.QueryLogicalType!)
            : SchemaLabel(row.PhysicalType, ["BOOLEAN", SchemaSqlInteger, SchemaSqlBigInt, SchemaTimestamp, SchemaFloat, "DOUBLE", "BLOB", "BLOB"]);
    }

    /// <summary>Maps scalar annotations.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The annotated type or null.</returns>
    private static string? SchemaSimpleSqlType(ParquetSchemaRow row)
    {
        if (row.LogicalType == ReadValue5 || row.ConvertedType == ReadValue5)
        {
            return $"DECIMAL({row.Precision},{row.Scale})";
        }

        var logical = row.LogicalType switch
        {
            1 or ReadValue4 => "VARCHAR",
            ReadValue6 => "DATE",
            SchemaJson => "JSON",
            SchemaUuid => "UUID",
            SchemaHalf => SchemaFloat,
            SchemaNull => "NULL",
            _ => null
        };
        return logical ?? SchemaConvertedSqlType(row.ConvertedType);
    }

    /// <summary>Maps legacy annotations.</summary>
    /// <param name="converted">The identifier.</param>
    /// <returns>The SQL type or null.</returns>
    private static string? SchemaConvertedSqlType(long? converted)
    {
        const int integerStart = 11;
        const int integerEnd = 18;
        return converted is >= integerStart and <= integerEnd
            ? SchemaLabel(converted.Value - integerStart, ["UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "TINYINT", "SMALLINT", SchemaSqlInteger, SchemaSqlBigInt])
            : SchemaConvertedScalarSqlType(converted);
    }

    /// <summary>Maps scalar legacy annotations.</summary>
    /// <param name="converted">The identifier.</param>
    /// <returns>The SQL type or null.</returns>
    private static string? SchemaConvertedScalarSqlType(long? converted) => converted switch
    {
        0 or ReadValue4 => "VARCHAR",
        ReadValue6 => "DATE",
        ReadValue7 or ReadValue8 => "TIME",
        SchemaTimestampMillis or SchemaInteger => SchemaTimestamp,
        SchemaConvertedJson => "JSON",
        _ => null
    };

    /// <summary>Gets the sole annotation member.</summary>
    /// <param name="fields">The fields.</param>
    /// <returns>The member.</returns>
    /// <exception cref="FormatException">The union is empty.</exception>
    private static KeyValuePair<int, object> SchemaSingleEntry(Dictionary<int, object> fields)
    {
        if (fields.Count != 1)
        {
            throw new FormatException("Expected one annotation union member.");
        }

        using var entries = fields.GetEnumerator();
        _ = entries.MoveNext();
        return entries.Current;
    }

    /// <summary>Maps temporal annotations to SQL types.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The SQL type.</returns>
    private static string SchemaTemporalSqlType(ParquetSchemaRow row)
    {
        var text = row.QueryLogicalType!;
        var utc = text.Contains("isAdjustedToUTC=true", StringComparison.Ordinal);
        if (row.LogicalType == ReadValue7)
        {
            return utc ? "TIME WITH TIME ZONE" : "TIME";
        }

        if (utc)
        {
            return "TIMESTAMP WITH TIME ZONE";
        }

        if (text.Contains("NANOS=", StringComparison.Ordinal))
        {
            return "TIMESTAMP_NS";
        }

        return text.Contains("MILLIS=", StringComparison.Ordinal) ? "TIMESTAMP_MS" : SchemaTimestamp;
    }

    /// <summary>Maps integer annotations to SQL types.</summary>
    /// <param name="text">The annotation.</param>
    /// <returns>The SQL type.</returns>
    private static string SchemaIntegerSqlType(string text)
    {
        var signed = text.Contains("isSigned=true", StringComparison.Ordinal);
        if (text.Contains("bitWidth=8,", StringComparison.Ordinal))
        {
            return signed ? "TINYINT" : "UTINYINT";
        }

        if (text.Contains("bitWidth=16,", StringComparison.Ordinal))
        {
            return signed ? "SMALLINT" : "USMALLINT";
        }

        if (text.Contains("bitWidth=32,", StringComparison.Ordinal))
        {
            return signed ? SchemaSqlInteger : "UINTEGER";
        }

        return signed ? SchemaSqlBigInt : "UBIGINT";
    }
}
