// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Discovers schemas one file at a time and reopens each input for independent scans.</summary>
/// <param name="files">Captured directory grant.</param>
/// <param name="function">Normalized reader name.</param>
/// <param name="options">Bound reader arguments.</param>
/// <param name="limits">Host-controlled materialization limits.</param>
/// <param name="predicate">Normalized query for optional physical row-group elimination.</param>
/// <param name="partitions">Filter for skipping files by their partition values.</param>
/// <param name="remote">Host registration for remote reads.</param>
internal sealed class SqlFileScan(
    SqlFileAccess? files,
    string function,
    SqlFileOptions options,
    FileQueryOptions limits,
    string predicate = "",
    SqlPartitionFilter? partitions = null,
    ISqlRemoteFileAccess? remote = null)
{
    /// <summary>Parquet reader name.</summary>
    private const string ReadParquet = "read_parquet";

    /// <summary>Parquet scan alias.</summary>
    private const string ParquetScan = "parquet_scan";

    /// <summary>Text output declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Whether each line of a JSON input holds one record.</summary>
    private readonly bool _isLineDelimited = function.StartsWith("read_ndjson", StringComparison.Ordinal);

    /// <summary>One version shared by remote schema discovery and row reads.</summary>
    private ISqlRemoteFile? _remoteFile;

    /// <summary>Gets the recorder for rejected records, or null when the query does not store them.</summary>
    internal SqlRejectQuery? Rejects { get; init; }

    /// <summary>Gets the host encryption capability captured during binding.</summary>
    internal ParquetEncryptionReadOptions? Encryption { get; init; }

    /// <summary>Gets a value indicating whether text compression is invalid for this reader.</summary>
    private bool InvalidCompression =>
        (options.Compression is not null || options.MaxDecodedBytes.HasValue) && function is "glob" or ReadParquet or ParquetScan;

    /// <summary>Gets whether a JSON setting was supplied for another format.</summary>
    private bool InvalidJsonOptions => options.HasJsonOptions && !_isLineDelimited && !function.StartsWith("read_json", StringComparison.Ordinal);

    /// <summary>Gets a value indicating whether an option that only CSV readers know was supplied to another reader.</summary>
    private bool InvalidCsvOptions => options.HasCsvOptions && function is not ("read_csv" or "read_csv_auto");

    /// <summary>Gets a value indicating whether a sample size was supplied to a reader that does not infer types from text.</summary>
    private bool InvalidSampleSize =>
        options.HasSampleSize && function is not ("read_csv" or "read_csv_auto" or "read_json" or "read_json_auto" or "read_ndjson" or "read_ndjson_auto");

    /// <summary>Gets whether the source requires an explicit managed decoder.</summary>
    private bool IsManaged => function is "read_xlsx" or "read_avro" or "read_orc" or "iceberg_scan" or "delta_scan";

    /// <summary>Resolves, samples and unifies files without retaining open handles.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A replayable table source.</returns>
    /// <exception cref="FormatException">A reader option does not apply to this source.</exception>
    internal async ValueTask<SqlFileData> BindAsync(CancellationToken token)
    {
        if (options.EncryptionConfig is not null && function is not (ReadParquet or ParquetScan))
        {
            throw new FormatException("ENCRYPTION_CONFIG applies only to Parquet readers.");
        }

        if (IsManaged)
        {
            return await BindManagedAsync(token).ConfigureAwait(false);
        }

        ValidateReaderOptions();
        ValidateMetadataOptions();
        var paths = await ResolvePathsAsync(token).ConfigureAwait(false);
        if (function == "glob")
        {
            return new(["file"], [TextType], ListFiles(paths).ToAsyncEnumerable());
        }

        if (function is "read_blob" or "read_text")
        {
            var text = function == "read_text";
            return new(["filename", "content", "size", "last_modified"], [TextType, text ? TextType : "BLOB", "BIGINT", "TIMESTAMPTZ"], WholeRows(paths, text, token));
        }

        return SqlFileParquetMetadata.Contains(function)
            ? SqlFileParquetMetadata.Bind(function, MetadataRows(paths, token))
            : await BindTablesAsync(paths, token).ConfigureAwait(false);
    }

    /// <summary>Checks column identities and declarations before any union conversions.</summary>
    /// <param name="first">First physical layout.</param>
    /// <param name="next">Another physical layout.</param>
    /// <returns>Whether both layouts agree.</returns>
    private static bool SameLayout(SqlFileData first, SqlFileData next) =>
        first.Names.AsSpan().SequenceEqual(next.Names) && first.Types.AsSpan().SequenceEqual(next.Types);

    /// <summary>Rejects a CSV column option that names a column no file has.</summary>
    /// <param name="inputs">Discovered layouts.</param>
    /// <param name="name">Requested column.</param>
    /// <exception cref="FormatException">The name is unknown.</exception>
    private static void RequireColumn(SqlFileData[] inputs, string name)
    {
        if (!Array.Exists(inputs, input => input.Names.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            throw new FormatException($"No CSV input has the column '{name}'.");
        }
    }

    /// <summary>Binds a decoder only after explicit host registration.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>The managed table.</returns>
    /// <exception cref="NotSupportedException">Registration or options are unsupported.</exception>
    /// <exception cref="FormatException">The decoder returned an invalid schema.</exception>
    /// <exception cref="OperationCanceledException">The query was cancelled.</exception>
    /// <exception cref="UnauthorizedAccessException">The host has not granted local file access.</exception>
    private async ValueTask<SqlFileData> BindManagedAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!limits.Readers.TryGetValue(function, out var reader))
        {
            throw new NotSupportedException($"InterchangeUnsupported: {function} requires explicit managed reader registration.");
        }

        if (options.HasNamedOptions)
        {
            throw new NotSupportedException($"InterchangeUnsupported: {function} accepts only one literal input path; reader options are unsupported.");
        }

        if (options.Paths.Length != 1)
        {
            throw new NotSupportedException($"InterchangeUnsupported: {function} requires one input path.");
        }

        var grant = files ?? throw new UnauthorizedAccessException("Managed file queries require a file transfer root.");
        var table = await reader(new(grant, options.Paths[0]), token).ConfigureAwait(false);
        SqlManagedRecords.ValidateLayout(table.Names, table.Types);
        return new(table.Names, table.Types, table.Rows);
    }

    /// <summary>Validates data format options.</summary>
    /// <exception cref="FormatException">A setting requires a different reader.</exception>
    private void ValidateReaderOptions()
    {
        if (InvalidJsonOptions)
        {
            throw new FormatException("JSON reader options require a JSON source.");
        }

        if (InvalidCompression)
        {
            throw new FormatException("Text compression requires a CSV or JSON reader.");
        }

        if (InvalidCsvOptions || InvalidSampleSize)
        {
            throw new FormatException("CSV reader options require a CSV source.");
        }
    }

    /// <summary>Validates virtual column options.</summary>
    /// <exception cref="FormatException">A setting needs partition discovery or a table reader.</exception>
    private void ValidateMetadataOptions()
    {
        if (options.HiveTypes is not null && !options.HivePartitioning)
        {
            throw new FormatException("Partition types require hive_partitioning=true.");
        }

        if (function == "glob" && (options.HivePartitioning || options.UnionByName || options.Filename is not null))
        {
            throw new FormatException("GLOB only lists file names.");
        }
    }

    /// <summary>Closes each handle before transferring the owned row to the consumer.</summary>
    /// <param name="paths">Authorized input paths.</param>
    /// <param name="text">Whether to decode strict UTF-8.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>One row for each selected file.</returns>
    private async IAsyncEnumerable<object?[]> WholeRows(string[] paths, bool text, [EnumeratorCancellation] CancellationToken token)
    {
        var skipped = SkipFiles(paths, null, "filename");
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (skipped[index])
            {
                continue;
            }

            var path = paths[index];
            object?[] row;
            await using (var stream = Open(path))
            {
                row = await SqlWholeFile.ReadAsync(stream, Relative(path), text, limits.MaxWholeFileBytes, token).ConfigureAwait(false);
            }

            yield return row;
        }
    }

    /// <summary>Reads one footer at a time and closes its handle before returning rows.</summary>
    /// <param name="paths">Authorized input paths.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Metadata rows in file order.</returns>
    private async IAsyncEnumerable<object?[]> MetadataRows(string[] paths, [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            List<object?[]> rows;
            await using (var stream = Open(path))
            {
                rows = await SqlFileParquetMetadata.ReadAsync(stream, function, Relative(path), token).ConfigureAwait(false);
            }

            foreach (var row in rows)
            {
                yield return row;
            }
        }
    }

    /// <summary>Combines table sources with optional partition columns.</summary>
    /// <param name="paths">Resolved input paths.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Unified table layout and row sequence.</returns>
    private async ValueTask<SqlFileData> BindTablesAsync(string[] paths, CancellationToken token)
    {
        var fields = options.HivePartitioning ? ReadPartitions(paths, token) : null;
        var skipped = SkipFiles(paths, fields, function is ReadParquet or ParquetScan ? null : options.Filename);
        var (inputs, sql) = await DiscoverAsync(paths, skipped, token).ConfigureAwait(false);
        CheckColumnNames(inputs);
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var path = paths[index];
            var schema = inputs[index];
            var data = schema with { Rows = skipped[index] ? AsyncEnumerable.Empty<object?[]>() : Read(path, schema, sql, token) };
            inputs[index] = SqlFileMetadata.Append(data, Relative(path), options, fields?[index], token);
        }

        return SqlFileUnion.Combine(inputs, options.UnionByName, token);
    }

    /// <summary>Checks the names in the CSV column options against every file.</summary>
    /// <param name="inputs">Discovered layouts.</param>
    private void CheckColumnNames(SqlFileData[] inputs)
    {
        foreach (var name in options.ForceNotNull)
        {
            RequireColumn(inputs, name);
        }

        if (options.Types is null)
        {
            return;
        }

        foreach (var name in options.Types.Keys)
        {
            RequireColumn(inputs, name);
        }
    }

    /// <summary>Discovers the physical columns of each file.</summary>
    /// <param name="paths">Resolved input paths.</param>
    /// <param name="skipped">Files that cannot contribute a row.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Layouts by path position, and the query for row-group elimination when all layouts agree.</returns>
    private async ValueTask<(SqlFileData[] Inputs, string Sql)> DiscoverAsync(string[] paths, bool[] skipped, CancellationToken token)
    {
        var inputs = new SqlFileData[paths.Length];

        // When no file can match, the first one still supplies the columns for an empty result.
        var first = Math.Max(Array.IndexOf(skipped, false), 0);
        inputs[first] = await SchemaAsync(paths[first], token).ConfigureAwait(false);
        var sql = predicate;
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (index == first)
            {
                continue;
            }

            // Without a union, all files must have the same columns, so a skipped file borrows them instead of being opened.
            var schema = skipped[index] && !options.UnionByName ? inputs[first] : await SchemaAsync(paths[index], token).ConfigureAwait(false);
            inputs[index] = schema;

            // A union can convert values before SQL comparison. Only prune across identical physical layouts.
            if (sql.Length != 0 && !SameLayout(inputs[first], schema))
            {
                sql = string.Empty;
            }
        }

        return (inputs, sql);
    }

    /// <summary>Tests the virtual values before opening a file.</summary>
    /// <param name="paths">Authorized paths.</param>
    /// <param name="fields">Hive values.</param>
    /// <param name="filename">Virtual path column.</param>
    /// <returns>Files unable to contribute rows.</returns>
    /// <exception cref="FormatException">A partition shadows the filename.</exception>
    private bool[] SkipFiles(string[] paths, Dictionary<string, object?>[]? fields, string? filename)
    {
        if (partitions is null)
        {
            return new bool[paths.Length];
        }

        if (filename is null)
        {
            return partitions.Skip(fields!, options.HiveTypes);
        }

        var metadata = fields ?? new Dictionary<string, object?>[paths.Length];
        for (var index = 0; index < paths.Length; index++)
        {
            var values = metadata[index] ??= [];
            if (!values.TryAdd(filename, Relative(paths[index])))
            {
                throw new FormatException("File metadata column name collides with another column.");
            }
        }

        var skipped = partitions.Skip(metadata, options.HiveTypes);
        foreach (var values in metadata)
        {
            _ = values.Remove(filename);
        }

        return skipped;
    }

    /// <summary>Reads and checks the partition values of every path without opening a file.</summary>
    /// <param name="paths">Resolved input paths.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Partition values by path position.</returns>
    /// <exception cref="FormatException">A partition is invalid, or a declared type names no partition.</exception>
    private Dictionary<string, object?>[] ReadPartitions(string[] paths, CancellationToken token)
    {
        var fields = new Dictionary<string, object?>[paths.Length];
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            fields[index] = SqlFilePartitions.Read(Relative(paths[index]), options.HiveTypes);
        }

        if (options.HiveTypes is null)
        {
            return fields;
        }

        foreach (var name in options.HiveTypes.Keys)
        {
            if (!Array.Exists(fields, field => field.ContainsKey(name)))
            {
                throw new FormatException($"No input path has the partition '{name}'.");
            }
        }

        return fields;
    }

    /// <summary>Resolves either local inputs or one pinned remote file.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Local paths or a remote format hint without the query credentials.</returns>
    /// <exception cref="UnauthorizedAccessException">Local inputs require a root grant.</exception>
    /// <exception cref="NotSupportedException">The remote call names an unsupported operation.</exception>
    private async ValueTask<string[]> ResolvePathsAsync(CancellationToken token)
    {
        if (remote is null || !Array.Exists(options.Paths, SqlFileAccess.IsRemote))
        {
            var grant = files ?? throw new UnauthorizedAccessException("Local file queries require a file transfer root.");
            return SqlFilePatterns.Resolve(grant, options.Paths, token);
        }

        if (options.Paths.Length != 1 || function == "glob" || options.HivePartitioning)
        {
            throw new NotSupportedException("Remote SQL readers require one object per call. GLOB and Hive partition discovery require local files.");
        }

        var address = options.Paths[0];
        _remoteFile = await remote.OpenAsync(address, token).ConfigureAwait(false);
        return [SqlRemoteLocation.FormatHint(address)];
    }

    /// <summary>Uses the fixed JSON value layout or discovers a structured file layout.</summary>
    /// <param name="path">Resolved input path.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Input layout without open handles.</returns>
    private async ValueTask<SqlFileData> SchemaAsync(string path, CancellationToken token)
    {
        if (function is "read_json_objects" or "read_ndjson_objects")
        {
            return new(["json"], ["JSON"], AsyncEnumerable.Empty<object?[]>());
        }

        await using var stream = Open(path);
        await using var decoder = OpenDecoder(stream, path);
        try
        {
            return await DecodeAsync(decoder ?? stream, true, path, token).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            DescribeJson(exception, path, 0);
            throw;
        }
    }

    /// <summary>Formats a root-relative portable file name.</summary>
    /// <param name="path">Validated full path.</param>
    /// <returns>Portable local file name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private string Relative(string path) => _remoteFile is null ? Path.GetRelativePath(files!.Root, path).Replace(Path.DirectorySeparatorChar, '/') : "remote";

    /// <summary>Lists matching files without opening them.</summary>
    /// <param name="paths">Resolved matches.</param>
    /// <returns>Portable names.</returns>
    private IEnumerable<object?[]> ListFiles(string[] paths)
    {
        foreach (var path in paths)
        {
            yield return [Relative(path)];
        }
    }

    /// <summary>Revalidates the grant on every open.</summary>
    /// <param name="path">Canonical file name.</param>
    /// <returns>Read-only sequential stream.</returns>
    private Stream Open(string path) => _remoteFile?.OpenRead() ?? SqlFileAccess.Open(files!.ResolveLocal(path));

    /// <summary>Opens an optional outer decoder for a text file.</summary>
    /// <param name="stream">Granted source.</param>
    /// <param name="path">Expanded name.</param>
    /// <returns>Owned decoder or null for raw input.</returns>
    private Stream? OpenDecoder(Stream stream, string path) =>
        function is ReadParquet or ParquetScan
            ? null
            : SqlTextCompression.Decode(stream, path, SqlTextCompression.Parse(options.Compression), options.MaxDecodedBytes ?? SqlTransferOptions.DefaultDecodedBytes);

    /// <summary>Opens the matching managed decoder.</summary>
    /// <param name="stream">Local input.</param>
    /// <param name="schemaOnly">Whether the caller only needs the schema.</param>
    /// <param name="path">Canonical input path.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="known">Types captured during discovery of a compressed source.</param>
    /// <param name="sql">Normalized physical scan query.</param>
    /// <returns>Ordered fields and an optional data stream.</returns>
    private ValueTask<SqlFileData> DecodeAsync(Stream stream, bool schemaOnly, string path, CancellationToken token, string?[]? known = null, string sql = "") => function switch
    {
        "read_csv" or "read_csv_auto" => SqlFileCsv.ReadAsync(
            stream,
            options with
            {
                DecodedTypes = known,
                Rejected = limits.Rejected,
                MaxRecordCharacters = limits.MaxRecordCharacters,
                MaxBufferedCharacters = limits.MaxBufferedCharacters,
            },
            token,
            schemaOnly,
            schemaOnly ? null : limits.CsvRejected,
            Relative(path),
            schemaOnly ? null : Rejects),
        ReadParquet or ParquetScan => SqlFileParquet.ReadAsync(stream, token, sql, limits.ParquetScan, Encryption),
        "read_json_objects" or "read_ndjson_objects" => ValueTask.FromResult(SqlFileObjects.Read(stream, _isLineDelimited, token, options.MaximumDepth, options.MaximumObjectSize)),
        _ when schemaOnly && options.HasSampleSize => SqlFileJson.DiscoverAsync(stream, options.SampleSize, _isLineDelimited, options, token),
        _ => SqlFileJson.ReadAsync(stream, token, schemaOnly, _isLineDelimited, options with { MaxBufferedCharacters = limits.MaxBufferedCharacters }),
    };

    /// <summary>Completes the JSON diagnostic with the granted name and execution position.</summary>
    /// <param name="exception">Original parse or conversion error.</param>
    /// <param name="path">Authorized path.</param>
    /// <param name="record">Current execution record.</param>
    private void DescribeJson(JsonException exception, string path, long record)
    {
        var context = exception.Data[nameof(FileDiagnostic)] as FileDiagnostic ?? new("JSON_STRUCTURE", string.Empty, record, null, "$");
        var number = context.RecordNumber == 0 ? record : context.RecordNumber;
        var line = context.PhysicalLine ?? (_isLineDelimited && number > 0 ? number : (long?)null);
        (context with { File = Relative(path), RecordNumber = number, PhysicalLine = line }).Attach(exception);
    }

    /// <summary>Validates the discovered layout before yielding any records from a reopened file.</summary>
    /// <param name="path">Canonical file path.</param>
    /// <param name="schema">Captured column layout.</param>
    /// <param name="sql">Normalized physical scan query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Typed rows in input order.</returns>
    /// <exception cref="InvalidDataException">The file schema changed between discovery and execution.</exception>
    private async IAsyncEnumerable<object?[]> Read(string path, SqlFileData schema, string sql, [EnumeratorCancellation] CancellationToken token)
    {
        await using var stream = Open(path);
        await using var decoder = OpenDecoder(stream, path);
        var data = schema.JsonColumns is { } columns
            ? schema with { Rows = SqlFileJson.Replay(decoder ?? stream, columns, _isLineDelimited, options, token) }
            : await DecodeAsync(decoder ?? stream, false, path, token, decoder is null ? null : schema.Types, sql).ConfigureAwait(false);
        await using var rows = data.Rows.GetAsyncEnumerator(token);
        if (!SameLayout(schema, data))
        {
            throw new InvalidDataException("The input schema changed after discovery.");
        }

        long record = 1;
        while (true)
        {
            bool available;
            try
            {
                available = await rows.MoveNextAsync().ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                DescribeJson(exception, path, record);
                throw;
            }

            if (!available)
            {
                yield break;
            }

            yield return rows.Current;
            record++;
        }
    }
}
