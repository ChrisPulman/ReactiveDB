// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using TUnit.Assertions.Enums;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Compares bounded DISTINCT and set execution with the unlimited row engine.</summary>
public sealed class SqlSetSpillTests
{
    /// <summary>Budget small enough to spill the key fixture.</summary>
    private const int KeyBudget = 4096;

    /// <summary>Clamps working memory without constraining the ordered sorter to an oversized input.</summary>
    private const int SortBudget = 16_384;

    /// <summary>Byte limit for collated keys with wider encoded values.</summary>
    private const int TextBudget = 8192;

    /// <summary>Workspace that also accommodates a cached projection per sort input.</summary>
    private const int CachedBudget = 32_768;

    /// <summary>Produces repeated keys with a nullable column and unsorted encounter order.</summary>
    private const string Left = "SELECT (i * 7) % 53 AS k, CASE WHEN i % 2 = 0 THEN NULL ELSE 5 END AS n FROM range(160) t(i)";

    /// <summary>Right operand with some overlapping keys and unequal multiplicities.</summary>
    private const string Right = "SELECT i % 37 AS x, CASE WHEN i % 2 = 0 THEN NULL ELSE 5 END AS y FROM range(143) t(i)";

    /// <summary>Metrics output field containing its value.</summary>
    private const string Value = "explain_value";

    /// <summary>All set forms preserve order, null equality and multiplicity under the byte budget.</summary>
    /// <param name="operation">Set syntax.</param>
    /// <param name="spills">Whether the set operator needs retained state.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", true)]
    [Arguments("UNION ALL", false)]
    [Arguments("EXCEPT", true)]
    [Arguments("EXCEPT ALL", true)]
    [Arguments("INTERSECT", true)]
    [Arguments("INTERSECT ALL", true)]
    public async Task SetFormsPreserveRows(string operation, bool spills)
    {
        var sql = $"{Left} {operation} {Right}";
        var expected = await Unlimited(sql);
        var db = new Database();
        await Limit(db, KeyBudget);
        var actual = await Read(db, sql);
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(await SpillBytes(db, sql) > 0).IsEqualTo(spills);
    }

    /// <summary>Distinct keys, ordered representatives and boundary peers match the row engine.</summary>
    /// <param name="sql">Distinct syntax and page.</param>
    /// <param name="budget">Byte limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT i % 53 AS k, i % 2 AS n FROM range(160) t(i) WHERE i <> 0", KeyBudget)]
    [Arguments("SELECT DISTINCT i % 53 AS k, i % 2 AS n FROM range(160) t(i) LIMIT 41 OFFSET 5", KeyBudget)]
    [Arguments("SELECT DISTINCT ON (i % 53) i % 53 AS k, i AS n FROM range(160) t(i) WHERE i <> 0 ORDER BY n DESC LIMIT 17 OFFSET 4", SortBudget)]
    [Arguments("SELECT DISTINCT ON (i % 53) i % 53 AS k, i % 2 AS n FROM range(70) t(i) ORDER BY n DESC FETCH FIRST 3 ROWS WITH TIES", SortBudget)]
    [Arguments("SELECT DISTINCT ON (i % 53) i % 53 AS k, i % 2 AS n FROM range(160) t(i) ORDER BY n DESC", SortBudget)]
    public async Task DistinctPreservesWinnersAndPage(string sql, int budget)
    {
        var expected = await Unlimited(sql);
        var db = new Database();
        await Limit(db, budget);
        await Assert.That(await Read(db, sql)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(await SpillBytes(db, sql)).IsGreaterThan(0L);
    }

    /// <summary>Spilled counts preserve case-insensitive equality and the original row spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SetByNameKeepsCollationAndSpelling()
    {
        const string sql = "SELECT (CASE WHEN i % 2 = 0 THEN 'Alpha' ELSE 'alpha' END) COLLATE NOCASE AS k, i % 69 AS n FROM range(190) t(i)"
            + " UNION BY NAME SELECT i % 89 AS n, 'ALPHA' COLLATE NOCASE AS k FROM range(155) r(i)";
        var expected = await Unlimited(sql);
        var db = new Database();
        await Limit(db, TextBudget);
        await Assert.That(await Read(db, sql)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(await SpillBytes(db, sql)).IsGreaterThan(0L);
    }

    /// <summary>Cached volatile output supplies the bound key and order without reevaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedDistinctCachesSequenceOutput()
    {
        const string sql = "SELECT DISTINCT nextval('s') AS k, i AS n FROM range(40) t(i) ORDER BY k DESC";
        var reference = new Database();
        var db = new Database();
        const string schema = "CREATE SEQUENCE s";
        _ = await reference.ExecuteSqlAsync(schema, default);
        _ = await db.ExecuteSqlAsync(schema, default);
        await Limit(db, CachedBudget);
        var expected = await reference.ExecuteReturningAsync(sql, default);
        var actual = await db.ExecuteReturningAsync(sql, default);
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < actual.Count; index++)
        {
            await Assert.That(actual[index]["k"]).IsEqualTo(expected[index]["k"]);
            await Assert.That(actual[index]["n"]).IsEqualTo(expected[index]["n"]);
        }
    }

    /// <summary>Writes packed blocks and can resume appending after a replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedBlocksReplayAfterAppend()
    {
        const int capacity = 128;
        const int count = 6;
        const int packedFileBytes = 180;
        using var account = new SqlQueryResources(KeyBudget, KeyBudget);
        using (var file = new SqlPackedSpill(account, capacity))
        {
            for (var index = 0; index < count; index++)
            {
                file.Append(new(index, [index], null), default);
            }

            await CheckReplay(file, count);
            await Assert.That(account.SpillBytesWritten).IsLessThan((long)packedFileBytes);
            await CheckReplay(file, count);
            file.Append(new(count, [count], null), default);
            await CheckReplay(file, count + 1);
            await Assert.That(() => file.Append(new(0, [new string('x', capacity)], null), default)).Throws<InvalidOperationException>();
        }

        await Assert.That(account.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
    }

    /// <summary>Memory, spill quota and row limit failures leave the connection reusable.</summary>
    /// <param name="setting">Setting to reduce.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("query_memory_bytes")]
    [Arguments("query_spill_bytes")]
    [Arguments("buffer_max_rows")]
    public async Task LimitFailureAllowsRetry(string setting)
    {
        var db = new Database();
        await Limit(db, KeyBudget);
        _ = await db.ExecuteSqlAsync($"SET {setting} = 1", default);
        const string sql = "SELECT DISTINCT i % 53 AS k, i % 2 AS n FROM range(160) t(i)";
        var error = await Assert.That(async () => await Read(db, sql)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        _ = await db.ExecuteSqlAsync($"RESET {setting}", default);
        await Assert.That(await Read(db, sql)).IsEquivalentTo(await Unlimited(sql), CollectionOrdering.Matching);
    }

    /// <summary>Quota failure during right-operand indexing disposes the input and releases the statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RightOperandQuotaFailureAllowsRetry()
    {
        const string sql = $"{Left} INTERSECT ALL {Right}";
        var db = new Database();
        await Limit(db, KeyBudget);
        _ = await db.ExecuteSqlAsync("SET query_spill_bytes = 1", default);
        var error = await Assert.That(async () => await Read(db, sql)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
        _ = await db.ExecuteSqlAsync("RESET query_spill_bytes", default);
        await Assert.That(await Read(db, sql)).IsEquivalentTo(await Unlimited(sql), CollectionOrdering.Matching);
    }

    /// <summary>Checks cleanup when a competing reservation denies key storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedAccountCanDenyKeyReservation()
    {
        using var account = new SqlQueryResources(KeyBudget, KeyBudget);
        await Assert.That(account.TryReserve(KeyBudget)).IsTrue();
        using var counts = new SqlSpillKeyCounts(account, SqlKeyComparer.Instance, default);
        var error = await Assert.That(() => counts.Set([1], SqlSpillKeyCounts.Missing, 1)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
    }

    /// <summary>Early limits avoid opening a spill run and disk failures name the quota.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedSpillQuotaAndZeroLimit()
    {
        var db = new Database();
        await Limit(db, SortBudget);
        _ = await db.ExecuteSqlAsync("SET query_spill_bytes = 64", default);
        const string ordered = "SELECT DISTINCT i AS k, i AS n FROM range(40) t(i) ORDER BY n DESC";
        await Assert.That(await Read(db, $"{ordered} LIMIT 0")).IsEmpty();
        var error = await Assert.That(async () => await Read(db, ordered)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
    }

    /// <summary>Links different binding and enumeration tokens for bounded row streams.</summary>
    /// <param name="sql">Query with spillable key state.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT i AS k FROM range(80) t(i)")]
    [Arguments("SELECT i AS k FROM range(80) t(i) UNION SELECT i AS k FROM range(40) s(i)")]
    public async Task BoundedKeysCombineCancellationTokens(string sql)
    {
        var db = new Database();
        await Limit(db, KeyBudget);
        using var bound = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var rows = db.Current.QuerySql(sql, bound.Token).GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await enumeration.CancelAsync();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Bound operators release their own linked tokens after natural completion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundOperatorsCompleteWithSeparateTokens()
    {
        using var bound = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        using var settings = new SqlStatementLimits.Scope(new() { QueryMemoryBytes = KeyBudget });
        using var resources = new SqlQueryResources(KeyBudget, KeyBudget);
        using var account = new SqlStatementLimits.AccountScope(resources);
        const string key = "k";
        Row[] input = [new Dictionary<string, object?> { [key] = 1 }];
        var source = input.ToAsyncEnumerable();
        var table = new SqlResult([key], source);
        var plan = new SqlSetPlan(table, table, table.Names, false, bound.Token);
        var columns = new Dictionary<string, Func<Row, object?>> { [key] = static row => row[key] };
        var distinct = new SqlDistinct<Row>([key], columns, [], static row => row, false);
        await Assert.That(await distinct.Run(source, null, (0, int.MaxValue, false), bound.Token).CountAsync(consumer.Token)).IsEqualTo(1);
        await Assert.That(await SqlBudgetedSet.Run(plan, table.Names, IntegerSetOperation.Union, bound.Token).CountAsync(consumer.Token)).IsEqualTo(1);
    }

    /// <summary>Repeated updates to a resident key preserve the remaining right count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResidentCountsAreUpdatedBeforeSpill()
    {
        const long expected = 3;
        const string sql = "SELECT 1 AS k FROM range(6) t(i) INTERSECT ALL SELECT 1 AS k FROM range(3) s(i)";
        var db = new Database();
        await Limit(db, KeyBudget);
        await Assert.That(await db.Current.QuerySql(sql, default).LongCountAsync()).IsEqualTo(expected);
    }

    /// <summary>Executes with vectorization disabled and the default unlimited budget.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Projected rows.</returns>
    private static async Task<(object? Key, object? Number)[]> Unlimited(string sql)
    {
        var previous = SqlVectorization.Enabled;
        SqlVectorization.Enabled = false;
        try
        {
            return await Read(new(), sql);
        }
        finally
        {
            SqlVectorization.Enabled = previous;
        }
    }

    /// <summary>Runs a query and captures encounter order.</summary>
    /// <param name="db">Database.</param>
    /// <param name="sql">Query text.</param>
    /// <returns>Projected pairs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<(object? Key, object? Number)[]> Read(Database db, string sql) =>
        db.Current.QuerySql(sql, default).Select(static row => (Key: row["k"], Number: row["n"])).ToArrayAsync().AsTask();

    /// <summary>Checks a packed stream's physical replay order.</summary>
    /// <param name="file">Spill file to read.</param>
    /// <param name="count">Expected number of rows.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckReplay(SqlPackedSpill file, int count)
    {
        long position = 0;
        foreach (var entry in file.Read(default))
        {
            await Assert.That(entry.Position).IsEqualTo(position);
            position++;
        }

        await Assert.That(position).IsEqualTo((long)count);
    }

    /// <summary>Configures a finite byte budget.</summary>
    /// <param name="db">Database.</param>
    /// <param name="bytes">Retained memory limit.</param>
    /// <returns>Setting completion.</returns>
    private static async Task Limit(Database db, int bytes) =>
        _ = await db.ExecuteSqlAsync($"SET query_memory_bytes = {bytes}", default);

    /// <summary>Reads statement spill traffic from EXPLAIN ANALYZE.</summary>
    /// <param name="db">Database.</param>
    /// <param name="sql">Query text.</param>
    /// <returns>Bytes written.</returns>
    private static async Task<long> SpillBytes(Database db, string sql)
    {
        var metric = await db.Current.QuerySql($"EXPLAIN ANALYZE {sql}", default)
            .SingleAsync(static row => Equals(row["explain_key"], "spill_bytes_written"));
        return long.Parse((string)metric[Value]!, System.Globalization.CultureInfo.InvariantCulture);
    }
}
