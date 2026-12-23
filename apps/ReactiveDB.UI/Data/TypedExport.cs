// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data;

/// <summary>Writes results to formats that require a schema, using types inferred from the first rows.</summary>
internal static class TypedExport
{
    /// <summary>Avro records in each block.</summary>
    private const int AvroBlock = 1000;

    /// <summary>Types stored by the Parquet writer.</summary>
    private static readonly HashSet<Type> ParquetTypes =
        [typeof(bool), typeof(int), typeof(long), typeof(double), typeof(string), typeof(byte[]), typeof(Guid), typeof(DateOnly)];

    /// <summary>Types stored by the Arrow writer.</summary>
    private static readonly HashSet<Type> ArrowTypes =
    [
        typeof(bool), typeof(int), typeof(long), typeof(double), typeof(string), typeof(byte[]), typeof(DateOnly), typeof(TimeOnly), typeof(DateTime),
        typeof(DateTimeOffset),
    ];

    /// <summary>Avro primitive names.</summary>
    private static readonly Dictionary<Type, string> AvroTypes = new()
    {
        [typeof(bool)] = "boolean",
        [typeof(int)] = "int",
        [typeof(long)] = "long",
        [typeof(double)] = "double",
        [typeof(string)] = "string",
        [typeof(byte[])] = "bytes",
    };

    /// <summary>Writes a Parquet file.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task ParquetAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        var shape = await ShapeAsync(rows, ParquetTypes.Contains, cancellationToken).ConfigureAwait(false);
        _ = await Parquet.WriteAsync(NamedAsync(shape, shape.Names, cancellationToken), Schema(shape), stream, ParquetCompression.Snappy, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Writes an Arrow IPC file.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task ArrowAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        var shape = await ShapeAsync(rows, ArrowTypes.Contains, cancellationToken).ConfigureAwait(false);
        _ = await ArrowIpc.WriteFileAsync(NamedAsync(shape, shape.Names, cancellationToken), Schema(shape), stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes an Avro container whose fields are all nullable.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    internal static async Task AvroAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken)
    {
        var shape = await ShapeAsync(rows, AvroTypes.ContainsKey, cancellationToken).ConfigureAwait(false);
        var names = SqlName.SimpleAll(shape.Names);
        var fields = new StringBuilder("""{"type":"record","name":"Row","fields":[""");
        for (var index = 0; index < names.Length; index++)
        {
            _ = fields.Append(index == 0 ? string.Empty : ",")
                .Append("""{"name":""").Append('"').Append(JsonEncodedText.Encode(names[index])).Append('"')
                .Append(""","type":["null",""").Append('"').Append(AvroTypes[shape.Types[index]]).Append("\"]}");
        }

        var schema = fields.Append("]}").ToString();
        await AvroFile.WriteAsync(stream, schema, NamedAsync(shape, names, cancellationToken), AvroCodec.Deflate, AvroBlock, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes a worksheet with a header.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of writing.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ExcelAsync(ResultSet rows, Stream stream, CancellationToken cancellationToken) =>
        ExcelWorkbook.WriteAsync(stream, ExcelRowsAsync(rows, cancellationToken), "Results", cancellationToken);

    /// <summary>Infers a schema, storing types that the format lacks as text.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="supported">Format support test.</param>
    /// <param name="cancellationToken">Stops sampling.</param>
    /// <returns>Rows matching the schema.</returns>
    /// <exception cref="InvalidOperationException">The result has no columns.</exception>
    private static async Task<RowShape> ShapeAsync(ResultSet rows, Predicate<Type> supported, CancellationToken cancellationToken)
    {
        var shape = await RowShape.InferAsync(rows, cancellationToken).ConfigureAwait(false);
        if (shape.Names.Length == 0)
        {
            throw new InvalidOperationException("The result is empty, so its columns are unknown. Export CSV or JSON instead.");
        }

        for (var index = 0; index < shape.Types.Length; index++)
        {
            // The array is shared with the lazy rows, so the converter also produces text for this column.
            shape.Types[index] = supported(shape.Types[index]) ? shape.Types[index] : typeof(string);
        }

        return shape;
    }

    /// <summary>Creates an ordered format schema.</summary>
    /// <param name="shape">Inferred columns.</param>
    /// <returns>Names and types.</returns>
    private static OrderedDictionary<string, Type> Schema(RowShape shape)
    {
        var schema = new OrderedDictionary<string, Type>(shape.Names.Length, StringComparer.Ordinal);
        for (var index = 0; index < shape.Names.Length; index++)
        {
            schema.Add(shape.Names[index], shape.Types[index]);
        }

        return schema;
    }

    /// <summary>Names typed rows for a format writer.</summary>
    /// <param name="shape">Typed rows.</param>
    /// <param name="names">Destination names.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>Named rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> NamedAsync(
        RowShape shape,
        string[] names,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in shape.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var values = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            for (var index = 0; index < names.Length; index++)
            {
                values.Add(names[index], row[index]);
            }

            yield return values;
        }
    }

    /// <summary>Prepares worksheet cells.</summary>
    /// <param name="rows">Results.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>A header and data rows.</returns>
    private static async IAsyncEnumerable<object?[]> ExcelRowsAsync(ResultSet rows, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var started = false;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (!started)
            {
                started = true;
                yield return Array.ConvertAll<string, object?>(rows.Columns.Current, static name => name);
            }

            yield return Array.ConvertAll(row, ExcelCell);
        }
    }

    /// <summary>Keeps values with a native worksheet form and formats the rest.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>The cell value.</returns>
    private static object? ExcelCell(object? value) => RowShape.Normalize(value) switch
    {
        null => null,
        var native and (bool or int or long or double or decimal or DateTime) => native,
        var other => CellText.Format(other),
    };
}
