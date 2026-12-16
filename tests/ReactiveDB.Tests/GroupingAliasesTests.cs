// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises projection aliases and ordinals used as grouping keys.</summary>
public sealed class GroupingAliasesTests
{
    /// <summary>Projected group label.</summary>
    private const string Bucket = "bucket";

    /// <summary>Number of parity groups.</summary>
    private const int Two = 2;

    /// <summary>Number of generated groups.</summary>
    private const int GroupCount = 16;

    /// <summary>Number of rows in a small group.</summary>
    private const long TwoRows = 2L;

    /// <summary>Number of rows in each generated group.</summary>
    private const long RowsPerGroup = 64L;

    /// <summary>Groups a generated series by a computed projection alias.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task RangeAlias()
    {
        const string sql = "SELECT i%16 AS k, COUNT(*) AS n FROM range(1024) r(i) GROUP BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        foreach (var row in rows)
        {
            await Assert.That(row["n"]).IsEqualTo(RowsPerGroup);
        }
    }

    /// <summary>Groups by a projected expression and orders its alias.</summary>
    /// <param name="key">Grouping expression.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments(Bucket)]
    [Arguments("BuCkEt")]
    [Arguments("GROUPING SETS ((bucket))")]
    [Arguments("1")]
    [Arguments("+1")]
    public async Task ComputedAlias(string key)
    {
        var sql = $"SELECT i % 2 AS bucket, COUNT(*) AS n FROM (VALUES (1), (2), (3)) t(i) GROUP BY {key} ORDER BY bucket";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][Bucket]).IsEqualTo(0);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1][Bucket]).IsEqualTo(1);
        await Assert.That(rows[1]["n"]).IsEqualTo(TwoRows);
    }

    /// <summary>Resolves a simple alias in grouping and aggregate aliases in HAVING.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task SimpleAliasWithHaving()
    {
        const string sql = "SELECT i AS bucket, COUNT(*) AS n FROM (VALUES (1), (1), (2)) t(i) GROUP BY bucket HAVING n > 1 ORDER BY bucket";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Bucket]).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(TwoRows);
    }

    /// <summary>Keeps quoted string contents intact when resolving aliases.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task QuotedLiteralAlias()
    {
        const string sql = "SELECT 'bucket' AS bucket, COUNT(*) AS n FROM (VALUES (1), (2)) t(i) GROUP BY bucket";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Bucket]).IsEqualTo(Bucket);
        await Assert.That(rows[0]["n"]).IsEqualTo(TwoRows);
    }

    /// <summary>Gives source columns precedence over identically named projection aliases.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task SourceColumnPrecedence()
    {
        const string sql = "SELECT i % 2 AS i, COUNT(*) AS n FROM (VALUES (1), (3)) t(i) GROUP BY i ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
    }

    /// <summary>Rejects an unresolved grouping identifier.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task UnknownGroupingKey()
    {
        const string sql = "SELECT i AS bucket, COUNT(*) AS n FROM (VALUES (1)) t(i) GROUP BY missing";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Rejects ambiguous, aggregate and invalid ordinal keys.</summary>
    /// <param name="sql">Invalid grouped query.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("SELECT COUNT(*) AS n FROM (VALUES (1)) t(i) GROUP BY n")]
    [Arguments("SELECT i AS bucket, i + 1 AS bucket FROM (VALUES (1)) t(i) GROUP BY bucket")]
    [Arguments("SELECT i AS bucket FROM (VALUES (1)) t(i) GROUP BY 0")]
    [Arguments("SELECT i AS bucket FROM (VALUES (1)) t(i) GROUP BY -1")]
    [Arguments("SELECT i AS bucket FROM (VALUES (1)) t(i) GROUP BY 999999999999999999999")]
    [Arguments("SELECT i AS bucket FROM (VALUES (1)) t(i) GROUP BY 2")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public async Task InvalidGroupingKey(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Preserves distinct case in string literal grouping expressions.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task CaseSensitiveLiterals()
    {
        const string sql = "SELECT 'A' AS a, 'a' AS b, COUNT(*) FROM range(1) t(i) GROUP BY a, b";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["a"]).IsEqualTo("A");
        await Assert.That(rows[0]["b"]).IsEqualTo("a");
    }
}
