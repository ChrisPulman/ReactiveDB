// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared types of ordered ranking functions without observed values.</summary>
public sealed class OrderedRankSchemaTests
{
    /// <summary>Ranking declarations in projection order.</summary>
    private const string ExpectedTypes = "BIGINT, BIGINT, DOUBLE, DOUBLE, BIGINT";

    /// <summary>The schema aggregation column.</summary>
    private const string TypesColumn = "types";

    /// <summary>The empty output row count.</summary>
    private const int EmptyRowCount = 0;

    /// <summary>Empty CTAS retains ranking declarations when arguments specify their own ordering.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyOrderedRankingProjectionRetainsDeclaredTypes()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (id INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE output AS SELECT ROW_NUMBER(ORDER BY id DESC) OVER () AS row_position, "
            + "RANK(ORDER BY id DESC) OVER () AS rank_position, "
            + "PERCENT_RANK(ORDER BY id DESC) OVER () AS relative_position, "
            + "CUME_DIST(ORDER BY id DESC) OVER () AS distribution, "
            + "NTILE(2 ORDER BY id DESC) OVER () AS bucket FROM source",
            CancellationToken.None);

        var schema = await db.Current.QuerySql("SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('output')", CancellationToken.None).SingleAsync();
        await Assert.That(schema[TypesColumn]).IsEqualTo(ExpectedTypes);
        var rows = await db.Current.QuerySql("SELECT * FROM output", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(EmptyRowCount);
    }
}
