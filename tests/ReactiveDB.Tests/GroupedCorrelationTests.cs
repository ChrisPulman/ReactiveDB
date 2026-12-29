// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks dependent operands against completed groups and correlated local definitions.</summary>
public sealed class GroupedCorrelationTests
{
    /// <summary>Second integer value.</summary>
    private const int Two = 2;

    /// <summary>Third integer value.</summary>
    private const int Three = 3;

    /// <summary>Number of generated grouping keys.</summary>
    private const int Four = 4;

    /// <summary>First expected sum.</summary>
    private const int Five = 5;

    /// <summary>Computed label offset.</summary>
    private const int LabelOffset = 10;

    /// <summary>Number of randomized cases.</summary>
    private const int Rounds = 12;

    /// <summary>Generated value bound.</summary>
    private const int ValueBound = 20;

    /// <summary>Rows generated for each case.</summary>
    private const int RowCount = 24;

    /// <summary>Initial deterministic generator state.</summary>
    private const uint Seed = 704;

    /// <summary>Deterministic generator multiplier.</summary>
    private const uint Multiplier = 1_664_525;

    /// <summary>Deterministic generator increment.</summary>
    private const uint Increment = 1_013_904_223;

    /// <summary>Discarded low bits of each generated value.</summary>
    private const int Shift = 16;

    /// <summary>Dependent output label.</summary>
    private const string Echoed = "echoed";

    /// <summary>Aggregate output label.</summary>
    private const string Total = "total";

    /// <summary>Evaluates a dependent projection once per group, retaining null grouping keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedProjection()
    {
        const string sql = "SELECT a.k, COUNT(*) AS n, (SELECT a.k) AS echoed "
            + "FROM (VALUES (1), (1), (2), (NULL)) a(k) GROUP BY a.k ORDER BY k NULLS LAST";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0][Echoed]).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo((long)Two);
        await Assert.That(rows[1][Echoed]).IsEqualTo(Two);
        await Assert.That(rows[Two][Echoed]).IsNull();
    }

    /// <summary>Uses a completed aggregate alias inside a dependent HAVING operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HavingAggregateAlias()
    {
        const string sql = "SELECT k, COUNT(*) AS n FROM (VALUES (1), (1), (2)) a(k) GROUP BY k HAVING EXISTS (SELECT 1 WHERE a.n > 1)";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["k"]).IsEqualTo(1);
    }

    /// <summary>Evaluates selected dependent aliases used by HAVING before filtering the group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HavingDependentAlias()
    {
        const string sql = "SELECT k, (SELECT a.k) AS echoed FROM (VALUES (0), (1), (1)) a(k) GROUP BY k HAVING echoed > 0";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Echoed]).IsEqualTo(1);
    }

    /// <summary>Defers selected scalar cardinality checks until after HAVING accepts a group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HavingPrecedesDependentProjection()
    {
        const string sql = "SELECT k, (SELECT j FROM range(3) b(j) WHERE b.j <= a.k) AS echoed "
            + "FROM (VALUES (0), (1)) a(k) GROUP BY k HAVING k = 0";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Echoed]).IsEqualTo(0L);
    }

    /// <summary>Keeps dependent aggregate arguments in the input-row evaluation phase.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregateArgumentRemainsPerRow()
    {
        const string sql = "SELECT k, SUM((SELECT a.v)) AS total FROM (VALUES (1, 2), (1, 3), (2, 4)) a(k, v) GROUP BY k ORDER BY k";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(Numeric(rows[0][Total])).IsEqualTo((decimal)Five);
        await Assert.That(Numeric(rows[1][Total])).IsEqualTo((decimal)Four);
    }

    /// <summary>Rejects a dependent projection over an input that is not a grouping expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNonGroupedReference()
    {
        const string sql = "SELECT k, (SELECT a.v) FROM (VALUES (1, 2), (1, 3)) a(k, v) GROUP BY k";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Resolves unprojected qualified keys and completed-group membership predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenGroupingKey()
    {
        const string sql = "SELECT (SELECT a.k + 10) AS n FROM (VALUES (1), (1), (2)) a(k) "
            + "GROUP BY a.k HAVING a.k IN (SELECT a.k WHERE a.k > 1)";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(LabelOffset + Two);
    }

    /// <summary>Runs a dependent alias projection for the global empty-input aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyGlobalAggregate()
    {
        const string sql = "SELECT COUNT(*) AS n, (SELECT a.n) AS echoed FROM range(0) a(i)";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Echoed]).IsEqualTo(0L);
    }

    /// <summary>Keeps aggregate FILTER and HAVING reduction arguments in the input phase.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DependentReductionFilter()
    {
        const string sql = "SELECT k, SUM(v) FILTER (WHERE (SELECT a.v) > 2) AS total "
            + "FROM (VALUES (1,2),(1,3),(2,4)) a(k,v) GROUP BY k HAVING SUM((SELECT a.v)) > 0 ORDER BY k";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(Numeric(rows[0][Total])).IsEqualTo((decimal)Three);
        await Assert.That(Numeric(rows[1][Total])).IsEqualTo((decimal)Four);
    }

    /// <summary>Skips quoted parentheses when classifying operands beside nested scalar reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarAndQuotedParentheses()
    {
        const string sql = "SELECT k, '(' AS marker, COALESCE(SUM(v), (SELECT a.k)) AS total "
            + "FROM (VALUES (1, NULL), (2, 4)) a(k,v) GROUP BY k ORDER BY k";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[0][Total]).IsEqualTo(1);
        await Assert.That(Numeric(rows[1][Total])).IsEqualTo((decimal)Four);
    }

    /// <summary>Retains each dependent group value through window partition buffering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedWindowOperand()
    {
        const string sql = "SELECT k, SUM((SELECT a.k)) OVER () AS total FROM (VALUES (1), (1), (2)) a(k) GROUP BY k ORDER BY k";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(Numeric(rows[0][Total])).IsEqualTo((decimal)Three);
        await Assert.That(Numeric(rows[1][Total])).IsEqualTo((decimal)Three);
    }

    /// <summary>Consumes membership operands before buffering scalar window inputs and specifications.</summary>
    /// <param name="expression">Window expression.</param>
    /// <param name="suffix">Optional named window definitions.</param>
    /// <param name="expected">Formatted completed results.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SUM(CASE WHEN k IN (SELECT a.k) THEN 1 ELSE 0 END) OVER ()", "", "1|2;2|2")]
    [Arguments("COUNT(DISTINCT (k = ANY (SELECT a.k))) OVER ()", "", "1|1;2|1")]
    [Arguments("SUM(ALL CASE WHEN k IN (SELECT a.k) THEN k ELSE 0 END) OVER ()", "", "1|3;2|3")]
    [Arguments("LIST(k ORDER BY CASE WHEN k IN (SELECT a.k) THEN -k ELSE k END) OVER ()", "", "1|[2,1];2|[2,1]")]
    [Arguments("COUNT(*) FILTER (WHERE k IN (SELECT a.k)) OVER ()", "", "1|2;2|2")]
    [Arguments("FIRST_VALUE(CASE WHEN k IN (SELECT a.k) THEN k ELSE NULL END IGNORE NULLS) OVER (ORDER BY k)", "", "1|1;2|1")]
    [Arguments("FIRST_VALUE(CASE WHEN k IN (SELECT a.k) THEN k ELSE NULL END RESPECT NULLS) OVER (ORDER BY k)", "", "1|1;2|1")]
    [Arguments("LAG(k, CASE WHEN k IN (SELECT a.k) THEN 1 ELSE 0 END, 0) OVER (ORDER BY k)", "", "1|0;2|1")]
    [Arguments("SUM(k) OVER (PARTITION BY k IN (SELECT a.k))", "", "1|3;2|3")]
    [Arguments("SUM(k) OVER (ORDER BY CASE WHEN k IN (SELECT a.k) THEN k ELSE 0 END ROWS UNBOUNDED PRECEDING)", "", "1|1;2|3")]
    [Arguments("SUM(k) OVER (ORDER BY k ROWS BETWEEN CASE WHEN k IN (SELECT a.k) THEN 1 ELSE 0 END PRECEDING AND CURRENT ROW)", "", "1|1;2|3")]
    [Arguments("SUM(k) OVER (ORDER BY k ROWS BETWEEN CURRENT ROW AND CASE WHEN k IN (SELECT a.k) THEN 1 ELSE 0 END FOLLOWING)", "", "1|3;2|2")]
    [Arguments("SUM(k) OVER w", " WINDOW w AS (PARTITION BY k IN (SELECT a.k))", "1|3;2|3")]
    public async Task GroupedWindowMembership(string expression, string suffix, string expected)
    {
        var sql = $"SELECT k, {expression} AS total FROM (VALUES (1), (1), (2)) a(k) GROUP BY k{suffix} ORDER BY k";
        await Assert.That(await SqlCriterionRows.ReadAsync(new Database().Current, sql)).IsEqualTo(expected);
    }

    /// <summary>Matches text literals in window keys and separates input predicates from grouped operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralGroupKey()
    {
        const string sql = "SELECT row_number() OVER (ORDER BY coalesce(k, 'a')) AS n FROM (VALUES ('b'), (NULL)) a(k) "
            + "WHERE EXISTS (SELECT 1 WHERE a.k IS NULL OR a.k = 'b') GROUP BY coalesce(k, 'a') ORDER BY n";
        await Assert.That(await SqlCriterionRows.ReadAsync(new Database().Current, sql)).IsEqualTo("1;2");
    }

    /// <summary>Recreates correlated WITH caches for every outer row and shares repeated references.</summary>
    /// <param name="mode">CTE materialization directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("MATERIALIZED")]
    [Arguments("NOT MATERIALIZED")]
    public async Task CorrelatedDefinitions(string mode)
    {
        var sql = $"SELECT (WITH c AS {mode} (SELECT a.i AS n) SELECT x.n + y.n FROM c x CROSS JOIN c y) AS total FROM range(4) a(i) ORDER BY i";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index][Total]).IsEqualTo(index * (long)Two);
        }
    }

    /// <summary>Propagates a correlated definition through a second materialized local relation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChainedDefinitions()
    {
        const string sql = "SELECT (WITH x AS (SELECT a.i AS n), y AS (SELECT n + 1 AS n FROM x) SELECT n FROM y) AS total "
            + "FROM (VALUES (1), (1), (2)) a(i)";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0][Total]).IsEqualTo(Two);
        await Assert.That(rows[1][Total]).IsEqualTo(Two);
        await Assert.That(rows[Two][Total]).IsEqualTo(Three);
    }

    /// <summary>Captures the enclosing row in a recursive seed and recursive termination condition.</summary>
    /// <param name="mode">CTE replay directive.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("MATERIALIZED")]
    [Arguments("NOT MATERIALIZED")]
    public async Task RecursiveDefinitions(string mode)
    {
        var sql = $"SELECT (WITH RECURSIVE c(n) AS {mode} (SELECT a.i UNION ALL SELECT n + 1 FROM c WHERE n < a.i + 2) SELECT MAX(n) FROM c) AS total FROM range(4) a(i) ORDER BY i";
        var rows = await ReadAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Four);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index][Total]).IsEqualTo(index + (long)Two);
        }
    }

    /// <summary>Keeps correlated materialization buffers independent between two active consumers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        const string sql = "SELECT (WITH c AS (SELECT a.i AS n) SELECT n FROM c) AS total FROM range(4) a(i)";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[Total]).IsEqualTo(1L);
        await Assert.That(second.Current[Total]).IsEqualTo(0L);
    }

    /// <summary>Compares dependent grouping and HAVING with a deterministic C# reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RandomizedReference()
    {
        var state = Seed;
        for (var round = 0; round < Rounds; round++)
        {
            var fragments = new string[RowCount];
            var sums = new int[Four];
            var present = new bool[Four];
            for (var index = 0; index < fragments.Length; index++)
            {
                var key = Next(ref state, Four);
                var value = Next(ref state, ValueBound);
                fragments[index] = $"({key},{value})";
                sums[key] += value;
                present[key] = true;
            }

            var input = string.Join(",", fragments);
            var sql = $"SELECT k, SUM(v) AS total, (SELECT a.k + 10) AS label FROM (VALUES {input}) a(k,v) GROUP BY k HAVING EXISTS (SELECT 1 WHERE a.k > 0) ORDER BY k";
            var rows = await ReadAsync(sql);
            var output = 0;
            for (var key = 1; key < present.Length; key++)
            {
                if (!present[key])
                {
                    continue;
                }

                await Assert.That(rows[output]["k"]).IsEqualTo(key);
                await Assert.That(Numeric(rows[output][Total])).IsEqualTo((decimal)sums[key]);
                await Assert.That(rows[output]["label"]).IsEqualTo(key + LabelOffset);
                output++;
            }

            await Assert.That(rows.Count).IsEqualTo(output);
        }
    }

    /// <summary>Advances the deterministic test-data generator.</summary>
    /// <param name="state">Current generator state.</param>
    /// <param name="bound">Exclusive value bound.</param>
    /// <returns>Next bounded test value.</returns>
    private static int Next(ref uint state, int bound)
    {
        state = unchecked((state * Multiplier) + Increment);
        return (int)((state >> Shift) % (uint)bound);
    }

    /// <summary>Compares SQL numeric values independently of their inferred storage width.</summary>
    /// <param name="value">Numeric result cell.</param>
    /// <returns>Invariant exact numeric value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static decimal Numeric(object? value) => Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    /// <summary>Reads a query to completion.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Completed output rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
