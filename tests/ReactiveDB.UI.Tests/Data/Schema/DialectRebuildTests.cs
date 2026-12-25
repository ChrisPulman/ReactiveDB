// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks what a SQLite table keeps when it is replaced with a copy.</summary>
public sealed class DialectRebuildTests
{
    /// <summary>Changed table.</summary>
    private const string People = "people";

    /// <summary>Column whose default changes.</summary>
    private const string City = "city";

    /// <summary>Query that counts the referring rows.</summary>
    private const string CountPets = "SELECT count(*) FROM pets";

    /// <summary>Views, triggers, indexes, references, collations and options survive a copy.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopiesKeepEverything() => DialectServer.OpenAsync(DialectEngine.Sqlite, static async source =>
    {
        await source.Run("""
            CREATE TABLE people (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT COLLATE NOCASE NOT NULL, city TEXT, size INTEGER, twice INTEGER GENERATED ALWAYS AS (size * 2) STORED) STRICT;
            CREATE TABLE pets (id INTEGER PRIMARY KEY, owner INTEGER REFERENCES people (id) ON DELETE CASCADE, name TEXT);
            CREATE TABLE log (text TEXT);
            CREATE INDEX people_name ON people (lower(name), city DESC) WHERE city IS NOT NULL;
            CREATE VIEW names AS SELECT name FROM people;
            CREATE TRIGGER people_log AFTER INSERT ON people BEGIN INSERT INTO log VALUES (NEW.name); END;
            INSERT INTO people (id, name, city, size) VALUES (1, 'Ann', 'Oslo', 3), (9, 'Bob', NULL, 4);
            DELETE FROM people WHERE id = 9;
            INSERT INTO pets VALUES (1, 1, 'Rex');
            """);
        var stored = (await source.Read(source.Table(People)))!;
        var after = DialectEdit.Rename(DialectEdit.Default(DialectEdit.Start(stored), City, "'Rome'"), "name", "title");
        await source.RunAsync(source.Dialect.Alter(stored, after with { Item = source.Table("persons") }));
        await Assert.That(await source.ValueAsync(CountPets)).IsEqualTo("1");
        await Assert.That(await source.ValueAsync("SELECT * FROM names")).IsEqualTo("Ann");
        await source.Run("INSERT INTO persons (title, size) VALUES ('Cleo', 5)");
        await Assert.That(await source.ValueAsync("SELECT id || city || twice FROM persons WHERE title = 'CLEO'")).IsEqualTo("10Rome10");
        await Assert.That(await source.ValueAsync("SELECT group_concat(text) FROM log")).IsEqualTo("Ann,Bob,Cleo");
        await Assert.That(await source.TryAsync("INSERT INTO persons (title, size) VALUES ('Dan', 'large')")).IsNotNull();
        await Assert.That(await source.TryAsync("INSERT INTO pets VALUES (2, 77, 'Tom')")).IsNotNull();
        await Assert.That(await source.ValueAsync("SELECT sql FROM sqlite_schema WHERE name = 'people_name'")).Contains("lower(");
        await source.Run("DELETE FROM persons WHERE id = 1");
        await Assert.That(await source.ValueAsync(CountPets)).IsEqualTo("0");
    });

    /// <summary>A new reference to missing rows stops the script and names the reason.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingRowsStopNewReferences() => DialectServer.OpenAsync(DialectEngine.Sqlite, static async source =>
    {
        await source.Run("CREATE TABLE owners (id INTEGER PRIMARY KEY); CREATE TABLE pets (id INTEGER PRIMARY KEY, owner INTEGER); INSERT INTO pets VALUES (1, 5);");
        var stored = (await source.Read(source.Table("pets")))!;
        var steps = source.Dialect.Alter(stored, DialectEdit.Start(stored) with { ForeignKeys = [new(null, ["owner"], source.Table("owners"), ["id"])] });
        var error = await source.TryAsync(source.Dialect.Script(steps));
        await Assert.That(error).Contains("a row of pets refers to a missing row");
        foreach (var statement in source.Dialect.Recovery)
        {
            _ = await source.TryAsync(statement);
        }

        await Assert.That(await source.ValueAsync(CountPets)).IsEqualTo("1");
        await Assert.That(await source.ValueAsync("PRAGMA foreign_keys")).IsEqualTo("1");
        await Assert.That(await source.ValueAsync("SELECT count(*) FROM sqlite_schema WHERE name LIKE '\\_%' ESCAPE '\\'")).IsEqualTo("0");
    });

    /// <summary>Tables with parts that a copy would lose are refused.</summary>
    /// <param name="definition">CREATE statement.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE people (id INTEGER PRIMARY KEY, city TEXT UNIQUE ON CONFLICT REPLACE)", "ON CONFLICT")]
    [Arguments("CREATE TABLE people (id INTEGER PRIMARY KEY, city TEXT REFERENCES towns (name) DEFERRABLE INITIALLY DEFERRED)", "DEFERRABLE")]
    [Arguments("CREATE VIRTUAL TABLE people USING fts5(city)", "extension")]
    [Arguments("CREATE TABLE people (id INTEGER PRIMARY KEY, city TEXT CHECK (city <> ''))", "check that cannot be read")]
    public async Task UnsupportedPartsAreRefused(string definition, string message)
    {
        var table = new TableModel(new(CatalogKind.Table, People), [new("id", "INTEGER"), new(City, "TEXT")], [], [], [], []) { Definition = definition };
        var error = Assert.Throws<ArgumentException>(() => _ = SqlDialects.Sqlite.Alter(table, DialectEdit.Default(DialectEdit.Start(table), City, "'x'")));
        await Assert.That(error.Message).Contains(message);
    }
}
