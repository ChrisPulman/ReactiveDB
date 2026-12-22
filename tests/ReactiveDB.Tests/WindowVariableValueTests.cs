// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks value selection in row-dependent, nonmonotone window frames.</summary>
public sealed class WindowVariableValueTests
{
    /// <summary>Recomputes endpoints and ordinals when both frame boundaries move backwards.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NonmonotoneFramesRespectNullTreatment()
    {
        const string sql = "SELECT first_value(v) OVER w AS first_respect, last_value(v) OVER w AS last_respect,"
            + " nth_value(v, 2) OVER w AS nth_respect, first_value(v IGNORE NULLS) OVER w AS first_ignore,"
            + " last_value(v IGNORE NULLS) OVER w AS last_ignore, nth_value(v, 2 IGNORE NULLS) OVER w AS nth_ignore"
            + " FROM (VALUES (1, NULL, 0, 4), (2, 20, 0, 0), (3, NULL, 2, 2),"
            + " (4, 40, 0, 0), (5, 50, 4, 0)) t(id,v,l,r)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN l PRECEDING AND r FOLLOWING) ORDER BY id";
        int?[] firstRespect = [null, 20, null, 40, null];
        int?[] lastRespect = [50, 20, 50, 40, 50];
        int?[] nthRespect = [20, null, 20, null, 20];
        int?[] firstIgnore = [20, 20, 20, 40, 20];
        int?[] nthIgnore = [40, null, 40, null, 40];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(firstRespect.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["first_respect"]).IsEqualTo(firstRespect[index]);
            await Assert.That(rows[index]["last_respect"]).IsEqualTo(lastRespect[index]);
            await Assert.That(rows[index]["nth_respect"]).IsEqualTo(nthRespect[index]);
            await Assert.That(rows[index]["first_ignore"]).IsEqualTo(firstIgnore[index]);
            await Assert.That(rows[index]["last_ignore"]).IsEqualTo(lastRespect[index]);
            await Assert.That(rows[index]["nth_ignore"]).IsEqualTo(nthIgnore[index]);
        }
    }

    /// <summary>Returns null for reversed or out-of-partition preceding frames.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyPrecedingFramesReturnNull()
    {
        const string sql = "SELECT first_value(v) OVER w AS first_respect, last_value(v) OVER w AS last_respect,"
            + " nth_value(v, 1) OVER w AS nth_respect, first_value(v IGNORE NULLS) OVER w AS first_ignore,"
            + " last_value(v IGNORE NULLS) OVER w AS last_ignore, nth_value(v, 1 IGNORE NULLS) OVER w AS nth_ignore"
            + " FROM (VALUES (1, 10, 2, 1), (2, 20, 0, 1), (3, 30, 1, 2)) t(id,v,l,r)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN l PRECEDING AND r PRECEDING) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 3;
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row["first_respect"]).IsNull();
            await Assert.That(row["last_respect"]).IsNull();
            await Assert.That(row["nth_respect"]).IsNull();
            await Assert.That(row["first_ignore"]).IsNull();
            await Assert.That(row["last_ignore"]).IsNull();
            await Assert.That(row["nth_ignore"]).IsNull();
        }
    }
}
