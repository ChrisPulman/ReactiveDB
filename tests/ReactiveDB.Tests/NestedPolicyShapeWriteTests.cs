// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structure shape conversion during multirow writes.</summary>
public sealed class NestedPolicyShapeWriteTests
{
    /// <summary>The original stored value.</summary>
    private const int Seven = 7;

    /// <summary>The number of rows after the tolerant insert.</summary>
    private const int TwoRows = 2;

    /// <summary>Rejects a later row with an extra field without publishing earlier rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtraFieldInLaterRowRollsBackInsert()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (value STRUCT(field INTEGER))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES ({'field': 7})", token);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES ({'field': 8}), ({'field': 9, 'extra': 10})", token))
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $. Unexpected structure fields.");

        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT value.field AS field FROM readings", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["field"]).IsEqualTo(Seven);
    }

    /// <summary>Stores null in a nullable struct column when tolerant conversion rejects extra fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCastExtraFieldInLaterRowStoresNull()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER, value STRUCT(field INTEGER))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (1, TRY_CAST({'field': 7} AS STRUCT(field INTEGER))), (2, TRY_CAST({'field': 9, 'extra': 10} AS STRUCT(field INTEGER)))", token);

        var rows = await db.Current.QuerySql("SELECT value FROM readings ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["value"]).IsNotNull();
        await Assert.That(rows[1]["value"]).IsNull();
        var valid = await db.Current.QuerySql("SELECT value.field AS field FROM readings WHERE id = 1", token).SingleAsync(token);
        await Assert.That(valid["field"]).IsEqualTo(Seven);
    }
}
