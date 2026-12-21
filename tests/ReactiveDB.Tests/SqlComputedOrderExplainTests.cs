// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks measured ordering by a computed projection alias.</summary>
public sealed class SqlComputedOrderExplainTests
{
    /// <summary>Two full scan batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Reports the selected operators and all input batches for both sorting strategies.</summary>
    /// <param name="count">Number of source records.</param>
    /// <param name="query">Query to analyze.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <param name="batches">Expected nonempty batch count.</param>
    /// <param name="source">Expected source count.</param>
    /// <param name="actual">Expected output count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, "SELECT d + 1 AS value FROM t ORDER BY value", "scan, sort, computed projection", "0", "0", "0")]
    [Arguments(0, "SELECT d + 1 AS value FROM t ORDER BY value LIMIT 7", "scan, top n, computed projection", "0", "0", "0")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t ORDER BY value", "scan, sort, computed projection", "3", "4099", "4099")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t ORDER BY value LIMIT 7", "scan, top n, computed projection", "3", "4099", "7")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g >= 0 ORDER BY value", "scan, filter, sort, computed projection", "3", "4099", "4099")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g >= 0 ORDER BY value LIMIT 7", "scan, filter, top n, computed projection", "3", "4099", "7")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g > 99 ORDER BY value", "scan, filter, sort, computed projection", "3", "4099", "0")]
    [Arguments(RecordCount, "SELECT d + 1 AS value FROM t WHERE g > 99 ORDER BY value LIMIT 7", "scan, filter, top n, computed projection", "3", "4099", "0")]
    public async Task AnalyzeReportsComputedOrder(int count, string query, string operators, string batches, string source, string actual)
    {
        var database = await SqlVectorizedFixture.CreateAsync(count);
        var rows = await database.Current.QuerySql($"EXPLAIN ANALYZE {query}", CancellationToken.None).ToArrayAsync();
        await Assert.That(Value(rows, SqlVectorizedFixture.Vectorized)).IsEqualTo(operators);
        await Assert.That(Value(rows, "vectorized_batches")).IsEqualTo(batches);
        await Assert.That(Value(rows, "source_rows")).IsEqualTo(source);
        await Assert.That(Value(rows, "actual_rows")).IsEqualTo(actual);
    }

    /// <summary>Finds one field in the same measured execution.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Field name.</param>
    /// <returns>Field value or null if absent.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static object? Value(IReadOnlyDictionary<string, object?>[] rows, string key) =>
        Array.Find(rows, row => Equals(row["explain_key"], key))?["explain_value"];
}
