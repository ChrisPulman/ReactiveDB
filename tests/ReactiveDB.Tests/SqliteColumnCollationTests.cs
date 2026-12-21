// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks source collation tracking for SQLite import metadata.</summary>
public sealed class SqliteColumnCollationTests
{
    /// <summary>Retains effective collations without changing ordinary column metadata.</summary>
    /// <param name="constraint">Declared column collation constraints.</param>
    /// <param name="expected">Whether the effective collation is nonbinary.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", false)]
    [Arguments("COLLATE BINARY", false)]
    [Arguments("COLLATE binary", false)]
    [Arguments("COLLATE NOCASE", true)]
    [Arguments("COLLATE RTRIM", true)]
    [Arguments("COLLATE \"custom_collation\"", true)]
    [Arguments("COLLATE \"BiNaRy\"", false)]
    [Arguments("COLLATE NOCASE COLLATE BINARY", false)]
    [Arguments("COLLATE BINARY COLLATE NOCASE", true)]
    [Arguments("CONSTRAINT c COLLATE NOCASE", true)]
    public async Task EffectiveCollationIsTracked(string constraint, bool expected)
    {
        var table = SqliteTableInfo.Parse($"CREATE TABLE sample (value TEXT {constraint}, other INTEGER)");
        await Assert.That(table.Columns[0].HasNonBinaryCollation).IsEqualTo(expected);
        await Assert.That(table.Columns[0].DeclaredType).IsEqualTo("TEXT");
        await Assert.That(table.Columns[0].StorageOrdinal).IsEqualTo(0);
        await Assert.That(table.Columns[1].HasNonBinaryCollation).IsFalse();
    }
}
