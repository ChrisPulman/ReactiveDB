// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Profiles every column of a single bound input during one asynchronous scan.</summary>
internal static class SqlSummary
{
    /// <summary>Accepts a catalog relation or a query, including a deferred pivot.</summary>
    private static readonly Regex Command = new(
        @"\ASUMMARIZE\s+(?:(?<query>(?:SELECT|FROM|WITH|VALUES|PIVOT(?:_WIDER)?|UNPIVOT)\s+[\s\S]+)|(?<table>(?:information_schema\.)?\w+))\s*;?\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Result fields in display order.</summary>
    private static readonly string[] Fields =
    [
        "column_name", "column_type", "min", "max", "approx_unique", "avg", "std", "q25", "q50", "q75", "count", "null_percentage",
    ];

    /// <summary>Shared field lookup for output rows.</summary>
    private static readonly Dictionary<string, int> Ordinals = Positions();

    /// <summary>Normalizes a relation name to a query in the enclosing scope.</summary>
    /// <param name="text">Summary statement.</param>
    /// <returns>Input query.</returns>
    /// <exception cref="FormatException">Missing or malformed source.</exception>
    internal static string Source(string text)
    {
        var match = Command.Match(text);
        if (!match.Success)
        {
            throw new FormatException("SUMMARIZE requires a relation or a query.");
        }

        var table = match.Groups["table"];
        if (!table.Success)
        {
            var query = match.Groups["query"].Value;
            return query.StartsWith("FROM", StringComparison.OrdinalIgnoreCase) ? $"SELECT * {query}" : query;
        }

        return table.Value.ToUpperInvariant() is "FROM" or "SELECT" or "WITH" or "VALUES"
            ? throw new FormatException("Incomplete SUMMARIZE query.")
            : $"SELECT * FROM {table.Value}";
    }

    /// <summary>Exposes the stable output layout before reading the input.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>One summary row per input column.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SqlResult Bind(SqlResult source, CancellationToken token) => new(Fields, Scan(source, token));

    /// <summary>Builds a case-insensitive index in projection order.</summary>
    /// <returns>Shared positions.</returns>
    private static Dictionary<string, int> Positions()
    {
        var positions = new Dictionary<string, int>(Fields.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in Fields)
        {
            positions.Add(field, positions.Count);
        }

        return positions;
    }

    /// <summary>Creates independent accumulators on each enumeration.</summary>
    /// <param name="source">Resolved input.</param>
    /// <returns>States ordered by input ordinal.</returns>
    private static SqlSummaryColumn[] Columns(SqlResult source)
    {
        var types = SqlTableSource.DeclaredTypes(source.Names.Length, source.Origin);
        var columns = new SqlSummaryColumn[types.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(source.Names[index], source.Origin?.CastTypes?[index] ?? types[index]);
        }

        return columns;
    }

    /// <summary>Computes all statistics before exposing the first result.</summary>
    /// <param name="source">Input stream and names.</param>
    /// <param name="token">Combined cancellation.</param>
    /// <returns>Summary rows.</returns>
    private static async IAsyncEnumerable<Row> Scan(SqlResult source, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        var columns = Columns(source);
        long total = 0;
        await using (var cursor = source.Rows.GetAsyncEnumerator(token))
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var row = cursor.Current;
                for (var index = 0; index < columns.Length; index++)
                {
                    columns[index].Add(row[source.Names[index]]);
                }

                total++;
            }
        }

        foreach (var column in columns)
        {
            token.ThrowIfCancellationRequested();
            yield return new SqlOutputRow(Ordinals, column.Result(total));
        }
    }
}
