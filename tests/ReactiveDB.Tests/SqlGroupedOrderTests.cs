// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Grouped results can be ordered by a key that the projection renames or leaves out.</summary>
public sealed class SqlGroupedOrderTests
{
    /// <summary>Four groups with different sums.</summary>
    private const string Setup = "CREATE TABLE t (p INTEGER, q VARCHAR, v INTEGER); INSERT INTO t VALUES (1, 'b', 5), (1, 'b', 6), (2, 'a', 1), (3, 'C', 9), (NULL, 'd', 2);";

    /// <summary>Each term finds its key, aggregate or projected label.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">First column of each row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT p AS v FROM t WHERE p > 0 GROUP BY p ORDER BY p", "1,2,3")]
    [Arguments("SELECT p AS k FROM t GROUP BY p ORDER BY p DESC NULLS LAST", "3,2,1,NULL")]
    [Arguments("SELECT sum(v) AS s FROM t GROUP BY p ORDER BY p NULLS FIRST", "2,11,1,9")]
    [Arguments("SELECT sum(v) FROM t WHERE p > 0 GROUP BY p ORDER BY p DESC LIMIT 2", "9,1")]
    [Arguments("SELECT sum(v) FROM t WHERE p > 0 GROUP BY p ORDER BY p LIMIT 1 OFFSET 1", "1")]
    [Arguments("SELECT q AS w FROM t GROUP BY q, p ORDER BY t.p DESC NULLS LAST", "C,a,b,d")]
    [Arguments("SELECT count(*) AS n FROM t GROUP BY v % 2 ORDER BY v % 2", "2,3")]
    [Arguments("SELECT q AS w FROM t GROUP BY q ORDER BY max(v) DESC", "C,b,d,a")]
    [Arguments("SELECT q AS w FROM t GROUP BY q ORDER BY q COLLATE NOCASE", "a,b,C,d")]
    [Arguments("SELECT q AS p, p AS q FROM t WHERE p > 0 GROUP BY p, q ORDER BY q", "b,a,C")]
    [Arguments("SELECT x.p AS k FROM t x JOIN t y ON x.v = y.v GROUP BY x.p ORDER BY x.p DESC NULLS LAST LIMIT 2", "3,2")]
    [Arguments("SELECT count(*) AS n FROM t GROUP BY p ORDER BY n, p NULLS FIRST FETCH FIRST 1 ROW WITH TIES", "1")]
    [Arguments("SELECT DISTINCT count(*) AS n FROM t GROUP BY p ORDER BY n", "1,2")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Orders(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>The added sort value is not part of the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenKeyIsNotReturned()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var row = await database.Current.QuerySql("SELECT sum(v) AS s FROM t WHERE p > 0 GROUP BY p ORDER BY p", CancellationToken.None).FirstAsync();
        await Assert.That(string.Join(',', row.Keys)).IsEqualTo("s");
    }

    /// <summary>The row, vectorized and temporary-file paths give the same order.</summary>
    /// <param name="setting">Session setting.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("RESET query_memory_bytes")]
    [Arguments("SET query_memory_bytes = 262144")]
    public async Task LargeGroupsKeepTheirOrder(string setting)
    {
        const int count = 5000;
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE big (k INTEGER, v INTEGER); INSERT INTO big SELECT (i * 7919) % 5000, i FROM range(10000) r(i)");
        _ = await database.ExecuteSqlAsync(setting, CancellationToken.None);
        var keys = (await ReadAsync(database.Current, "SELECT k AS renamed FROM big GROUP BY k ORDER BY k DESC")).Split(',');
        await Assert.That(keys.Length).IsEqualTo(count);
        for (var index = 0; index < keys.Length; index++)
        {
            await Assert.That(int.Parse(keys[index], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(count - 1 - index);
        }
    }

    /// <summary>A term outside the groups or outside a distinct result is rejected.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="message">Exact message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT p FROM t GROUP BY p ORDER BY v", "ORDER BY must reference a projected column, a group key or an aggregate.")]
    [Arguments("SELECT DISTINCT count(*) AS n FROM t GROUP BY p ORDER BY p", "ORDER BY must reference a projected column when the result is DISTINCT.")]
    public async Task Rejections(string sql, string message)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var error = await Assert.That(async () => await ReadAsync(database.Current, sql)).Throws<Exception>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }
}
