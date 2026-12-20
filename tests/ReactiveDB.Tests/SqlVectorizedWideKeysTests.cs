// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouping by wide tuples of direct columns.</summary>
public sealed class SqlVectorizedWideKeysTests
{
    /// <summary>Distinct final BIGINT components remain separate while duplicate tuples share a group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideKeysPreserveLastComponentAndDuplicates()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, c VARCHAR, d TEXT, e INTEGER, f BIGINT, g VARCHAR, tail BIGINT, value INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES "
            + "(1, 2, 'c', 'd', 5, 6, NULL, 9223372036854775807, 10), "
            + "(1, 2, 'c', 'd', 5, 6, NULL, 9223372036854775807, 20), "
            + "(1, 2, 'c', 'd', 5, 6, NULL, 9223372036854775806, 40), "
            + "(1, 2, 'c', 'd', 5, 6, NULL, -9223372036854775807, 80), "
            + "(1, 2, 'c', 'd', 5, 6, NULL, NULL, 160)",
            CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT tail, COUNT(*) AS n, SUM(value) AS total FROM t GROUP BY a, b, c, d, e, f, g, tail",
            SqlVectorizedFixture.Grouped);

        const int expectedGroups = 4;
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedGroups);
        await Assert.That(result).Contains("tail=Int64:9223372036854775807;n=Int64:2;total=Decimal:30;");
        await Assert.That(result).Contains("tail=Int64:9223372036854775806;n=Int64:1;total=Decimal:40;");
        await Assert.That(result).Contains("tail=Int64:-9223372036854775807;n=Int64:1;total=Decimal:80;");
        await Assert.That(result).Contains("tail=:;n=Int64:1;total=Decimal:160;");
    }
}
