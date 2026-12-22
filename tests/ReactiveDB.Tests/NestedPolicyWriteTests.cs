// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested conversion policy during SQL writes.</summary>
public sealed class NestedPolicyWriteTests
{
    /// <summary>Expected converted value.</summary>
    private const int Seven = 7;

    /// <summary>Rejects an invalid struct field and rolls back the entire insert.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidStructFieldRollsBackInsert()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (value STRUCT(field INTEGER))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES ({'field': 7})", token);
        var before = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings VALUES ({'field': 8}), ({'field': 'bad'})", token))
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $.field.");

        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT value.field AS field FROM readings", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["field"]).IsEqualTo(Seven);
    }
}
