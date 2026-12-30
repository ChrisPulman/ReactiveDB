// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that reductions select, group and return values by their explicit collation.</summary>
public sealed class CollatedAggregateTests
{
    /// <summary>Values whose binary and case-insensitive orders differ.</summary>
    private const string Values = "(VALUES (1, 'a'), (1, 'B'), (2, 'C'), (2, 'b'), (2, NULL)) t(g, v)";

    /// <summary>The same values behind a collated column.</summary>
    private const string View = $"(SELECT g, v COLLATE nocase AS v FROM {Values}) w";

    /// <summary>Reductions and windows compare with the collation in every clause.</summary>
    /// <param name="sql">Collated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT min(v COLLATE nocase), max(v COLLATE nocase) FROM (VALUES ('a'), ('B')) t(v)", "a, B")]
    [Arguments("SELECT min(v COLLATE binary), max(v COLLATE binary) FROM (VALUES ('a'), ('B')) t(v)", "B, a")]
    [Arguments("SELECT min(v), max(v) FROM (VALUES ('a'), ('B')) t(v)", "B, a")]
    [Arguments("SELECT min(v COLLATE noaccent), max(v COLLATE noaccent) FROM (VALUES ('é'), ('f')) t(v)", "é, f")]
    [Arguments($"SELECT min(v), max(v) FROM {View}", "a, C")]
    [Arguments($"SELECT g, min(v COLLATE nocase), max(v COLLATE nocase) FROM {Values} GROUP BY g ORDER BY g", "1, a, B; 2, b, C")]
    [Arguments("SELECT min(DISTINCT v COLLATE nocase), max(DISTINCT v COLLATE nocase) FROM (VALUES ('a'), ('B'), ('A')) t(v)", "a, B")]
    [Arguments($"SELECT min(v COLLATE nocase) FILTER (WHERE g = 2) FROM {Values}", "b")]
    [Arguments("SELECT DISTINCT min(v COLLATE nocase) OVER (), max(v COLLATE nocase) OVER () FROM (VALUES ('a'), ('B')) t(v)", "a, B")]
    [Arguments($"SELECT g, max(v COLLATE nocase) OVER (PARTITION BY g ORDER BY v ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM {Values} WHERE g = 1", "1, B; 1, B")]
    [Arguments($"SELECT arg_min(g, v COLLATE nocase), arg_max(g, v COLLATE nocase) FROM {Values}", "1, 2")]
    [Arguments("SELECT min(v COLLATE nocase, 2), max(v COLLATE nocase, 2) FROM (VALUES ('a'), ('B'), ('C')) t(v)", "[a, B], [C, B]")]
    [Arguments("SELECT mode(v COLLATE nocase) FROM (VALUES ('b'), ('A'), ('a')) t(v)", "A")]
    [Arguments("SELECT mode() WITHIN GROUP (ORDER BY v COLLATE nocase) FROM (VALUES ('B'), ('a')) t(v)", "a")]
    [Arguments($"SELECT g FROM {Values} GROUP BY g HAVING min(v COLLATE nocase) = 'A'", "1")]
    [Arguments($"SELECT (SELECT min(w.v) FROM (VALUES (1)) i(x)) = 'A' AS k FROM {View} WHERE g = 1 ORDER BY k", "False; True")]
    [Arguments("SELECT count(DISTINCT v) FROM (SELECT v COLLATE nocase AS v FROM (VALUES ('a'), ('A')) t(v)) w", "1")]
    [Arguments("SELECT v, count(*) OVER (PARTITION BY v) FROM (SELECT v COLLATE nocase AS v, n FROM (VALUES ('a', 1), ('B', 2), ('A', 3)) t(v, n)) w GROUP BY v ORDER BY v", "a, 1; B, 1")]
    [Arguments($"SELECT rank() OVER (ORDER BY min(v)) AS r, min(v) FROM {View} GROUP BY g ORDER BY r", "1, a; 2, b")]
    [Arguments($"SELECT g FROM {View} QUALIFY v = 'A' AND row_number() OVER (ORDER BY g, v) > 0", "1")]
    [Arguments($"SELECT v, row_number() OVER (ORDER BY v) AS r FROM {View} WHERE g = 1 ORDER BY v", "a, 1; B, 2")]
    [Arguments($"SELECT least(v, 'b') || first_value(g) OVER () AS k FROM {View} WHERE g = 1 ORDER BY v", "a1; B1")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResultsUseCollation(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>A reduction that returns an input value keeps the collation of that value.</summary>
    /// <param name="call">Reduction over the rows 'A' and 'A'.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("min(v)")]
    [Arguments("max(v)")]
    [Arguments("first(v)")]
    [Arguments("last(v)")]
    [Arguments("any_value(v)")]
    [Arguments("arbitrary(v)")]
    [Arguments("mode(v)")]
    [Arguments("arg_min(v, n)")]
    [Arguments("arg_max(v, n)")]
    [Arguments("min(v, 1)[1]")]
    [Arguments("list(v)[1]")]
    public async Task SelectedInputKeepsCollation(string call)
    {
        const string source = "(SELECT v COLLATE nocase AS v, n FROM (VALUES ('A', 1), ('A', 2)) t(v, n)) w";
        await CollationAssertions.CheckAsync($"SELECT {call} = 'a' FROM {source}", "True");
        await CollationAssertions.CheckAsync($"SELECT k = 'a', k FROM (SELECT {call} AS k FROM {source}) q", "True, A");
        await CollationAssertions.CheckAsync($"SELECT n FROM {source} GROUP BY n HAVING {call} = 'a' ORDER BY n", "1; 2");
    }

    /// <summary>Window functions that return an input value keep the collation in every clause.</summary>
    /// <param name="call">Window call over two rows with the value 'A'.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("lag(v, 1, 'A') OVER (ORDER BY n)")]
    [Arguments("lead(v, 0) OVER (ORDER BY n)")]
    [Arguments("first_value(v) OVER (ORDER BY n)")]
    [Arguments("first_value(v IGNORE NULLS) OVER (ORDER BY n)")]
    [Arguments("first_value(v ORDER BY n) OVER ()")]
    [Arguments("last_value(v) OVER (ORDER BY n)")]
    [Arguments("nth_value(v, 1) OVER (ORDER BY n)")]
    [Arguments("min(v) OVER ()")]
    [Arguments("max(v) OVER (ORDER BY n)")]
    public async Task WindowInputKeepsCollation(string call)
    {
        const string source = "(SELECT v COLLATE nocase AS v, n FROM (VALUES ('A', 1), ('A', 2)) t(v, n)) w";
        await CollationAssertions.CheckAsync($"SELECT {call} = 'a' FROM {source}", "True; True");
        await CollationAssertions.CheckAsync($"SELECT k = 'a' FROM (SELECT {call} AS k FROM {source}) q", "True; True");
        await CollationAssertions.CheckAsync($"SELECT n FROM {source} QUALIFY {call} = 'a' ORDER BY n", "1; 2");
        await CollationAssertions.CheckAsync($"SELECT n, {call} AS k FROM {source} QUALIFY k = 'a' ORDER BY n", "1, A; 2, A");
    }

    /// <summary>Spilled groups and windows give the same extrema as buffered ones.</summary>
    /// <param name="temporary">Whether a small memory limit forces spilling.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SpilledExtremaUseCollation(bool temporary)
    {
        const string source = "(SELECT i % 200 AS g, CASE WHEN i // 200 % 2 = 0 THEN 'a' ELSE 'B' END || CAST(i // 200 AS VARCHAR) AS v FROM range(4000) r(i))";
        var database = new Database();
        if (temporary)
        {
            _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 262144", CancellationToken.None);
        }

        foreach (var sql in new[]
        {
            $"SELECT count(*) FROM (SELECT g, min(v COLLATE nocase) AS low FROM {source} GROUP BY g) q WHERE low COLLATE binary = 'a0'",
            $"""
            SELECT count(*) FROM (SELECT min(v COLLATE nocase) OVER (PARTITION BY g) AS low, max(v COLLATE nocase) OVER (PARTITION BY g) AS high FROM {source}) q
            WHERE low COLLATE binary = 'a0' AND high COLLATE binary = 'B9'
            """,
        })
        {
            var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(CollationAssertions.Render(rows)).IsEqualTo(sql.Contains("OVER", StringComparison.Ordinal) ? "4000" : "200");
        }
    }

    /// <summary>A watched query recomputes collated extrema after every commit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatchedExtremaUseCollation()
    {
        const int seconds = 10;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE words(id INTEGER PRIMARY KEY, v VARCHAR)", timeout.Token);
        await database.ExecuteSqlAsync("INSERT INTO words VALUES (1, 'b'), (2, 'C')", timeout.Token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var connection = await pool.RentAsync(TimeSpan.FromSeconds(1));
        await using var updates = connection.WatchQueryAsync("SELECT min(v COLLATE nocase) AS low, max(v COLLATE nocase) AS high FROM words", timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(CollationAssertions.Render(updates.Current)).IsEqualTo("b, C");
        await database.ExecuteSqlAsync("INSERT INTO words VALUES (3, 'a'), (4, 'D')", timeout.Token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(CollationAssertions.Render(updates.Current)).IsEqualTo("a, D");
        await database.ExecuteSqlAsync("DELETE FROM words WHERE id > 2", timeout.Token);
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        await Assert.That(CollationAssertions.Render(updates.Current)).IsEqualTo("b, C");
    }

    /// <summary>Reductions without a collated meaning reject the collation by name.</summary>
    /// <param name="call">Reduction with a collated argument.</param>
    /// <param name="name">Reduction named by the diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("median(v COLLATE nocase)", "MEDIAN")]
    [Arguments("quantile_disc(v COLLATE nocase, 0.5)", "QUANTILE_DISC")]
    [Arguments("percentile_disc(0.5) WITHIN GROUP (ORDER BY v COLLATE nocase)", "QUANTILE_DISC")]
    [Arguments("histogram(v COLLATE nocase)", "HISTOGRAM")]
    [Arguments("histogram_exact(v COLLATE nocase, ['a'])", "HISTOGRAM_EXACT")]
    [Arguments("entropy(v COLLATE nocase)", "ENTROPY")]
    [Arguments("approx_count_distinct(v COLLATE nocase)", "APPROX_COUNT_DISTINCT")]
    [Arguments("approx_top_k(v COLLATE nocase, 1)", "APPROX_TOP_K")]
    public async Task RejectsUnsupportedReductions(string call, string name)
    {
        await CollationAssertions.RejectAsync($"SELECT {call} FROM (VALUES ('a')) t(v)", $"{name} does not support the nocase collation. Use COLLATE binary to compare the original text.");
        var rows = await new Database().Current.QuerySql($"SELECT {call.Replace("nocase", "binary", StringComparison.Ordinal)} FROM (VALUES ('a')) t(v)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }
}
