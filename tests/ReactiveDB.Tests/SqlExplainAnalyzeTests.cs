// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Verifies measured execution and stream lifecycle.</summary>
public sealed class SqlExplainAnalyzeTests
{
    /// <summary>Measured source query.</summary>
    private const string AnalyzeStatement = "EXPLAIN ANALYZE SELECT * FROM evidence";

    /// <summary>Diagnostic key field.</summary>
    private const string ExplainKey = "explain_key";

    /// <summary>Diagnostic value field.</summary>
    private const string ExplainValue = "explain_value";

    /// <summary>Measures a single execution per enumeration and accepts whitespace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExecutesOnEnumeration()
    {
        var source = new CountingSource();
        var result = SqlExplain.Bind(" \tEXPLAIN\n ANALYZE\t SELECT * FROM evidence", _ => source, 0, null, default, default)!.Value;
        await Assert.That(source.Executions).IsEqualTo(0);
        const int repetitions = 2;
        for (var iteration = 0; iteration < repetitions; iteration++)
        {
            var rows = await result.Rows.ToArrayAsync();
            await Assert.That(source.Executions).IsEqualTo(iteration + 1);
            await Assert.That(Array.Find(rows, static row => Equals(row[ExplainKey], "actual_rows"))![ExplainValue]).IsEqualTo("1");
            var elapsedRow = Array.Find(rows, static row => Equals(row[ExplainKey], "elapsed_ms"))!;
            var elapsed = double.Parse((string)elapsedRow[ExplainValue]!, System.Globalization.CultureInfo.InvariantCulture);
            await Assert.That(elapsed >= 0).IsTrue();
        }
    }

    /// <summary>Handles empty streams and propagates execution failures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndFailure()
    {
        var source = new CountingSource { Empty = true };
        var result = SqlExplain.Bind(AnalyzeStatement, _ => source, 0, null, default, default)!.Value;
        var rows = await result.Rows.ToArrayAsync();
        await Assert.That(Array.Find(rows, static row => Equals(row[ExplainKey], "actual_rows"))![ExplainValue]).IsEqualTo("0");
        source.Fail = true;
        await Assert.That(async () => await result.Rows.ToArrayAsync()).Throws<InvalidOperationException>();
        var plain = SqlExplain.Bind("EXPLAIN SELECT * FROM evidence", _ => source, 0, null, default, default)!.Value;
        _ = await plain.Rows.ToArrayAsync();
        const int expectedExecutions = 2;
        await Assert.That(source.Executions).IsEqualTo(expectedExecutions);
    }

    /// <summary>Honors cancellation at enumeration and rejects malformed statements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationAndSyntax()
    {
        var source = new CountingSource();
        var result = SqlExplain.Bind(AnalyzeStatement, _ => source, 0, null, default, default)!.Value;
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await result.Rows.ToArrayAsync(cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(source.Executions).IsEqualTo(0);
        using var during = new CancellationTokenSource();
        await using var enumerator = result.Rows.GetAsyncEnumerator(during.Token);
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await during.CancelAsync();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        using var binding = new CancellationTokenSource();
        using var scanning = new CancellationTokenSource();
        var linked = SqlExplain.Bind(AnalyzeStatement, _ => source, 0, null, default, binding.Token)!.Value;
        _ = await linked.Rows.ToArrayAsync(scanning.Token);
        foreach (var sql in new[]
        {
            "EXPLAIN ANALYZE", "EXPLAIN ANALYZESELECT * FROM evidence",
            "EXPLAIN ANALYZE ", "EXPLAIN garbage", "EXPLAINANALYZE SELECT * FROM evidence",
        })
        {
            await Assert.That(() => SqlExplain.Bind(sql, _ => source, 0, null, default, default)).Throws<FormatException>();
        }
    }

    /// <summary>Supplies an observable execution stream.</summary>
    private sealed class CountingSource : ISqlSource
    {
        /// <summary>Gets the number of executed scans.</summary>
        internal int Executions { get; private set; }

        /// <summary>Gets or sets a value indicating whether no rows are returned.</summary>
        internal bool Empty { get; set; }

        /// <summary>Gets or sets a value indicating whether scanning fails.</summary>
        internal bool Fail { get; set; }

        /// <inheritdoc/>
        public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) => new(["value"], Scan());

        /// <summary>Records each execution before returning its row.</summary>
        /// <returns>The source stream.</returns>
        /// <exception cref="InvalidOperationException">The test requests a failed execution.</exception>
        private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Scan()
        {
            await Task.CompletedTask;
            Executions++;
            if (Fail)
            {
                throw new InvalidOperationException("Execution failed.");
            }

            if (!Empty)
            {
                yield return new Dictionary<string, object?> { ["value"] = 1 };
            }
        }
    }
}
