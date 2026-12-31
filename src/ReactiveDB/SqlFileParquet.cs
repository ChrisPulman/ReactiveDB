// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Adapts a caller-owned Parquet stream to a typed SQL file source.</summary>
internal static class SqlFileParquet
{
    /// <summary>Reads the schema before exposing a lazy row stream.</summary>
    /// <param name="stream">Readable seekable stream, kept open by the caller.</param>
    /// <param name="token">Read cancellation.</param>
    /// <param name="sql">Normalized SQL used for optional row-group pruning.</param>
    /// <param name="options">Optional Parquet scan controls.</param>
    /// <param name="encryption">Host-registered read capability.</param>
    /// <returns>Column names, declarations and file rows.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read or sought.</exception>
    /// <exception cref="FormatException">The schema is invalid or contains duplicate column names.</exception>
    internal static async ValueTask<SqlFileData> ReadAsync(Stream stream, CancellationToken token, string sql = "", ParquetScanOptions? options = null, ParquetEncryptionReadOptions? encryption = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(stream));
        }

        var position = stream.Position;
        IReadOnlyList<ParquetSchemaRow> schema;
        try
        {
            schema = await Parquet.ReadSchemaCoreAsync(stream, encryption, options?.ReadUnknownLogicalTypesAsPhysical, token).ConfigureAwait(false);
        }
        finally
        {
            stream.Position = position;
        }

        _ = ParquetNestedPlan.Create(schema, token);
        var names = new List<string>();
        var types = new List<string?>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < schema.Count; index++)
        {
            if (schema[index].Depth != 1)
            {
                continue;
            }

            var name = schema[index].Name;
            if (!seen.Add(name))
            {
                throw new FormatException("Parquet column names must be distinct ignoring case.");
            }

            names.Add(name);
            types.Add(Parquet.FileDeclaration(schema, index));
        }

        if (options?.FileRowNumber is { } fileRowNumber)
        {
            Parquet.ValidateFileRowNumberName(fileRowNumber, seen.Contains(fileRowNumber));
            names.Add(fileRowNumber);
            types.Add("BIGINT");
        }

        var columns = names.ToArray();
        return new(columns, types.ToArray(), Rows(stream, columns, sql, options, encryption, token));
    }

    /// <summary>Converts each decoded dictionary into a schema-ordered row.</summary>
    /// <param name="stream">Caller-owned input.</param>
    /// <param name="names">Column order.</param>
    /// <param name="sql">Normalized SQL used for optional row-group pruning.</param>
    /// <param name="options">Optional Parquet scan controls.</param>
    /// <param name="encryption">Host-registered read capability.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Decoded rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(
        Stream stream,
        string[] names,
        string sql,
        ParquetScanOptions? options,
        ParquetEncryptionReadOptions? encryption,
        [EnumeratorCancellation] CancellationToken token)
    {
        var rows = await Parquet.ReadFileRowsAsync(stream, sql, options, encryption, token).ConfigureAwait(false);
        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            var values = new object?[names.Length];
            for (var index = 0; index < names.Length; index++)
            {
                values[index] = row.GetValueOrDefault(names[index]);
            }

            yield return values;
        }
    }
}
