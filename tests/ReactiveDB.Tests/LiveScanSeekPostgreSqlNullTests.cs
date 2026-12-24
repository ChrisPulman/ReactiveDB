// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable composite keyset bounds with PostgreSQL null ordering.</summary>
public sealed class LiveScanSeekPostgreSqlNullTests
{
    /// <summary>Qualified table in generated SQL.</summary>
    private const string Relation = "\"s\".\"t\"";

    /// <summary>First ordering key in generated SQL.</summary>
    private const string First = "\"s\".\"t\".\"a\"";

    /// <summary>Second ordering key in generated SQL.</summary>
    private const string Second = "\"s\".\"t\".\"b\"";

    /// <summary>Bound value for the second key.</summary>
    private const int SecondBound = 5;

    /// <summary>Bound value for the first key.</summary>
    private const int FirstBound = 9;

    /// <summary>Maximum result count.</summary>
    private const long PageLimit = 3;

    /// <summary>Null after-first and before-last keys omit their corresponding parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullFirstAfterAndNullLastBefore()
    {
        var options = new RelationalScan
        {
            Filters = [new("status", RelationalComparison.Equal, "active")],
            OrderBy = [new("a", false), new("b", true)],
            After = [null, SecondBound],
            Before = [FirstBound, DBNull.Value],
            Limit = PageLimit,
        };
        var plan = RelationalScanSql.Build(RelationalDialect.PostgreSql, "t", "s", options);
        const string expected = $"SELECT * FROM {Relation} WHERE {Relation}.\"status\" = @p0 "
            + $"AND (1 = 0 OR ({First} IS NULL AND ({Second} < @after1))) "
            + $"AND ({First} < @before0 OR ({First} = @before0 AND (1 = 0))) "
            + $"ORDER BY {First} ASC, {Second} DESC LIMIT @limit";
        await Assert.That(plan.Sql).IsEqualTo(expected);
        var parameters = plan.Parameters!;
        await Assert.That(string.Join(",", parameters.Keys)).IsEqualTo("@p0,@after1,@before0,@limit");
        await Assert.That(parameters["@p0"]).IsEqualTo("active");
        await Assert.That(parameters["@after1"]).IsEqualTo(SecondBound);
        await Assert.That(parameters["@before0"]).IsEqualTo(FirstBound);
        await Assert.That(parameters["@limit"]).IsEqualTo(PageLimit);
    }

    /// <summary>PostgreSQL nulls sort high for both ascending and descending key comparisons.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullLastAfterAndNullFirstBefore()
    {
        var options = new RelationalScan { OrderBy = [new("a", false), new("b", true)], After = [FirstBound, null], Before = [DBNull.Value, SecondBound] };
        var plan = RelationalScanSql.Build(RelationalDialect.PostgreSql, "t", "s", options);
        const string expected = $"SELECT * FROM {Relation} WHERE "
            + $"({First} > @after0 OR {First} IS NULL OR ({First} = @after0 AND ({Second} IS NOT NULL))) "
            + $"AND ({First} IS NOT NULL OR ({First} IS NULL AND ({Second} > @before1 OR {Second} IS NULL))) "
            + $"ORDER BY {First} ASC, {Second} DESC";
        await Assert.That(plan.Sql).IsEqualTo(expected);
        var parameters = plan.Parameters!;
        await Assert.That(string.Join(",", parameters.Keys)).IsEqualTo("@after0,@before1");
        await Assert.That(parameters["@after0"]).IsEqualTo(FirstBound);
        await Assert.That(parameters["@before1"]).IsEqualTo(SecondBound);
    }
}
