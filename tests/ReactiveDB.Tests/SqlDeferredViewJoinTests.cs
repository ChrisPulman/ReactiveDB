// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that joins bind stored reshape schemas after discovery.</summary>
public sealed class SqlDeferredViewJoinTests
{
    /// <summary>Stored dynamic pivot with explicit public names.</summary>
    private const string Pivot = "PIVOT samples ON k USING SUM(n) GROUP BY id";

    /// <summary>Stored reshape joins produce the same rows as physical copies.</summary>
    /// <param name="query">Query template.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT keys.id, {0}.b FROM keys JOIN {0} ON keys.id = {0}.a")]
    [Arguments("SELECT t.id, v.b, v.c FROM keys t JOIN {0} v ON t.id = v.a")]
    [Arguments("SELECT t.id, v.b, v.c FROM keys t LEFT JOIN {0} v ON t.id = v.a")]
    [Arguments("SELECT t.id, v.b, v.c FROM keys t RIGHT JOIN {0} v ON t.id = v.a")]
    [Arguments("SELECT t.id, v.b, v.c FROM keys t FULL JOIN {0} v ON t.id = v.a")]
    [Arguments("SELECT v.a, t.id FROM {0} v JOIN keys t ON v.a = t.id")]
    [Arguments("SELECT x.a, y.b FROM {0} x JOIN {0} y ON x.a = y.a")]
    [Arguments("SELECT t.id, v.b FROM keys t JOIN (SELECT * FROM {0}) v ON t.id = v.a")]
    [Arguments("WITH v AS (SELECT * FROM {0}) SELECT t.id, v.b FROM keys t JOIN v ON t.id = v.a")]
    [Arguments("SELECT a, b, c FROM public_keys t JOIN {0} v USING (a)")]
    [Arguments("SELECT a, b, c FROM public_keys t LEFT JOIN {0} v USING (a)")]
    [Arguments("SELECT a, b, c FROM public_keys t RIGHT JOIN {0} v USING (a)")]
    [Arguments("SELECT a, b, c FROM public_keys t FULL JOIN {0} v USING (a)")]
    [Arguments("SELECT t.id, v.b FROM keys t JOIN {0} v ON t.id = v.a JOIN keys z ON z.id = v.a")]
    [Arguments("SELECT v.a, v.b FROM {0} v JOIN keys t ON v.a = t.id JOIN keys z ON z.id = v.a")]
    [Arguments("SELECT t.id, v.b FROM keys t JOIN keys z ON t.id = z.id JOIN {0} v ON z.id = v.a")]
    public async Task PivotMatchesPhysical(string query)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, k VARCHAR, n INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 'x', 5), (2, 'x', 6), (2, 'y', 7)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE keys (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO keys VALUES (1), (3)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE public_keys (a INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO public_keys VALUES (1), (3)", token);
        _ = await db.ExecuteSqlAsync($"CREATE VIEW shaped (a,b,c) AS {Pivot}", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE copied AS SELECT * FROM shaped", token);
        var actual = await db.Current.QuerySql(string.Format(System.Globalization.CultureInfo.InvariantCulture, query, "shaped"), token).ToArrayAsync();
        var expected = await db.Current.QuerySql(string.Format(System.Globalization.CultureInfo.InvariantCulture, query, "copied"), token).ToArrayAsync();
        await Assert.That(Render(actual)).IsEqualTo(Render(expected));
    }

    /// <summary>A deferred row stream can start a chain without a catalog origin or collation metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeferredRowsWithoutTableMetadata()
    {
        const string sql = "SELECT a.id AS matched FROM a JOIN b ON a.id = b.id JOIN c ON b.id = c.id";
        var token = CancellationToken.None;
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["id"] = 1 }];
        var input = new SqlResult(["id"], rows.ToAsyncEnumerable());
        var pending = new SqlDeferred(_ => ValueTask.FromResult(input), token);
        var result = SqlJoinChain.Bind(sql, SqlJoinChain.Locate(sql)!, _ => pending.Result, null, token);
        var row = await result.Rows.SingleAsync();
        await Assert.That(row["matched"]).IsEqualTo((object)1);
    }

    /// <summary>Inline reshape sources bind the same schema as a copied relation.</summary>
    /// <param name="source">Reshape expression.</param>
    /// <param name="cte">Use a common table expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("PIVOT samples ON k USING SUM(n) GROUP BY id", false)]
    [Arguments("PIVOT samples ON k USING SUM(n) GROUP BY id", true)]
    [Arguments("UNPIVOT samples ON n INTO NAME category VALUE amount", false)]
    [Arguments("UNPIVOT samples ON n INTO NAME category VALUE amount", true)]
    public async Task InlineMatchesPhysical(string source, bool cte)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, k VARCHAR, n INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES (1, 'x', 5), (2, 'x', 6), (2, 'y', 7)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE keys (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO keys VALUES (1), (3)", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE copied AS {source}", token);
        var columns = source.StartsWith("UNPIVOT", StringComparison.Ordinal) ? "(id,k,category,amount)" : "(id,x,y)";
        _ = await db.ExecuteSqlAsync($"CREATE VIEW reshaped{columns} AS {source}", token);
        var expected = await db.Current.QuerySql("SELECT * FROM keys t FULL JOIN copied v ON t.id = v.id", token).ToArrayAsync();
        var sql = cte
            ? $"WITH v AS ({source}) SELECT * FROM keys t FULL JOIN v ON t.id = v.id"
            : $"SELECT * FROM keys t FULL JOIN ({source}) v ON t.id = v.id";
        var actual = await db.Current.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(Render(actual)).IsEqualTo(Render(expected));
        var stored = await db.Current.QuerySql("SELECT * FROM keys t FULL JOIN reshaped v ON t.id = v.id", token).ToArrayAsync();
        await Assert.That(Render(stored)).IsEqualTo(Render(expected));
    }

    /// <summary>Formats rows independently of hash join traversal order.</summary>
    /// <param name="rows">Query rows.</param>
    /// <returns>Stable labels and values.</returns>
    private static string Render(IReadOnlyDictionary<string, object?>[] rows)
    {
        var result = Array.ConvertAll(rows, static row => $"{string.Join(',', row.Keys)}:{string.Join(',', row.Values)}");
        Array.Sort(result, StringComparer.Ordinal);
        return string.Join('|', result);
    }
}
