// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies prepared statement catalog lifecycle.</summary>
public sealed class SqlNativePreparedStatementsTests
{
    /// <summary>Checks empty, populated, typed and deallocated definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Lifecycle()
    {
        var db = new Database();
        const string query = "SELECT * FROM reactivedb_prepared_statements()";
        await Assert.That(await db.Current.QuerySql(query, CancellationToken.None).CountAsync()).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("PREPARE item (INTEGER) AS SELECT $1 AS value", CancellationToken.None);
        var row = await db.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["name"]).IsEqualTo("item");
        await Assert.That(row["parameter_count"]).IsEqualTo(1);
        await Assert.That(row["parameter_types"]).IsEqualTo("INTEGER");
        await Assert.That(row["result_types"]).IsNull();
        _ = await db.ExecuteSqlAsync("DEALLOCATE item", CancellationToken.None);
        await Assert.That(await db.Current.QuerySql(query, CancellationToken.None).CountAsync()).IsEqualTo(0);
    }
}
