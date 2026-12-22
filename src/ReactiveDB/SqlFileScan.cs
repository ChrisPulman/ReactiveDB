// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Discovers schemas one file at a time and reopens each input for independent scans.</summary>
/// <param name="files">Captured directory grant.</param>
/// <param name="function">Normalized reader name.</param>
/// <param name="options">Bound reader arguments.</param>
internal sealed class SqlFileScan(SqlFileAccess files, string function, SqlFileOptions options)
{
    /// <summary>Sequential input buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Resolves, samples and unifies files without retaining open handles.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>A replayable table source.</returns>
    /// <exception cref="FormatException">A reader option does not apply to this source.</exception>
    internal async ValueTask<SqlFileData> BindAsync(CancellationToken token)
    {
        if (options.HasCsvOptions && function is not ("read_csv" or "read_csv_auto"))
        {
            throw new FormatException("CSV reader options require a CSV source.");
        }

        if (function == "glob" && (options.HivePartitioning || options.UnionByName || options.Filename is not null))
        {
            throw new FormatException("GLOB only lists file names.");
        }

        var paths = SqlFilePatterns.Resolve(files, options.Paths, token);
        if (function == "glob")
        {
            return new(["file"], ["VARCHAR"], ListFiles(paths).ToAsyncEnumerable());
        }

        var inputs = new SqlFileData[paths.Length];
        for (var index = 0; index < paths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var path = paths[index];
            await using var stream = Open(path);
            var schema = await DecodeAsync(stream, true, token).ConfigureAwait(false);
            var data = schema with { Rows = Read(path, schema, token) };
            inputs[index] = SqlFileMetadata.Append(data, Relative(path), options, token);
        }

        return SqlFileUnion.Combine(inputs, options.UnionByName, token);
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

    /// <summary>Revalidates the grant on every open.</summary>
    /// <param name="path">Canonical file name.</param>
    /// <returns>Read-only sequential stream.</returns>
    private FileStream Open(string path) =>
        new(files.ResolveLocal(path), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <summary>Opens the matching managed decoder.</summary>
    /// <param name="stream">Local input.</param>
    /// <param name="schemaOnly">Whether the caller only needs the schema.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Ordered fields and an optional data stream.</returns>
    private ValueTask<SqlFileData> DecodeAsync(Stream stream, bool schemaOnly, CancellationToken token) => function switch
    {
        "read_csv" or "read_csv_auto" => SqlFileCsv.ReadAsync(stream, options, token, schemaOnly),
        "read_parquet" or "parquet_scan" => SqlFileParquet.ReadAsync(stream, token),
        _ => SqlFileJson.ReadAsync(stream, token, schemaOnly, function.StartsWith("read_ndjson", StringComparison.Ordinal)),
    };

    /// <summary>Validates the discovered layout before yielding any records from a reopened file.</summary>
    /// <param name="path">Canonical file path.</param>
    /// <param name="schema">Captured column layout.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Typed rows in input order.</returns>
    /// <exception cref="InvalidDataException">The file schema changed between discovery and execution.</exception>
    private async IAsyncEnumerable<object?[]> Read(string path, SqlFileData schema, [EnumeratorCancellation] CancellationToken token)
    {
        await using var stream = Open(path);
        var data = await DecodeAsync(stream, false, token).ConfigureAwait(false);
        await using var rows = data.Rows.GetAsyncEnumerator(token);
        if (!schema.Names.AsSpan().SequenceEqual(data.Names) || !schema.Types.AsSpan().SequenceEqual(data.Types))
        {
            throw new InvalidDataException("The input schema changed after discovery.");
        }

        while (await rows.MoveNextAsync().ConfigureAwait(false))
        {
            yield return rows.Current;
        }
    }
}
