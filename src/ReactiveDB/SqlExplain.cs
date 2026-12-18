// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captures physical decisions made while binding a query without reading its rows.</summary>
internal static class SqlExplain
{
    /// <summary>Binding-local diagnostics, isolated between concurrent callers.</summary>
    private static readonly AsyncLocal<List<object?[]>?> Capture = new();

    /// <summary>Records a planner decision when diagnostics are requested.</summary>
    /// <param name="key">Operator category.</param>
    /// <param name="value">Actual bound decision.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Record(string key, string value) => Capture.Value?.Add([key, value]);

    /// <summary>Captures already bound pipeline fields without formatting ordinary queries.</summary>
    /// <param name="names">Projection labels.</param>
    /// <param name="filter">Whether a predicate is bound.</param>
    /// <param name="order">Bound ordering key count.</param>
    /// <param name="limit">Bound row limit.</param>
    /// <param name="offset">Bound skipped rows.</param>
    /// <param name="aggregate">Whether reduction is bound.</param>
    /// <param name="window">Whether window processing is bound.</param>
    internal static void Plan(string[] names, bool filter, int order, int limit, int offset, bool aggregate, bool window)
    {
        if (Capture.Value is null)
        {
            return;
        }

        Record("projection", string.Join(", ", names));
        Record("filter", filter.ToString());
        Record("order", order.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Record("limit", limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Record("offset", offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Record("aggregate", aggregate.ToString());
        Record("window", window.ToString());
    }

    /// <summary>Binds a SELECT and returns its recorded decisions.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Captured source resolver.</param>
    /// <param name="depth">View nesting depth.</param>
    /// <param name="sequences">Sequence bindings.</param>
    /// <param name="instant">Transaction time.</param>
    /// <param name="token">Cancellation token.</param>
    /// <param name="bindings">Captured extension services.</param>
    /// <returns>Explain rows, or null for ordinary statements.</returns>
    /// <exception cref="FormatException">The input is not an EXPLAIN SELECT.</exception>
    internal static SqlResult? Bind(
        string sql,
        Func<string, ISqlSource> resolve,
        int depth,
        SqlSequenceBindings? sequences,
        SqlTransactionContext? instant,
        CancellationToken token,
        SqlStatementBindings? bindings = null)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(resolve);
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("EXPLAIN", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        const int keywordLength = 7;
        text = text[keywordLength..];
        if (text.IsEmpty || !char.IsWhiteSpace(text[0]))
        {
            throw new FormatException("Expected EXPLAIN SELECT or EXPLAIN ANALYZE SELECT.");
        }

        text = text.TrimStart();
        var analyze = text.StartsWith("ANALYZE", StringComparison.OrdinalIgnoreCase);
        if (analyze)
        {
            text = text[keywordLength..];
            if (text.IsEmpty || !char.IsWhiteSpace(text[0]))
            {
                throw new FormatException("Expected SELECT after ANALYZE.");
            }

            text = text.TrimStart();
        }

        if (!text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Expected SELECT after EXPLAIN or EXPLAIN ANALYZE.");
        }

        token.ThrowIfCancellationRequested();
        var previous = Capture.Value;
        List<object?[]> rows = [];
        SqlResult result;
        Capture.Value = rows;
        try
        {
            result = CatalogQuery.Execute(text.ToString(), new(resolve, depth, instant, Bindings: bindings), token, sequences);
            Record("result", string.Join(", ", result.Names));
        }
        finally
        {
            Capture.Value = previous;
        }

        return analyze
            ? new SqlResult(["explain_key", "explain_value"], Analyze(result, rows, token))
            : new SqlMetadata("explain_key explain_value").Bind(rows, SqlGrammar.Parse("SELECT * FROM explanation"), token);
    }

    /// <summary>Executes the bound stream and reports measured output metrics.</summary>
    /// <param name="result">Bound query.</param>
    /// <param name="rows">Plan rows.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Plan and measured metrics.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Analyze(
        SqlResult result,
        List<object?[]> rows,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        long count = 0;
        await foreach (var row in result.Rows.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            count++;
        }

        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        List<object?[]> measured = [.. rows,
            ["actual_rows", count.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            ["elapsed_ms", elapsed.ToString("R", System.Globalization.CultureInfo.InvariantCulture)]];
        foreach (var row in measured)
        {
            token.ThrowIfCancellationRequested();
            yield return new Dictionary<string, object?> { ["explain_key"] = row[0], ["explain_value"] = row[1] };
        }
    }
}
