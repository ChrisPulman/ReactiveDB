// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Uses a vector index for a query that ends with LIMIT count APPROXIMATE.</summary>
internal static class SqlVectorScan
{
    /// <summary>Capture of the request, and its plan field.</summary>
    private const string Approximate = "approximate";

    /// <summary>Clauses that need every row or change the row count.</summary>
    private static readonly string[] CompleteClauses = ["filter", "group", "having", "windows", "qualify", "unique", "sample", "leftSample", "fetch"];

    /// <summary>Distance functions with their metric and required direction.</summary>
    private static readonly FrozenDictionary<string, (VectorSearchMetric Metric, bool Descending)> Distances = CreateDistances();

    /// <summary>A column on the left of a distance operator.</summary>
    private static readonly Regex Operator = new(
        @"\A(?<column>(?:\w+\.)?\w+)\s*(?<name><->|<=>)\s*(?<query>(?:ARRAY\s*)?\[[^\[\]]*\](?:\s*::\s*\w+\s*\[\s*\d*\s*\])?|CAST\s*\([^()]*\))\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Names assigned by an alias or by a star modifier.</summary>
    private static readonly Regex OutputName = new(
        @"\bAS\s+(?<output>\w+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads candidate rows in key order when an index can answer the query.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="statement">Bound statement.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates, or null when the exact scan must run.</returns>
    /// <exception cref="InvalidOperationException">The matching index needs a rebuild.</exception>
    internal static IAsyncEnumerable<SqlRecord>? Read(SqlTable table, Match statement, CancellationToken token)
    {
        if (!statement.Groups[Approximate].Success)
        {
            return null;
        }

        if (Candidates(table, statement, token) is not ({ } rows, { } index))
        {
            SqlExplain.Field(Approximate, bool.FalseString);
            return null;
        }

        var graph = index.Graph!;
        SqlExplain.Scan("vector index", rows.Count);
        SqlExplain.Field("scan_index", index.Describe());
        SqlExplain.Field(Approximate, bool.TrueString);
        SqlExplain.Field("declared_recall", index.Options.Recall.ToString(CultureInfo.InvariantCulture));
        SqlExplain.Field("measured_recall", graph.Recall.ToString(CultureInfo.InvariantCulture));
        SqlExplain.Field("search_breadth", graph.Breadth.ToString(CultureInfo.InvariantCulture));
        return rows.ToAsyncEnumerable();
    }

    /// <summary>Creates the distance registry.</summary>
    /// <returns>Functions and operators.</returns>
    private static FrozenDictionary<string, (VectorSearchMetric Metric, bool Descending)> CreateDistances()
    {
        var result = new Dictionary<string, (VectorSearchMetric Metric, bool Descending)>
        { ["<->"] = (VectorSearchMetric.Euclidean, false), ["<=>"] = (VectorSearchMetric.Cosine, false) };
        foreach (var prefix in new[] { "ARRAY", "LIST" })
        {
            result.Add($"{prefix}_DISTANCE", (VectorSearchMetric.Euclidean, false));
            result.Add($"{prefix}_COSINE_DISTANCE", (VectorSearchMetric.Cosine, false));
            result.Add($"{prefix}_COSINE_SIMILARITY", (VectorSearchMetric.Cosine, true));
            result.Add($"{prefix}_INNER_PRODUCT", (VectorSearchMetric.InnerProduct, true));
            result.Add($"{prefix}_DOT_PRODUCT", (VectorSearchMetric.InnerProduct, true));
            result.Add($"{prefix}_NEGATIVE_INNER_PRODUCT", (VectorSearchMetric.InnerProduct, false));
            result.Add($"{prefix}_NEGATIVE_DOT_PRODUCT", (VectorSearchMetric.InnerProduct, false));
        }

        return result.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Searches the index that matches the first ordering term.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="statement">Bound statement.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates and their index, or null.</returns>
    private static (List<SqlRecord> Rows, SqlVectorIndex Index)? Candidates(SqlTable table, Match statement, CancellationToken token)
    {
        var count = Count(statement);
        if (count == 0 || Distance(statement) is not { } distance || Match(table.Layout, SqlProjection.Source(statement, false), distance) is not ({ } metric, var position, { } query)
            || Find(table, position, metric) is not { } index
            || index.Read(SqlMethodCall.Constant(query, null)) is not { } vector)
        {
            return null;
        }

        return index.Search(table.Data.Current.Rows, vector, count, token) is { } rows ? (rows, index) : null;
    }

    /// <summary>Counts the rows that the page needs.</summary>
    /// <param name="statement">Bound statement.</param>
    /// <returns>Limit plus offset, or zero when the query needs an exact scan.</returns>
    private static long Count(Match statement)
    {
        var groups = statement.Groups;
        if (Array.Exists(CompleteClauses, name => groups[name].Success) || !int.TryParse(groups["limit"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit == 0)
        {
            return 0;
        }

        return int.TryParse(groups["offset"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ? (long)limit + offset : limit;
    }

    /// <summary>Reads the first ordering term and resolves a projection alias.</summary>
    /// <param name="statement">Bound statement.</param>
    /// <returns>Expression and direction, or null for a projection that needs every row.</returns>
    private static (string Expression, bool Descending, string[] Projection)? Distance(Match statement)
    {
        var projection = SqlGrammar.Split(SqlGrammar.Projection(statement, out _));
        if (Array.Exists(projection, static item => SqlWindowExpressions.Contains(item) || SqlWindowExpressions.HasReduction(item) || SqlUnnestSyntax.Required(item)))
        {
            return null;
        }

        var term = SqlGrammar.OrderTerm.Match(SqlGrammar.Split(statement.Groups["order"].Value)[0]);
        if (term.Groups["nulls"].Value.Equals("FIRST", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var key = term.Groups["key"].Value.Trim();
        var descending = term.Groups["direction"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
        foreach (var item in projection)
        {
            var alias = SqlGrammar.ColumnAlias.Match(item);
            if (alias.Success && alias.Groups["output"].Value.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return (alias.Groups["input"].Value.Trim(), descending, []);
            }
        }

        return (key, descending, projection);
    }

    /// <summary>Checks whether an output name replaces a stored column in ORDER BY.</summary>
    /// <param name="projection">Projected items, or none when the expression reads stored columns only.</param>
    /// <param name="column">Stored column name.</param>
    /// <returns>Whether ORDER BY reads another value under the name.</returns>
    private static bool Hides(string[] projection, string column)
    {
        foreach (var item in projection)
        {
            for (var match = OutputName.Match(item); match.Success; match = match.NextMatch())
            {
                if (match.Groups["output"].Value.Equals(column, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Splits a distance into its column and query argument.</summary>
    /// <param name="layout">Table declaration.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="distance">Expression and direction.</param>
    /// <returns>Metric, column position and query text, or null for another expression.</returns>
    private static (VectorSearchMetric? Metric, int Position, string Query)? Match(SqlLayout layout, string source, (string Expression, bool Descending, string[] Projection) distance)
    {
        var infix = Operator.Match(distance.Expression);
        var call = infix.Success
            ? (infix.Groups["name"].Value, [infix.Groups["column"].Value, infix.Groups["query"].Value])
            : SqlMethodCall.Read(distance.Expression);
        if (call is not ({ } name, { } arguments) || !Distances.TryGetValue(name, out var function) || function.Descending != distance.Descending)
        {
            return null;
        }

        var first = SqlMethodCall.Position(layout, source, arguments[0]);
        var position = first >= 0 ? first : SqlMethodCall.Position(layout, source, arguments[1]);
        return position < 0 || Hides(distance.Projection, layout.Columns[position].Name)
            ? null
            : (function.Metric, position, arguments[first >= 0 ? 1 : 0]);
    }

    /// <summary>Finds a current index for a column and metric.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="position">Column position.</param>
    /// <param name="metric">Query metric.</param>
    /// <returns>The index, or null.</returns>
    /// <exception cref="InvalidOperationException">Only an index that needs a rebuild matches.</exception>
    private static SqlVectorIndex? Find(SqlTable table, int position, VectorSearchMetric metric)
    {
        SqlMethodDefinition? stale = null;
        foreach (var method in table.Methods)
        {
            if (method is not SqlVectorIndex index || index.Position != position || index.Options.Metric != metric)
            {
                continue;
            }

            if (!index.Definition.Stale)
            {
                return index;
            }

            stale = index.Definition;
        }

        if (stale is null)
        {
            return null;
        }

        var name = SqlQuotedNames.Decode(stale.Name);
        throw new InvalidOperationException(
            $"Vector index '{name}' has graph version {stale.Version}, but this engine requires version {stale.EngineVersion}. Run REINDEX {SqlQuotedNames.Restore(stale.Name, true)}.");
    }
}
