// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks EXT-05 binding, empty results and resource diagnostics.</summary>
public sealed class ApplicationAggregateBindingTests
{
    /// <summary>Checks unsupported aggregate forms before execution.</summary>
    /// <param name="call">SQL projection.</param>
    /// <param name="reason">Diagnostic fragment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("app_sum(DISTINCT i)", "DISTINCT")]
    [Arguments("app_sum(i ORDER BY i)", "ORDER BY")]
    [Arguments("app_sum(i) OVER ()", "OVER")]
    [Arguments("app_sum()", "expects")]
    public async Task RejectsUnsupportedCalls(string call, string reason)
    {
        var database = await Loaded();
        var error = await Assert.That(async () => await database.Current.QuerySql($"SELECT {call} FROM range(0) r(i)", default).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(reason);
    }

    /// <summary>Checks bounded queries reject nonspillable reductions.</summary>
    /// <param name="suffix">Optional grouping.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" GROUP BY i")]
    public async Task RejectsUnsupportedSpill(string suffix)
    {
        var database = await Loaded();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1048576", default);
        var error = await Assert.That(async () => await database.Current.QuerySql($"SELECT app_sum(i) FROM range(2) r(i){suffix}", default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
    }

    /// <summary>Checks typed results, predicate scope and grouped alternatives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableSumAndGroupingSets()
    {
        var database = await Loaded();
        var row = await database.Current.QuerySql("SELECT app_sum(ALL i) AS s FROM range(0) r(i)", default).SingleAsync();
        await Assert.That(row["s"]).IsNull();
        var rows = await database.Current.QuerySql("SELECT i, app_sum(i) AS s FROM range(2) r(i) GROUP BY GROUPING SETS ((i), ())", default).ToArrayAsync();
        const int expectedGroups = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedGroups);
        var grouped = await database.Current.QuerySql("SELECT i, app_sum(i) AS s FROM range(2) r(i) GROUP BY ALL HAVING app_sum(i) > 0", default).SingleAsync();
        await Assert.That(grouped["s"]).IsEqualTo((object)1L);
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_sum('x')", default).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_wrong()", default).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Compares nullable grouped sums against the same rows reduced in one or many partitions.</summary>
    /// <param name="size">Accepted inputs per partition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(17)]
    [Arguments(4096)]
    public async Task NullableGroupsMatchForEveryPartitionSize(int size)
    {
        var sum = Sum(ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        using var even = new ApplicationAggregateState(sum, default, size);
        using var odd = new ApplicationAggregateState(sum, default, size);
        const int count = 4096;
        const int stride = 2;
        for (long i = 0; i < count; i += stride)
        {
            even.Add([i]);
            odd.Add([i + 1]);
            odd.Add([null]);
        }

        var database = await Loaded();
        var rows = await database.Current.QuerySql("SELECT i % 2 AS k, app_sum(i) AS s FROM range(4096) r(i) GROUP BY i % 2 ORDER BY k", default).ToArrayAsync();
        await Assert.That(rows[0]["s"]).IsEqualTo(even.Finish());
        await Assert.That(rows[1]["s"]).IsEqualTo(odd.Finish());
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_sum(i,i) FROM range(0) r(i)", default).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Checks volatile occurrences have independent states and typed multi-argument input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VolatileCallsAreIndependent()
    {
        var calls = 0;
        Type[] types = [typeof(int), typeof(string)];
        var function = ApplicationAggregateFunction.Create(
            "app_pair",
            (types, typeof(long)),
            static () => new State(),
            static (state, args, _) => state.Sum = (int)args[0]! + ((string)args[1]!).Length,
            static (left, right, _) => left.Sum += right.Sum,
            (state, _) =>
            {
                var result = state.Sum + calls;
                calls++;
                return result;
            },
            (ScalarNullHandling.Strict, ScalarVolatility.Volatile));
        types[0] = typeof(bool);
        var db = new Database([], [], [new("pairs", "1.0.0", [function])]);
        _ = await db.ExecuteSqlAsync("LOAD pairs", default);
        var row = await db.Current.QuerySql("SELECT app_pair(0,'x') AS a, app_pair(0,'x') AS b", default).SingleAsync();
        const long second = 2;
        await Assert.That(row["a"]).IsEqualTo((object)1L);
        await Assert.That(row["b"]).IsEqualTo((object)second);
        await Assert.That(async () => await db.Current.QuerySql("SELECT app_pair(0,1)", default).SingleAsync()).Throws<ArgumentException>();
    }

    /// <summary>Checks invalid policy values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidPolicy()
    {
        await Assert.That(static () => Sum((ScalarNullHandling)(-1), ScalarVolatility.Immutable)).Throws<ArgumentException>();
        await Assert.That(static () => Sum(ScalarNullHandling.Strict, (ScalarVolatility)(-1))).Throws<ArgumentException>();
    }

    /// <summary>Creates a nullable sum registration.</summary>
    /// <param name="handling">Null policy.</param>
    /// <param name="volatility">Stability policy.</param>
    /// <returns>Typed reduction.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationAggregateFunction Sum(ScalarNullHandling handling, ScalarVolatility volatility) =>
        ApplicationAggregateFunction.Create(
            "app_sum",
            ([typeof(long)], typeof(long)),
            static () => new State(),
            static (state, values, _) => state.Sum = (state.Sum ?? 0) + (long)values[0]!,
            static (left, right, _) => left.Sum += right.Sum,
            static (state, _) => state.Sum,
            (handling, volatility));

    /// <summary>Loads both a valid sum and a bad return fixture.</summary>
    /// <returns>Activated database.</returns>
    private static async Task<Database> Loaded()
    {
        var wrong = ApplicationAggregateFunction.Create(
            "app_wrong",
            ([], typeof(long)),
            static () => new State(),
            static (_, _, _) => { },
            static (_, _, _) => { },
            static (_, _) => "wrong",
            (ScalarNullHandling.Strict, ScalarVolatility.Immutable));
        var sum = Sum(ScalarNullHandling.Strict, ScalarVolatility.Immutable);
        await Assert.That(sum.NullHandling).IsEqualTo(ScalarNullHandling.Strict);
        var db = new Database([], [], [new("sumtest", "1.0.0", [sum, wrong])]);
        _ = await db.ExecuteSqlAsync("LOAD sumtest", default);
        return db;
    }

    /// <summary>Nullable input total.</summary>
    private sealed class State : IDisposable
    {
        /// <summary>Gets or sets the accumulated value.</summary>
        internal long? Sum { get; set; }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
