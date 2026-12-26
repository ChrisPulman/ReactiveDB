// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Reads Parquet footers as typed SQL rows. Pages are never requested.</summary>
internal static class SqlFileParquetMetadata
{
    /// <summary>Column that identifies the input file.</summary>
    private const string FileName = "file_name";

    /// <summary>Text declaration.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Count, size and position declaration.</summary>
    private const string Number = "BIGINT";

    /// <summary>Binary declaration.</summary>
    private const string Binary = "BLOB";

    /// <summary>Flag declaration.</summary>
    private const string Flag = "BOOLEAN";

    /// <summary>Name list declaration.</summary>
    private const string TextList = "VARCHAR[]";

    /// <summary>Formats a decoded bound with the rules of an SQL cast.</summary>
    private static readonly Func<object, object?> ToText = SqlCast.Resolve(Text);

    /// <summary>Fixed result columns by function. They do not depend on the content of a file.</summary>
    private static readonly FrozenDictionary<string, (string[] Names, string[] Types)> Layouts = new Dictionary<string, (string[] Names, string[] Types)>(StringComparer.Ordinal)
    {
        ["parquet_file_metadata"] = Layout(
            (FileName, Text),
            ("created_by", Text),
            ("num_rows", Number),
            ("num_row_groups", Number),
            ("format_version", Number),
            ("num_columns", Number)),
        ["parquet_metadata"] = Layout(
            (FileName, Text),
            ("row_group_id", Number),
            ("path_in_schema", Text),
            ("column_id", Number),
            ("encodings", Text),
            ("stats_null_count", Number),
            ("stats_distinct_count", Number),
            ("stats_min", Text),
            ("stats_max", Text),
            ("stats_min_value", Text),
            ("stats_max_value", Text),
            ("stats_min_raw", Binary),
            ("stats_max_raw", Binary),
            ("stats_min_value_raw", Binary),
            ("stats_max_value_raw", Binary),
            ("min_is_exact", Flag),
            ("max_is_exact", Flag),
            ("compression", Number),
            ("num_values", Number),
            ("data_page_offset", Number),
            ("dictionary_page_offset", Number),
            ("total_compressed_size", Number),
            ("total_uncompressed_size", Number)),
        ["parquet_schema"] = Layout(
            (FileName, Text),
            ("name", Text),
            ("type", Text),
            ("type_length", Text),
            ("repetition_type", Text),
            ("num_children", Number),
            ("converted_type", Text),
            ("scale", Number),
            ("precision", Number),
            ("field_id", Number),
            ("logical_type", Text),
            ("sql_type", Text),
            ("column_id", Number),
            ("field_path", TextList)),
        ["parquet_kv_metadata"] = Layout(
            (FileName, Text),
            ("key", Binary),
            ("value", Binary),
            ("ordinal", Number)),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Identifies the functions that describe a file instead of reading its rows.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <returns>Whether the function reads a footer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string function) => Layouts.ContainsKey(function);

    /// <summary>Creates a relation with the fixed columns of a function.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="rows">Rows of all input files.</param>
    /// <returns>Typed relation.</returns>
    internal static SqlFileData Bind(string function, IAsyncEnumerable<object?[]> rows)
    {
        var (names, types) = Layouts[function];
        return new(names, types, rows);
    }

    /// <summary>Reads all metadata rows of one file, so that its handle can be closed before a row is returned.</summary>
    /// <param name="stream">Open input, kept open.</param>
    /// <param name="function">Normalized function name.</param>
    /// <param name="file">Portable file name for the first column.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Rows in footer order.</returns>
    /// <exception cref="FormatException">The footer is malformed.</exception>
    /// <exception cref="NotSupportedException">The file is encrypted.</exception>
    internal static async ValueTask<List<object?[]>> ReadAsync(Stream stream, string function, string file, CancellationToken token)
    {
        var rows = new List<object?[]>();
        switch (function)
        {
            case "parquet_file_metadata":
            {
                var metadata = await Parquet.ReadFileMetadataAsync(stream, token).ConfigureAwait(false);
                rows.Add(Row(function, file, name => Parquet.FileMetadataReaders[name](metadata)));
                break;
            }

            case "parquet_metadata":
            {
                foreach (var column in await Parquet.ReadColumnMetadataAsync(stream, token).ConfigureAwait(false))
                {
                    rows.Add(Row(function, file, name => Parquet.ColumnMetadataReaders[name](column)));
                }

                break;
            }

            default:
            {
                var source = function == "parquet_schema" ? Parquet.SchemaQueryRows(stream, token) : Parquet.KeyValueQueryRows(stream, token);
                foreach (var fields in await source.ToListAsync(token).ConfigureAwait(false))
                {
                    rows.Add(Row(function, file, name => fields[name]));
                }

                break;
            }
        }

        return rows;
    }

    /// <summary>Splits column declarations into parallel arrays.</summary>
    /// <param name="columns">Names and types in output order.</param>
    /// <returns>Names and types.</returns>
    private static (string[] Names, string[] Types) Layout(params (string Name, string Type)[] columns) =>
        (Array.ConvertAll(columns, static column => column.Name), Array.ConvertAll(columns, static column => column.Type));

    /// <summary>Creates one row with the declared column types.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="file">Portable file name.</param>
    /// <param name="read">Reads a metadata value by column name.</param>
    /// <returns>Owned row.</returns>
    private static object?[] Row(string function, string file, Func<string, object?> read)
    {
        var (names, types) = Layouts[function];
        var values = new object?[names.Length];
        values[0] = file;
        for (var index = 1; index < values.Length; index++)
        {
            values[index] = read(names[index]) is { } value ? Convert(value, types[index]) : null;
        }

        return values;
    }

    /// <summary>Converts a metadata value to its declared SQL type.</summary>
    /// <param name="value">Stored or decoded value.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>SQL value.</returns>
    private static object? Convert(object value, string type) => type switch
    {
        Text => ToText(value is byte[] bytes ? new Blob(bytes) : value),
        Binary => new Blob([.. (IEnumerable<byte>)value]),
        TextList => ImmutableArray.CreateRange<object?>((IReadOnlyList<string>)value),
        _ => value,
    };
}
