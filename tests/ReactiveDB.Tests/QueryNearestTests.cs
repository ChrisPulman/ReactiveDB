// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ASOF tie ordering across a large ordered right input.</summary>
public sealed class QueryNearestTests
{
    /// <summary>Number of enumerations of the same query.</summary>
    private const int Enumerations = 2;

    /// <summary>Expected labels for the ordered right input, in probe order.</summary>
    private static readonly long[] ExpectedLabels = [1, 1025, 2049];

    /// <summary>Retains first-encountered ties across repeated enumerations and a large right stream.</summary>
    /// <param name="comparison">Equivalent directed comparison.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a.tick >= b.tick")]
    [Arguments("b.tick <= a.tick")]
    public async Task OrderedRightTiesAcrossLargeInput(string comparison)
    {
        var sql = "SELECT a.tick, b.label FROM (VALUES (0), (512), (1024)) a(tick) ASOF JOIN "
            + "(SELECT i // 2 AS tick, i AS label FROM range(2050) t(i) ORDER BY i DESC) b "
            + $"ON {comparison} ORDER BY a.tick";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        for (var iteration = 0; iteration < Enumerations; iteration++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(ExpectedLabels.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                await Assert.That(rows[index]["label"]).IsEqualTo(ExpectedLabels[index]);
            }
        }
    }
}
