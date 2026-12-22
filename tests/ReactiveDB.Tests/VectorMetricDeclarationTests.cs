// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metric declarations without sampling non-null vector results.</summary>
public sealed class VectorMetricDeclarationTests
{
    /// <summary>Retains DOUBLE for empty and all-null metric table creation.</summary>
    /// <param name="expression">Vector metric expression.</param>
    /// <param name="empty">Whether the input contains no rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("a <-> b", true)]
    [Arguments("a <-> b", false)]
    [Arguments("a <=> b", true)]
    [Arguments("a <=> b", false)]
    [Arguments("list_distance(a,b)", true)]
    [Arguments("list_distance(a,b)", false)]
    [Arguments("list_cosine_distance(a,b)", true)]
    [Arguments("list_cosine_similarity(a,b)", false)]
    [Arguments("array_distance(a,b)", true)]
    [Arguments("array_inner_product(a,b)", false)]
    [Arguments("list_dot_product(a,b)", true)]
    [Arguments("list_negative_inner_product(a,b)", false)]
    public async Task MetricCtasDeclaresDouble(string expression, bool empty)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE vectors (a DOUBLE[2], b DOUBLE[2])", CancellationToken.None);
        if (!empty)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO vectors VALUES (NULL, NULL)", CancellationToken.None);
        }

        _ = await db.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {expression} AS metric FROM vectors", CancellationToken.None);
        var schema = await db.Current.QuerySql("DESCRIBE result", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("DOUBLE");
        var rows = await db.Current.QuerySql("SELECT metric FROM result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : 1);
        if (!empty)
        {
            await Assert.That(rows[0]["metric"]).IsNull();
        }
    }
}
