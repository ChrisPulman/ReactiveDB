// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which partitioned files a query opens, and that skipping files does not change the result.</summary>
public sealed class PartitionPruneTests
{
    /// <summary>Files of 2026.</summary>
    private const string Current = "2026e 2026w";

    /// <summary>Compares the result with a table and lists every file that the query opens.</summary>
    /// <param name="predicate">WHERE clause.</param>
    /// <param name="opened">Files that the query opens.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("year = 2026", Current)]
    [Arguments("2026 <= year", Current)]
    [Arguments("\"year\" = 2026", Current)]
    [Arguments("YEAR = 2026.0", Current)]
    [Arguments("year - 1 = 2025", Current)]
    [Arguments("year = 2026 AND amount > 40", Current)]
    [Arguments("amount > 5 AND year = 2026 AND region = 'west'", "2026w")]
    [Arguments("year = 2026 OR region = 'west'", "2025w 2026e 2026w")]
    [Arguments("(amount = 10 AND year = 2025) OR (region = 'west' AND year = 2026)", "2025e 2025w 2026w")]
    [Arguments("NOT year = 2026", "2025e 2025w")]
    [Arguments("NOT (year = 2026 OR amount = 10)", "2025e 2025w")]
    [Arguments("NOT (year = 2026 AND amount = 10)", PartitionedFiles.All)]
    [Arguments("NOT NOT (year = 2026 AND amount = 10)", Current)]
    [Arguments("year <> 2026", "2025e 2025w")]
    [Arguments("year IS NULL", "nulle")]
    [Arguments("year IS NOT NULL AND amount = 10", "2025e 2025w 2026e 2026w")]
    [Arguments("year IS DISTINCT FROM 2026", "2025e 2025w nulle")]
    [Arguments("year IN (2025, 2027)", "2025e 2025w")]
    [Arguments("year NOT IN (2025, 2027)", Current)]
    [Arguments("year BETWEEN 2026 AND 2030 AND amount = 10 AND region = 'east'", "2026e")]
    [Arguments("amount BETWEEN 1 AND 20 AND year = 2025", "2025e 2025w")]
    [Arguments("CAST(year AS VARCHAR) = '2026'", Current)]
    [Arguments("year::VARCHAR LIKE '%5'", "2025e 2025w")]
    [Arguments("CAST(year AS DECIMAL(10, 2)) = 2026", Current)]
    [Arguments("DATE '2026-01-01' = DATE '2026-01-01' AND year = 2026", Current)]
    [Arguments("read_csv.year = 2026 AND amount IN (10, 40)", Current)]
    [Arguments("year = 2026 AND amount IN (SELECT 10)", Current)]
    [Arguments("year = 2030", "2025e")]
    [Arguments("year = 2030 AND amount = 10", "2025e")]
    [Arguments("year = 2026 ORDER BY id DESC LIMIT 2", Current)]
    public async Task SkipsFiles(string predicate, string opened)
    {
        using var files = await PartitionedFiles.CreateAsync();
        var sql = $"SELECT id, year, region FROM {PartitionedFiles.Reader} WHERE {predicate}";
        await Assert.That(await files.QueryAsync(sql)).IsEquivalentTo(
            await files.TableAsync($"SELECT id, year, region FROM t WHERE {predicate.Replace("read_csv.", string.Empty, StringComparison.Ordinal)}"));
        await Assert.That(await files.OpenedAsync(sql)).IsEqualTo(opened);
    }

    /// <summary>Opens every file when the partition values do not decide the condition.</summary>
    /// <param name="predicate">WHERE clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("amount = 40")]
    [Arguments("year = 2026.")]
    [Arguments("year = 2026 OR amount = 10")]
    [Arguments("NOT (year = 2025 AND amount = 10)")]
    [Arguments("year = id + 2025")]
    [Arguments("ABS(year) = 2026")]
    [Arguments("(year = 2026) IS NOT TRUE")]
    [Arguments("year NOT IN (2026, NULL)")]
    [Arguments("CASE WHEN amount = 10 AND year = 2025 AND id < 9 THEN TRUE ELSE year = 2026 END")]
    [Arguments("[year, 1] = [2026, 1] AND amount > 0")]
    [Arguments("year = (SELECT MAX(year) FROM t)")]
    public async Task KeepsUndecidedFiles(string predicate)
    {
        using var files = await PartitionedFiles.CreateAsync();
        var sql = $"SELECT id FROM {PartitionedFiles.Reader} WHERE {predicate}";
        await Assert.That(await files.QueryAsync(sql)).IsEquivalentTo(await files.TableAsync($"SELECT id FROM t WHERE {predicate}"));
        await Assert.That(await files.OpenedAsync(sql)).IsEqualTo(PartitionedFiles.All);
    }

    /// <summary>Skips files only in statements where a missing file row cannot change another result row.</summary>
    /// <param name="template">Statement with a placeholder for the source.</param>
    /// <param name="opened">Files that the query opens.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT s.id, d.name FROM {0} s JOIN d ON s.id = d.id WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id, d.name FROM d JOIN {0} AS s ON s.id = d.id WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id, s.year FROM {0} s JOIN d USING (id, year) WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id, d.name FROM {0} s CROSS JOIN d WHERE s.year = 2026 AND d.id = 1", Current)]
    [Arguments("SELECT s.id, x.v FROM {0} s, (SELECT 5 AS v) x WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id, d.name FROM {0} s LEFT JOIN d ON s.id = d.id WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id FROM {0} s SEMI JOIN d ON s.id = d.id WHERE s.year = 2026", Current)]
    [Arguments("SELECT s.id FROM {0} s ANTI JOIN d ON s.id = d.id WHERE s.year = 2026", Current)]
    [Arguments("SELECT region, COUNT(*) AS n FROM {0} s WHERE year = 2026 GROUP BY region ORDER BY region", Current)]
    [Arguments("SELECT id, 2025 AS year FROM {0} s WHERE year = 2026;", Current)]
    [Arguments("SELECT d.id, s.year FROM d LEFT JOIN {0} s ON s.id = d.id WHERE s.year IS NULL", PartitionedFiles.All)]
    [Arguments("SELECT d.id, s.year FROM {0} s RIGHT JOIN d ON s.id = d.id WHERE s.year IS NULL", PartitionedFiles.All)]
    [Arguments("SELECT d.id, s.id AS sid FROM {0} s FULL JOIN d ON s.id = d.id WHERE s.year IS NULL", PartitionedFiles.All)]
    [Arguments("SELECT s.id FROM {0} s JOIN d ON s.id = d.id WHERE d.year = 2026", PartitionedFiles.All)]
    [Arguments("SELECT s.id, region FROM {0} s JOIN d ON s.id = d.id WHERE region = 'west'", PartitionedFiles.All)]
    [Arguments("SELECT id FROM {0} s", PartitionedFiles.All)]
    [Arguments("SELECT id FROM {0} s WHERE year = 2026 UNION ALL SELECT id FROM d WHERE year = 2025", PartitionedFiles.All)]
    [Arguments("SELECT id FROM d WHERE year = 2025 UNION ALL SELECT id FROM {0} s", PartitionedFiles.All)]
    [Arguments("SELECT q.id FROM (SELECT * FROM {0} s) q WHERE q.year = 2026", PartitionedFiles.All)]
    [Arguments("WITH q AS (SELECT * FROM {0} s) SELECT id FROM q WHERE year = 2026", PartitionedFiles.All)]
    public async Task ChecksStatementShape(string template, string opened)
    {
        using var files = await PartitionedFiles.CreateAsync();
        var sql = template.Replace("{0}", PartitionedFiles.Reader, StringComparison.Ordinal);
        await Assert.That(await files.QueryAsync(sql)).IsEquivalentTo(await files.TableAsync(template.Replace("{0}", "t", StringComparison.Ordinal)));
        await Assert.That(await files.OpenedAsync(sql)).IsEqualTo(opened);
    }

    /// <summary>A macro can replace CAST, so the filter uses the expanded statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MacroReplacesCast()
    {
        using var files = await PartitionedFiles.CreateAsync();
        await files.Execute("CREATE MACRO cast(v) AS 2025");
        const string condition = "CAST(year) = 2025";
        const string sql = $"SELECT id FROM {PartitionedFiles.Reader} WHERE {condition}";
        await Assert.That(await files.QueryAsync(sql)).IsEquivalentTo(await files.TableAsync($"SELECT id FROM t WHERE {condition}"));
        await Assert.That(await files.OpenedAsync(sql)).IsEqualTo(PartitionedFiles.All);
    }

    /// <summary>A condition that fails for a partition value fails as it does without skipping.</summary>
    /// <param name="predicate">Invalid condition.</param>
    /// <param name="error">Expected error type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("year = '2026'", typeof(InvalidOperationException))]
    [Arguments("CAST(region AS INTEGER) = 1", typeof(FormatException))]
    [Arguments("year = 2026 OR", typeof(FormatException))]
    [Arguments("year = 1.2.3", typeof(FormatException))]
    [Arguments("read_csv.year.part = 1", typeof(FormatException))]
    [Arguments("year(1) = 1", typeof(FormatException))]
    public async Task InvalidConditionsStillFail(string predicate, Type error)
    {
        using var files = await PartitionedFiles.CreateAsync();
        var failure = await Assert.That(async () => await files.QueryAsync($"SELECT id FROM {PartitionedFiles.Reader} WHERE {predicate}")).Throws<Exception>();
        await Assert.That(failure!.GetType()).IsEqualTo(error);
    }

    /// <summary>Deep groups are left to the scan instead of growing the stack.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeepGroupsKeepFiles()
    {
        const int depth = 70;
        using var files = await PartitionedFiles.CreateAsync();
        var sql = $"SELECT id FROM {PartitionedFiles.Reader} WHERE {new string('(', depth)}year = 2026 AND amount = 10{new string(')', depth)}";
        await Assert.That(await files.QueryAsync(sql)).IsEquivalentTo(["id=5"]);
        await Assert.That(await files.OpenedAsync(sql)).IsEqualTo(PartitionedFiles.All);
    }

    /// <summary>Lists and structs nest like parentheses, so a keyword inside them does not separate conditions.</summary>
    /// <param name="symbol">Token text.</param>
    /// <param name="change">Expected nesting change.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(", 1)]
    [Arguments("[", 1)]
    [Arguments("{", 1)]
    [Arguments(")", -1)]
    [Arguments("]", -1)]
    [Arguments("}", -1)]
    [Arguments("=", 0)]
    [Arguments("^", 0)]
    [Arguments("|", 0)]
    [Arguments("~", 0)]
    [Arguments("year", 0)]
    public async Task BracketsNest(string symbol, int change) =>
        await Assert.That(SqlPartitionPredicate.Nesting(symbol, SqlTokens.Tokenize(symbol)[0])).IsEqualTo(change);

    /// <summary>Rejects statements where the private source is absent or its columns are renamed.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="supported">Whether files can be skipped.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM src AS s WHERE year = 1", true)]
    [Arguments("SELECT id FROM src s(id, year) WHERE year = 1", false)]
    [Arguments("SELECT id FROM src AS \"my s\" WHERE year = 1", false)]
    [Arguments("SELECT id FROM other o WHERE year = 1", false)]
    [Arguments("SELECT id FROM src s TABLESAMPLE 50% WHERE year = 1", false)]
    [Arguments("SELECT id FROM src s WHERE year = 1 USING SAMPLE 2 ROWS", false)]
    [Arguments("SELECT id FROM src s POSITIONAL JOIN o WHERE s.year = 1", false)]
    [Arguments("EXPLAIN SELECT id FROM src s WHERE year = 1", false)]
    public async Task FindsConditions(string sql, bool supported) =>
        await Assert.That(SqlPartitionFilter.Create(sql, "src") is not null).IsEqualTo(supported);
}
