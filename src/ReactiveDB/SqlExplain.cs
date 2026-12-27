// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captures physical decisions made while binding a query without reading its rows.</summary>
internal static class SqlExplain
{
    /// <summary>Binding-local diagnostics and runtime-measurement mode, isolated between concurrent callers.</summary>
    private static readonly AsyncLocal<(List<object?[]> Rows, bool Analyze)?> Capture = new();

    /// <summary>Gets a value indicating whether to compute plan-only diagnostics.</summary>
    internal static bool IsCapturing => Capture.Value is not null;

    /// <summary>Records one additional plan field.</summary>
    /// <param name="key">Field name.</param>
    /// <param name="value">Invariant field value.</param>
    internal static void Field(string key, string value)
    {
        if (Capture.Value is { } capture)
        {
            capture.Rows.Add([key, SqlQuotedNames.Restore(value)]);
        }
    }

    /// <summary>Gets a position that <see cref="Rewind"/> can return to.</summary>
    /// <returns>Number of recorded fields.</returns>
    internal static int Mark() => Capture.Value?.Rows.Count ?? 0;

    /// <summary>Removes the fields of an access path that is replaced.</summary>
    /// <param name="mark">Position from <see cref="Mark"/>.</param>
    internal static void Rewind(int mark)
    {
        if (Capture.Value is { } capture)
        {
            capture.Rows.RemoveRange(mark, capture.Rows.Count - mark);
        }
    }

    /// <summary>Counts rows produced by a bound scan when EXPLAIN ANALYZE executes the query.</summary>
    /// <typeparam name="T">Scan row type.</typeparam>
    /// <param name="source">Bound scan.</param>
    /// <returns>The original scan, or a counting wrapper while measuring.</returns>
    internal static IAsyncEnumerable<T> Source<T>(IAsyncEnumerable<T> source)
    {
        if (Capture.Value is not { Analyze: true } capture)
        {
            return source;
        }

        var counted = new SqlExplainSource<T>(source, new());
        capture.Rows.Add(["source_rows", counted.Counter]);
        return counted;
    }

    /// <summary>Records the bound access path and its exact snapshot candidate count.</summary>
    /// <param name="path">Selected access path.</param>
    /// <param name="candidates">Rows available before residual processing or early termination.</param>
    internal static void Scan(string path, int candidates)
    {
        Field("scan", path);
        Field("scan_candidate_rows", candidates.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Captures already bound pipeline fields without formatting ordinary queries.</summary>
    /// <param name="names">Projection labels.</param>
    /// <param name="filter">Whether a predicate is bound.</param>
    /// <param name="order">Bound ordering key count.</param>
    /// <param name="limit">Bound row limit.</param>
    /// <param name="offset">Bound skipped rows.</param>
    /// <param name="aggregate">Whether reduction is bound.</param>
    /// <param name="window">Whether window processing is bound and its finite-budget path.</param>
    internal static void Plan(string[] names, bool filter, int order, int limit, int offset, bool aggregate, (bool Bound, string? Spill) window)
    {
        if (Capture.Value is not { } capture)
        {
            return;
        }

        var rows = capture.Rows;
        rows.Add(["projection", string.Join(", ", SqlQuotedNames.Decode(names))]);
        rows.Add(["filter", filter.ToString()]);
        rows.Add(["order", order.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        rows.Add(["limit", limit.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        rows.Add(["offset", offset.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        rows.Add(["aggregate", aggregate.ToString()]);
        rows.Add(["window", window.Bound.ToString()]);
        if (window.Bound)
        {
            rows.Add(["window_execution", window.Spill ?? "row"]);
        }
    }

    /// <summary>Records whether the bound pipeline runs on the vector batch kernels.</summary>
    /// <param name="plan">Lowered plan, or null for the row engine.</param>
    /// <remarks>EXPLAIN ANALYZE also reports the batches the lowered plan processed.</remarks>
    internal static void Vectorized(SqlVectorizedPlan? plan)
    {
        if (Capture.Value is not { } capture)
        {
            return;
        }

        capture.Rows.Add(["vectorized", plan?.Operators ?? "none"]);
        if (plan is not null)
        {
            capture.Rows.Add(["vectorized_batches", plan]);
        }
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

        if (!IsQuery(text))
        {
            throw new FormatException("Expected SELECT after EXPLAIN or EXPLAIN ANALYZE.");
        }

        token.ThrowIfCancellationRequested();
        var previous = Capture.Value;
        List<object?[]> rows = [];
        SqlResult result;
        Capture.Value = (rows, analyze);
        try
        {
            result = CatalogQuery.Execute(text.ToString(), new(resolve, depth, instant, Bindings: bindings), token, sequences);
            rows.Add(["result", string.Join(", ", SqlQuotedNames.Decode(result.Names))]);
        }
        finally
        {
            Capture.Value = previous;
        }

        if (!analyze)
        {
            _ = rows.RemoveAll(static row => row[1] is SqlVectorizedPlan);
        }

        return analyze
            ? new SqlResult(["explain_key", "explain_value"], Analyze(result, rows, token))
            : new SqlMetadata("explain_key explain_value").Bind(rows, SqlGrammar.Parse("SELECT * FROM explanation"), token);
    }

    /// <summary>Recognizes a direct or CTE-prefixed query before binding its result.</summary>
    /// <param name="text">Statement following the EXPLAIN modifiers.</param>
    /// <returns>Whether the statement can start a query.</returns>
    private static bool IsQuery(ReadOnlySpan<char> text) =>
        text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);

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
        foreach (var row in rows)
        {
            if (row[1] is SqlExplainCounter counter)
            {
                counter.Reset();
            }
        }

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
        if (SqlStatementLimits.Resources is { } resources)
        {
            measured.Add(["peak_reserved_bytes", resources.PeakMemoryReservedBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            measured.Add(["spill_bytes_written", resources.SpillBytesWritten.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        }

        foreach (var row in measured)
        {
            token.ThrowIfCancellationRequested();
            var value = row[1] switch
            {
                SqlVectorizedPlan plan => plan.Batches.ToString(System.Globalization.CultureInfo.InvariantCulture),
                SqlExplainCounter counter => counter.Rows.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => row[1],
            };
            yield return new Dictionary<string, object?> { ["explain_key"] = row[0], ["explain_value"] = value };
        }
    }
}
