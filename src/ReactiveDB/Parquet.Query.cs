// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries caller-owned Parquet streams.</summary>
public static partial class Parquet
{
    /// <summary>Recognizes quoted tokens and input functions.</summary>
    private static readonly Regex ParquetQueryPattern = new(
        "'(''|[^'])*'|\"(\"\"|[^\"])*\"|\\b(?:read_parquet|parquet_scan|parquet_file_metadata|parquet_metadata)\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Queries a readable seekable stream using read_parquet('input') or parquet_scan('input'). The stream remains open.</summary>
    /// <param name="source">The readable seekable stream.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">SQL is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(Stream source, string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var rows = ReadAsync(source, cancellationToken);
        var bound = ParquetQueryPattern.Replace(sql, static match =>
            match.Value[0] is '\'' or '"' ? match.Value : "input");
        if (bound == sql)
        {
            throw new FormatException("Query must reference read_parquet('input') or parquet_scan('input').");
        }

        var matches = ParquetQueryPattern.Matches(sql);
        for (var index = 0; index < matches.Count; index++)
        {
            var function = matches[index].Value;
            if (function.StartsWith("parquet_file_metadata", StringComparison.OrdinalIgnoreCase)
                || function.StartsWith("parquet_metadata", StringComparison.OrdinalIgnoreCase))
            {
                return QueryMetadataAsync(source, bound, function.StartsWith("parquet_file_metadata", StringComparison.OrdinalIgnoreCase), cancellationToken);
            }
        }

        return ExecuteParquetQueryAsync(source, rows, bound, cancellationToken);
    }

    /// <summary>Builds column mappings from the footer, including empty tables.</summary>
    /// <param name="source">The input stream.</param>
    /// <param name="rows">The decoded rows.</param>
    /// <param name="sql">The bound query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ExecuteParquetQueryAsync(
        Stream source,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        string sql,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (metadata, _) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var schema = ReadSchema(metadata);
        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < schema.Count; index++)
        {
            var name = ReadText(ReadStruct(schema[index]), ReadValue4);
            columns.Add(name, row => row[name]);
        }

        await foreach (var row in rows.QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }
}
