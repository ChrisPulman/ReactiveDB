// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent comparison policies in composite ASOF keys.</summary>
public sealed class SqlAsOfMixedPolicyTests
{
    /// <summary>Explicit predicates with independent text policies.</summary>
    private const string On = "ON a.tenant = b.tenant AND a.symbol = b.symbol AND a.tick >= b.tick";

    /// <summary>Composite USING key with the ordered component last.</summary>
    private const string Using = "USING (tenant, symbol, tick)";

    /// <summary>Result label column.</summary>
    private const string Label = "label";

    /// <summary>Preserves numeric partitions, folds symbol case and ordered accents, and chooses the first ordered peer.</summary>
    /// <param name="condition">Join condition syntax.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments(On)]
    [Arguments(Using)]
    public async Task CompositeKeysRetainIndependentPolicies(string condition)
    {
        var sql = $"""
            SELECT a.id, b.label FROM
              (SELECT id, tenant, symbol COLLATE nocase AS symbol, tick COLLATE noaccent AS tick
               FROM (VALUES (1, 1, 'ABC', 'é'), (2, 2, 'abc', 'e'),
                            (3, 1, 'other', 'e'), (4, 3, 'ABC', 'e')) p(id,tenant,symbol,tick)) a
            ASOF LEFT JOIN
              (SELECT tenant, symbol COLLATE nocase AS symbol, tick COLLATE noaccent AS tick, label
               FROM (VALUES (1, 'abc', 'z', 'future'), (1, 'abc', 'é', 'first'),
                            (2, 'ABC', 'e', 'tenant-two'), (1, 'ABC', 'e', 'peer'),
                            (1, 'OTHER', 'e', 'other-symbol'), (1, 'abc', 'a', 'earlier')) q(tenant,symbol,tick,label)) b
            {condition} ORDER BY a.id
            """;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        string?[] expected = ["first", "tenant-two", "other-symbol", null];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][Label]).IsEqualTo(expected[index]);
        }
    }
}
