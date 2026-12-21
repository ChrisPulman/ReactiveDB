// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the embedded database catalog projection.</summary>
public sealed class SqlNativeDatabasesTests
{
    /// <summary>Checks metadata and filtering for the single catalog.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmbeddedDatabaseMetadata()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql("SELECT * FROM reactivedb_databases()", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["database_name"]).IsEqualTo("reactivedb");
        await Assert.That(rows[0]["database_oid"]).IsEqualTo(0);
        await Assert.That(rows[0]["comment"]).IsNull();
        await Assert.That(rows[0]["tags"]).IsNull();
        await Assert.That((bool)rows[0]["internal"]!).IsFalse();
        await Assert.That(rows[0]["type"]).IsEqualTo("reactivedb");
        await Assert.That((bool)rows[0]["readonly"]!).IsFalse();
        var empty = await db.Current.QuerySql("SELECT database_name FROM reactivedb_databases() WHERE database_name = 'missing'", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
    }

    /// <summary>Checks cancellation and unavailable columns.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationAndUnknownColumn()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_databases()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT missing FROM reactivedb_databases()", CancellationToken.None).ToArrayAsync(CancellationToken.None))
            .Throws<ArgumentException>();
    }
}
