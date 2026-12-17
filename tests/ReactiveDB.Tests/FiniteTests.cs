// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks finite classifications using real mapped IEEE values.</summary>
public sealed class FiniteTests
{
    /// <summary>Classifies floating-point values and applies them as predicates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Mapped()
    {
        object[] values = [0D, double.PositiveInfinity, double.NegativeInfinity, double.NaN, float.PositiveInfinity, float.NaN, (Int128)1, 1M];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static value => value };
        const int infiniteCount = 3;
        var rows = await values.ToAsyncEnumerable().QuerySql("SELECT isfinite(v) AS f, isinf(v) AS i, isnan(v) AS n FROM inputs", columns).ToArrayAsync();
        await Assert.That((bool)rows[0]["f"]!).IsTrue();
        await Assert.That((bool)rows[1]["i"]!).IsTrue();
        await Assert.That((bool)rows[infiniteCount - 1]["i"]!).IsTrue();
        const int nan = 3;
        await Assert.That((bool)rows[nan]["n"]!).IsTrue();
        const int finiteCount = 3;
        await Assert.That(await values.ToAsyncEnumerable().QuerySql("SELECT v FROM inputs WHERE isfinite(v)", columns).CountAsync()).IsEqualTo(finiteCount);

        await Assert.That(await values.ToAsyncEnumerable().QuerySql("SELECT v FROM inputs WHERE isinf(v)", columns).CountAsync()).IsEqualTo(infiniteCount);
    }

    /// <summary>Checks temporal values, nulls, invalid domains and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TemporalAndErrors()
    {
        await GroupingAssertions.CheckAsync("SELECT isfinite(DATE '2024-01-01'), isinf(TIMESTAMP '2024-01-01'), isnan(NULL)", [[true, false, null]]);
        foreach (var sql in new[] { "SELECT isfinite('x')", "SELECT isnan(DATE '2024-01-01')", "SELECT isinf()", "SELECT isnan(1,2)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
