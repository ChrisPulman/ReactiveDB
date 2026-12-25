// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Writes scripts of databases whose tables, views and functions use each other.</summary>
public sealed class ScriptFunctionTests
{
    /// <summary>A macro that a view reads.</summary>
    private const string Native = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, price INTEGER);
        CREATE MACRO dear(lowest) AS TABLE SELECT id FROM items WHERE price >= lowest;
        CREATE MACRO half(x) AS x / 2, (x, y) AS x / y;
        CREATE VIEW best AS SELECT id FROM dear(2);
        """;

    /// <summary>Functions that a condition, a view and a trigger need.</summary>
    private const string PostgreSql = """
        CREATE FUNCTION valid(amount integer) RETURNS boolean LANGUAGE sql IMMUTABLE AS 'SELECT amount > 0';
        CREATE TABLE items (id integer PRIMARY KEY, price integer CHECK (valid(price)));
        CREATE FUNCTION dear(lowest integer) RETURNS SETOF items LANGUAGE sql AS 'SELECT * FROM items WHERE price >= lowest';
        CREATE VIEW best AS SELECT id FROM dear(2);
        CREATE FUNCTION a_count() RETURNS bigint LANGUAGE sql AS 'SELECT count(*) FROM best';
        CREATE FUNCTION raise() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN NEW.price := NEW.price + (SELECT 0 * count(*) FROM items); RETURN NEW; END $$;
        CREATE TRIGGER raised BEFORE INSERT ON items FOR EACH ROW EXECUTE FUNCTION raise();
        """;

    /// <summary>A function that a view needs, and a procedure.</summary>
    private const string MySql = """
        CREATE TABLE items (id INT PRIMARY KEY, price INT);
        CREATE FUNCTION dear(lowest INT) RETURNS INT READS SQL DATA RETURN (SELECT min(id) FROM items WHERE price >= lowest);
        CREATE VIEW best AS SELECT dear(2) AS id;
        CREATE FUNCTION a_count() RETURNS INT READS SQL DATA RETURN (SELECT count(*) FROM best);
        CREATE PROCEDURE raise(amount INT) UPDATE items SET price = price + amount;
        """;

    /// <summary>Functions that a condition and a view need, one that is bound to them, and a procedure.</summary>
    private const string SqlServer = """
        CREATE FUNCTION valid(@amount int) RETURNS int AS BEGIN RETURN CASE WHEN @amount > 0 THEN 1 ELSE 0 END END
        GO
        CREATE TABLE items (id int PRIMARY KEY, price int CHECK (dbo.valid(price) = 1));
        GO
        CREATE FUNCTION dear(@lowest int) RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT id FROM dbo.items WHERE price >= @lowest
        GO
        CREATE VIEW best WITH SCHEMABINDING AS SELECT id FROM dbo.dear(2)
        GO
        CREATE FUNCTION a_count() RETURNS int WITH SCHEMABINDING AS BEGIN RETURN (SELECT count(*) FROM dbo.best) END
        GO
        /* Raises
           every price. */
        CREATE PROCEDURE raise @amount int AS UPDATE items SET price = price + @amount
        GO
        """;

    /// <summary>A script that first removes a database creates it again, also when it runs twice, with everything after what it needs.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FunctionsFollowWhatTheyUse(string adapter) => ModelSources.RunAsync(adapter, SourceOf(adapter), async (session, schema) =>
    {
        const string rows = "SELECT id FROM best";
        const int runs = 2;
        var count = $"SELECT {(adapter is Servers.SqlServer ? "dbo." : string.Empty)}a_count()";
        _ = await SessionReader.TextAsync(session, "INSERT INTO items VALUES (1, 1), (2, 2)");
        var before = await ObjectsAsync(session, schema);
        var contents = await ModelContents.ReadAsync(session.Catalog!, schema, null, CancellationToken.None);
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        var writer = new ScriptWriter(session, contents, new(session.Dialect, adapter) { HasDrops = true, HasRows = true }, text);
        await writer.WriteAsync(new Progress<WorkProgress>(), CancellationToken.None);
        for (var run = 0; run < runs; run++)
        {
            await Assert.That(async () => await SessionReader.TextAsync(session, text.ToString())).ThrowsNothing().Because(text.ToString());
            await Assert.That(await SessionReader.TextAsync(session, rows)).IsEqualTo("2");
            await Assert.That(await ObjectsAsync(session, schema)).IsEqualTo(before);
        }

        await Assert.That(adapter is ModelSources.Native or Servers.Sqlite ? "1" : await SessionReader.TextAsync(session, count)).IsEqualTo("1");
    });

    /// <summary>Selects the script of a source.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Statements.</returns>
    private static string SourceOf(string adapter) => adapter switch
    {
        Servers.PostgreSql => PostgreSql,
        Servers.MySql => MySql,
        Servers.SqlServer => SqlServer,
        Servers.Sqlite => "CREATE TABLE items (id INTEGER PRIMARY KEY, price INTEGER); CREATE VIEW best AS SELECT id FROM items WHERE price >= 2;",
        _ => Native,
    };

    /// <summary>Lists the tables, views and functions with their statements.</summary>
    /// <param name="session">Database.</param>
    /// <param name="schema">Schema of the test, or null.</param>
    /// <returns>Text to compare.</returns>
    private static async Task<string> ObjectsAsync(IDataSession session, CatalogItem? schema)
    {
        var contents = await ModelContents.ReadAsync(session.Catalog!, schema, null, CancellationToken.None);
        var lines = new List<string>();
        foreach (var table in contents.Tables)
        {
            lines.Add($"{table.Item.Name} {table.Triggers.Count} {table.Checks.Count}");
        }

        foreach (var routine in contents.Routines)
        {
            lines.Add($"{routine.Item.Name}({routine.Item.Arguments}) {routine.Definition?.Trim()}");
        }

        lines.Sort(StringComparer.Ordinal);
        return string.Join('\n', lines);
    }
}
