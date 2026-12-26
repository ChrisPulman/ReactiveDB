// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks EXT-05 application aggregate results and ownership through SQL.</summary>
public sealed class ApplicationAggregateTests
{
    /// <summary>Result column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Registered SQL name.</summary>
    private const string Function = "app_total";

    /// <summary>Divisor for triangular numbers.</summary>
    private const int Divisor = 2;

    /// <summary>Checks grouped, global, filtered and empty execution.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task GroupedGlobalFilteredAndEmptyResults()
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,2),(1,3),(2,7),(2,NULL)", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT k, app_total(n) AS total FROM t GROUP BY k ORDER BY k", CancellationToken.None).ToArrayAsync();
        const int groups = 2;
        const int first = 5;
        const int second = 7;
        const int combined = 12;
        const int filtered = 10;
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0][TotalColumn]).IsEqualTo(first);
        await Assert.That(rows[1][TotalColumn]).IsEqualTo(second);
        var global = await db.Current.QuerySql("SELECT app_total(n) AS total, app_total(n) FILTER (WHERE n > 2) AS filtered FROM t", CancellationToken.None).SingleAsync();
        await Assert.That(global[TotalColumn]).IsEqualTo(combined);
        await Assert.That(global["filtered"]).IsEqualTo(filtered);
        var empty = await db.Current.QuerySql("SELECT app_total(n) AS total FROM t WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(empty[TotalColumn]).IsEqualTo(0);
        await Assert.That(states.Count > 0).IsTrue();
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks declared null policies without confusing strict input skipping with result nulls.</summary>
    /// <param name="policy">Input null policy.</param>
    /// <param name="expected">Expected accumulated result.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(ScalarNullHandling.Strict, 0)]
    [Arguments(ScalarNullHandling.CalledOnNull, 100)]
    public async Task AllNullInputUsesDeclaredPolicy(ScalarNullHandling policy, int expected)
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states, policy: policy);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL)", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT app_total(n) AS total FROM t", CancellationToken.None).SingleAsync();
        await Assert.That(row[TotalColumn]).IsEqualTo(expected);
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks that failures in application callbacks release every successfully created state.</summary>
    /// <param name="phase">Callback that fails.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("factory")]
    [Arguments("null-factory")]
    [Arguments("accumulate")]
    [Arguments("merge")]
    [Arguments("finish")]
    [Arguments("dispose")]
    public async Task CallbackFailureDisposesCreatedStates(string phase)
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states, phase);
        var error = await Assert.That(async () => await db.Current.QuerySql("SELECT app_total(CAST(i AS INTEGER)) AS total FROM range(3073) r(i)", CancellationToken.None).ToArrayAsync())
            .Throws<InvalidOperationException>();
        await Assert.That(error!.Message.Contains("private", StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.InnerException).IsNull();
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks associative results and ownership across single and many partitions.</summary>
    /// <param name="partitionSize">Number of accepted inputs in a partition.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(7)]
    [Arguments(1024)]
    [Arguments(4096)]
    public async Task ResultsAreInvariantAcrossPartitions(int partitionSize)
    {
        const int count = 3073;
        var states = new List<AggregateState>();
        var merges = 0;
        var function = ApplicationAggregateFunction.Create(
            Function,
            ([typeof(int)], typeof(int)),
            () => NewState(states),
            static (state, values, _) => state.Total += (int)values[0]!,
            (target, source, _) =>
            {
                merges++;
                target.Total += source.Total;
            },
            static (state, _) => state.Total,
            (ScalarNullHandling.Strict, ScalarVolatility.Immutable));
        using (var aggregate = new ApplicationAggregateState(function, CancellationToken.None, partitionSize))
        {
            for (var i = 0; i < count; i++)
            {
                aggregate.Add([i]);
            }

            await Assert.That(aggregate.Finish()).IsEqualTo(count * (count - 1) / Divisor);
        }

        await Assert.That(merges > 0).IsEqualTo(partitionSize < count);
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks SQL invokes combine across complete partitions and a final partial partition.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SqlCombinesPartitionedGroups()
    {
        const int count = 3073;
        var states = new List<AggregateState>();
        var db = await CreateAsync(states);
        var row = await db.Current.QuerySql("SELECT app_total(CAST(i AS INTEGER)) AS total FROM range(3073) r(i)", CancellationToken.None).SingleAsync();
        await Assert.That(row[TotalColumn]).IsEqualTo(count * (count - 1) / Divisor);
        await Assert.That(states.Count > 1).IsTrue();
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks cleanup continues after a state disposal failure.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalFailureStillReleasesOtherStates()
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states, "dispose");
        await Assert.That(async () => await db.Current.QuerySql("SELECT i % 3 AS k, app_total(CAST(i AS INTEGER)) FROM range(30) r(i) GROUP BY i % 3", CancellationToken.None).ToArrayAsync())
            .Throws<InvalidOperationException>();
        await Assert.That(states.Count > 1).IsTrue();
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks cancellation during callbacks, including callbacks that also fail.</summary>
    /// <param name="throws">Whether accumulation also throws.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringAccumulationDisposesStates(bool throws)
    {
        var states = new List<AggregateState>();
        using var cancellation = new CancellationTokenSource();
        var receivedToken = false;
        var function = ApplicationAggregateFunction.Create(
            Function,
            ([typeof(int)], typeof(int)),
            () => NewState(states),
            (state, values, token) =>
            {
                receivedToken = token.CanBeCanceled;
                cancellation.Cancel();
                if (throws)
                {
                    throw new InvalidOperationException("private failure");
                }

                state.Total += (int)values[0]!;
            },
            static (target, source, _) => target.Total += source.Total,
            static (state, _) => state.Total,
            (ScalarNullHandling.Strict, ScalarVolatility.Immutable));
        var db = await LoadAsync(function);
        await Assert.That(async () => await db.Current.QuerySql("SELECT app_total(1)", cancellation.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(receivedToken).IsTrue();
        await AssertDisposedAsync(states);
    }

    /// <summary>Checks pre-cancellation avoids creating application state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreCancelledQueryCreatesNoState()
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await db.Current.QuerySql("SELECT app_total(1)", cancellation.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(states.Count).IsEqualTo(0);
    }

    /// <summary>Checks disposing an enumerator before consuming all groups releases all state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyEnumerationDisposalReleasesAllGroups()
    {
        var states = new List<AggregateState>();
        var db = await CreateAsync(states);
        var enumerator = db.Current.QuerySql("SELECT i, app_total(CAST(i AS INTEGER)) FROM range(20) r(i) GROUP BY i", CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await enumerator.DisposeAsync();
        await Assert.That(states.Count > 0).IsTrue();
        await AssertDisposedAsync(states);
    }

    /// <summary>Creates an aggregate bundle with observable ownership.</summary>
    /// <param name="states">Created state inventory.</param>
    /// <param name="failure">Optional failure phase.</param>
    /// <param name="policy">Input null policy.</param>
    /// <returns>Activated database.</returns>
    private static Task<Database> CreateAsync(List<AggregateState> states, string? failure = null, ScalarNullHandling policy = ScalarNullHandling.Strict)
    {
        var function = ApplicationAggregateFunction.Create(
            Function,
            ([typeof(int)], typeof(int)),
            () => failure switch
            {
                "factory" => throw new InvalidOperationException("private factory"),
                "null-factory" => null!,
                _ => NewState(states, failure == "dispose"),
            },
            (state, values, _) =>
            {
                if (failure == "accumulate")
                {
                    throw new InvalidOperationException("private accumulation");
                }

                const int nullValue = 100;
                state.Total += values[0] is int value ? value : nullValue;
            },
            (target, source, _) =>
            {
                if (failure == "merge")
                {
                    throw new InvalidOperationException("private merge");
                }

                target.Total += source.Total;
            },
            (state, _) => failure == "finish" ? throw new InvalidOperationException("private finish") : state.Total,
            (policy, ScalarVolatility.Immutable));
        return LoadAsync(function);
    }

    /// <summary>Activates a statically registered aggregate.</summary>
    /// <param name="function">Aggregate descriptor.</param>
    /// <returns>Activated database.</returns>
    private static async Task<Database> LoadAsync(ApplicationAggregateFunction function)
    {
        var db = new Database([], [], [new ApplicationAggregateExtension("aggregate_tests", "1.0.0", [function])]);
        _ = await db.ExecuteSqlAsync("LOAD aggregate_tests", CancellationToken.None);
        return db;
    }

    /// <summary>Tracks a newly allocated state.</summary>
    /// <param name="states">Created state inventory.</param>
    /// <param name="throwsOnDispose">Whether disposal fails after recording the call.</param>
    /// <returns>New independent state.</returns>
    private static AggregateState NewState(List<AggregateState> states, bool throwsOnDispose = false)
    {
        var state = new AggregateState { ThrowsOnDispose = throwsOnDispose };
        states.Add(state);
        return state;
    }

    /// <summary>Verifies every created state was disposed exactly once.</summary>
    /// <param name="states">Created states.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertDisposedAsync(List<AggregateState> states)
    {
        foreach (var state in states)
        {
            await Assert.That(state.DisposeCount).IsEqualTo(1);
        }
    }

    /// <summary>Disposable integer accumulator with observable ownership.</summary>
    private sealed class AggregateState : IDisposable
    {
        /// <summary>Gets or sets the running result.</summary>
        public int Total { get; set; }

        /// <summary>Gets or sets whether disposal throws.</summary>
        public bool ThrowsOnDispose { get; set; }

        /// <summary>Gets the number of disposal calls.</summary>
        public int DisposeCount { get; private set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            DisposeCount++;
            if (ThrowsOnDispose)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(new InvalidOperationException("private disposal"));
            }
        }
    }
}
