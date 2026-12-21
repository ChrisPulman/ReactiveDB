// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite import declarations and metadata validation.</summary>
public sealed class SqliteImportSchemaTests
{
    /// <summary>Profiles override affinity while unobserved columns use their declared affinity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaresObservedAndUnobservedStorage()
    {
        const string sql = "CREATE TABLE sample (a INTEGER, b NUMERIC, c REAL, d TEXT, e BLOB, f TEXT, g INTEGER, h BLOB, i REAL)";
        const int integerColumn = 5;
        const int realColumn = 6;
        const int textColumn = 7;
        const int blobColumn = 8;
        const double realValue = 1.5D;
        var info = SqliteTableInfo.Parse(sql);
        var profiles = new SqliteStorageProfile[info.Columns.Count];
        profiles[integerColumn].Observe(1L);
        profiles[realColumn].Observe(realValue);
        profiles[textColumn].Observe("text");
        profiles[blobColumn].Observe(Array.Empty<byte>());
        const string expected = "a BIGINT, b DOUBLE, c DOUBLE, d VARCHAR, e BLOB, f BIGINT, g DOUBLE, h VARCHAR, i BLOB";
        await Assert.That(SqliteImportSchema.Declaration(info.Columns, profiles)).IsEqualTo(expected);
    }

    /// <summary>Required columns and row identifier aliases are retained with key order.</summary>
    /// <param name="sql">Source declaration.</param>
    /// <param name="expected">Expected destination declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE sample (id INTEGER PRIMARY KEY, value TEXT NOT NULL, note BLOB)", "id BIGINT NOT NULL, value VARCHAR NOT NULL, note BLOB, PRIMARY KEY (id)")]
    [Arguments(
        "CREATE TABLE sample (first TEXT, second INTEGER, value REAL, PRIMARY KEY(second, first)) WITHOUT ROWID",
        "first VARCHAR NOT NULL, second BIGINT NOT NULL, value DOUBLE, PRIMARY KEY (second, first)")]
    [Arguments("CREATE TABLE sample (a TEXT PRIMARY KEY, b INTEGER)", "a VARCHAR, b BIGINT, PRIMARY KEY (a)")]
    public async Task RetainsNullabilityAndPrimaryKeyOrder(string sql, string expected)
    {
        var info = SqliteTableInfo.Parse(sql);
        await Assert.That(SqliteImportSchema.Declaration(info.Columns, new SqliteStorageProfile[info.Columns.Count])).IsEqualTo(expected);
    }

    /// <summary>Plain ASCII letters, digits after the first character and underscores are accepted.</summary>
    /// <param name="name">Candidate name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments("_id2")]
    [Arguments("ABC_xyz09")]
    public async Task AcceptsPlainNames(string name)
    {
        SqliteImportSchema.ValidateName(name);
        var info = SqliteTableInfo.Parse($"CREATE TABLE sample ({name} TEXT)");
        await Assert.That(SqliteImportSchema.Declaration(info.Columns, new SqliteStorageProfile[1])).IsEqualTo($"{name} VARCHAR");
    }

    /// <summary>Rejects names that cannot be safely embedded as destination identifiers.</summary>
    /// <param name="name">Invalid name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("1name")]
    [Arguments("a b")]
    [Arguments("a-b")]
    [Arguments("a.b")]
    [Arguments("é")]
    [Arguments("a\0b")]
    public async Task RejectsMalformedNames(string? name) =>
        await Assert.That(() => SqliteImportSchema.ValidateName(name!)).Throws<InvalidDataException>();

    /// <summary>A decoded quoted column name is still validated before declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidColumnName()
    {
        var info = SqliteTableInfo.Parse("CREATE TABLE sample (\"bad name\" TEXT)");
        await Assert.That(() => SqliteImportSchema.Declaration(info.Columns, new SqliteStorageProfile[1])).Throws<InvalidDataException>();
    }

    /// <summary>Null arguments and mismatched profile counts are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidArityAndNullArguments()
    {
        const int extraProfileCount = 2;
        var info = SqliteTableInfo.Parse("CREATE TABLE sample (a TEXT)");
        await Assert.That(static () => SqliteImportSchema.Declaration(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteImportSchema.Declaration(info.Columns, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => SqliteImportSchema.Declaration(info.Columns, [])).Throws<InvalidDataException>();
        await Assert.That(() => SqliteImportSchema.Declaration(info.Columns, new SqliteStorageProfile[extraProfileCount])).Throws<InvalidDataException>();
    }

    /// <summary>Invalid metadata cannot bypass ordinal, name or key-position checks.</summary>
    /// <param name="kind">Malformed layout to construct.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown test layout.</exception>
    [Test]
    [Arguments("duplicate-name")]
    [Arguments("negative-ordinal")]
    [Arguments("large-ordinal")]
    [Arguments("duplicate-key")]
    public async Task RejectsInvalidLayouts(string kind)
    {
        const int outOfRange = 2;
        var parsed = SqliteTableInfo.Parse("CREATE TABLE sample (a INTEGER, b TEXT)");
        SqliteColumnInfo[] columns = [parsed.Columns[0], parsed.Columns[1]];
        columns[1] = kind switch
        {
            "duplicate-name" => columns[1] with { Name = "A" },
            "negative-ordinal" => columns[1] with { Ordinal = -1 },
            "large-ordinal" => columns[1] with { Ordinal = outOfRange },
            "duplicate-key" => columns[1] with { PrimaryKeyOrdinal = 1 },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        if (kind == "duplicate-key")
        {
            columns[0] = columns[0] with { PrimaryKeyOrdinal = 1 };
        }

        await Assert.That(() => SqliteImportSchema.Declaration(columns, new SqliteStorageProfile[columns.Length])).Throws<InvalidDataException>();
    }
}
