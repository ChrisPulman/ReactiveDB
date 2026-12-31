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
    /// <summary>File stream buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Pending JSON bytes that trigger a flush.</summary>
    private const int JsonFlushBytes = 64 * 1024;

    /// <summary>Strict UTF-8 without a byte order mark.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Canonical SQL text conversion shared with CAST to VARCHAR.</summary>
    private static readonly Func<object, object?> Text = SqlCast.Resolve("VARCHAR");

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

            await using var file = SqlFileAccess.Open(files.ResolveLocal(path));
            await using var decoder = SqlTextCompression.Decode(file, path, SqlTextCompression.Resolve(path, options), options.MaxDecodedBytes);
            var relative = Path.GetRelativePath(files.Root, path).Replace(Path.DirectorySeparatorChar, '/');
            await using var source = ReadStream(decoder ?? file, targets, columns, relative, options, json, token);

            while (await source.MoveNextAsync().ConfigureAwait(false))
            {
                yield return source.Current;
            }
        }
    }

    /// <summary>Streams a version-confirmed remote object into COPY FROM.</summary>
    /// <param name="access">Host grant.</param>
    /// <param name="location">Remote object URL.</param>
    /// <param name="targets">Destination names in input order.</param>
    /// <param name="columns">Destination declarations.</param>
    /// <param name="options">Format settings.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Rows from the granted object.</returns>
    internal static async IAsyncEnumerable<Row> ReadRemoteAsync(
        ISqlRemoteFileAccess access,
        string location,
        string[] targets,
        SqlColumn[] columns,
        SqlTransferOptions options,
        [EnumeratorCancellation] CancellationToken token)
    {
        var remote = await access.OpenAsync(location, token).ConfigureAwait(false);
        await using var file = remote.OpenRead();
        var path = SqlRemoteLocation.FormatHint(location);
        await using var decoder = SqlTextCompression.Decode(file, path, SqlTextCompression.Resolve(path, options), options.MaxDecodedBytes);
        var json = options.Format == SqlTransferFormat.Json ? new SqlCopyJsonInput(targets, columns) : null;
        await using var source = ReadStream(decoder ?? file, targets, columns, "remote", options, json, token);
        while (await source.MoveNextAsync().ConfigureAwait(false))
        {
            yield return source.Current;
        }
    }

    /// <summary>Writes a query result to a staged file and publishes it only after success.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="destination">Validated local destination.</param>
    /// <param name="options">Format options.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Number of rows written.</returns>
    /// <exception cref="IOException">The destination exists and OVERWRITE is false.</exception>
    /// <exception cref="NotSupportedException">A column type or value has no Parquet representation.</exception>
    internal static async ValueTask<long> WriteAsync(SqlResult source, string destination, SqlTransferOptions options, CancellationToken token)
    {
        if (!options.Overwrite && Path.Exists(destination))
        {
            throw new IOException("The COPY destination already exists. Use OVERWRITE true to replace it.");
        }

        var (prepared, fields) = await PrepareWriteAsync(source, options, token).ConfigureAwait(false);
        var staged = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            long count;
            await using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                count = await WriteContentAsync(prepared, fields, file, destination, options, token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            StorageBarrier.Platform.Publish(staged, destination, options.Overwrite, token);
            return count;
        }
        finally
        {
            File.Delete(staged);
        }
    }

    /// <summary>Stages complete encoded output beneath the file grant, then publishes it remotely.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="files">Directory grant for private staging.</param>
    /// <param name="access">Host remote grant.</param>
    /// <param name="location">Remote object URL.</param>
    /// <param name="options">Format settings.</param>
    /// <param name="inMemory">Whether to stage in memory, because an encrypted source must not leave a plaintext temporary file.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Rows published.</returns>
    /// <exception cref="InvalidDataException">The encoded output exceeds the remote limit.</exception>
    internal static async ValueTask<long> WriteRemoteAsync(
        SqlResult source,
        SqlFileAccess files,
        ISqlRemoteFileAccess access,
        string location,
        SqlTransferOptions options,
        bool inMemory,
        CancellationToken token)
    {
        var (prepared, fields) = await PrepareWriteAsync(source, options, token).ConfigureAwait(false);
        var staged = files.ResolveLocal($".{Guid.NewGuid():N}.tmp");
        await using Stream file = inMemory
            ? new MemoryStream()
            : new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        var count = await WriteContentAsync(prepared, fields, file, SqlRemoteLocation.FormatHint(location), options, token).ConfigureAwait(false);
        if (file.Length > access.MaxPublicationBytes)
        {
            throw new InvalidDataException("The remote SQL output exceeds the configured byte limit.");
        }

        file.Position = 0;
        await access.PublishAsync(location, file, file.Length, token).ConfigureAwait(false);
        return count;
    }

    /// <summary>Formats one scalar for both managed and SQL CSV output.</summary>
    /// <param name="value">SQL value.</param>
    /// <param name="column">Column name for errors.</param>
    /// <param name="dateFormat">Optional date layout.</param>
    /// <param name="timestampFormat">Optional timestamp layout.</param>
    /// <returns>Formatted field or null.</returns>
    internal static string? CsvField(object? value, string column, string? dateFormat, string? timestampFormat) => value switch
    {
        null => null,
        DateOnly date when dateFormat is not null => SqlDateFormat.Format(date, dateFormat),
        not DateOnly when timestampFormat is not null && SqlExtendedTemporal.IsCalendar(value) => SqlDateFormat.Format(value, timestampFormat),
        _ => Canonical(value, column),
    };

    /// <summary>Gets the result and any declared Parquet field layout before opening the destination.</summary>
    /// <param name="source">Bound result.</param>
    /// <param name="options">Format settings.</param>
    /// <param name="token">Preparation cancellation.</param>
    /// <returns>The prepared result and Parquet fields, when applicable.</returns>
    private static async ValueTask<(SqlResult Source, ParquetField[] Fields)> PrepareWriteAsync(
        SqlResult source,
        SqlTransferOptions options,
        CancellationToken token)
    {
        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        if (options.Format != SqlTransferFormat.Parquet)
        {
            return (source, []);
        }

        var (fields, rows) = await SqlCopyParquet.BindAsync(source, token).ConfigureAwait(false);
        return (source with { Rows = rows }, fields);
    }

    /// <summary>Encodes the query's rows into an owned staging file.</summary>
    /// <param name="source">Prepared result.</param>
    /// <param name="fields">Declared Parquet layout.</param>
    /// <param name="file">Staging handle.</param>
    /// <param name="path">Format suffix hint.</param>
    /// <param name="options">Format settings.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Rows written.</returns>
    private static async ValueTask<long> WriteContentAsync(
        SqlResult source,
        ParquetField[] fields,
        Stream file,
        string path,
        SqlTransferOptions options,
        CancellationToken token)
    {
        long count;
        await using (var encoder = SqlTextCompression.Encode(file, path, options))
        {
            var stream = encoder ?? file;
            count = options.Format switch
            {
                SqlTransferFormat.Csv => await WriteCsvAsync(source, stream, options, token).ConfigureAwait(false),
                SqlTransferFormat.Json => await WriteJsonAsync(source, stream, options.Array, token).ConfigureAwait(false),
                _ => await Parquet.WriteFieldsAsync(
                    source.Rows,
                    fields,
                    stream,
                    new ParquetWriteOptions
                    {
                        Compression = options.Compression,
                        Encryption = options.WriteEncryption,
                        PageSize = options.ParquetPages.PageSize,
                        PageVersion = options.ParquetPages.PageVersion,
                        CompressionLevel = options.ParquetPages.CompressionLevel,
                    },
                    token).ConfigureAwait(false),
            };
        }

        if (count == 0 && SqlTextCompression.EmptyGzip(options, path))
        {
            file.SetLength(0);
            await file.WriteAsync(ParquetGzip.Compress([]), token).ConfigureAwait(false);
        }

        await file.FlushAsync(token).ConfigureAwait(false);
        return count;
    }

    /// <summary>Chooses the managed record decoder for the prepared stream.</summary>
    /// <param name="stream">Local or remote input.</param>
    /// <param name="targets">Destination names in input order.</param>
    /// <param name="columns">Declared destination columns.</param>
    /// <param name="path">Source identity.</param>
    /// <param name="options">Format settings.</param>
    /// <param name="json">JSON schema projection, when applicable.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The record cursor.</returns>
    private static IAsyncEnumerator<Row> ReadStream(Stream stream, string[] targets, SqlColumn[] columns, string path, SqlTransferOptions options, SqlCopyJsonInput? json, CancellationToken token) =>
        options.Format switch
        {
            SqlTransferFormat.Csv => ReadCsvAsync(stream, targets, columns, path, options, token),
            SqlTransferFormat.Json => ReadJsonAsync(stream, new(targets, columns, path, options), json!, options, token),
            _ => ReadRecordsAsync(
                options.ReadEncryption is { } encryption ? Parquet.ReadEncryptedAsync(stream, encryption, token) : Parquet.ReadAsync(stream, token),
                record => Project(record, targets),
                token),
        };

    /// <summary>Reads CSV records, skipping an optional header.</summary>
    /// <param name="stream">Source bytes.</param>
    /// <param name="targets">Target columns in field order.</param>
    /// <param name="columns">Declared destination columns.</param>
    /// <param name="path">Source identity.</param>
    /// <param name="options">Dialect and header policy.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>CSV rows with unquoted null markers decoded.</returns>
    /// <exception cref="FormatException">A record has the wrong width.</exception>
    private static async IAsyncEnumerator<Row> ReadCsvAsync(Stream stream, string[] targets, SqlColumn[] columns, string path, SqlTransferOptions options, CancellationToken token)
    {
        using var reader = new Utf8TextReader(stream, true);
        var number = 0L;
        var input = new SqlCopyRejectInput(targets, columns, path, options);
        var parser = new Csv.Parser(options.Csv) { File = path };
        await using var cursor = Csv.ParseAsync(reader, options.Csv, token, parser).GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            number++;
            if (number == 1 && options.Header)
            {
                continue;
            }

            var row = input.Csv(cursor.Current, number, parser.LastLine);
            token.ThrowIfCancellationRequested();
            if (row is null)
            {
                continue;
            }

            options.CurrentInput = (path, number, parser.LastLine);
            yield return row;
            options.CurrentInput = null;
        }
    }

    /// <summary>Projects independently parsed JSON records and rejects recoverable conversions.</summary>
    /// <param name="stream">Source bytes.</param>
    /// <param name="input">Conversion and diagnostic state.</param>
    /// <param name="json">JSON projection.</param>
    /// <param name="options">Read settings.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Accepted records.</returns>
    private static async IAsyncEnumerator<Row> ReadJsonAsync(Stream stream, SqlCopyRejectInput input, SqlCopyJsonInput json, SqlTransferOptions options, CancellationToken token)
    {
        var number = 0L;
        var scanner = new JsonObjectStream(options.MaxJsonRecordBytes, false) { File = input.File };
        await foreach (var record in scanner.Read(stream, token).ConfigureAwait(false))
        {
            number++;
            var row = input.Json(record, json, number, scanner.LastLine);
            if (row is null)
            {
                continue;
            }

            options.CurrentInput = (input.File, number, scanner.LastLine);
            yield return row;
            options.CurrentInput = null;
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
        await using var writer = new StreamWriter(stream, options.Encoding, BufferSize, leaveOpen: true);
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
                    fields[index] = CsvField(row[source.Names[index]], source.Names[index], options.DateFormat, options.TimestampFormat);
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
}
