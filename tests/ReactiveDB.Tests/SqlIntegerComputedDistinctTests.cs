// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares calculated distinct keys and winner projections with row evaluation.</summary>
public sealed class SqlIntegerComputedDistinctTests
{
    /// <summary>Arithmetic keys retain null equality and first occurrences across batches.</summary>
    /// <param name="sql">Statement selecting calculated or hidden keys.</param>
    /// <param name="operators">Expected batch operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT k % 3 AS bucket, g, s FROM t", "scan, distinct, computed projection")]
    [Arguments("SELECT DISTINCT ON (k % 3) a FROM t", "scan, distinct, projection")]
    [Arguments("SELECT DISTINCT ON (k) a + 1 AS g FROM t WHERE g = 1 LIMIT 3 OFFSET 2", "scan, filter, distinct, computed projection")]
    [Arguments("SELECT DISTINCT a + 1 AS v, d / 2 AS w FROM t WHERE k + 1 > 2", "scan, filter, distinct, computed projection")]
    public async Task CalculatedKeysAndPayloadsMatchRows(string sql, string operators)
    {
        const int rows = 4097;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, operators);
        await Assert.That(actual.Length > 0 && !actual.StartsWith('!')).IsTrue();
    }

    /// <summary>Stopping after a single result must not probe the next overflowing key in the batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstRowPrecedesLaterKeyOverflow()
    {
        const long first = 5;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (b BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (4),(9223372036854775807)", CancellationToken.None);
        const string sql = "SELECT DISTINCT b + 1 AS v FROM t";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).FirstAsync();
        await Assert.That(row["v"]).IsEqualTo(first);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, computed projection");
        await Assert.That(actual).IsEqualTo("!OverflowException");
    }

    /// <summary>Overflow is observable for consumed keys and emitted payloads only.</summary>
    /// <param name="sql">Query controlling which arithmetic values are consumed.</param>
    /// <param name="expected">Rendered output or exception.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT ON (k) b + 1 AS v FROM t OFFSET 1", "v=Int64:5;\n")]
    [Arguments("SELECT DISTINCT ON (k) b + 1 AS v FROM t", "!OverflowException")]
    [Arguments("SELECT DISTINCT b + 1 AS v FROM t OFFSET 1", "!OverflowException")]
    public async Task OverflowRespectsWinnerSelection(string sql, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, b BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,9223372036854775807),(2,4),(2,9223372036854775807)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, computed projection");
        await Assert.That(actual).IsEqualTo(expected);
    }
}
