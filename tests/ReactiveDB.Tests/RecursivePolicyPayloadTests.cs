// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks semantic payload changes in keyed recursion.</summary>
public sealed class RecursivePolicyPayloadTests
{
    /// <summary>Retains the first representative when only payload casing changes.</summary>
    /// <param name="key">Key declaration, optionally including a payload aggregate.</param>
    /// <param name="cancellationToken">Bounded execution token.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("id")]
    [Arguments("id, MIN(payload)")]
    public async Task EquivalentPayloadRetainsFirstRow(string key, CancellationToken cancellationToken)
    {
        var sql = $"WITH RECURSIVE t(id, payload) USING KEY ({key}) AS (SELECT 1, 'Alpha' COLLATE nocase UNION SELECT id, 'ALPHA' COLLATE nocase FROM t) SELECT id, payload FROM t";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["payload"]).IsEqualTo("Alpha");
    }
}
