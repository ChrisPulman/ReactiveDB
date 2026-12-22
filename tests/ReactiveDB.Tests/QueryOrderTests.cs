// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORDER BY ordinal binding and zero-limit validation.</summary>
public sealed class QueryOrderTests
{
    /// <summary>Largest value in the three-row series.</summary>
    private const long LastValue = 2;

    /// <summary>Orders by a projected ordinal with a direction and an offset.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidOrdinalOrdersProjectedColumns()
    {
        const string sql = "SELECT i AS a, i + 1 AS b FROM range(3) t(i) ORDER BY 2 DESC OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)LastValue);
        await Assert.That(rows[0]["a"]).IsEqualTo(1L);
        await Assert.That(rows[1]["a"]).IsEqualTo(0L);
    }

    /// <summary>Rejects positions outside the projection even when no rows are requested.</summary>
    /// <param name="order">Invalid positional key.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("0")]
    [Arguments("3")]
    [Arguments("2147483648")]
    [Arguments("999999999999999999999999999999")]
    public async Task InvalidOrdinalsFailBeforeLimit(string order)
    {
        var sql = $"SELECT i AS a, i AS b FROM range(3) t(i) ORDER BY {order} LIMIT 0";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Unknown simple and computed sort keys are bound despite LIMIT zero.</summary>
    /// <param name="order">Unresolvable ordering key.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("missing + 1")]
    public async Task UnknownOrderKeyFailsBeforeLimit(string order)
    {
        var sql = $"SELECT i FROM range(3) t(i) ORDER BY {order} LIMIT 0";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Allows a hidden source key and valid ordinal with ordinary nonzero pages.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task HiddenSourceKeyStillOrders()
    {
        const string sql = "SELECT i + 1 AS value FROM range(3) t(i) ORDER BY i DESC LIMIT 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(LastValue + 1);
    }
}
