// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Enforces imported real numeric checks through destination SQL writes.</summary>
public sealed class SqliteNumericCheckRealWriteTests
{
    /// <summary>Sample reading.</summary>
    private const double Sample = 0.5D;

    /// <summary>Sensor column name.</summary>
    private const string Reading = "value";

    /// <summary>Accepts inclusive fractional bounds, interior values, and SQL null.</summary>
    /// <param name="literal">SQL value to insert.</param>
    /// <param name="expected">Expected stored value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-0.5", -Sample)]
    [Arguments("1.25", 1.25D)]
    [Arguments("0.5", Sample)]
    [Arguments("NULL", null)]
    public async Task AcceptsBoundsAndNull(string literal, double? expected)
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync($"INSERT INTO readings VALUES ({literal})", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT value FROM readings", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        if (expected is null)
        {
            await Assert.That(rows[0][Reading]).IsNull();
        }
        else
        {
            await Assert.That(Convert.ToDouble(rows[0][Reading])).IsEqualTo(expected.Value);
        }
    }

    /// <summary>Rejects writes outside either fractional endpoint without changing the row.</summary>
    /// <param name="literal">Out-of-range SQL value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-0.5001")]
    [Arguments("1.2501")]
    public async Task RejectsInvalidInsertsAndUpdates(string literal)
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (0.5)", CancellationToken.None);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"INSERT INTO readings VALUES ({literal})", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync($"UPDATE readings SET value = {literal}", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT value FROM readings", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToDouble(rows[0][Reading])).IsEqualTo(Sample);
    }

    /// <summary>Creates the destination from the actual imported declaration.</summary>
    /// <returns>The destination database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var declaration = SqliteCheckPlan.Declare("value BETWEEN -0.5 AND 1.25", "REAL", Sample);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsTrue();
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE readings ({declaration})", CancellationToken.None);
        return db;
    }
}
