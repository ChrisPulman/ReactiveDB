// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that incompatible ASOF comparison policies are rejected during binding.</summary>
public sealed class SqlAsOfPolicyConflictTests
{
    /// <summary>Partition comparison with explicit incompatible policies.</summary>
    private const string Partition = "a.symbol COLLATE nocase = b.symbol COLLATE noaccent AND a.tick >= b.tick";

    /// <summary>Null-safe partition comparison with explicit incompatible policies.</summary>
    private const string NullSafePartition = "a.symbol COLLATE nocase IS NOT DISTINCT FROM b.symbol COLLATE noaccent AND a.tick >= b.tick";

    /// <summary>Ordering comparison with explicit incompatible policies.</summary>
    private const string Ordering = "a.symbol = b.symbol AND a.tick COLLATE nocase >= b.tick COLLATE noaccent";

    /// <summary>Projection with a collation on the partition column.</summary>
    private const string PartitionProjection = "symbol COLLATE {0} AS symbol, tick";

    /// <summary>Projection with a collation on the ordering column.</summary>
    private const string OrderingProjection = "symbol, tick COLLATE {0} AS tick";

    /// <summary>Checks ON policies even if either source has no rows.</summary>
    /// <param name="condition">ASOF predicate with conflicting policies.</param>
    /// <param name="leftFilter">Filter applied to the left source.</param>
    /// <param name="rightFilter">Filter applied to the right source.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments(Partition, "", "")]
    [Arguments(NullSafePartition, "", "")]
    [Arguments(Ordering, "", "")]
    [Arguments(Partition, "WHERE 1 = 0", "")]
    [Arguments(Ordering, "", "WHERE 1 = 0")]
    public async Task OnRejectsConflictingPolicies(string condition, string leftFilter, string rightFilter)
    {
        var sql = $"SELECT * FROM (SELECT symbol, tick FROM (VALUES ('A', 'b')) s(symbol,tick) {leftFilter}) a"
            + $" ASOF JOIN (SELECT symbol, tick FROM (VALUES ('a', 'a')) s(symbol,tick) {rightFilter}) b ON {condition}";
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message.Contains("Conflicting collations.", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks policies inherited by USING keys even when an input is empty.</summary>
    /// <param name="projection">Projection selecting which key carries a policy.</param>
    /// <param name="leftFilter">Filter applied to the left source.</param>
    /// <param name="rightFilter">Filter applied to the right source.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments(PartitionProjection, "", "")]
    [Arguments(OrderingProjection, "", "")]
    [Arguments(PartitionProjection, "WHERE 1 = 0", "")]
    [Arguments(OrderingProjection, "", "WHERE 1 = 0")]
    public async Task UsingRejectsConflictingPolicies(string projection, string leftFilter, string rightFilter)
    {
        var left = string.Format(System.Globalization.CultureInfo.InvariantCulture, projection, "nocase");
        var right = string.Format(System.Globalization.CultureInfo.InvariantCulture, projection, "noaccent");
        var sql = $"SELECT * FROM (SELECT {left} FROM (VALUES ('A', 'b')) s(symbol,tick) {leftFilter}) a"
            + $" ASOF JOIN (SELECT {right} FROM (VALUES ('a', 'a')) s(symbol,tick) {rightFilter}) b USING (symbol, tick)";
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message.Contains("Conflicting collations.", StringComparison.Ordinal)).IsTrue();
    }
}
