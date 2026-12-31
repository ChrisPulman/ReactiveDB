// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads local Parquet file rows with optional row-group pruning.</summary>
public static partial class Parquet
{
    /// <summary>Streams complete physical rows after conservative group pruning.</summary>
    /// <param name="source">Readable seekable file stream, left open.</param>
    /// <param name="sql">Normalized pruning query, or empty to retain all groups.</param>
    /// <param name="options">Optional pruning controls and row-group observer.</param>
    /// <param name="encryption">Optional host-provided encryption credentials.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Full rows for later SQL evaluation.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source is not readable and seekable.</exception>
    internal static async ValueTask<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> ReadFileRowsAsync(
        Stream source,
        string sql,
        ParquetScanOptions? options,
        ParquetEncryptionReadOptions? encryption,
        CancellationToken token)
    {
        ValidateReadSource(source);
        var context = await PrepareReadAsync(source, null, token, encryption, options?.ReadUnknownLogicalTypesAsPhysical).ConfigureAwait(false);
        var exclude = encryption is null ? GroupFilter(source, context, sql, options, token) : null;
        var (schema, schemaRows, nested) = context.Layout;
        var flat = nested is null && sql.Length != 0 ? PlanFlatProjection(PhysicalColumnNames(schema), sql) : null;
        var projection = nested is not null && sql.Length != 0 ? PlanNestedProjection(schemaRows, nested, sql) : null;
        return ReadRowsAsync(source, token, (exclude, options?.FileRowNumber, flat), projection, context);
    }

    /// <summary>Checks that a virtual column has a usable, unambiguous name.</summary>
    /// <param name="name">Requested virtual column name.</param>
    /// <param name="collision">Whether a physical column already has this name.</param>
    /// <exception cref="FormatException">The name is empty or already used.</exception>
    internal static void ValidateFileRowNumberName(string name, bool collision)
    {
        if (string.IsNullOrWhiteSpace(name) || collision)
        {
            throw new FormatException("The Parquet file row number column must have a nonempty name distinct from physical column names.");
        }
    }

    /// <summary>Reads flat field names without interpreting logical types.</summary>
    /// <param name="schema">Physical schema with the root in position zero.</param>
    /// <returns>Physical names in column order.</returns>
    private static string[] PhysicalColumnNames(List<object> schema)
    {
        var names = new string[schema.Count - 1];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = ReadText(ReadStruct(schema[index + 1]), ReadValue4);
        }

        return names;
    }
}
