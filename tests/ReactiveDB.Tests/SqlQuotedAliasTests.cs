// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks delimited output labels across binding and metadata discovery.</summary>
public sealed class SqlQuotedAliasTests
{
    /// <summary>Preserves punctuation, escaped quotes, keywords and long labels.</summary>
    /// <param name="label">Decoded label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("v")]
    [Arguments("a \"quoted\" value")]
    [Arguments("ALL")]
    [Arguments("1")]
    [Arguments("from; order by, union")]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task ScalarLabels(string label)
    {
        var quoted = Quote(label);
        var row = await new Database().Current.QuerySql($"SELECT 1 AS {quoted} ORDER BY {quoted}", CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        await Assert.That(row[label]).IsEqualTo(1);
    }

    /// <summary>Uses decoded labels in grouped, windowed, nested and set queries.</summary>
    /// <param name="sql">Query spelling.</param>
    /// <param name="expected">First output value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i AS \"a,b\" FROM range(3) t(i) ORDER BY \"a,b\" DESC", 2L)]
    [Arguments("SELECT count(*) AS \"a,b\" FROM range(3) t(i) ORDER BY \"a,b\"", 3L)]
    [Arguments("SELECT i AS \"a,b\" FROM range(3) t(i) GROUP BY \"a,b\" ORDER BY \"a,b\" DESC", 2L)]
    [Arguments("SELECT row_number() OVER (ORDER BY i) AS \"a,b\" FROM range(3) t(i) ORDER BY \"a,b\" DESC", 3L)]
    [Arguments("SELECT \"a,b\" FROM (SELECT 2 AS \"a,b\") t ORDER BY \"a,b\"", 2)]
    [Arguments("SELECT \"a,b\" FROM (SELECT 2 AS \"a,b\") t GROUP BY \"a,b\" ORDER BY \"a,b\"", 2)]
    [Arguments("SELECT 1 AS \"a,b\" UNION ALL SELECT 2 AS \"a,b\" ORDER BY \"a,b\" DESC", 2)]
    public async Task ProjectionPaths(string sql, object expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).FirstAsync();
        await Assert.That(row["a,b"]).IsEqualTo(expected);
    }

    /// <summary>Metadata reports the decoded label without delimiters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Metadata()
    {
        var row = await new Database().Current.QuerySql("DESCRIBE SELECT 1 AS \"a\"\"b\"", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_name"]).IsEqualTo("a\"b");
    }

    /// <summary>Quoted aggregate labels preserve the decimal SUM result type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalSum()
    {
        const decimal expected = 3M;
        var row = await new Database().Current.QuerySql("SELECT sum(i) AS \"a,b\" FROM range(3) t(i) ORDER BY \"a,b\"", CancellationToken.None).SingleAsync();
        await Assert.That(row["a,b"]).IsEqualTo(expected);
    }

    /// <summary>Quoted reserved words and digits remain names instead of sort syntax.</summary>
    /// <param name="label">Label whose spelling has ordering significance.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ALL")]
    [Arguments("2")]
    public async Task QuotedOrderIsName(string label)
    {
        var quoted = Quote(label);
        var row = await new Database().Current.QuerySql($"SELECT 1 AS {quoted}, i FROM range(3) t(i) ORDER BY {quoted} DESC", CancellationToken.None).FirstAsync();
        await Assert.That(row["i"]).IsEqualTo(0L);
    }

    /// <summary>Delimited aliases enforce the identifier null-character restriction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullCharacterFails() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT 1 AS \"a\0b\"", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Quotes a visible label using SQL escaping.</summary>
    /// <param name="label">Visible name.</param>
    /// <returns>Delimited identifier.</returns>
    private static string Quote(string label) => $"\"{label.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
