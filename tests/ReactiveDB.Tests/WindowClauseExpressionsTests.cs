// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Independent references for post-window clauses and correlated final ordering.</summary>
public sealed class WindowClauseExpressionsTests
{
    /// <summary>Checks inline windows, source and output alias precedence, grouping and outer scopes.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Complete visible rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM range(4) t(i) QUALIFY row_number() OVER (ORDER BY i DESC) <= 2 ORDER BY i", "2;3")]
    [Arguments("SELECT i FROM range(4) t(i) ORDER BY row_number() OVER (ORDER BY i DESC)", "3;2;1;0")]
    [Arguments("SELECT i FROM range(4) t(i) WINDOW w AS (ORDER BY i) QUALIFY row_number() OVER w + rank() OVER w > 4 ORDER BY i DESC", "3;2")]
    [Arguments("SELECT row_number() OVER (ORDER BY i DESC) AS i FROM range(4) t(i) ORDER BY i * 2 DESC", "4;3;2;1")]
    [Arguments("SELECT i, row_number() OVER () AS n FROM range(4) t(i) QUALIFY n > 1 AND row_number() OVER () < 4 ORDER BY n + i DESC", "2|3;1|2")]
    [Arguments("SELECT count(*) AS n FROM range(4) QUALIFY row_number() OVER () = 1", "4")]
    [Arguments("SELECT i%2 AS k, count(*) AS n FROM range(4) t(i) GROUP BY i%2 QUALIFY row_number() OVER (ORDER BY count(*) DESC, i%2) = 1", "0|2")]
    [Arguments("SELECT (SELECT j FROM range(4) b(j) ORDER BY j * (1 - 2 * i) LIMIT 1) AS v FROM range(2) a(i) ORDER BY i", "0;3")]
    [Arguments("SELECT (SELECT j FROM range(4) b(j) QUALIFY row_number() OVER (ORDER BY j DESC) <= i+1 ORDER BY j LIMIT 1) AS v FROM range(2) a(i) ORDER BY i", "3;2")]
    [Arguments("SELECT (SELECT row_number() OVER (ORDER BY j) AS n FROM range(4) b(j) ORDER BY n * (1 - 2 * i) LIMIT 1) AS v FROM range(2) a(i) ORDER BY i", "1;4")]
    [Arguments("SELECT i FROM range(0) t(i) QUALIFY row_number() OVER () = 1", "")]
    [Arguments("SELECT DISTINCT i FROM range(3) t(i) QUALIFY row_number() OVER () <= 2 ORDER BY i DESC", "1;0")]
    [Arguments("SELECT DISTINCT row_number() OVER () FROM range(2) ORDER BY row_number() OVER ()", "1;2")]
    [Arguments("SELECT i, i%2 AS k FROM range(3) t(i) GROUP BY i, i%2 QUALIFY row_number() OVER (ORDER BY i % 2 DESC, i DESC) = 1", "1|1")]
    [Arguments("SELECT 'a' AS k, count(*) AS n FROM range(2) GROUP BY 'a' QUALIFY row_number() OVER (ORDER BY 'A', 'a') = 1", "a|2")]
    [Arguments("SELECT 1 AS v FROM range(4) QUALIFY row_number() OVER (ORDER BY count(*)) = 1", "1")]
    [Arguments("SELECT 1 AS v FROM range(4) ORDER BY row_number() OVER (ORDER BY count(*))", "1")]
    [Arguments("SELECT * FROM range(3) t(i) QUALIFY row_number() OVER (ORDER BY i DESC) = 1", "2")]
    public async Task Clauses(string sql, string expected)
    {
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        await Assert.That(SqlCriterionRows.Format(await query.ToArrayAsync())).IsEqualTo(expected);
        await Assert.That(SqlCriterionRows.Format(await query.ToArrayAsync())).IsEqualTo(expected);
    }

    /// <summary>Compares independently ranked and sorted nullable rows across deterministic random cases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RandomizedReference()
    {
        const int cases = 32;
        const int maximumRows = 17;
        const int maximumValue = 6;
        const int factorMinimum = -2;
        const int factorRange = 5;
        uint state = 52_731;
        for (var sample = 0; sample < cases; sample++)
        {
            var count = 1 + Next(ref state, maximumRows);
            var rows = new (int Index, int Value)[count];
            var values = new string[count];
            for (var index = 0; index < count; index++)
            {
                var value = Next(ref state, maximumValue);
                rows[index] = (index, value);
                values[index] = string.Create(CultureInfo.InvariantCulture, $"({index},{Literal(value)})");
            }

            var cutoff = 1 + Next(ref state, count);
            var factor = factorMinimum + Next(ref state, factorRange);
            var offset = Next(ref state, cutoff);
            var limit = 1 + Next(ref state, cutoff);
            var expected = Reference(rows, cutoff, factor, offset, limit);
            var sql = $"SELECT i, row_number() OVER (ORDER BY v NULLS LAST, i) AS n FROM (VALUES {string.Join(',', values)}) t(i,v) "
                + string.Create(CultureInfo.InvariantCulture, $"QUALIFY row_number() OVER (ORDER BY v NULLS LAST, i) <= {cutoff} ")
                + string.Create(CultureInfo.InvariantCulture, $"ORDER BY n * {factor} + coalesce(v,0) DESC, i DESC LIMIT {limit} OFFSET {offset}");
            await Assert.That(await SqlCriterionRows.ReadAsync(new Database().Current, sql)).IsEqualTo(expected);
        }
    }

    /// <summary>Retains private window operands through qualification during bounded partition replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundedQualify()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 262144", CancellationToken.None);
        const string sql = "SELECT i FROM range(40) t(i) QUALIFY row_number() OVER (PARTITION BY i%4 ORDER BY i DESC) <= 2 ORDER BY i";
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, sql)).IsEqualTo("32;33;34;35;36;37;38;39");
    }

    /// <summary>Rejects invalid hidden window and ordering bindings without exposing implementation operands.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM range(3) t(i) QUALIFY row_number() OVER missing = 1")]
    [Arguments("SELECT DISTINCT i FROM range(3) t(i) QUALIFY row_number() OVER () > 0 ORDER BY i + 1")]
    [Arguments("SELECT i FROM range(3) t(i) QUALIFY row_number() OVER () > 0 ORDER BY missing + 1")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Formats a nullable input independently from the SQL engine.</summary>
    /// <param name="value">Zero represents null.</param>
    /// <returns>SQL input literal.</returns>
    private static string Literal(int value) => value == 0 ? "NULL" : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Advances a deterministic bounded corpus generator.</summary>
    /// <param name="state">Current corpus state.</param>
    /// <param name="bound">Exclusive upper bound.</param>
    /// <returns>Bounded corpus index.</returns>
    private static int Next(ref uint state, int bound)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        state = unchecked((state * multiplier) + increment);
        return (int)(state % (uint)bound);
    }

    /// <summary>Ranks, filters and pages independently of SQL parsing and execution.</summary>
    /// <param name="rows">Input values, with zero representing null.</param>
    /// <param name="cutoff">Inclusive row-number cutoff.</param>
    /// <param name="factor">Multiplier in the final sort expression.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="limit">Maximum rows returned.</param>
    /// <returns>Complete reference rows.</returns>
    private static string Reference((int Index, int Value)[] rows, int cutoff, int factor, int offset, int limit)
    {
        Array.Sort(rows, static (left, right) =>
        {
            var first = left.Value == 0 ? int.MaxValue : left.Value;
            var second = right.Value == 0 ? int.MaxValue : right.Value;
            var value = first.CompareTo(second);
            return value == 0 ? left.Index.CompareTo(right.Index) : value;
        });
        var retained = new (int Index, int Rank, int Score)[cutoff];
        for (var index = 0; index < cutoff; index++)
        {
            retained[index] = (rows[index].Index, index + 1, ((index + 1) * factor) + rows[index].Value);
        }

        Array.Sort(retained, static (left, right) =>
        {
            var score = right.Score.CompareTo(left.Score);
            return score == 0 ? right.Index.CompareTo(left.Index) : score;
        });
        var expected = new List<string>();
        var end = Math.Min(cutoff, offset + limit);
        for (var index = offset; index < end; index++)
        {
            expected.Add(string.Create(CultureInfo.InvariantCulture, $"{retained[index].Index}|{retained[index].Rank}"));
        }

        return string.Join(';', expected);
    }
}
