// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds query results to typed Parquet fields for COPY TO and EXPORT DATABASE.</summary>
internal static class SqlCopyParquet
{
    /// <summary>Exact CLR storage of canonical SQL scalars without a dedicated Parquet field shape.</summary>
    private static readonly FrozenDictionary<string, Type> Scalars = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["BOOLEAN"] = typeof(bool),
        ["TINYINT"] = typeof(sbyte),
        ["SMALLINT"] = typeof(short),
        ["INTEGER"] = typeof(int),
        ["BIGINT"] = typeof(long),
        ["UTINYINT"] = typeof(byte),
        ["USMALLINT"] = typeof(ushort),
        ["UINTEGER"] = typeof(uint),
        ["UBIGINT"] = typeof(ulong),
        ["REAL"] = typeof(float),
        ["DOUBLE"] = typeof(double),
        ["VARCHAR"] = typeof(string),
        ["JSON"] = typeof(string),
        ["BLOB"] = typeof(byte[]),
        ["UUID"] = typeof(Guid),
        ["DATE"] = typeof(DateOnly),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Resolves every column type before output starts, buffering rows only when a type must be inferred.</summary>
    /// <param name="source">Resolved query result.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Writer schema and rows holding the CLR values the writer accepts.</returns>
    /// <exception cref="NotSupportedException">A column type has no Parquet representation.</exception>
    internal static async ValueTask<(ParquetField[] Fields, IAsyncEnumerable<Row> Rows)> BindAsync(SqlResult source, CancellationToken token)
    {
        var names = source.Names;
        var rows = source.Rows;
        var types = SqlTableSource.DeclaredTypes(names.Length, source.Origin);
        var fields = new ParquetField[names.Length];
        var columns = new SqlColumn[names.Length];
        List<Row>? buffered = null;
        for (var index = 0; index < names.Length; index++)
        {
            var type = source.Origin?.Declaration(index) ?? types[index];
            var field = type is null ? null : Field(names[index], type);
            if (field is null)
            {
                if (buffered is null)
                {
                    buffered = await SqlStatementLimits.Active.CollectAsync(rows, token).ConfigureAwait(false);
                    rows = buffered.ToAsyncEnumerable();
                }

                type = Infer(names[index], type, buffered);
                field = Field(names[index], type) ?? throw Unsupported(names[index], type, null);
            }

            fields[index] = field;
            columns[index] = Column(names[index], type!);
        }

        return (fields, Convert(names, columns, rows, token));
    }

    /// <summary>Maps an SQL declaration to an optional Parquet field.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="type">SQL declaration.</param>
    /// <returns>The field, or null when Parquet has no matching type.</returns>
    private static ParquetField? Field(string name, string type)
    {
        type = type.Trim();
        if (SqlNamedType.Find(type) is { } named)
        {
            type = named.Underlying;
        }

        if (type.EndsWith(']'))
        {
            return Field("element", type[..type.LastIndexOf('[')]) is { } element ? ParquetField.List(name, element) : null;
        }

        if (SqlSetStruct.IsStruct(type))
        {
            return Struct(name, type);
        }

        if (SqlSetMap.IsMap(type))
        {
            var parts = SqlGrammar.Split(type[(type.IndexOf('(') + 1)..^1]);
            return Field("key", parts[0]) is { } key && Field("value", parts[1]) is { } value ? ParquetField.Map(name, key, value) : null;
        }

        return Scalar(name, type);
    }

    /// <summary>Maps the ordered fields of a struct declaration.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="type">Struct declaration.</param>
    /// <returns>The group, or null when a member has no matching type.</returns>
    private static ParquetField? Struct(string name, string type)
    {
        var fields = new List<ParquetField>();
        foreach (var member in SqlSetStruct.Fields(type))
        {
            if (Field(member.Name, member.Type) is not { } field)
            {
                return null;
            }

            fields.Add(field);
        }

        return ParquetField.Struct(name, fields);
    }

    /// <summary>Maps a scalar declaration, including aliases and character lengths.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="type">Scalar declaration.</param>
    /// <returns>The field, or null when Parquet has no matching type.</returns>
    private static ParquetField? Scalar(string name, string type)
    {
        var open = type.IndexOf('(');
        var root = string.Join(' ', (open < 0 ? type : type[..open]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        if (root is "DECIMAL" or "NUMERIC")
        {
            var number = SqlTypeInfo.Describe(type);
            return ParquetField.Decimal(name, number.Precision!.Value, number.Scale!.Value);
        }

        // Parquet has no second resolution, so TIMESTAMP_S uses the nearest finer unit.
        return SqlCast.ScalarName(root) switch
        {
            null => null,
            "TIME" => ParquetField.Time(name, ParquetTimeUnit.Microseconds),
            "TIMESTAMP" => ParquetField.Timestamp(name, ParquetTimeUnit.Microseconds, false),
            "TIMESTAMP_S" or "TIMESTAMP_MS" => ParquetField.Timestamp(name, ParquetTimeUnit.Milliseconds, false),
            "TIMESTAMP_NS" => ParquetField.Timestamp(name, ParquetTimeUnit.Nanoseconds, false),
            "TIMESTAMP WITH TIME ZONE" => ParquetField.Timestamp(name, ParquetTimeUnit.Microseconds, true),
            { } scalar => Scalars.TryGetValue(scalar, out var storage) ? ParquetField.Scalar(name, storage) : null,
        };
    }

    /// <summary>Binds the conversion of a resolved column type.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="type">SQL declaration.</param>
    /// <returns>Unconstrained converter.</returns>
    /// <exception cref="NotSupportedException">A struct member name cannot be declared.</exception>
    private static SqlColumn Column(string name, string type)
    {
        try
        {
            return new($"value {type}", [], []);
        }
        catch (FormatException error)
        {
            throw Unsupported(name, type, error);
        }
    }

    /// <summary>Infers a common type from every value of a column without a storable declaration.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="declared">Declaration without a Parquet representation, or null.</param>
    /// <param name="rows">Buffered rows.</param>
    /// <returns>SQL declaration covering all values.</returns>
    /// <exception cref="NotSupportedException">The values have no common type, or a declared type would be lost.</exception>
    private static string Infer(string name, string? declared, List<Row> rows)
    {
        var type = default(SqlInferredType);
        var observed = false;
        try
        {
            foreach (var row in rows)
            {
                var value = row[name];
                observed |= value is not null;
                type.Observe(value, 0);
            }

            return observed || declared is null ? type.Declaration() : throw Unsupported(name, declared, null);
        }
        catch (FormatException error)
        {
            throw Unsupported(name, declared ?? "unknown", error);
        }
    }

    /// <summary>Converts rows one at a time. The writer consumes each row before the next, so one dictionary is reused.</summary>
    /// <param name="names">Column order.</param>
    /// <param name="columns">Converters for the resolved types.</param>
    /// <param name="rows">Query rows.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Writer rows.</returns>
    /// <exception cref="NotSupportedException">A value cannot be stored in its column.</exception>
    private static async IAsyncEnumerable<Row> Convert(string[] names, SqlColumn[] columns, IAsyncEnumerable<Row> rows, [EnumeratorCancellation] CancellationToken token)
    {
        var result = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            for (var index = 0; index < names.Length; index++)
            {
                try
                {
                    result[names[index]] = Physical(columns[index].ConvertValue(row[names[index]]));
                }
                catch (FormatException error)
                {
                    throw Unsupported(names[index], columns[index].TypeName, error);
                }
            }

            yield return result;
        }
    }

    /// <summary>Replaces SQL carriers with the CLR values accepted by the writer.</summary>
    /// <param name="value">Value converted to its declared type.</param>
    /// <returns>Writer value.</returns>
    /// <exception cref="FormatException">The value is infinite, outside the calendar range or the end of a day.</exception>
    private static object? Physical(object? value) => value switch
    {
        SqlEnumValue enumeration => enumeration.Label,
        Blob blob => blob.Bytes.ToArray(),
        SqlExtendedTemporal { Unit: not SqlTemporalUnit.Date, IsInfinite: false } time => new NanosecondTimestamp(time.Nanoseconds, time.IsAware),
        SqlExtendedTemporal or SqlEndOfDay => throw new FormatException("The temporal value has no Parquet representation."),
        SqlStructValue fields => Fields(fields),
        SqlMap map => Entries(map),
        ReadOnlyCollection<object?> list => Items(list),
        _ => value,
    };

    /// <summary>Converts struct members in declaration order.</summary>
    /// <param name="fields">Struct value.</param>
    /// <returns>Writer struct.</returns>
    private static Dictionary<string, object?> Fields(SqlStructValue fields)
    {
        var result = new Dictionary<string, object?>(fields.Count, StringComparer.Ordinal);
        foreach (var field in fields)
        {
            result.Add(field.Key, Physical(field.Value));
        }

        return result;
    }

    /// <summary>Converts map entries in iteration order.</summary>
    /// <param name="map">Map value.</param>
    /// <returns>Writer entries.</returns>
    private static KeyValuePair<object, object?>[] Entries(SqlMap map)
    {
        var result = new KeyValuePair<object, object?>[map.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = new(Physical(map[index].Key)!, Physical(map[index].Value));
        }

        return result;
    }

    /// <summary>Converts list elements in order.</summary>
    /// <param name="list">List value.</param>
    /// <returns>Writer list.</returns>
    private static object?[] Items(ReadOnlyCollection<object?> list)
    {
        var result = new object?[list.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = Physical(list[index]);
        }

        return result;
    }

    /// <summary>Creates the error for a column that Parquet output cannot hold.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="type">SQL declaration.</param>
    /// <param name="error">Conversion failure, or null when the type itself is unsupported.</param>
    /// <returns>The exception.</returns>
    private static NotSupportedException Unsupported(string name, string type, FormatException? error) =>
        new($"COPY TO PARQUET cannot store column '{name}' of type {type} in this build. Cast it or use FORMAT csv or json.", error);
}
