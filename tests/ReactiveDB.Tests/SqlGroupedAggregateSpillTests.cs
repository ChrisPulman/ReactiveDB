// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks grouped replay, bounded skew handling and failure cleanup.</summary>
public sealed class SqlGroupedAggregateSpillTests
{
    /// <summary>Finite budget that forces several deferred passes.</summary>
    private const int MemoryBytes = 262_144;

    /// <summary>Grouping cardinality, deliberately larger than a resident pass.</summary>
    private const int Keys = 96;

    /// <summary>Input repetitions with the same keys spread across packed block boundaries.</summary>
    private const int Repetitions = 4;

    /// <summary>Disk allowance for differential tests.</summary>
    private const long SpillBudget = 64_000_000;

    /// <summary>Disk allowance for resource tests.</summary>
    private const long SmallSpillBudget = 1_000_000;

    /// <summary>Frequency of null grouping keys.</summary>
    private const int NullKeyInterval = 7;

    /// <summary>Frequency of null aggregate arguments.</summary>
    private const int ValueNullInterval = 11;

    /// <summary>Stride that shuffles the grouping keys.</summary>
    private const int KeyStride = 17;

    /// <summary>Offset that produces both signs in the input.</summary>
    private const long ValueOffset = 91L;

    /// <summary>First fractional value.</summary>
    private const double PositiveFraction = 0.1;

    /// <summary>Second fractional value.</summary>
    private const double NegativeFraction = -0.1;

    /// <summary>Third fractional value.</summary>
    private const double FinalFraction = 0.3;

    /// <summary>Length of the repeating floating sequence.</summary>
    private const int FractionInterval = 3;

    /// <summary>Maximum group count for row-limit evidence.</summary>
    private const int GroupRowLimit = 2;

    /// <summary>Budget that admits a narrow group state before a larger row arrives.</summary>
    private const int NarrowStateBudget = 15_500;

    /// <summary>Width of the growing aggregate endpoint.</summary>
    private const int EndpointWidth = 16;

    /// <summary>Input ordinal field.</summary>
    private const string PositionColumn = "position";

    /// <summary>Second grouping field.</summary>
    private const string LabelColumn = "label";

    /// <summary>Projection for group-count checks.</summary>
    private const string CountProjection = "k, label, COUNT(*) AS n";

    /// <summary>Projection combining several fixed-size aggregate states.</summary>
    private const string DetailedProjection = "k, label, COUNT(*) AS n, COUNT(v) AS present, SUM(v) AS total, AVG(v) AS mean, MIN(v) AS lo, MAX(v) AS hi, FIRST(d) AS first, LAST(d) AS last";

    /// <summary>SQL lowered scalar and vector plans use the same spill semantics as the ordinary row plan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LoweredSqlMatchesUnboundedRowEngine()
    {
        var database = await SqlVectorizedFixture.CreateAsync(Keys * Repetitions);
        const string Sql = "SELECT k, g, COUNT(*) AS n, SUM(a) FILTER (WHERE a > 0) AS total, AVG(d) AS mean, MIN(s) AS label "
            + "FROM t WHERE a IS NULL OR a < 40 GROUP BY k,g HAVING COUNT(*) > 1";
        var expected = await SqlVectorizedFixture.RunAsync(database, Sql, false, VectorExecution.Vector);
        await Assert.That(expected).IsNotEqualTo("!InvalidOperationException");
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {MemoryBytes}", default);
        await Assert.That(await SqlVectorizedFixture.RunAsync(database, Sql, false, VectorExecution.Vector)).IsEqualTo(expected);
        await Assert.That(await SqlVectorizedFixture.RunAsync(database, Sql, true, VectorExecution.Scalar)).IsEqualTo(expected);
        await Assert.That(await SqlVectorizedFixture.RunAsync(database, Sql, true, VectorExecution.Vector)).IsEqualTo(expected);
    }

    /// <summary>Deferred groups retain the ordering of the original aggregate argument.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedExtremaSpill()
    {
        const string projection = "k, label, min(word COLLATE nocase) AS lo, max(word COLLATE nocase) AS hi";
        using var resources = new SqlQueryResources(MemoryBytes, SpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var rows = await Aggregate(projection).ReduceAsync(Input(), null, SqlComparison.Values, default);
            foreach (var row in rows)
            {
                await Assert.That(row["lo"]).IsEqualTo("a");
                await Assert.That(row["hi"]).IsEqualTo("B");
            }
        }

        await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
        await Clean(resources);
    }

    /// <summary>Filtered nullable composite keys, statistics, HAVING and first-appearance ordering match the row engine.</summary>
    /// <param name="filtered">Whether to exclude some input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompositeGroupsMatchRowEngine(bool filtered)
    {
        Func<Row, bool?>? filter = filtered ? static row => (int)row[PositionColumn]! % FractionInterval != 0 : null;
        var expected = await Aggregate(DetailedProjection, "COUNT(*) > 1").ReduceAsync(Input(), filter, SqlComparison.Values, default);
        using var resources = new SqlQueryResources(MemoryBytes, SpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var actual = await Aggregate(DetailedProjection, "COUNT(*) > 1").ReduceAsync(Input(), filter, SqlComparison.Values, default);
            await Assert.That(actual.Count).IsEqualTo(expected.Count);
            await Assert.That(RowsHaveEqualValues(actual, expected)).IsTrue();
        }

        await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That(resources.PeakMemoryReservedBytes).IsLessThanOrEqualTo(MemoryBytes);
        await Clean(resources);
    }

    /// <summary>A skewed key keeps every row and preserves floating accumulation order across blocks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkewedFloatingGroupPreservesInputOrder()
    {
        const string Projection = "k, label, COUNT(*) AS n, SUM(d) AS total, AVG(d) AS mean, VAR_POP(v) AS variance";
        var expected = await Aggregate(Projection).ReduceAsync(Input(skewed: true), null, SqlComparison.Values, default);
        using var resources = new SqlQueryResources(MemoryBytes, SpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var actual = await Aggregate(Projection).ReduceAsync(Input(skewed: true), null, SqlComparison.Values, default);
            await Assert.That(RowsHaveEqualValues(actual, expected)).IsTrue();
            await Assert.That(actual.Count).IsEqualTo(1);
            await Assert.That(actual[0]["n"]).IsEqualTo((long)Keys * Repetitions);
        }

        await Clean(resources);
    }

    /// <summary>Grouping sets report the explicit unsupported limit for bounded queries.</summary>
    /// <param name="sets">Unsupported grouping alternatives.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("((i), ())")]
    [Arguments("(())")]
    public async Task GroupingSetsNameTheLimit(string sets)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"SET query_memory_bytes = {MemoryBytes}", default);
        var sql = $"SELECT COUNT(*) AS n FROM range(5) t(i) GROUP BY GROUPING SETS {sets}";
        var error = await Assert.That(async () => await db.Current.QuerySql(sql, default).AnyAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("Grouping sets");
    }

    /// <summary>Empty input produces no grouped output or spill file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputDoesNotCreateFiles()
    {
        using var resources = new SqlQueryResources(MemoryBytes, SmallSpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var rows = await Aggregate(CountProjection).ReduceAsync(Input(empty: true), null, SqlComparison.Values, default);
            await Assert.That(rows).IsEmpty();
        }

        await Assert.That(resources.SpillBytesWritten).IsEqualTo(0L);
        await Clean(resources);
    }

    /// <summary>Unsupported retained-input reductions identify both the aggregate and the configured limit.</summary>
    /// <param name="expression">Unsupported call.</param>
    /// <param name="operation">Expected operation name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIST(v)", "LIST")]
    [Arguments("COUNT(DISTINCT v)", "COUNT")]
    [Arguments("APPROX_COUNT_DISTINCT(v)", "APPROX_COUNT_DISTINCT")]
    [Arguments("FIRST(v ORDER BY d)", "FIRST")]
    public async Task UnsupportedAggregateNamesItsLimit(string expression, string operation)
    {
        using var resources = new SqlQueryResources(MemoryBytes, SmallSpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var error = await Assert.That(async () => await Aggregate($"k, {LabelColumn}, {expression} AS value")
                .ReduceAsync(Input(), null, SqlComparison.Values, default)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains(operation);
            await Assert.That(error.Message).Contains("query_memory_bytes");
        }

        await Clean(resources);
    }

    /// <summary>Memory and disk quota failures release all resources before the account is disposed.</summary>
    /// <param name="memory">Retained memory budget.</param>
    /// <param name="spill">Temporary disk budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(128L, 1_000_000L)]
    [Arguments(8192L, 1_000_000L)]
    [Arguments(MemoryBytes, 0L)]
    public async Task QuotaFailureCleansResources(long memory, long spill)
    {
        using var resources = new SqlQueryResources(memory, spill);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            await Assert.That(static async () => await Aggregate(CountProjection)
                .ReduceAsync(Input(), null, SqlComparison.Values, default)).Throws<InvalidOperationException>();
        }

        await Clean(resources);
    }

    /// <summary>A group whose fixed state cannot fit fails instead of endlessly deferring its first key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedStateFailsWithNamedLimit()
    {
        const int StateBudget = 32_768;
        using var resources = new SqlQueryResources(StateBudget, SmallSpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var error = await Assert.That(static async () => await Aggregate(DetailedProjection)
                .ReduceAsync(Input(), null, SqlComparison.Values, default)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("query_memory_bytes");
        }

        await Clean(resources);
    }

    /// <summary>Shared accounting denies a new grouped workspace when another operator has reserved it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedAccountCanDenyGroupingWorkspace()
    {
        using var resources = new SqlQueryResources(MemoryBytes, SmallSpillBudget);
        await Assert.That(resources.TryReserve(MemoryBytes)).IsTrue();
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var error = await Assert.That(static async () => await Aggregate(CountProjection).ReduceAsync(Input(), null, SqlComparison.Values, default))
                .Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("before buffering");
        }

        resources.Release(MemoryBytes);
        await Clean(resources);
    }

    /// <summary>Accounts for a later, larger endpoint when replaying an existing group.</summary>
    /// <param name="budget">Memory allowance.</param>
    /// <param name="fits">Whether the grown state will fit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(MemoryBytes, true)]
    [Arguments(NarrowStateBudget, false)]
    public async Task GroupStateGrowthUsesAccount(int budget, bool fits)
    {
        var endpoint = new string('x', EndpointWidth);
        Row[] rows =
        [
            new Dictionary<string, object?> { ["k"] = 1, [LabelColumn] = "k", ["v"] = "a" },
            new Dictionary<string, object?> { ["k"] = 1, [LabelColumn] = "k", ["v"] = endpoint },
        ];
        using var resources = new SqlQueryResources(budget, SmallSpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var aggregate = Aggregate("k, label, COUNT(*) AS n, LAST(v) AS tail");
            if (fits)
            {
                var result = await aggregate.ReduceAsync(rows.ToAsyncEnumerable(), null, SqlComparison.Values, default);
                await Assert.That(result[0]["tail"]).IsEqualTo(endpoint);
            }
            else
            {
                var error = await Assert.That(async () => await aggregate.ReduceAsync(rows.ToAsyncEnumerable(), null, SqlComparison.Values, default))
                    .Throws<InvalidOperationException>();
                await Assert.That(error!.Message).Contains("state exceeds query_memory_bytes");
            }
        }

        await Clean(resources);
    }

    /// <summary>Several narrow groups sharing a partition can all grow after admission.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrowdedPartitionDefersGrowingGroups()
    {
        const int budget = 65_536;
        const int groups = 32;
        const int width = 96;
        const long rowsPerGroup = 2;
        var endpoint = new string('x', width);
        var rows = new List<Row>();
        foreach (var value in new[] { "a", endpoint })
        {
            for (var key = 0; key < groups; key++)
            {
                rows.Add(new Dictionary<string, object?> { ["k"] = key, [LabelColumn] = "k", ["v"] = value });
            }
        }

        using var resources = new SqlQueryResources(budget, SmallSpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var aggregate = Aggregate("k, label, COUNT(*) AS n, LAST(v) AS tail");
            var result = await aggregate.ReduceAsync(rows.ToAsyncEnumerable(), null, SqlComparison.Values, default);
            await Assert.That(result.Count).IsEqualTo(groups);
            for (var key = 0; key < groups; key++)
            {
                await Assert.That(result[key]["k"]).IsEqualTo(key);
                await Assert.That(result[key]["n"]).IsEqualTo(rowsPerGroup);
                await Assert.That(result[key]["tail"]).IsEqualTo(endpoint);
            }
        }

        await Assert.That(resources.PeakMemoryReservedBytes).IsLessThanOrEqualTo(budget);
        await Clean(resources);
    }

    /// <summary>Cancellation after writing some partitions releases their files and reservations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationCleansResources()
    {
        using var resources = new SqlQueryResources(MemoryBytes, SmallSpillBudget);
        using var cancellation = new CancellationTokenSource();
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            await Assert.That(async () => await Aggregate(CountProjection)
                .ReduceAsync(Input(cancel: cancellation), null, SqlComparison.Values, cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Clean(resources);
    }

    /// <summary>The group row limit counts all passes rather than resetting for each partition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupLimitAppliesAcrossPartitions()
    {
        using var resources = new SqlQueryResources(MemoryBytes, SmallSpillBudget);
        using var limits = new SqlStatementLimits.Scope(new() { BufferRows = GroupRowLimit });
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            var error = await Assert.That(static async () => await Aggregate(CountProjection)
                .ReduceAsync(Input(), null, SqlComparison.Values, default)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("buffer_max_rows");
        }

        await Clean(resources);
    }

    /// <summary>Partition replay rejects grouped volatile expressions whose result depends on source order.</summary>
    /// <param name="sql">Grouped query with a volatile expression.</param>
    /// <param name="sequence">Whether the query needs a write transaction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i % 2 AS k, SUM(nextval('s')) AS n FROM range(5) t(i) GROUP BY k", true)]
    [Arguments("SELECT i % 2 AS k, SUM(RANDOM()) AS n FROM range(5) t(i) GROUP BY k", false)]
    [Arguments("SELECT i % 2 AS k, SUM(i) AS n FROM range(5) t(i) GROUP BY k HAVING RANDOM() >= 0", false)]
    public async Task VolatileGroupingNamesTheLimit(string sql, bool sequence)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s", default);
        _ = await db.ExecuteSqlAsync($"SET query_memory_bytes = {MemoryBytes}", default);
        var error = await Assert.That(async () => sequence
            ? (await db.ExecuteReturningAsync(sql, default)).Count
            : await db.Current.QuerySql(sql, default).CountAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("volatile expressions");
    }

    /// <summary>Consumer failures during ordered output release both aggregate and merge resources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OutputConsumerFailureCleansResources()
    {
        using var resources = new SqlQueryResources(MemoryBytes, SpillBudget);
        using (var account = new SqlStatementLimits.AccountScope(resources))
        {
            await Assert.That(static async () => await Aggregate(CountProjection)
                .ReduceAsync(Input(), null, SqlComparison.Values, default, static _ => throw new FormatException("consumer")))
                .Throws<FormatException>();
        }

        await Clean(resources);
    }

    /// <summary>Builds the ordinary aggregate binder used by both execution paths.</summary>
    /// <param name="projection">SQL select expressions.</param>
    /// <param name="having">Optional group predicate.</param>
    /// <returns>Bound grouped aggregate.</returns>
    private static SqlAggregate<Row> Aggregate(string projection, string having = "")
    {
        var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["word"] = static row => (int)row[PositionColumn]! < Keys ? "B" : "a",
            ["k"] = static row => row["k"],
            [LabelColumn] = static row => row[LabelColumn],
            ["v"] = static row => row["v"],
            ["d"] = static row => row["d"],
        };
        return new(SqlGrammar.Split(projection), "k, label", columns, string.Empty, having, SqlComparison.Values, null);
    }

    /// <summary>Produces nullable keys and values with repeat encounters in a different order.</summary>
    /// <param name="skewed">Whether every record belongs to the same key.</param>
    /// <param name="empty">Whether to produce no records.</param>
    /// <param name="cancel">Optional cancellation injected after files have been created.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Deterministic input rows.</returns>
    private static async IAsyncEnumerable<Row> Input(
        bool skewed = false,
        bool empty = false,
        CancellationTokenSource? cancel = null,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.Yield();
        var count = empty ? 0 : Keys * Repetitions;
        for (var position = 0; position < count; position++)
        {
            token.ThrowIfCancellationRequested();
            yield return CreateInputRow(position, skewed);
            if (position == Keys && cancel is not null)
            {
                await cancel.CancelAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Builds a row with deterministic nullable and signed values.</summary>
    /// <param name="position">Input ordinal.</param>
    /// <param name="skewed">Whether to use one key for all input.</param>
    /// <returns>Fixture row.</returns>
    private static Dictionary<string, object?> CreateInputRow(int position, bool skewed)
    {
        var key = skewed ? 0 : (position * KeyStride) % Keys;
        var decimalValue = (position % FractionInterval) switch
        {
            0 => PositiveFraction,
            1 => NegativeFraction,
            _ => FinalFraction,
        };
        var nullableKey = key % NullKeyInterval == 0 ? (int?)null : key;
        var label = skewed ? null : $"key-{key}";
        var value = position % ValueNullInterval == 0 ? (long?)null : position - ValueOffset;
        return new() { ["k"] = nullableKey, [LabelColumn] = label, ["v"] = value, ["d"] = decimalValue, [PositionColumn] = position };
    }

    /// <summary>Compares two result sequences in encounter order.</summary>
    /// <param name="actual">Spilled output rows.</param>
    /// <param name="expected">Reference output rows.</param>
    /// <returns>Whether all ordered values match.</returns>
    private static bool RowsHaveEqualValues(List<Dictionary<string, object?>> actual, List<Dictionary<string, object?>> expected)
    {
        if (actual.Count != expected.Count)
        {
            return false;
        }

        for (var rowIndex = 0; rowIndex < actual.Count; rowIndex++)
        {
            using var actualValues = actual[rowIndex].Values.GetEnumerator();
            using var expectedValues = expected[rowIndex].Values.GetEnumerator();
            while (actualValues.MoveNext())
            {
                if (!expectedValues.MoveNext() || !Equals(actualValues.Current, expectedValues.Current))
                {
                    return false;
                }
            }

            if (expectedValues.MoveNext())
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Verifies cleanup independently of account disposal.</summary>
    /// <param name="resources">Resource account.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Clean(SqlQueryResources resources)
    {
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
    }
}
