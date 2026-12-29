// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks joins that move their build input to temporary storage under a finite budget.</summary>
public sealed class SqlPackedJoinTests
{
    /// <summary>Budget that forces the generated build input to temporary storage.</summary>
    private const int Budget = 65_536;

    /// <summary>Budget that keeps the generated build input in memory.</summary>
    private const int Large = 16_777_216;

    /// <summary>Plan field of the join operator.</summary>
    private const string Field = "join";

    /// <summary>Join returning matching pairs only.</summary>
    private const string Inner = "INNER";

    /// <summary>Plan value of an equality join.</summary>
    private const string KeyPlan = "packed key join";

    /// <summary>Plan value of a general condition.</summary>
    private const string PredicatePlan = "packed predicate join";

    /// <summary>Probe input with null, repeated and unmatched keys.</summary>
    private const string Probe = "(SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 90 END AS k, 'g' || CAST(i % 3 AS VARCHAR) AS g, i AS s FROM range(120) t(i)) a";

    /// <summary>Build input with null, repeated and unmatched keys.</summary>
    private const string Build =
        "(SELECT CASE WHEN i % 13 = 0 THEN NULL ELSE (i * 7) % 110 END AS k, 'g' || CAST(i % 4 AS VARCHAR) AS g, CAST(i * 0.1 AS DOUBLE) AS v FROM range(260) t(i)) b";

    /// <summary>Selected columns of joins that return both inputs.</summary>
    private const string Pairs = "a.s AS s, a.k AS ak, b.k AS bk, b.v AS v";

    /// <summary>Repeated composite and numeric values carried through a join.</summary>
    private const string TypedBuild = "(SELECT i % 9 AS k, [i % 3, NULL] AS l, {'x': i % 5} AS r, CAST(i % 7 AS DECIMAL(10,2)) AS d, "
        + "CASE WHEN i % 2 = 0 THEN CAST('NaN' AS DOUBLE) ELSE CAST(i AS DOUBLE) END AS f FROM range(240) t(i)) b";

    /// <summary>Sort and grouping replay both sides of a spilled outer join.</summary>
    /// <param name="sql">Query to compare with the unlimited engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"SELECT {Pairs} FROM {Probe} FULL JOIN {Build} ON a.k = b.k ORDER BY b.g, a.s DESC NULLS LAST")]
    [Arguments($"SELECT a.g AS ag, b.g AS bg, COUNT(*) AS n, FIRST(a.s) AS s, LAST(b.v) AS v FROM {Probe} FULL JOIN {Build} ON a.k = b.k GROUP BY a.g, b.g")]
    [Arguments($"SELECT a.i AS x, b.l AS l, b.r AS y, b.d AS d, b.f AS f FROM range(10) a(i) LEFT JOIN {TypedBuild} ON a.i = b.k ORDER BY b.f, b.d, b.l, b.r")]
    [Arguments($"SELECT b.l AS l, b.r AS r, b.d AS d, b.f AS f, COUNT(*) AS n FROM range(10) a(i) LEFT JOIN {TypedBuild} ON a.i = b.k GROUP BY b.l, b.r, b.d, b.f")]
    [Arguments("SELECT a.i AS x, b.i AS y, c.t AS z FROM range(90) a(i) JOIN (SELECT i, 't' || CAST(i AS VARCHAR) AS t FROM range(300) t(i)) c ON a.i = c.i "
        + "LEFT JOIN (SELECT i * 2 AS i, 'u' AS u FROM range(300) t(i)) b ON b.i = a.i ORDER BY c.t")]
    [Arguments("SELECT a.i AS x, b.i AS y FROM range(500) a(i) JOIN range(500) b(i) ON a.i = b.i ORDER BY a.i DESC")]
    public async Task JoinedSpill(string sql)
    {
        await SqlSpillFixture.AssertEquivalentAsync(new(), sql, Budget, true);
        await SqlSpillFixture.AssertFailsAsync(new(), sql, (1, long.MaxValue), "query_memory_bytes");
    }

    /// <summary>A join frame cannot substitute a scalar for a row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinedFrameRejectsScalar()
    {
        var encoded = SqlSortEntryCodec.Encode(new(0, [], new SqlJoinPair(1, null)));
        await Assert.That(() => SqlSortEntryCodec.Decode(encoded)).Throws<InvalidDataException>();
    }

    /// <summary>Every join kind keeps the row engine's order, nulls, duplicates and DOUBLE bits.</summary>
    /// <param name="kind">Join kind.</param>
    /// <param name="condition">Join constraint.</param>
    /// <param name="plan">Expected operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("LEFT JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("RIGHT JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("FULL JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("SEMI JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("ANTI JOIN", "ON a.k = b.k", KeyPlan)]
    [Arguments("FULL JOIN", "ON a.k IS NOT DISTINCT FROM b.k", KeyPlan)]
    [Arguments("ANTI JOIN", "ON a.k IS NOT DISTINCT FROM b.k", KeyPlan)]
    [Arguments("JOIN", "USING (k, g)", KeyPlan)]
    [Arguments("FULL JOIN", "USING (k, g)", KeyPlan)]
    [Arguments("SEMI JOIN", "USING (k, g)", KeyPlan)]
    [Arguments("ANTI JOIN", "USING (k)", KeyPlan)]
    [Arguments("JOIN", "ON a.k = b.k AND a.g = b.g", PredicatePlan)]
    [Arguments("LEFT JOIN", "ON a.k < b.k AND a.g = b.g", PredicatePlan)]
    [Arguments("RIGHT JOIN", "ON a.k + 100 < b.k AND a.g = b.g", PredicatePlan)]
    [Arguments("FULL JOIN", "ON a.k > 200 AND b.k > 100", PredicatePlan)]
    [Arguments("SEMI JOIN", "ON a.k + 60 < b.k", PredicatePlan)]
    [Arguments("ANTI JOIN", "ON a.k + 60 < b.k", PredicatePlan)]
    public async Task JoinKindsMatchRows(string kind, string condition, string plan)
    {
        var projection = kind is "SEMI JOIN" or "ANTI JOIN" ? "a.s AS s" : Pairs;
        if (condition.StartsWith("USING", StringComparison.Ordinal) && projection == Pairs)
        {
            projection = "k, g, a.s AS s, b.v AS v";
        }

        var sql = $"SELECT {projection} FROM {Probe} {kind} {Build} {condition}";
        var database = new Database();
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", Field)).IsEqualTo("row");
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, Budget, Field)).IsEqualTo(plan);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, true);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Large, false);
    }

    /// <summary>A build input that no table or projection describes keeps its columns under a budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummariesJoinAsBuildInput()
    {
        const string sql = "SELECT k.v AS v, s.column_type AS t, s.max AS m FROM (VALUES ('i'), ('g'), ('x')) k(v) "
            + "LEFT JOIN (SUMMARIZE SELECT i, 'g' || CAST(i AS VARCHAR) AS g FROM range(9) t(i)) s ON k.v = s.column_name";
        var database = new Database();
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, Large, Field)).IsEqualTo(KeyPlan);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, Large, false);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('|', Array.ConvertAll(rows, static row => $"{row["v"]},{row["t"]},{row["m"]}"))).IsEqualTo("i,BIGINT,8|g,VARCHAR,g8|x,,");
    }

    /// <summary>Other key types, chained inputs and condition subqueries keep their comparison rules.</summary>
    /// <param name="sql">Join query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a.x AS x, b.y AS y FROM (SELECT CAST(i AS HUGEINT) * 100000000000000000000 AS x FROM range(90) t(i)) a "
        + "JOIN (SELECT CAST(i % 80 AS HUGEINT) * 100000000000000000000 AS y FROM range(300) t(i)) b ON a.x = b.y")]
    [Arguments("SELECT a.x AS x, b.y AS y FROM (SELECT CAST(i AS DECIMAL(12,2)) AS x FROM range(90) t(i)) a "
        + "FULL JOIN (SELECT CAST(i % 120 AS DECIMAL(10,3)) AS y FROM range(300) t(i)) b ON a.x = b.y")]
    [Arguments("SELECT a.x AS x, b.y AS y FROM (SELECT CAST(i AS DOUBLE) / 4 AS x FROM range(90) t(i)) a "
        + "FULL JOIN (SELECT CAST(i % 120 AS DOUBLE) / 4 AS y FROM range(300) t(i)) b ON a.x = b.y")]
    [Arguments("SELECT a.x AS x, b.y AS y FROM (SELECT 'K' || CAST(i AS VARCHAR) COLLATE NOCASE AS x FROM range(90) t(i)) a "
        + "FULL JOIN (SELECT 'k' || CAST(i % 120 AS VARCHAR) AS y FROM range(300) t(i)) b ON a.x = b.y")]
    [Arguments("SELECT a.i AS x, b.i AS y, c.t AS z FROM range(90) a(i) JOIN (SELECT i, 't' || CAST(i AS VARCHAR) AS t FROM range(300) t(i)) c ON a.i = c.i "
        + "LEFT JOIN (SELECT i * 2 AS i, 'u' AS u FROM range(300) t(i)) b ON b.i = a.i")]
    [Arguments("SELECT a.i AS x, b.i AS y FROM range(6) a(i) LEFT JOIN range(400) b(i) ON a.i = b.i AND EXISTS (SELECT 1 FROM range(5) q(z) WHERE q.z = b.i)")]
    [Arguments("SELECT a.i AS x, b.i AS y FROM range(6) a(i) LEFT JOIN range(400) b(i) ON a.i = b.i AND EXISTS (SELECT 1 FROM range(5) q(z) WHERE q.z = a.i)")]
    [Arguments("SELECT a.i AS x, b.i AS y FROM range(3) a(i) CROSS JOIN range(400) b(i)")]
    [Arguments("SELECT a.x AS x, b.y AS y FROM (VALUES (1)) a(x) RIGHT JOIN (SELECT CAST(NULL AS VARCHAR) AS y, REPEAT('n', 40) AS p FROM range(150) t(i)) b ON a.x = b.y")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TypedAndChainedInputsMatchRows(string sql) => SqlSpillFixture.AssertEquivalentAsync(new(), sql, Budget, true);

    /// <summary>One key shared by every row neither loses duplicates nor repartitions.</summary>
    /// <param name="workers">Integer worker override, which must not select another general operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(4)]
    public async Task SkewedTextKeysKeepMultiplicity(int workers)
    {
        var previous = SqlIntegerJoin.WorkerLimit;
        SqlIntegerJoin.WorkerLimit = workers;
        try
        {
            const string sql = "SELECT COUNT(*) AS n, SUM(b.v) AS total FROM (VALUES ('x'),('x')) a(k) JOIN (SELECT 'x' AS k, CAST(i * 0.1 AS DOUBLE) AS v FROM range(700) t(i)) b ON a.k = b.k";
            await SqlSpillFixture.AssertEquivalentAsync(new(), sql, Budget, true);
            const string canonical = "SELECT COUNT(*) AS n FROM (VALUES ('1'),('1')) a(x) FULL JOIN (VALUES ('1'),('1'),('1')) b(y) ON a.x=b.y";
            var row = await new Database().Current.QuerySql(canonical, CancellationToken.None).SingleAsync();
            const long canonicalMatches = 6;
            await Assert.That(row["n"]).IsEqualTo(canonicalMatches);
        }
        finally
        {
            SqlIntegerJoin.WorkerLimit = previous;
        }
    }

    /// <summary>Virtual source fields remain available after the build input is stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VirtualFieldsSurviveStorage()
    {
        const int budget = 262_144;
        const int count = 90;
        var items = string.Join(',', Enumerable.Range(0, count));
        var sql = $"SELECT a.i AS x, b.value AS v, b.rowid AS r FROM range(4) a(i) LEFT JOIN json_each('[{items}]') b ON a.i = b.rowid";
        var database = new Database();
        await Assert.That(await SqlSpillFixture.PlanAsync(database, sql, budget, Field)).IsEqualTo(KeyPlan);
        await SqlSpillFixture.AssertEquivalentAsync(database, sql, budget, true);
    }

    /// <summary>Row limits count build rows, or distinct keys when only a match is needed.</summary>
    /// <param name="tail">Join under a limit of 100 rows.</param>
    /// <param name="fails">Whether the build input exceeds the limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("JOIN (SELECT i % 50 AS k, i AS v FROM range(300) t(i)) b USING (k)", true)]
    [Arguments("RIGHT JOIN (SELECT CASE WHEN i < 0 THEN 1 END AS k, i AS v FROM range(300) t(i)) b USING (k)", true)]
    [Arguments("JOIN (SELECT i % 50 AS k, i AS v FROM range(300) t(i)) b ON a.k < b.k", true)]
    [Arguments("SEMI JOIN (SELECT i % 150 AS k, REPEAT('x', 40) AS v FROM range(300) t(i)) b USING (k)", true)]
    [Arguments("SEMI JOIN (SELECT i % 50 AS k, REPEAT('x', 40) AS v FROM range(300) t(i)) b USING (k)", false)]
    public async Task BufferLimitMatchesRows(string tail, bool fails)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET buffer_max_rows = 100", CancellationToken.None);
        var sql = $"SELECT a.k AS x FROM (VALUES (1),(2)) a(k) {tail}";
        if (!fails)
        {
            await SqlSpillFixture.AssertEquivalentAsync(database, sql, Budget, true);
            return;
        }

        const string setting = "buffer_max_rows";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        await SqlSpillFixture.AssertFailsAsync(database, sql, (Budget, long.MaxValue), setting);
    }

    /// <summary>Quota, workspace and row size failures name the setting and release the join.</summary>
    /// <param name="condition">Join condition.</param>
    /// <param name="memory">Memory budget.</param>
    /// <param name="disk">Temporary disk budget.</param>
    /// <param name="setting">Expected setting.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a.k = b.k", Budget, 24L, "query_spill_bytes")]
    [Arguments("a.k < b.k", Budget, 24L, "query_spill_bytes")]
    [Arguments("a.k = b.k", 1_024, long.MaxValue, "query_memory_bytes")]
    [Arguments("a.k < b.k", 1_024, long.MaxValue, "query_memory_bytes")]
    public async Task ResourceFailuresReleaseTheJoin(string condition, int memory, long disk, string setting)
    {
        var sql = $"SELECT {Pairs} FROM {Probe} FULL JOIN {Build} ON {condition}";
        await SqlSpillFixture.AssertFailsAsync(new(), sql, (memory, disk), setting);
    }

    /// <summary>Early disposal and cancellation release stored rows after the first pair.</summary>
    /// <param name="condition">Join condition.</param>
    /// <param name="cancel">Whether to cancel before the next pair.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a.k = b.k", false)]
    [Arguments("a.k = b.k", true)]
    [Arguments("a.k < b.k", false)]
    [Arguments("a.k < b.k", true)]
    [Arguments("a.k = b.k ORDER BY b.g, a.s", true)]
    public async Task EarlyExitReleasesTheJoin(string condition, bool cancel)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", CancellationToken.None);
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var source = new CancellationTokenSource();
        await using (var reader = database.Current.QuerySql($"SELECT {Pairs} FROM {Probe} JOIN {Build} ON {condition}", source.Token).GetAsyncEnumerator(source.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
            if (cancel)
            {
                await source.CancelAsync();
                await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await SqlSpillFixture.ReleasedAsync(account);
        await Assert.That(Directory.Exists(account.SpillDirectory)).IsFalse();
    }

    /// <summary>The build input is disposed before the probe input is opened.</summary>
    /// <param name="budget">Statement memory.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Budget)]
    [Arguments(Large)]
    public async Task BuildInputClosesBeforeTheProbeOpens(int budget)
    {
        const int rows = 300;
        var closed = false;
        var ordered = false;
        using var account = new SqlQueryResources(budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        string[] names = ["k"];
        (string Left, string Right, string[] Shared, SqlJoinKeys Comparer) keys = ("k", "k", [], new([], false));
        var pairs = SqlPackedJoin.Execute(
            BuildRows(),
            names,
            build => SqlIndexedJoin.Execute(ProbeRows(), build, static row => ((Row)row)["k"]!, static row => row["k"]!, Inner, keys.Comparer, CancellationToken.None),
            resources => new SqlPackedKeyJoin(resources, ProbeRows(), names, keys, Inner),
            CancellationToken.None);
        await Assert.That(await pairs.CountAsync()).IsEqualTo(1);
        await Assert.That(ordered).IsTrue();
        await SqlSpillFixture.ReleasedAsync(account);

        async IAsyncEnumerable<Row> BuildRows()
        {
            try
            {
                for (var index = 0; index < rows; index++)
                {
                    await Task.Yield();
                    yield return Cell(index);
                }
            }
            finally
            {
                closed = true;
            }
        }

        async IAsyncEnumerable<object> ProbeRows()
        {
            ordered = closed;
            await Task.Yield();
            yield return Cell(1);
        }
    }

    /// <summary>Statement and reader cancellation both stop a join that has already returned a pair.</summary>
    /// <param name="budget">Statement memory, resident or spilled.</param>
    /// <param name="statement">Whether to cancel the statement instead of the reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Budget, true)]
    [Arguments(Budget, false)]
    [Arguments(Large, true)]
    [Arguments(Large, false)]
    public async Task EitherTokenCancelsTheJoin(int budget, bool statement)
    {
        using var account = new SqlQueryResources(budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var owner = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using (var reader = Repeated(owner.Token).GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await (statement ? owner : consumer).CancelAsync();
            await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A reader closed before its first read leaves the inputs and the account untouched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnreadJoinReservesNothing()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var reader = Repeated(CancellationToken.None).GetAsyncEnumerator(CancellationToken.None);
        await reader.DisposeAsync();
        await Assert.That(account.PeakMemoryReservedBytes).IsEqualTo(0L);
        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A match map that no longer fits fails before the first pair.</summary>
    /// <param name="keyed">Whether to use the equality operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task MatchMapReportsTheMemoryLimit(bool keyed)
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        long blocked = 0;
        var probe = AsyncEnumerable.Empty<object>();
        string[] names = ["k"];
        ISqlJoinStore store = keyed
            ? new SqlPackedKeyJoin(account, probe, names, ("k", "k", [], new([], false)), "RIGHT")
            : new SqlPackedPredicateJoin(account, probe, names, new(static _ => true, null, null), "RIGHT");
        using (store)
        {
            var error = await Assert.That(async () => await store.BuildAsync(Rows(), CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("query_memory_bytes");
        }

        account.Release(blocked);
        await SqlSpillFixture.ReleasedAsync(account);

        async IAsyncEnumerable<Row> Rows()
        {
            yield return Cell(null);
            await Task.Yield();
            blocked = Budget - account.MemoryReservedBytes;
            _ = account.TryReserve(blocked);
        }
    }

    /// <summary>Unequal keys with one hash stay separate for matches, preserved rows and distinct counting.</summary>
    /// <param name="kind">Join kind.</param>
    /// <param name="count">Expected pairs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Inner, 1)]
    [Arguments("FULL", 3)]
    [Arguments("SEMI", 1)]
    [Arguments("ANTI", 1)]
    public async Task CollidingHashesCompareKeys(string kind, int count)
    {
        const long first = 1;
        const long second = 1L << 32;
        const long third = 7;
        await Assert.That(SqlJoinKeys.Hash(first)).IsEqualTo(SqlJoinKeys.Hash(second));
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        var probe = new object[] { Cell(second), Cell(third) }.ToAsyncEnumerable();
        using (var store = new SqlPackedKeyJoin(account, probe, ["k"], ("k", "k", [], new([], false)), kind))
        {
            await store.BuildAsync(new Row[] { Cell(first), Cell(second) }.ToAsyncEnumerable(), CancellationToken.None);
            var pairs = await store.ProbeAsync(CancellationToken.None).ToArrayAsync();
            await Assert.That(pairs.Length).IsEqualTo(count);
            await Assert.That(((Row?)pairs[0].Left)?["k"]).IsEqualTo(kind == "ANTI" ? third : second);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Joins one probe row to many build rows with the same key.</summary>
    /// <param name="statement">Statement cancellation.</param>
    /// <returns>Unread join.</returns>
    private static IAsyncEnumerable<SqlJoinPair> Repeated(CancellationToken statement)
    {
        const int count = 300;
        string[] names = ["k"];
        var build = new Row[count];
        Array.Fill(build, Cell(1));
        var probe = new object[] { Cell(1) }.ToAsyncEnumerable();
        (string Left, string Right, string[] Shared, SqlJoinKeys Comparer) keys = ("k", "k", [], new([], false));
        return SqlPackedJoin.Execute(
            build.ToAsyncEnumerable(),
            names,
            rows => SqlIndexedJoin.Execute(probe, rows, static row => ((Row)row)["k"]!, static row => row["k"]!, Inner, keys.Comparer, CancellationToken.None),
            resources => new SqlPackedKeyJoin(resources, probe, names, keys, Inner),
            statement);
    }

    /// <summary>Creates a one-column row.</summary>
    /// <param name="key">Value.</param>
    /// <returns>Row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Cell(object? key) => new(StringComparer.OrdinalIgnoreCase) { ["k"] = key };
}
