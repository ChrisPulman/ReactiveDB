// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Discovers schemas one file at a time and reopens each input for independent scans.</summary>
/// <param name="files">Captured directory grant.</param>
/// <param name="function">Normalized reader name.</param>
/// <param name="options">Bound reader arguments.</param>
/// <param name="limits">Host-controlled materialization limits.</param>
/// <param name="predicate">Normalized query for optional physical row-group elimination.</param>
internal sealed class SqlFileScan(SqlFileAccess files, string function, SqlFileOptions options, FileQueryOptions limits, string predicate = "")
{
    /// <summary>Text output declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Sequential input buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Whether each line of a JSON input holds one record.</summary>
    private readonly bool _isLineDelimited = function.StartsWith("read_ndjson", StringComparison.Ordinal);

    /// <summary>Gets a value indicating whether text compression is invalid for this reader.</summary>
    private bool InvalidCompression =>
        (options.Compression is not null || options.MaxDecodedBytes.HasValue) && function is "glob" or "read_parquet" or "parquet_scan";

    /// <summary>Gets a value indicating whether an option that only CSV readers know was supplied to another reader.</summary>
    private bool InvalidCsvOptions => options.HasCsvOptions && function is not ("read_csv" or "read_csv_auto");

    /// <summary>Gets a value indicating whether a sample size was supplied to a reader that does not infer types from text.</summary>
    private bool InvalidSampleSize =>
        options.HasSampleSize && function is not ("read_csv" or "read_csv_auto" or "read_json" or "read_json_auto" or "read_ndjson" or "read_ndjson_auto");

    /// <summary>Resolves, samples and unifies files without retaining open handles.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A replayable table source.</returns>
    /// <exception cref="FormatException">A reader option does not apply to this source.</exception>
    internal async ValueTask<SqlFileData> BindAsync(CancellationToken token)
    {
        ValidateOptions();
        var paths = SqlFilePatterns.Resolve(files, options.Paths, token);
        if (function == "glob")
        {
            return new(["file"], [TextType], ListFiles(paths).ToAsyncEnumerable());
        }

        if (function is "read_blob" or "read_text")
        {
            var text = function == "read_text";
            return new(["filename", "content", "size", "last_modified"], [TextType, text ? TextType : "BLOB", "BIGINT", "TIMESTAMPTZ"], WholeRows(paths, text, token));
        }

        return await BindTablesAsync(paths, token).ConfigureAwait(false);
    }

    /// <summary>Checks column identities and declarations before any union conversions.</summary>
    /// <param name="first">First physical layout.</param>
    /// <param name="next">Another physical layout.</param>
    /// <returns>Whether both layouts agree.</returns>
    private static bool SameLayout(SqlFileData first, SqlFileData next) =>
        first.Names.AsSpan().SequenceEqual(next.Names) && first.Types.AsSpan().SequenceEqual(next.Types);

    /// <summary>Rejects settings incompatible with the selected reader.</summary>
    /// <exception cref="FormatException">An option does not apply.</exception>
    private void ValidateOptions()
    {
        if (InvalidCompression)
        {
            throw new FormatException("Text compression requires a CSV or JSON reader.");
        }

        if (InvalidCsvOptions || InvalidSampleSize)
        {
            throw new FormatException("CSV reader options require a CSV source.");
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
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            object?[] row;
            await using (var stream = Open(path))
            {
                row = await SqlWholeFile.ReadAsync(stream, Relative(path), text, limits.MaxWholeFileBytes, token).ConfigureAwait(false);
            }

            yield return row;
        }
    }

    /// <summary>Combines table sources with optional partition columns.</summary>
    /// <param name="paths">Resolved input paths.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Unified table layout and row sequence.</returns>
    private async ValueTask<SqlFileData> BindTablesAsync(string[] paths, CancellationToken token)
    {
        var inputs = new SqlFileData[paths.Length];
        var sql = predicate;
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var schema = await SchemaAsync(paths[index], token).ConfigureAwait(false);
            inputs[index] = schema;

            // A union can convert values before SQL comparison. Only prune across identical physical layouts.
            if (sql.Length != 0 && index != 0 && !SameLayout(inputs[0], schema))
            {
                sql = string.Empty;
            }
        }

        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var path = paths[index];
            var schema = inputs[index];
            var data = schema with { Rows = Read(path, schema, sql, token) };
            inputs[index] = SqlFileMetadata.Append(data, Relative(path), options, token);
        }

        return SqlFileUnion.Combine(inputs, options.UnionByName, token);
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
        return await DecodeAsync(decoder ?? stream, true, path, token).ConfigureAwait(false);
    }

    /// <summary>Formats a root-relative portable file name.</summary>
    /// <param name="path">Validated full path.</param>
    /// <returns>Portable local file name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private string Relative(string path) => Path.GetRelativePath(files.Root, path).Replace(Path.DirectorySeparatorChar, '/');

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

    /// <summary>Revalidates the grant on every open. A program that has the file open for writing, such as a spreadsheet, does not prevent reading.</summary>
    /// <param name="path">Canonical file name.</param>
    /// <returns>Read-only sequential stream.</returns>
    private FileStream Open(string path) =>
        new(files.ResolveLocal(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>Opens an optional outer decoder for a text file.</summary>
    /// <param name="stream">Granted source.</param>
    /// <param name="path">Expanded name.</param>
    /// <returns>Owned decoder or null for raw input.</returns>
    private Stream? OpenDecoder(FileStream stream, string path) =>
        function is "read_parquet" or "parquet_scan"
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
            known is null ? options : options with { DecodedTypes = known },
            token,
            schemaOnly,
            schemaOnly ? null : limits.CsvRejected,
            !schemaOnly && limits.CsvRejected is not null ? Relative(path) : null),
        "read_parquet" or "parquet_scan" => SqlFileParquet.ReadAsync(stream, token, sql, limits.ParquetScan),
        "read_json_objects" or "read_ndjson_objects" => ValueTask.FromResult(SqlFileObjects.Read(stream, _isLineDelimited, token)),
        _ when schemaOnly && options.HasSampleSize => SqlFileJson.DiscoverAsync(stream, options.SampleSize, _isLineDelimited, token),
        _ => SqlFileJson.ReadAsync(stream, token, schemaOnly, _isLineDelimited),
    };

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
            ? schema with { Rows = SqlFileJson.Replay(decoder ?? stream, columns, _isLineDelimited, token) }
            : await DecodeAsync(decoder ?? stream, false, path, token, decoder is null ? null : schema.Types, sql).ConfigureAwait(false);
        await using var rows = data.Rows.GetAsyncEnumerator(token);
        if (!SameLayout(schema, data))
        {
            throw new InvalidDataException("The input schema changed after discovery.");
        }

        while (await rows.MoveNextAsync().ConfigureAwait(false))
        {
            yield return rows.Current;
        }
    }
}
