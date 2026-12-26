// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks named type dependency restrictions and cascading removal.</summary>
public sealed class SqlNamedTypeDropTests
{
    /// <summary>Detaches both incoming keys without dropping the surviving child or unrelated constraints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CascadeRetainsUnrelatedKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, """
            CREATE TYPE tag AS INTEGER;
            CREATE TABLE a (id INTEGER PRIMARY KEY, value tag);
            CREATE TABLE b (id INTEGER PRIMARY KEY, value tag, parent INTEGER REFERENCES a(id));
            CREATE TABLE c (id INTEGER PRIMARY KEY);
            CREATE TABLE retained (x INTEGER REFERENCES a(id), y INTEGER REFERENCES b(id), z INTEGER REFERENCES c(id));
            CREATE TEMP MACRO tagged(n) AS n::tag;
            CREATE TABLE nested (v STRUCT(tag INTEGER, n tag));
            INSERT INTO c VALUES (1);
            """);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TYPE tag", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DROP TYPE tag CASCADE", token);
        await Assert.That(db.Current.Definitions.TemporaryMacros.IsEmpty).IsTrue();
        _ = await db.ExecuteSqlAsync("INSERT INTO retained VALUES (1, 2, 1)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO retained VALUES (1, 2, 3)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE nested", token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Unqualified casts in delayed macro bodies resolve against the search path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestrictMacroOnSearchPath()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE SCHEMA owned; CREATE TYPE owned.n AS INTEGER; CREATE MACRO m(x) AS CAST(x AS n); SET search_path = 'main,owned'");
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TYPE owned.n", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DROP TYPE owned.n CASCADE", token);
        await Assert.That(db.Current.Definitions.Macros.IsEmpty).IsTrue();
    }

    /// <summary>An absent type can be ignored explicitly and otherwise reports an error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingTypeRequiresIfExists()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("DROP TYPE IF EXISTS absent", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TYPE absent", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Restrictions preserve the entire graph; cascade removes nested aliases and dependent relations.</summary>
    /// <param name="suffix">Drop restriction spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" RESTRICT")]
    public async Task RestrictPreservesNestedDependents(string suffix)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(
            "CREATE TYPE base_number AS INTEGER; CREATE TYPE child_number AS base_number; "
            + "CREATE TABLE items (n child_number); INSERT INTO items VALUES (3); CREATE VIEW visible AS SELECT n FROM items",
            CancellationToken.None);
        var previous = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync($"DROP TYPE base_number{suffix}", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await ReadAsync(database.Current, "SELECT n FROM visible")).IsEqualTo("3");
        _ = await database.ExecuteSqlAsync("DROP TYPE base_number CASCADE", CancellationToken.None);
        await Assert.That(await ReadAsync(previous, "SELECT n FROM visible")).IsEqualTo("3");
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TYPE child_number", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TABLE items", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP VIEW visible", CancellationToken.None)).Throws<KeyNotFoundException>();
        _ = await database.ExecuteSqlAsync("CREATE TYPE base_number AS INTEGER", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DROP TYPE base_number", CancellationToken.None);
    }

    /// <summary>Schema restrictions include types and cascade follows dependencies into other schemas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaCascadeRemovesOutsideTypeDependents()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(
            "CREATE SCHEMA owned; CREATE TYPE owned.number AS INTEGER; "
            + "CREATE TYPE outside_number AS owned.number; CREATE TABLE items (n outside_number)",
            CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP SCHEMA owned", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync("DROP SCHEMA owned CASCADE", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TYPE outside_number", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TABLE items", CancellationToken.None)).Throws<KeyNotFoundException>();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA owned", CancellationToken.None);
    }

    /// <summary>Stored macro signatures, defaults and generated casts all prevent restricted removal.</summary>
    /// <param name="definition">Dependent stored object.</param>
    /// <param name="drop">Removal proving cascade removed that object.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO typed(x) AS CAST(x AS main.number_kind)", "DROP MACRO typed")]
    [Arguments("CREATE MACRO typed(x) AS CAST(x AS STRUCT(a number_kind))", "DROP MACRO typed")]
    [Arguments("CREATE MACRO typed(x number_kind) AS x", "DROP MACRO typed")]
    [Arguments("CREATE MACRO typed(x := CAST(1 AS number_kind)) AS x", "DROP MACRO typed")]
    [Arguments("CREATE MACRO typed(x) AS CAST(x AS number_kind)", "DROP MACRO typed")]
    [Arguments("CREATE VIEW typed AS SELECT CAST(1 AS number_kind) AS n", "DROP VIEW typed")]
    [Arguments("CREATE TABLE typed (n INTEGER, g number_kind GENERATED ALWAYS AS (CAST(n AS number_kind)))", "DROP TABLE typed")]
    public async Task StoredDefinitionsParticipateInDrops(string definition, string drop)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TYPE number_kind AS INTEGER", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(definition, CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP TYPE number_kind RESTRICT", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync("DROP TYPE number_kind CASCADE", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync(drop, CancellationToken.None)).Throws<KeyNotFoundException>();
    }
}
