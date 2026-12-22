// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independently evaluated dynamic endpoints in overlapping window frames.</summary>
public sealed class WindowVariableOverlapTests
{
    /// <summary>Checks equal, reversed, and partition-clipped endpoints in every frame unit.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SameDirectionDynamicEndpoints()
    {
        const string source = " FROM (VALUES (1, 2, 1), (2, 0, 0), (3, 0, 1), (4, 9, 1), (5, 1, 9)) t(k, a, b) ORDER BY k";
        string[] units = ["ROWS", "RANGE", "GROUPS"];
        long[] preceding = [0, 1, 0, 3, 0];
        long[] following = [0, 1, 2, 0, 0];
        long[] prefix = [0, 2, 2, 3, 0];
        long[] suffix = [3, 4, 3, 0, 0];
        foreach (var unit in units)
        {
            var sql = $"SELECT k, COUNT(*) OVER (ORDER BY k {unit} BETWEEN a PRECEDING AND b PRECEDING) AS p,"
                + $" COUNT(*) OVER (ORDER BY k {unit} BETWEEN a FOLLOWING AND b FOLLOWING) AS f,"
                + $" COUNT(*) OVER (ORDER BY k {unit} BETWEEN UNBOUNDED PRECEDING AND b PRECEDING) AS prefix,"
                + $" COUNT(*) OVER (ORDER BY k {unit} BETWEEN a FOLLOWING AND UNBOUNDED FOLLOWING) AS suffix"
                + source;
            var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(preceding.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                await Assert.That(rows[index]["p"]).IsEqualTo(preceding[index]);
                await Assert.That(rows[index]["f"]).IsEqualTo(following[index]);
                await Assert.That(rows[index]["prefix"]).IsEqualTo(prefix[index]);
                await Assert.That(rows[index]["suffix"]).IsEqualTo(suffix[index]);
            }
        }
    }
}
