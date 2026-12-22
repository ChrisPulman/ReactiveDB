// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks execution-time digit limits for prepared BIGNUM conversions.</summary>
public sealed class BigLimitPreparedTests
{
    /// <summary>Execute prepared.</summary>
    private const string ExecutePrepared = "EXECUTE limited_big('1234')";

    /// <summary>Value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>A prepared conversion observes session changes on every execution.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreparedTryCastObservesSetAndReset()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE limited_big (VARCHAR) AS SELECT TRY_CAST($1 AS BIGNUM)::VARCHAR AS value", default);
        var row = await db.Current.QuerySql(ExecutePrepared, default).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo("1234");

        _ = await db.ExecuteSqlAsync("SET bignum_max_digits=3", default);
        row = await db.Current.QuerySql(ExecutePrepared, default).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        row = await db.Current.QuerySql("EXECUTE limited_big('123')", default).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo("123");

        _ = await db.ExecuteSqlAsync("RESET bignum_max_digits", default);
        row = await db.Current.QuerySql(ExecutePrepared, default).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo("1234");
    }
}
