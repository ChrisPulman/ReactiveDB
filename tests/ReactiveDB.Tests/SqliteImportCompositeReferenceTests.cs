// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks imported composite SQLite references and their column order.</summary>
public sealed class SqliteImportCompositeReferenceTests
{
    /// <summary>Reference mapping and nullable components survive a table import.</summary>
    /// <param name="table">Imported child table.</param>
    /// <param name="valid">Child values in the source reference order.</param>
    /// <param name="invalid">Reversed values that do not match the target.</param>
    /// <param name="first">First component of the first imported reference.</param>
    /// <param name="second">Second component of the first imported reference.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("child_reverse", "20,10", "10,20", 20L, 10L)]
    [Arguments("child_implicit", "2,1", "1,2", 2L, 1L)]
    public async Task CompositeReferencesPreserveTargetOrderAndNulls(string table, string valid, string invalid, long first, long second)
    {
        const int sourceRows = 5;
        const int nullFirstIndex = 2;
        const int nullSecondIndex = 3;
        const int bothNullIndex = 4;
        await using var data = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(data, true, CancellationToken.None);
        var db = new Database();
        _ = await SqliteMigration.ImportTablesAsync(db, source, ["child_reverse", "child_implicit", "parent"], 1, CancellationToken.None);

        var rows = await db.Current.QuerySql($"SELECT x, y FROM {table} ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(sourceRows);
        await Assert.That(rows[0]["x"]).IsEqualTo(first);
        await Assert.That(rows[0]["y"]).IsEqualTo(second);
        await Assert.That(rows[nullFirstIndex]["x"]).IsNull();
        await Assert.That(rows[nullSecondIndex]["y"]).IsNull();
        await Assert.That(rows[bothNullIndex]["x"]).IsNull();
        await Assert.That(rows[bothNullIndex]["y"]).IsNull();

        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"INSERT INTO {table} VALUES (6, {invalid})", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        _ = await db.ExecuteSqlAsync($"INSERT INTO {table} VALUES (6, {valid}), (7, NULL, 999), (8, 999, NULL), (9, NULL, NULL)", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM parent WHERE a = 1 AND b = 2", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Returns a SQLite-generated fixture with composite unique and primary reference targets.</summary>
    /// <returns>An independent portable SQLite snapshot.</returns>
    /// <remarks>The parent has PRIMARY KEY(b,a) and UNIQUE(c,d). Child references are (x,y) to (d,c),
    /// and (x,y) to the implicit primary key. Each child has two matching rows and three null-component rows.</remarks>
    private static MemoryStream Fixture()
    {
        const string encoded = "G/8PAMQ+1766My9DVd8tQZaTBSyPl2VQQCDHrj970twJCaQYhm4GElBIgSQe+NgYwpy4RcI0zfI2QeHzNpyGjwciPwB/d2441FJiS1uR7CGXm50e27vcMtsn50drl6YLCiR6jAEQAoiRMQIAApTEvoZoffhEAyD/A0DM/7jnn7EbsyKJChsamJ08WEvdU15m5Xzreuv8grGj7p/xvXPezPX2jXkj7mD3Ns3wxJwf9DNmamZ4vHdm2Yz65WZzK4o1m7vu/AOTM354cMKM+mV723znzIwf8DN+ot/PmtO1863jS7vZvOHcDaPC4mJmw9YRUqJlV/YQIWLXFCLWLRtdxKbU0kvY9eY112zmJ4an573daN50rikIC7uLic//112cHe5dbq2sXV2e8IQVleJKp+qi0qQGQB1CMAm/MCPJAVB8D/7ie1QtE6VJMpAKG1MnJFWal64B8PMb+I/fgA2RkJRAaWGSKAQ+v4J/+RXw9BdhhVWhkEmalwOg+RT8wy98y9d8CouIFgBaBMSGDgTgRqgEpK0IKSDzUuSf7QFAId/xDZ+BRoIl0G9BonL8A8E9WMfHfHQ+d0f1XPEBcP+Oz/lnL4sdcAdxZVago0LnmO0s8Ap7R6eHext7lxy3sFDy6yLOAQ==";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        compressed.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
