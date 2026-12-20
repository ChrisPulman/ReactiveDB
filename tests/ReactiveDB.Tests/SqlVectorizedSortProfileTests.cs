// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks measured vectorized ordering across physical scan batches.</summary>
public sealed class SqlVectorizedSortProfileTests
{
    /// <summary>Input spans three scan batches.</summary>
    private const int Records = 5000;

    /// <summary>Filtered bounded ordering plan.</summary>
    private const string TopN = "scan, filter, top n, projection";

    /// <summary>Filtered full ordering plan.</summary>
    private const string Sort = "scan, filter, sort, projection";

    /// <summary>Shared filtered query with mixed typed ordering terms and directions.</summary>
    private const string Query = "SELECT id, k, d FROM profile_order WHERE id >= 1000 ORDER BY k ASC, d DESC";

    /// <summary>Every input row is scanned even when an ordered page is bounded.</summary>
    /// <param name="page">Ordering page clause.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <param name="actualRows">Expected number of output rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" LIMIT 19 OFFSET 7", TopN, "19")]
    [Arguments("", Sort, "4000")]
    [Arguments(" FETCH FIRST 19 ROWS WITH TIES", Sort, "400")]
    public async Task ReportsBatches(string page, string operators, string actualRows)
    {
        var db = await CreateAsync();
        var rows = await db.Current.QuerySql($"EXPLAIN ANALYZE {Query}{page}", default).ToArrayAsync();
        await AssertProfileAsync(rows, operators, actualRows);
    }

    /// <summary>Concurrent measured queries retain their own counters and output sizes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentProfilesAreIndependent()
    {
        var db = await CreateAsync();
        var bounded = Task.Run(() => db.Current.QuerySql($"EXPLAIN ANALYZE {Query} LIMIT 19 OFFSET 7", default).ToArrayAsync().AsTask());
        var full = Task.Run(() => db.Current.QuerySql($"EXPLAIN ANALYZE {Query}", default).ToArrayAsync().AsTask());
        var results = await Task.WhenAll(bounded, full);
        await AssertProfileAsync(results[0], TopN, "19");
        await AssertProfileAsync(results[1], Sort, "4000");
    }

    /// <summary>Asserts fields from the same measured execution.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="operators">Expected operators.</param>
    /// <param name="actualRows">Expected output count.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertProfileAsync(IReadOnlyDictionary<string, object?>[] rows, string operators, string actualRows)
    {
        await Assert.That(Value(rows, "vectorized")).IsEqualTo(operators);
        await Assert.That(Value(rows, "vectorized_batches")).IsEqualTo("3");
        await Assert.That(Value(rows, "source_rows")).IsEqualTo("5000");
        await Assert.That(Value(rows, "actual_rows")).IsEqualTo(actualRows);
    }

    /// <summary>Finds the value of one explain field.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Field name.</param>
    /// <returns>Field value, or null when absent.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Value(IReadOnlyDictionary<string, object?>[] rows, string key) =>
        Array.Find(rows, row => Equals(row["explain_key"], key))?["explain_value"];

    /// <summary>Creates repeated key combinations so the boundary includes ties.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE profile_order (id INTEGER, k INTEGER, d DOUBLE)", default);
        _ = await db.ExecuteSqlAsync($"INSERT INTO profile_order SELECT i, i % 2, (i % 5) * 1.0 FROM range({Records}) r(i)", default);
        return db;
    }
}
