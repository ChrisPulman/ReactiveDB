// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies logical values reconstructed from physical SQLite records.</summary>
public sealed class SqliteLogicalRowTests
{
    /// <summary>Source table name.</summary>
    private const string FixtureName = "sample";

    /// <summary>The physical integer value.</summary>
    private const long IntegerValue = 7L;

    /// <summary>The corresponding real value.</summary>
    private const double RealValue = 7D;

    /// <summary>REAL affinity restores compact integer encodings to doubles.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRestoresRealAffinityAndPreservesRawValues()
    {
        var real = SqliteTableInfo.Parse("CREATE TABLE sample(value REAL)").Columns[0];
        var raw = SqliteTableInfo.Parse("CREATE TABLE sample(value BLOB)").Columns[0];
        var row = new SqliteLogicalRow(1L, [IntegerValue]);
        await Assert.That(row.Read(real)).IsEqualTo((object)RealValue);
        await Assert.That(row.Read(raw)).IsEqualTo((object)IntegerValue);
    }

    /// <summary>Defaults apply only to absent trailing storage fields.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadDistinguishesExplicitNullFromAbsentDefault()
    {
        var column = SqliteTableInfo.Parse("CREATE TABLE sample(value INTEGER DEFAULT 7)").Columns[0];
        var explicitNull = new SqliteLogicalRow(1L, [null]);
        var absent = new SqliteLogicalRow(1L, []);
        await Assert.That(explicitNull.Read(column)).IsNull();
        await Assert.That(absent.Read(column)).IsEqualTo((object)IntegerValue);
    }

    /// <summary>A key cannot be reconstructed from missing physical storage.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRejectsMissingPrimaryKeyStorage()
    {
        var column = SqliteTableInfo.Parse("CREATE TABLE sample(value TEXT PRIMARY KEY) WITHOUT ROWID").Columns[0];
        var row = new SqliteLogicalRow(1L, []);
        await Assert.That(() => row.Read(column)).Throws<InvalidDataException>();
    }

    /// <summary>Catalog entries require SQL matching their table identity.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DescribeRejectsMissingSqlAndMismatchedNames()
    {
        var missingSql = new SqliteSchemaEntry("table", FixtureName, FixtureName, 1U, null);
        var mismatched = new SqliteSchemaEntry("table", FixtureName, FixtureName, 1U, "CREATE TABLE other(value TEXT)");
        await Assert.That(() => SqliteLogicalRow.Describe(missingSql)).Throws<InvalidDataException>();
        await Assert.That(() => SqliteLogicalRow.Describe(mismatched)).Throws<InvalidDataException>();
    }
}
