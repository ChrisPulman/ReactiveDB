// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent session limits on retained rows in blocking query operators.</summary>
public sealed class SqlBufferLimitTests
{
    /// <summary>Session setting named in capacity errors.</summary>
    private const string Setting = "buffer_max_rows";

    /// <summary>Setting projection alias.</summary>
    private const string Capacity = "capacity";

    /// <summary>Small limit for operator boundaries.</summary>
    private const string Configure = "SET buffer_max_rows TO 2";

    /// <summary>Remove the local override.</summary>
    private const string Reset = "RESET buffer_max_rows";

    /// <summary>Inspects the current session.</summary>
    private const string Inspect = "SELECT current_setting('BUFFER_MAX_ROWS') AS capacity";

    /// <summary>Two members updating a single key each.</summary>
    private const string MutualKeys = "WITH RECURSIVE a(k,v) USING KEY (k) AS (SELECT 0,0 UNION SELECT k,v+1 FROM b WHERE v < 2), "
        + "b(k,v) USING KEY (k) AS (SELECT 0,0 UNION SELECT k,v+1 FROM a WHERE v < 2) SELECT v FROM a";

    /// <summary>Nested input with an integer value.</summary>
    private static readonly object?[] IntegerCells = [1, null];

    /// <summary>Equivalent input with a long value.</summary>
    private static readonly object?[] LongCells = [1L, null];

    /// <summary>A third retained row fails before a partial result escapes.</summary>
    /// <param name="sql">Query requiring more than two slots.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM range(3) t(i) ORDER BY i DESC")]
    [Arguments("SELECT i FROM range(5) t(i) ORDER BY i DESC LIMIT 2 OFFSET 1")]
    [Arguments("SELECT i FROM range(3) t(i) LIMIT 50%")]
    [Arguments("SELECT i FROM range(5) t(i) USING SAMPLE 3 ROWS (reservoir, 7)")]
    [Arguments("SELECT i FROM range(3) t(i) USING SAMPLE 10% (reservoir, 7)")]
    [Arguments("SELECT i, count(*) AS n FROM range(3) t(i) GROUP BY i ORDER BY i")]
    [Arguments("SELECT i, count(*) AS n FROM range(3) t(i) GROUP BY i ORDER BY i LIMIT 3")]
    [Arguments("SELECT row_number() OVER (ORDER BY i) AS n FROM range(3) t(i)")]
    [Arguments("SELECT i, count(*) AS n FROM range(3) t(i) GROUP BY i LIMIT 1")]
    [Arguments("SELECT i, count(*) AS n FROM range(3) t(i) GROUP BY i HAVING count(*) > 5")]
    [Arguments("SELECT i, count(*) AS n FROM range(2) t(i) GROUP BY GROUPING SETS ((i), ())")]
    [Arguments("SELECT count(*) AS n FROM range(0) t(i) GROUP BY GROUPING SETS ((), (), ())")]
    [Arguments("PIVOT (VALUES (1),(2),(3)) t(k) ON k")]
    [Arguments("PIVOT (VALUES (1,0),(2,0),(3,0)) t(k,g) ON k, g IN (1)")]
    [Arguments("PIVOT (VALUES (1,0),(2,0),(3,0)) t(g,k) ON k IN (1) GROUP BY g")]
    [Arguments("PIVOT (VALUES (1,0),(2,0),(2,1)) t(g,k) ON k IN (0,1) GROUP BY g")]
    [Arguments("PIVOT (VALUES (1,1),(1,2),(2,3)) t(k,n) ON k USING LIST(n)")]
    [Arguments("SELECT x FROM range(1) a(x) JOIN (VALUES (0),(0),(0)) b(y) ON a.x = b.y")]
    [Arguments("SELECT x FROM range(1) a(x) FULL JOIN (VALUES (0),(1),(NULL)) b(y) ON a.x = b.y")]
    [Arguments("SELECT x FROM range(1) a(x) SEMI JOIN range(3) b(y) ON a.x = b.y")]
    [Arguments("SELECT x FROM range(1) a(x) ANTI JOIN range(3) b(y) ON a.x = b.y")]
    [Arguments("SELECT x FROM range(1) a(x) JOIN range(3) b(y) ON a.x < b.y")]
    [Arguments("SELECT x FROM range(1) a(x) CROSS JOIN range(3) b(y) LIMIT 1")]
    [Arguments("SELECT x FROM range(1) a(x) ASOF JOIN range(3) b(y) ON a.x >= b.y")]
    [Arguments("SELECT count(DISTINCT i) AS n FROM (VALUES (1),(2),(3)) t(i)")]
    [Arguments("SELECT sum(DISTINCT i) AS n FROM range(3) t(i) GROUP BY i%2")]
    [Arguments("SELECT count(DISTINCT v) AS n FROM (VALUES (1,1),(2,1),(2,2)) t(k,v) GROUP BY k")]
    [Arguments("SELECT list(i) AS xs FROM (VALUES (1),(NULL),(2)) t(i)")]
    [Arguments("SELECT list(i ORDER BY i DESC) AS xs FROM range(3) t(i) GROUP BY i%2")]
    [Arguments("SELECT string_agg(v) AS s FROM (VALUES ('a'),('b'),('c')) t(v)")]
    [Arguments("SELECT median(i) AS n FROM (VALUES (1),(1),(2)) t(i)")]
    [Arguments("SELECT mad(i) AS n FROM (VALUES (1),(1),(2)) t(i)")]
    [Arguments("SELECT quantile_cont(i,0.5) AS n FROM (VALUES (1),(2),(3)) t(i)")]
    [Arguments("SELECT reservoir_quantile(i,0.5,3) AS n FROM (VALUES (1),(2),(3)) t(i)")]
    [Arguments("SELECT product(i ORDER BY i DESC) AS n FROM (VALUES (1),(2),(3)) t(i)")]
    [Arguments("SELECT lttb(x,y,3 ORDER BY x) AS pts FROM (VALUES (1,2),(2,3),(3,4)) t(x,y)")]
    [Arguments("SELECT mode(v) AS m FROM (VALUES (1),(2),(3)) t(v)")]
    [Arguments("SELECT mode(v ORDER BY v DESC) AS m FROM (VALUES (1),(2),(3)) t(v)")]
    [Arguments("SELECT mode(v ORDER BY k) AS m FROM (VALUES (1,3),(1,2),(1,1)) t(v,k)")]
    [Arguments("SELECT entropy(v) AS e FROM (VALUES (1),(2),(3)) t(v)")]
    [Arguments("SELECT histogram(v) AS h FROM (VALUES (1),(2),(3)) t(v)")]
    [Arguments("SELECT histogram(v,[1,2,3]) AS h FROM (VALUES (1)) t(v)")]
    [Arguments("SELECT histogram_exact(v,[1,2]) AS h FROM (VALUES (3)) t(v)")]
    [Arguments("SELECT histogram(v) AS h FROM (VALUES (1,1),(1,2),(2,1)) t(k,v) GROUP BY k")]
    [Arguments("SELECT regr_count(DISTINCT v,w) FROM (VALUES (1,1),(1,2),(2,1)) t(v,w)")]
    [Arguments("SELECT weighted_avg(DISTINCT v,w) FROM (VALUES (1,1),(1,2),(2,1)) t(v,w)")]
    [Arguments("SELECT weighted_avg(v,w ORDER BY w) FROM (VALUES (1,1),(1,1),(1,1)) t(v,w)")]
    [Arguments("SELECT arg_min(DISTINCT v,w) FROM (VALUES (1,1),(1,2),(2,1)) t(v,w)")]
    [Arguments("SELECT arg_max(i,i,3) FROM range(4) t(i)")]
    [Arguments("SELECT arg_min(i,i,2) FROM range(4) t(i) GROUP BY i%2")]
    public async Task StopsBeforeOutput(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var query = db.Current.QuerySql(sql, default);
        var error = await Assert.That(async () => await query.AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
    }

    /// <summary>Streaming rows and replacements in a full prefix do not consume extra slots.</summary>
    /// <param name="suffix">Query suffix.</param>
    /// <param name="expected">Number of matching rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY i DESC LIMIT 2", 2)]
    [Arguments("ORDER BY i LIMIT 1 OFFSET 1", 1)]
    [Arguments("WHERE i < 2 ORDER BY i", 2)]
    [Arguments("LIMIT 50% OFFSET 8", 2)]
    [Arguments("LIMIT 100%", 10)]
    [Arguments("USING SAMPLE 2 ROWS (reservoir, 42)", 2)]
    [Arguments("USING SAMPLE 100% (system, 42)", 10)]
    public async Task CountsOnlyRetainedRows(string suffix, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var rows = db.Current.QuerySql($"SELECT i FROM range(10) t(i) {suffix}", default);
        await Assert.That(await rows.CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Deferred reads retain their original limits independently of later session changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaptureAndReset()
    {
        const int configured = 2;
        const int count = 3;
        const string sql = "SELECT i FROM range(3) t(i) ORDER BY i";
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var query = db.Current.QuerySql(sql, default);
        var current = await db.Current.QuerySql(Inspect, default).SingleAsync();
        await Assert.That(current[Capacity]).IsEqualTo(configured);
        _ = await db.ExecuteSqlAsync(Reset, default);
        await Assert.That(async () => await query.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await query.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(count);
        var restored = await db.Current.QuerySql(Inspect, default).SingleAsync();
        await Assert.That(restored[Capacity]).IsEqualTo(int.MaxValue);
    }

    /// <summary>Stored ordering honors the cap across scan batches and permits replacement in a full heap.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredOrder()
    {
        const int expected = 2;
        const int maximum = 4096;
        const string order = "SELECT id FROM measurements ORDER BY id DESC";
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE measurements (id INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO measurements SELECT i FROM range(4097) t(i)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        await Assert.That(async () => await db.Current.QuerySql(order, default).ToArrayAsync()).Throws<InvalidOperationException>();
        var rows = await db.Current.QuerySql($"{order} LIMIT 2", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["id"]).IsEqualTo(maximum);
        await Assert.That(rows[1]["id"]).IsEqualTo(maximum - 1);
    }

    /// <summary>Repeated groups share capacity while null and composite keys occupy separate slots.</summary>
    /// <param name="columns">Grouping expressions.</param>
    /// <param name="extra">Third group inserted after the successful query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id", "NULL")]
    [Arguments("id", "3")]
    [Arguments("id, v", "3")]
    public async Task StoredGroups(string columns, string extra)
    {
        const int expected = 2;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER, v INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings SELECT i%2, 1 FROM range(4097) t(i)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        var sql = $"SELECT {columns}, count(*) AS n FROM readings GROUP BY {columns}";
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(expected);
        _ = await db.ExecuteSqlAsync($"INSERT INTO readings VALUES ({extra}, 1)", default);
        var error = await Assert.That(async () => await db.Current.QuerySql(sql, default).AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
        _ = await db.ExecuteSqlAsync(Reset, default);
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(expected + 1);
    }

    /// <summary>Counts every selected row in numeric and null groups across batch boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountNullableKeysAsync()
    {
        const long nullRows = 2049;
        const long numericRows = 2048;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples (k BIGINT, v BIGINT)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples SELECT CASE WHEN i % 2 = 0 THEN NULL ELSE 7 END AS k, i AS v FROM range(4098) t(i)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        const string sql = "SELECT k, count(*) AS n FROM samples WHERE v < 4097 GROUP BY k ORDER BY k NULLS LAST";
        var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsEqualTo(numericRows);
        await Assert.That(rows[1]["k"]).IsNull();
        await Assert.That(rows[1]["n"]).IsEqualTo(nullRows);
    }

    /// <summary>Replaying a failed query preserves its bound limit and never returns a partial cache.</summary>
    /// <param name="sql">A query requiring a third slot.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH q AS MATERIALIZED (SELECT i FROM range(3) t(i)) SELECT i FROM q LIMIT 1")]
    [Arguments("WITH q AS (SELECT i FROM range(3) t(i)) SELECT i FROM q LIMIT 1")]
    [Arguments("SELECT ARRAY(SELECT i FROM range(3) t(i)) AS vals")]
    [Arguments("SELECT 1 WHERE 1 IN (SELECT i FROM range(3) t(i))")]
    [Arguments("SELECT 1 WHERE 1 = ANY (SELECT i FROM range(3) t(i))")]
    [Arguments("SELECT 1 WHERE 4 <> ALL (SELECT i FROM range(3) t(i))")]
    public async Task SubqueryOverflow(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var query = db.Current.QuerySql(sql, default);
        _ = await db.ExecuteSqlAsync(Reset, default);
        var error = await Assert.That(async () => await query.AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
        await Assert.That(async () => await query.AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(await db.Current.QuerySql(sql, default).AnyAsync()).IsTrue();
    }

    /// <summary>Streaming inputs and repeated probes do not require another slot.</summary>
    /// <param name="sql">Query with bounded retained state.</param>
    /// <param name="expected">Expected output cardinality.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH q AS NOT MATERIALIZED (SELECT i FROM range(3) t(i)) SELECT i FROM q", 3)]
    [Arguments("WITH q AS MATERIALIZED (SELECT i FROM range(2) t(i)) SELECT i FROM q UNION ALL SELECT i FROM q", 4)]
    [Arguments("WITH q AS MATERIALIZED (SELECT i FROM range(3) t(i)) SELECT 1", 1)]
    [Arguments("SELECT ARRAY(SELECT i FROM range(2) t(i)) AS vals", 1)]
    [Arguments("SELECT 1 WHERE 1 IN (SELECT i FROM (VALUES (1),(2),(1),(NULL)) t(i))", 1)]
    [Arguments("SELECT 1 WHERE 5 > ALL (SELECT i FROM range(4) t(i))", 1)]
    [Arguments("SELECT 1 WHERE EXISTS (SELECT i FROM range(4) t(i))", 1)]
    public async Task SubqueryCapacity(string sql, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var query = db.Current.QuerySql(sql, default);
        await Assert.That(await query.CountAsync()).IsEqualTo(expected);
        await Assert.That(await query.CountAsync()).IsEqualTo(expected);
    }

    /// <summary>A failed source scan cannot delete even an early matching target.</summary>
    /// <param name="sql">Mutation with a buffered source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MERGE INTO items t USING changes s ON t.id = s.id WHEN MATCHED THEN DELETE")]
    [Arguments("MERGE INTO items t USING changes s ON t.id >= s.id WHEN MATCHED THEN DELETE")]
    [Arguments("UPDATE items t SET id = s.id FROM changes s WHERE t.id = s.id AND s.id IN (SELECT id FROM items)")]
    [Arguments("DELETE FROM items t USING changes s WHERE t.id = s.id AND s.id IN (SELECT id FROM items)")]
    public async Task SourceOverflowIsAtomic(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE changes (id INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1),(2),(3)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        var error = await Assert.That(async () => await db.ExecuteSqlAsync(sql, default)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
        await Assert.That(await db.Current.QuerySql("TABLE items", default).CountAsync()).IsEqualTo(1);
        _ = await db.ExecuteSqlAsync(Reset, default);
        await Assert.That(await db.ExecuteSqlAsync(sql, default)).IsEqualTo(1L);
    }

    /// <summary>Schema inference respects the cap before replacing an existing Parquet file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportOverflowIsAtomic()
    {
        using var root = new TransferRoot();
        const string copy = "COPY (SELECT date_part(lower('YEAR'), make_date(id, 1, 1)) AS id FROM src) TO 'rows.parquet' (OVERWRITE true)";
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1),(2)");
        _ = await root.ExecuteAsync(Configure);
        _ = await root.ExecuteAsync(copy);
        var path = root.Combine("rows.parquet");
        var before = await File.ReadAllBytesAsync(path);
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (3)");
        var error = await Assert.That(async () => await root.ExecuteAsync(copy)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
        var after = await File.ReadAllBytesAsync(path);
        await Assert.That(before.AsSpan().SequenceEqual(after)).IsTrue();
    }

    /// <summary>Both lookup and scan joins fail before changing the destination.</summary>
    /// <param name="comparison">Comparison used by the deletion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("=")]
    [Arguments("<")]
    public async Task MutationLimit(string comparison)
    {
        const int initial = 3;
        const string query = "SELECT id FROM items";
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE selection (id INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (0),(1),(2)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO selection VALUES (1),(2),(NULL),(2),(3)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        var sql = $"DELETE FROM items i USING selection s WHERE i.id {comparison} s.id";
        var error = await Assert.That(async () => await db.ExecuteSqlAsync(sql, default)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
        await Assert.That(await db.Current.QuerySql(query, default).CountAsync()).IsEqualTo(initial);
        _ = await db.ExecuteSqlAsync(Reset, default);
        _ = await db.ExecuteSqlAsync(sql, default);
        await Assert.That(await db.Current.QuerySql(query, default).CountAsync()).IsEqualTo(comparison == "=" ? 1 : 0);
    }

    /// <summary>Checks typed distinct storage across batches and groups.</summary>
    /// <param name="type">Stored column type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER")]
    [Arguments("DOUBLE")]
    [Arguments("VARCHAR")]
    public async Task StoredDistinct(string type)
    {
        const string global = "SELECT count(DISTINCT v) AS n FROM samples";
        const string grouped = "SELECT k, count(DISTINCT v) AS n FROM samples GROUP BY k";
        const int expected = 2;
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE samples (k INTEGER, v {type})", default);
        _ = await db.ExecuteSqlAsync($"INSERT INTO samples SELECT i%2, CAST(i%2 AS {type}) FROM range(4097) t(i)", default);
        _ = await db.ExecuteSqlAsync(Configure, default);
        await Assert.That(await db.Current.QuerySql(grouped, default).CountAsync()).IsEqualTo(expected);
        _ = await db.ExecuteSqlAsync($"INSERT INTO samples VALUES (0, CAST(1 AS {type}))", default);
        await Assert.That(async () => await db.Current.QuerySql(grouped, default).AnyAsync()).Throws<InvalidOperationException>();
        var row = await db.Current.QuerySql(global, default).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo((long)expected);
        _ = await db.ExecuteSqlAsync($"INSERT INTO samples VALUES (1, CAST(2 AS {type}))", default);
        await Assert.That(async () => await db.Current.QuerySql(global, default).AnyAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>SQL equality compares both components by value even for mixed numeric types and nested lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PairEquality()
    {
        const int weight = 2;
        var first = new SqlReductionPair(IntegerCells, (long)weight);
        var equivalent = new SqlReductionPair(LongCells, weight);
        await Assert.That(first).IsEqualTo(equivalent);
        await Assert.That(first.GetHashCode()).IsEqualTo(equivalent.GetHashCode());
        await Assert.That(first).IsNotEqualTo(new(first.First, null));
        await Assert.That(first).IsNotEqualTo(new(null, first.Second));
    }

    /// <summary>Duplicate probes reuse retained positions even at capacity.</summary>
    /// <param name="sql">Set or distinct query.</param>
    /// <param name="expected">Rows emitted with a two-key cap.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i%2 AS k, count(*) AS n FROM range(12) t(i) GROUP BY i%2", 2)]
    [Arguments("SELECT i, count(*) AS n FROM range(1) t(i) GROUP BY GROUPING SETS ((i), ())", 2)]
    [Arguments("SELECT DISTINCT i%2 AS k FROM range(8) t(i)", 2)]
    [Arguments("SELECT DISTINCT ON (k) k, i FROM (VALUES (0,1),(1,2),(0,3)) t(k,i) ORDER BY i DESC", 2)]
    [Arguments("SELECT DISTINCT i FROM range(8) t(i) LIMIT 2", 2)]
    [Arguments("SELECT i%2 AS k FROM range(6) t(i) UNION SELECT 1 AS k", 2)]
    [Arguments("SELECT DISTINCT i FROM (VALUES (NULL),(1),(NULL),(1)) t(i)", 2)]
    [Arguments("SELECT i FROM range(3) t(i) UNION ALL SELECT 3 AS i", 4)]
    [Arguments("SELECT i FROM range(5) t(i) INTERSECT SELECT i%2 AS k FROM range(6) t(i)", 2)]
    [Arguments("SELECT i FROM range(2) t(i) EXCEPT SELECT 0 AS i", 1)]
    [Arguments("SELECT i%2 AS k FROM range(8) t(i) INTERSECT ALL SELECT i%2 AS k FROM range(6) t(i)", 6)]
    [Arguments("SELECT i%2 AS k FROM range(8) t(i) EXCEPT ALL SELECT i%2 AS k FROM range(6) t(i)", 2)]
    [Arguments("PIVOT (VALUES (1,0),(1,0),(2,1),(2,1)) t(g,k) ON k GROUP BY g", 2)]
    [Arguments("PIVOT (VALUES (1,1),(2,2)) t(k,n) ON k USING LIST(n) AS a, LIST(n) AS b", 1)]
    [Arguments("PIVOT (VALUES (1,1),(1,1),(2,2)) t(k,n) ON k USING SUM(n)", 1)]
    [Arguments("PIVOT (VALUES (1),(2)) t(k) ON k IN (1,2,3,4)", 1)]
    [Arguments("SELECT x FROM range(8) a(x) JOIN (VALUES (0),(0),(NULL)) b(y) ON a.x = b.y", 2)]
    [Arguments("SELECT x FROM range(8) a(x) SEMI JOIN (VALUES (0),(1),(0)) b(y) ON a.x = b.y", 2)]
    [Arguments("SELECT x FROM range(8) a(x) ANTI JOIN (VALUES (0),(1),(1)) b(y) ON a.x = b.y", 6)]
    [Arguments("SELECT x FROM range(4) a(x) CROSS JOIN range(2) b(y)", 8)]
    [Arguments("SELECT x FROM range(4) a(x) POSITIONAL JOIN range(5) b(y)", 5)]
    [Arguments("SELECT x FROM range(4) a(x) ASOF JOIN range(2) b(y) ON a.x >= b.y", 4)]
    [Arguments("SELECT x FROM range(4) a(x) ASOF JOIN (VALUES (0),(NULL),(2)) b(y) ON a.x >= b.y", 4)]
    [Arguments("SELECT count(DISTINCT i%2) AS n, sum(DISTINCT i%2) AS s FROM range(12) t(i)", 1)]
    [Arguments("SELECT count(DISTINCT i) FILTER (WHERE i < 2) AS n FROM range(8) t(i)", 1)]
    [Arguments("SELECT count(DISTINCT v) AS n FROM (VALUES (1),(1),(NULL),(2),(2)) t(v)", 1)]
    [Arguments("SELECT list(DISTINCT i) AS xs FROM (VALUES (1),(2),(1)) t(i)", 1)]
    [Arguments("SELECT DISTINCT ON (i) i FROM range(3) t(i) ORDER BY i DESC LIMIT 1", 1)]
    [Arguments("SELECT median(i), mad(i), quantile_cont(i,0.5) FROM (VALUES (1),(NULL),(2)) t(i)", 1)]
    [Arguments("SELECT first(i ORDER BY i DESC), last(i ORDER BY i) FROM (VALUES (1),(2),(3)) t(i)", 1)]
    [Arguments("SELECT reservoir_quantile(i,0.5,2) AS n FROM range(50) t(i)", 1)]
    [Arguments("SELECT lttb(x,y,3 ORDER BY x) AS pts FROM (VALUES (1,2),(2,NULL),(3,4)) t(x,y)", 1)]
    [Arguments("SELECT mode(v) AS m, entropy(v) AS e, histogram(v) AS h FROM (VALUES (1),(2),(2),(NULL)) t(v)", 1)]
    [Arguments("SELECT mode(v ORDER BY v DESC) AS m FROM (VALUES (1),(2),(2)) t(v)", 1)]
    [Arguments("SELECT histogram(DISTINCT v) AS h, entropy(DISTINCT v) AS e, mode(DISTINCT v) AS m FROM (VALUES (1),(2),(2)) t(v)", 1)]
    [Arguments("SELECT histogram(v,[1,1,2]) AS h FROM (VALUES (1),(2),(2)) t(v)", 1)]
    [Arguments("SELECT histogram_exact(v,[1]) AS h FROM (VALUES (1),(2),(3)) t(v)", 1)]
    [Arguments("SELECT weighted_avg(i,i), regr_count(i,i), arg_max(i,i) FROM range(8) t(i)", 1)]
    [Arguments("SELECT weighted_avg(v,w ORDER BY w) FROM (VALUES (1,1),(2,NULL),(1,2)) t(v,w)", 1)]
    [Arguments("SELECT arg_max(i,i,2), arg_min(i,i,2) FROM range(12) t(i)", 1)]
    [Arguments("SELECT arg_min(DISTINCT v,w), weighted_avg(DISTINCT v,w), regr_count(DISTINCT v,w) FROM (VALUES (1,1),(1,2),(1,1),(2,NULL)) t(v,w)", 1)]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT 0 UNION ALL SELECT n+1 FROM t WHERE n < 8) SELECT n FROM t", 9)]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT i FROM range(2) r(i) UNION SELECT n FROM t) SELECT n FROM t", 2)]
    [Arguments("WITH RECURSIVE t(k,v) USING KEY (k) AS (SELECT 0,0 UNION ALL SELECT k,v+1 FROM t WHERE v < 4) TABLE t", 1)]
    [Arguments("WITH RECURSIVE t(k,v) USING KEY (k) AS (SELECT i,0 FROM range(2) r(i) UNION SELECT k,v+1 FROM t WHERE v < 3) TABLE t", 2)]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n+1 FROM b WHERE n < 3), b(n) AS (SELECT 0 UNION ALL SELECT n+1 FROM a WHERE n < 3) SELECT n FROM a", 4)]
    [Arguments(MutualKeys, 1)]
    [Arguments("SELECT approx_quantile(v,0.5) AS q FROM (VALUES (1),(2),(3)) t(v)", 1)]
    public async Task ReusesKeys(string sql, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Only new keys cause a full set to fail, including after partial streaming.</summary>
    /// <param name="sql">Query that retains a third key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT i FROM range(3) t(i)")]
    [Arguments("SELECT DISTINCT ON (i) i FROM range(3) t(i) ORDER BY i DESC LIMIT 3")]
    [Arguments("SELECT i FROM range(2) t(i) UNION SELECT 2 AS i")]
    [Arguments("SELECT i FROM range(2) t(i) EXCEPT SELECT 2 AS i")]
    [Arguments("SELECT 0 AS i INTERSECT SELECT i FROM range(3) t(i)")]
    [Arguments("SELECT 0 AS i INTERSECT ALL SELECT i FROM range(3) t(i)")]
    [Arguments("SELECT 0 AS i EXCEPT ALL SELECT i FROM range(3) t(i)")]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT i FROM range(3) r(i) UNION ALL SELECT n FROM t WHERE n < 0) SELECT n FROM t")]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT 0 UNION SELECT n+1 FROM t WHERE n < 2) SELECT n FROM t")]
    [Arguments("WITH RECURSIVE t(k,v) USING KEY (k) AS (SELECT 0,0 UNION SELECT k+1,v+1 FROM t WHERE v < 2) TABLE t")]
    [Arguments("WITH RECURSIVE t(k,v) USING KEY (k) AS (SELECT 0,i FROM range(3) r(i) UNION ALL SELECT k,v FROM t WHERE v < 0) TABLE t")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n FROM b WHERE n < 0), b(n) AS (SELECT i FROM range(2) r(i) UNION ALL SELECT n FROM a WHERE n < 0) SELECT n FROM a")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 0 UNION SELECT n+1 FROM b WHERE n < 2), b(n) AS (SELECT 0 UNION SELECT n+1 FROM a WHERE n < 2) SELECT n FROM a")]
    public async Task RejectsNewKeys(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var query = db.Current.QuerySql(sql, default);
        var error = await Assert.That(async () => await query.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(Setting);
    }

    /// <summary>A direct series count uses arithmetic without storing distinct values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeriesCount()
    {
        const long expected = 3;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        var row = await db.Current.QuerySql("SELECT count(DISTINCT i) AS n FROM range(3) t(i)", default).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }

    /// <summary>Candidate limits apply before admission and each enumeration owns its history.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveReplay()
    {
        const string sql = "WITH RECURSIVE t(n) AS (VALUES (1),(2),(2),(3) UNION SELECT n FROM t WHERE n < 0) SELECT n FROM t";
        const int unique = 3;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        _ = await db.ExecuteSqlAsync("SET recursive_max_rows = 2", default);
        var limited = db.Current.QuerySql(sql, default);
        _ = await db.ExecuteSqlAsync("RESET recursive_max_rows", default);
        var bounded = db.Current.QuerySql(sql, default);
        _ = await db.ExecuteSqlAsync(Reset, default);
        var candidates = await Assert.That(async () => await limited.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(candidates!.Message).Contains("recursive_max_rows");
        var history = await Assert.That(async () => await bounded.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(history!.Message).Contains(Setting);
        await Assert.That(async () => await bounded.CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(unique);
    }

    /// <summary>Retained set keys use the aligned collation rather than raw input text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedKeys()
    {
        const string sql = "SELECT 'É' COLLATE nocase.noaccent AS v UNION BY NAME SELECT 'e' COLLATE noaccent.nocase AS v";
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET buffer_max_rows = 1", default);
        await Assert.That(await db.Current.QuerySql(sql, default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Rejects an invalid cap without losing the existing setting.</summary>
    /// <param name="sql">Invalid configuration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SET buffer_max_rows = 0")]
    [Arguments("SET buffer_max_rows = 2147483648")]
    public async Task InvalidLimit(string sql)
    {
        const int configured = 2;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Configure, default);
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, default)).Throws<FormatException>();
        var row = await db.Current.QuerySql(Inspect, default).SingleAsync();
        await Assert.That(row[Capacity]).IsEqualTo(configured);
    }
}
