// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Reads and writes COPY data files through the managed CSV, JSON and Parquet codecs.</summary>
internal static partial class SqlTransferFiles
{
    /// <summary>Largest JSON record accepted by COPY FROM.</summary>
    private const int MaxJsonRecordBytes = 16 * 1024 * 1024;

    /// <summary>File stream buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Pending JSON bytes that trigger a flush.</summary>
    private const int JsonFlushBytes = 64 * 1024;

    /// <summary>Strict UTF-8 without a byte order mark.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Canonical SQL text conversion shared with CAST to VARCHAR.</summary>
    private static readonly Func<object, object?> Text = SqlCast.Resolve("VARCHAR");

    /// <summary>CLR types the Parquet writer accepts.</summary>
    private static readonly HashSet<Type> ParquetTypes =
    [
        typeof(bool), typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(string), typeof(byte[]), typeof(Guid), typeof(DateOnly),
    ];

    /// <summary>Streams ordered source files into rows keyed by the target columns.</summary>
    /// <param name="files">Host file grant for validation immediately before opening each file.</param>
    /// <param name="paths">Ordered local inputs.</param>
    /// <param name="targets">Target columns in source order.</param>
    /// <param name="columns">Destination schema.</param>
    /// <param name="options">Format options.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Raw values for INSERT conversion.</returns>
    /// <exception cref="FileNotFoundException">The source does not exist.</exception>
    /// <exception cref="FormatException">A CSV record has the wrong width.</exception>
    internal static async IAsyncEnumerable<Row> ReadAsync(
        SqlFileAccess files,
        string[] paths,
        string[] targets,
        SqlColumn[] columns,
        SqlTransferOptions options,
        [EnumeratorCancellation] CancellationToken token)
    {
        var json = options.Format == SqlTransferFormat.Json ? new SqlCopyJsonInput(targets, columns) : null;
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();

            // A program that has the file open for writing, such as a spreadsheet, does not prevent reading.
            await using var file = new FileStream(
                files.Resolve(path),
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var decoder = SqlTextCompression.Decode(file, path, SqlTextCompression.Resolve(path, options), options.MaxDecodedBytes);
            var stream = decoder ?? file;
            await using var source = options.Format switch
            {
                SqlTransferFormat.Csv => ReadCsvAsync(stream, targets, options, token),
                SqlTransferFormat.Json => ReadRecordsAsync(new JsonObjectStream(MaxJsonRecordBytes, false).Read(stream, token), json!.Read, token),
                _ => ReadRecordsAsync(Parquet.ReadAsync(stream, token), record => Project(record, targets), token),
            };

            while (await source.MoveNextAsync().ConfigureAwait(false))
            {
                yield return source.Current;
            }
        }
    }

    /// <summary>Writes a query result to a staged file and publishes it only after success.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="destination">Validated local destination.</param>
    /// <param name="options">Format options.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Number of rows written.</returns>
    /// <exception cref="IOException">The destination exists and OVERWRITE is false.</exception>
    /// <exception cref="NotSupportedException">A column has a type the Parquet writer cannot store.</exception>
    internal static async ValueTask<long> WriteAsync(SqlResult source, string destination, SqlTransferOptions options, CancellationToken token)
    {
        if (!options.Overwrite && Path.Exists(destination))
        {
            throw new IOException("The COPY destination already exists. Use OVERWRITE true to replace it.");
        }

        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        Dictionary<string, Type>? schema = null;
        if (options.Format == SqlTransferFormat.Parquet)
        {
            var buffered = await SqlStatementLimits.Active.CollectAsync(source.Rows, token).ConfigureAwait(false);
            schema = ParquetSchema(source.Names, buffered);
            source = source with { Rows = ParquetRows(source.Names, buffered).ToAsyncEnumerable() };
        }

        var staged = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            long count;
            await using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                await using (var encoder = SqlTextCompression.Encode(file, destination, options))
                {
                    var stream = encoder ?? file;
                    count = options.Format switch
                    {
                        SqlTransferFormat.Csv => await WriteCsvAsync(source, stream, options, token).ConfigureAwait(false),
                        SqlTransferFormat.Json => await WriteJsonAsync(source, stream, options.Array, token).ConfigureAwait(false),
                        _ => await Parquet.WriteAsync(source.Rows, schema!, stream, options.Compression, token).ConfigureAwait(false),
                    };
                }

                if (count == 0 && SqlTextCompression.EmptyGzip(options, destination))
                {
                    file.SetLength(0);
                    await file.WriteAsync(ParquetGzip.Compress([]), token).ConfigureAwait(false);
                }

                await file.FlushAsync(token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            StorageBarrier.Platform.Publish(staged, destination, options.Overwrite);
            return count;
        }
        finally
        {
            File.Delete(staged);
        }
    }

    /// <summary>Reads CSV records, skipping an optional header.</summary>
    /// <param name="stream">Source bytes.</param>
    /// <param name="targets">Target columns in field order.</param>
    /// <param name="options">Dialect and header policy.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>CSV rows with unquoted null markers decoded.</returns>
    /// <exception cref="FormatException">A record has the wrong width.</exception>
    private static async IAsyncEnumerator<Row> ReadCsvAsync(Stream stream, string[] targets, SqlTransferOptions options, CancellationToken token)
    {
        using var reader = new StreamReader(stream, Utf8, true, BufferSize, leaveOpen: true);
        var number = 0L;
        await using var cursor = Csv.ReadAsync(reader, options.Csv, token).GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var record = cursor.Current;
            number++;
            if (number == 1 && options.Header)
            {
                continue;
            }

            if (record.Length != targets.Length)
            {
                throw new FormatException($"CSV record {number} has {record.Length} fields; COPY expects {targets.Length}.");
            }

            var row = new Dictionary<string, object?>(targets.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < targets.Length; index++)
            {
                row[targets[index]] = record[index];
            }

            token.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    /// <summary>Decodes named records and keeps the target fields.</summary>
    /// <typeparam name="T">Source record type.</typeparam>
    /// <param name="source">Source records.</param>
    /// <param name="decode">Converts a record to projected fields.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Rows in input order.</returns>
    private static async IAsyncEnumerator<Row> ReadRecordsAsync<T>(
        IAsyncEnumerable<T> source,
        Func<T, IReadOnlyDictionary<string, object?>> decode,
        CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            yield return decode(cursor.Current);
        }
    }

    /// <summary>Selects Parquet target fields by name.</summary>
    /// <param name="record">Decoded record.</param>
    /// <param name="targets">Target columns.</param>
    /// <returns>Row keyed by target name; a missing field is SQL null.</returns>
    private static Dictionary<string, object?> Project(IReadOnlyDictionary<string, object?> record, string[] targets)
    {
        var row = new Dictionary<string, object?>(targets.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            row[target] = record.GetValueOrDefault(target);
        }

        return row;
    }

    /// <summary>Writes a header and canonical SQL text for each value.</summary>
    /// <param name="source">Query result.</param>
    /// <param name="stream">Staged output.</param>
    /// <param name="options">Dialect and header policy.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Number of data rows.</returns>
    private static async ValueTask<long> WriteCsvAsync(SqlResult source, Stream stream, SqlTransferOptions options, CancellationToken token)
    {
        await using var writer = new StreamWriter(stream, Utf8, BufferSize, leaveOpen: true);
        var count = await Csv.WriteAsync(Records(), writer, options.Csv, token).ConfigureAwait(false);
        await writer.FlushAsync(token).ConfigureAwait(false);
        return options.Header ? count - 1 : count;

        async IAsyncEnumerable<string?[]> Records()
        {
            if (options.Header)
            {
                yield return source.Names;
            }

            await foreach (var row in source.Rows.WithCancellation(token).ConfigureAwait(false))
            {
                var fields = new string?[source.Names.Length];
                for (var index = 0; index < fields.Length; index++)
                {
                    fields[index] = row[source.Names[index]] is { } value ? Canonical(value, source.Names[index]) : null;
                }

                yield return fields;
            }
        }
    }

    /// <summary>Writes one JSON object per row as JSON Lines or one array.</summary>
    /// <param name="source">Query result.</param>
    /// <param name="stream">Staged output.</param>
    /// <param name="array">Whether to write one array.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Number of rows.</returns>
    private static async ValueTask<long> WriteJsonAsync(SqlResult source, Stream stream, bool array, CancellationToken token)
    {
        var count = 0L;
        var buffer = new ArrayBufferWriter<byte>(BufferSize);
        await using var writer = new Utf8JsonWriter(buffer);
        var names = Array.ConvertAll(source.Names, static name => JsonEncodedText.Encode(name));
        if (array)
        {
            writer.WriteStartArray();
        }

        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = cursor.Current;
            writer.WriteStartObject();
            for (var index = 0; index < names.Length; index++)
            {
                var name = source.Names[index];
                writer.WritePropertyName(names[index]);
                WriteJsonCell(writer, row[name], name, token);
            }

            writer.WriteEndObject();
            count++;
            if (!array)
            {
                await writer.FlushAsync(token).ConfigureAwait(false);
                writer.Reset();
                buffer.Write("\n"u8);
            }

            if (buffer.WrittenCount + writer.BytesPending < JsonFlushBytes)
            {
                continue;
            }

            await writer.FlushAsync(token).ConfigureAwait(false);
            await stream.WriteAsync(buffer.WrittenMemory, token).ConfigureAwait(false);
            buffer.ResetWrittenCount();
        }

        if (array)
        {
            writer.WriteEndArray();
        }

        await writer.FlushAsync(token).ConfigureAwait(false);
        await stream.WriteAsync(buffer.WrittenMemory, token).ConfigureAwait(false);
        return count;
    }

    /// <summary>Writes JSON scalars natively and other SQL values as canonical SQL text.</summary>
    /// <param name="writer">JSON output.</param>
    /// <param name="value">SQL value.</param>
    /// <param name="column">Column name for diagnostics.</param>
    private static void WriteJsonValue(Utf8JsonWriter writer, object? value, string column)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case bool flag:
            {
                writer.WriteBooleanValue(flag);
                break;
            }

            case string text:
            {
                writer.WriteStringValue(text);
                break;
            }

            case double number when double.IsFinite(number):
            {
                writer.WriteNumberValue(number);
                break;
            }

            case float number when float.IsFinite(number):
            {
                writer.WriteNumberValue(number);
                break;
            }

            case long integer:
            {
                writer.WriteNumberValue(integer);
                break;
            }

            case int integer:
            {
                writer.WriteNumberValue(integer);
                break;
            }

            case Int128 or UInt128 or System.Numerics.BigInteger or ExactDecimal:
            case IConvertible when Type.GetTypeCode(value.GetType()) is (>= TypeCode.SByte and <= TypeCode.UInt64) or TypeCode.Decimal:
            {
                writer.WriteRawValue(Convert.ToString(value, CultureInfo.InvariantCulture)!);
                break;
            }

            default:
            {
                writer.WriteStringValue(Canonical(value, column));
                break;
            }
        }
    }

    /// <summary>Formats a scalar as canonical SQL text, the same spelling CAST to VARCHAR produces.</summary>
    /// <param name="value">Non-null SQL value.</param>
    /// <param name="column">Column name for diagnostics.</param>
    /// <returns>Text that casts back to the original type.</returns>
    /// <exception cref="NotSupportedException">The value is a list, struct or map.</exception>
    private static string Canonical(object value, string column) => value switch
    {
        string text => text,
        System.Collections.IEnumerable => throw new NotSupportedException(
            $"COPY cannot write the nested list, struct or map value in column '{column}' in this build. Select scalar columns or convert it explicitly."),
        _ => (string)Text(value)!,
    };

    /// <summary>Copies buffered rows with binary values as byte arrays for the Parquet writer.</summary>
    /// <param name="names">Column order.</param>
    /// <param name="rows">Buffered rows.</param>
    /// <returns>Writer rows.</returns>
    private static List<Row> ParquetRows(string[] names, List<Row> rows)
    {
        var result = new List<Row>(rows.Count);
        foreach (var row in rows)
        {
            var copy = new Dictionary<string, object?>(names.Length, StringComparer.Ordinal);
            foreach (var name in names)
            {
                copy[name] = row[name] is Blob blob ? blob.Bytes.ToArray() : row[name];
            }

            result.Add(copy);
        }

        return result;
    }

    /// <summary>Infers one Parquet column type per field from its non-null values.</summary>
    /// <param name="names">Column order.</param>
    /// <param name="rows">Buffered rows.</param>
    /// <returns>Writer schema.</returns>
    /// <exception cref="NotSupportedException">A column type is outside the writer's supported set.</exception>
    private static Dictionary<string, Type> ParquetSchema(string[] names, List<Row> rows)
    {
        var schema = new Dictionary<string, Type>(names.Length, StringComparer.Ordinal);
        foreach (var name in names)
        {
            var type = typeof(string);
            foreach (var row in rows)
            {
                if (row[name] is not { } value)
                {
                    continue;
                }

                type = value.GetType();
                break;
            }

            type = type == typeof(Blob) ? typeof(byte[]) : type;
            schema[name] = ParquetTypes.Contains(type)
                ? type
                : throw new NotSupportedException($"COPY TO PARQUET cannot store column '{name}' of type {type.Name} in this build. Cast it or use FORMAT csv or json.");
        }

        return schema;
    }
}
