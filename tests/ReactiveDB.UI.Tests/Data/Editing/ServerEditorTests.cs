// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests edits of tables in SQLite and in the servers of this computer.</summary>
public sealed class ServerEditorTests
{
    /// <summary>Creates a table with a key, a unique column, a default and a check.</summary>
    private const string PeopleSql =
        "CREATE TABLE @@people (id INTEGER NOT NULL PRIMARY KEY, code VARCHAR(5) UNIQUE, age INTEGER DEFAULT 30 NOT NULL, note VARCHAR(20), CONSTRAINT adult CHECK (age > 0))";

    /// <summary>Fills the table.</summary>
    private const string PeopleRows = "INSERT INTO @@people VALUES (1, 'a', 10, NULL), (2, 'b', 20, 'x'), (3, 'c', 30, 'y')";

    /// <summary>Reads the table.</summary>
    private const string PeopleQuery = "SELECT * FROM @@people ORDER BY id";

    /// <summary>Columns of the table.</summary>
    private const string PeopleColumns = "id INTEGER!;code VARCHAR(5);age INTEGER!;note VARCHAR(20)";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Outcome of one stored change.</summary>
    private const string OneStored = "1 stored";

    /// <summary>Column types of SQL Server with typed text that must be read again without a change.</summary>
    private const string SqlServerTypes = """
        bit=true
        tinyint=255
        smallint=-32768
        bigint=-9223372036854775808
        decimal(20,4)=1234567890123456.1234
        decimal(38,10)=-1234567890123456789012345678.0123456789
        numeric(38,0)=99999999999999999999999999999999999999
        money=-922337203685477.5808
        smallmoney=214748.3647
        real=0.1
        float=0.1
        varchar(40)=it's é 'x' @p0 [a]
        nvarchar(40)=日本 'x' 😀
        nvarchar(max)=line\none
        char(5)=ab cd
        nchar(5)=ab  é
        xml=<a b="1">x</a>
        varbinary(10)=0x00FF10
        varbinary(max)=0x00FF10
        binary(3)=0x00FF10
        uniqueidentifier=123e4567-e89b-12d3-a456-426614174000
        date=0001-01-01
        time(7)=23:59:59.1234567
        datetime2(7)=0001-01-01 00:00:00.0000001
        datetime2(0)=2026-01-31 10:00:00
        datetime=2026-01-31 10:00:00.997
        smalldatetime=2026-01-31 10:01:00
        datetimeoffset(7)=2026-01-31 10:00:00.1234567+02:00
        """;

    /// <summary>Lists the sources available on this computer.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => RelationalSource.Names();

    /// <summary>Inserts, updates and deletes are stored together, defaults apply and unchanged columns keep their values.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task ChangesAreStoredTogether(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var rows = await RowsAsync(source, people);
        var outcome = await ApplyAsync(
            source,
            people,
            Change.Update(rows[0], "note=new;code=a2"),
            Change.Update(rows[1], "age=DEFAULT;note=NULL"),
            Change.Delete(rows[^1]),
            Change.Insert("id=4;code=d;age=DEFAULT"),
            Change.Insert("id=5;code=NULL;age=50;note=it's"));
        await Assert.That(Change.Text(outcome)).IsEqualTo("5 stored");
        await Assert.That(TestRows.Column(outcome.InsertedKeys, 0)).IsEqualTo("4,5");
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a2|10|new;2|b|30|NULL;4|d|30|NULL;5|NULL|50|it's");
    }

    /// <summary>Rows changed or removed by another writer are reported with their current values, and nothing is stored.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task ConflictsStoreNothing(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var rows = await RowsAsync(source, people);
        _ = await source.ExecuteAsync("UPDATE @@people SET note = 'other' WHERE id = 1");
        _ = await source.ExecuteAsync("DELETE FROM @@people WHERE id = 3");
        var outcome = await ApplyAsync(source, people, Change.Update(rows[1], "note=mine"), Change.Update(rows[0], "age=11"), Change.Delete(rows[^1]));
        await Assert.That(Change.Text(outcome)).IsEqualTo("0 stored, conflict 1 with 1|a|10|other, conflict 2 with missing");
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a|10|other;2|b|20|x");
    }

    /// <summary>A refused value names its row and column, and the changes before it are undone.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task RefusedValuesNameCell(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var rows = await RowsAsync(source, people);
        (string Change, string Expected)[] cases =
        [
            ("code=a", "2 code: Another row already has this value in 'code'."),
            ("id=1", "2 id: Another row already has this value in 'id'."),
            ("age=NULL", "2 age: 'age' needs a value."),
            ("age=-1", "2 age: The row breaks the rule age > 0."),
            ("code=much too long", "2 code: The value in 'code' is too long."),
            ("age=x", "2 age: The value in 'age' does not fit the type of the column."),
        ];
        const int Loose = 2;

        // SQLite stores text of any length, and text in a number column.
        foreach (var (change, expected) in name == ProviderDialect.Sqlite.Name ? cases[..^Loose] : cases)
        {
            var error = await Assert.That(async () => await ApplyAsync(source, people, Change.Delete(rows[1]), Change.Update(rows[0], "note=first"), Change.Update(rows[^1], change)))
                .Throws<RowChangeException>();
            await Assert.That(Change.Text(error)).IsEqualTo(expected);
        }

        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a|10|NULL;2|b|20|x;3|c|30|y");
    }

    /// <summary>Rows exchange optional unique values, move to the key of the next row, and are removed together with the rows that need them.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task DependentChangesFindTheirOrder(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var rows = await RowsAsync(source, people);
        _ = await ApplyAsync(source, people, Change.Update(rows[0], "code=b"), Change.Update(rows[1], "code=c"), Change.Update(rows[^1], "code=a"));
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|b|10|NULL;2|c|20|x;3|a|30|y");
        rows = await RowsAsync(source, people);
        _ = await ApplyAsync(source, people, Change.Update(rows[0], "id=2"), Change.Update(rows[1], "id=3"), Change.Update(rows[^1], "id=4"), Change.Insert("id=1;code=n"));
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|n|30|NULL;2|b|10|NULL;3|c|20|x;4|a|30|y");
        rows = await RowsAsync(source, people);
        var stuck = await Assert.That(async () => await ApplyAsync(source, people, Change.Update(rows[0], "id=2"), Change.Update(rows[1], "id=1"))).Throws<RowChangeException>();
        await Assert.That(Change.Text(stuck)).IsEqualTo("0 id: Another row already has this value in 'id'. To exchange values between rows, save one of them with another value first.");
        _ = await source.ExecuteAsync("CREATE TABLE @@tree (id INTEGER NOT NULL PRIMARY KEY, parent INTEGER, CONSTRAINT up FOREIGN KEY (parent) REFERENCES @@tree (id))");
        _ = await source.ExecuteAsync("INSERT INTO @@tree VALUES (1, NULL), (2, 1), (3, 2)");
        var tree = TestTable.Create("tree", "id INTEGER!;parent INTEGER", Id, source.Schema);
        rows = await RowsAsync(source, tree);
        _ = await ApplyAsync(source, tree, Change.Delete(rows[0]), Change.Delete(rows[1]), Change.Update(rows[^1], "parent=5"), Change.Insert("id=6;parent=5"), Change.Insert("id=5"));
        await Assert.That(await source.TextAsync("SELECT * FROM @@tree ORDER BY id")).IsEqualTo("3|5;5|NULL;6|5");
    }

    /// <summary>References to missing rows and rows that others use are explained.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task ReferencesAreExplained(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        _ = await source.ExecuteAsync("CREATE TABLE @@pets (id INTEGER NOT NULL PRIMARY KEY, owner INTEGER, CONSTRAINT keeper FOREIGN KEY (owner) REFERENCES @@people (id))");
        _ = await source.ExecuteAsync("INSERT INTO @@pets VALUES (1, 2)");
        var people = People(source);
        var rows = await RowsAsync(source, people);
        var pets = TestTable.Create("pets", "id INTEGER!;owner INTEGER", Id, source.Schema) with { ForeignKeys = [new("keeper", ["owner"], people.Item, [Id])] };
        var missing = await Assert.That(async () => await ApplyAsync(source, pets, Change.Insert("id=2;owner=99"))).Throws<RowChangeException>();
        await Assert.That(Change.Text(missing)).IsEqualTo("0 owner: There is no matching row in 'people'.");
        var used = await Assert.That(async () => await ApplyAsync(source, people, Change.Delete(rows[0]), Change.Delete(rows[1]))).Throws<RowChangeException>();
        await Assert.That(Change.Text(used)).IsEqualTo(name == ProviderDialect.Sqlite.Name ? "1 : Other rows still use this row." : "1 : Rows in 'pets' still use this row.");
    }

    /// <summary>Numbers that the source assigns are returned as keys, also when every value is a default.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task AssignedKeysAreReturned(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        var type = name switch
        {
            _ when name == ProviderDialect.Sqlite.Name => "INTEGER PRIMARY KEY",
            _ when name == ProviderDialect.PostgreSql.Name => "INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY",
            _ when name == ProviderDialect.MySql.Name => "INTEGER AUTO_INCREMENT PRIMARY KEY",
            _ => "INTEGER IDENTITY PRIMARY KEY",
        };
        _ = await source.ExecuteAsync($"CREATE TABLE @@items (id {type}, name VARCHAR(20) DEFAULT 'none')");
        var items = TestTable.Create("items", "id INTEGER!;name VARCHAR(20)", Id, source.Schema);
        items = items with { Columns = [items.Columns[0] with { IsIdentity = true }, items.Columns[1]] };
        var outcome = await ApplyAsync(source, items, Change.Insert("name=x"), Change.Insert(string.Empty), Change.Insert("id=DEFAULT;name=NULL"));
        await Assert.That(TestRows.Column(outcome.InsertedKeys, 0)).IsEqualTo("1,2,3");
        await Assert.That(await source.TextAsync("SELECT * FROM @@items ORDER BY id")).IsEqualTo("1|x;2|none;3|NULL");
    }

    /// <summary>Equal rows of a table without a key are changed one at a time when the source numbers its rows.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task RowsWithoutKeyAreEdited(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        _ = await source.ExecuteAsync("CREATE TABLE @@log (at INTEGER, line VARCHAR(20))");
        _ = await source.ExecuteAsync("INSERT INTO @@log VALUES (1, 'same'), (1, 'same'), (1, 'same')");
        var log = Editor(source).Prepare(TestTable.Create("log", "at INTEGER;line VARCHAR(20)", string.Empty, source.Schema));
        if (name == ProviderDialect.MySql.Name || name == ProviderDialect.SqlServer.Name)
        {
            await Assert.That(log.ReadOnlyReason).StartsWith("This table has no primary key");
            return;
        }

        var rows = await RowsAsync(source, log);
        await Assert.That(RowIdentity.VisibleColumns(log)).IsEqualTo(log.Columns.Count - 1);
        var outcome = await ApplyAsync(source, log, Change.Update(rows[1], "line=changed"), Change.Delete(rows[^1]), Change.Insert("at=2"));
        await Assert.That(outcome.InsertedKeys[0]).IsNotNull();
        await Assert.That(await source.TextAsync("SELECT * FROM @@log ORDER BY at, line")).IsEqualTo("1|changed;1|same;2|NULL");
        var gone = await ApplyAsync(source, log, Change.Delete(rows[^1]));
        await Assert.That(gone.Conflicts.Count).IsEqualTo(1);
    }

    /// <summary>Text typed for each type is stored, read again and shown as the same text, and rows with these values can be edited.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task TypedTextIsStoredExactly(string name)
    {
        await using var source = await RelationalSource.OpenAsync(name);
        var cases = Types(name).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var columns = Array.ConvertAll(cases, static line => $"c{line.GetHashCode(StringComparison.Ordinal):x8} {line[..line.IndexOf('=', StringComparison.Ordinal)]}");
        _ = await source.ExecuteAsync($"CREATE TABLE @@types (id INTEGER NOT NULL PRIMARY KEY, {string.Join(", ", columns)}, note VARCHAR(20))");
        var table = TestTable.Create("types", $"id INTEGER!;{string.Join(';', columns)};note VARCHAR(20)", Id, source.Schema);
        var insert = Change.Insert("id=1");
        for (var index = 0; index < cases.Length; index++)
        {
            var column = table.Columns[index + 1];
            var parsed = ValueParser.Parse(cases[index][(cases[index].IndexOf('=', StringComparison.Ordinal) + 1)..], ColumnFormats.For(source.Provider, column.Type));
            await Assert.That(parsed.Error).IsNull().Because(cases[index]);
            insert = Change.With(insert, column.Name, parsed.Value);
        }

        await Assert.That(Change.Text(await ApplyAsync(source, table, insert))).IsEqualTo(OneStored);
        var stored = (await RowsAsync(source, table))[0];
        for (var index = 0; index < cases.Length; index++)
        {
            var type = table.Columns[index + 1].Type;
            await Assert.That($"{type}={ValueText.For(stored[index + 1], ColumnFormats.For(source.Provider, type))}").IsEqualTo(cases[index]);
        }

        await Assert.That(Change.Text(await ApplyAsync(source, table, Change.Update(stored, "note=edited")))).IsEqualTo(OneStored);
        var again = (await RowsAsync(source, table))[0];
        stored[^1] = "edited";
        await Assert.That(ValueComparer.SameRow(again, stored, stored.Length)).IsTrue();
        await Assert.That(Change.Text(await ApplyAsync(source, table, Change.Delete(again)))).IsEqualTo(OneStored);
    }

    /// <summary>Many edits are stored together in an acceptable time, also when every key moves to the place of the next row.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task ManyEditsAreStored(string name)
    {
        const int Rows = 1000;
        const int Limit = 60;
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        _ = await ApplyAsync(source, people, [.. Array.ConvertAll(await RowsAsync(source, people), Change.Delete), .. Generate(static (_, id) => Change.Insert($"id={id};code={id};note=row"))]);
        var rows = await RowsAsync(source, people, Rows);
        var outcome = await ApplyAsync(source, people, Generate((index, id) => Change.Update(rows[index], $"id={id + 1};note=moved")));
        await Assert.That(System.Diagnostics.Stopwatch.GetElapsedTime(start)).IsLessThan(TimeSpan.FromSeconds(Limit));
        await Assert.That(outcome.Applied).IsEqualTo(Rows);
        await Assert.That(await source.TextAsync("SELECT COUNT(*), MIN(id), MAX(id), MIN(note) FROM @@people")).IsEqualTo("1000|2|1001|moved");

        static RowChange[] Generate(Func<int, int, RowChange> create)
        {
            var changes = new RowChange[Rows];
            for (var index = 0; index < Rows; index++)
            {
                changes[index] = create(index, index + 1);
            }

            return changes;
        }
    }

    /// <summary>Messages of triggers are shown, and a change that a trigger ignores is not reported as stored.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task TriggersAreRespected()
    {
        await using var source = await OpenPeopleAsync(ProviderDialect.Sqlite.Name);
        _ = await source.ExecuteAsync("CREATE TRIGGER closed BEFORE UPDATE ON people WHEN old.id = 1 BEGIN SELECT RAISE(ABORT, 'The first person is closed.'); END");
        _ = await source.ExecuteAsync("CREATE TRIGGER silent BEFORE DELETE ON people BEGIN SELECT RAISE(IGNORE); END");
        var people = People(source);
        var rows = await RowsAsync(source, people);
        var refused = await Assert.That(async () => await ApplyAsync(source, people, Change.Update(rows[0], "note=new"))).Throws<RowChangeException>();
        await Assert.That(refused!.Message).Contains("The first person is closed.");
        var ignored = await Assert.That(async () => await ApplyAsync(source, people, Change.Delete(rows[0]))).Throws<RowChangeException>();
        await Assert.That(ignored!.Message).StartsWith("The source accepted this change but did not store it.");
    }

    /// <summary>The preview is a script that stores the same changes.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task PreviewCanRun(string name)
    {
        await using var source = await OpenPeopleAsync(name);
        var people = People(source);
        var rows = await RowsAsync(source, people);
        var script = Editor(source).Preview(people, [Change.Update(rows[0], "note=it's;age=DEFAULT"), Change.Delete(rows[1]), Change.Insert("id=4;note=a\\b")]);
        _ = await source.ExecuteAsync(script);
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a|30|it's;3|c|30|y;4|NULL|30|a\\b");
    }

    /// <summary>Lists column types with typed text that must be read again without a change.</summary>
    /// <param name="name">Source.</param>
    /// <returns>Lines with a type and a text.</returns>
    private static string Types(string name) => name switch
    {
        _ when name == ProviderDialect.Sqlite.Name => """
            INTEGER=-9223372036854775808
            REAL=0.1
            TEXT=it's é 'x' ?1 @p0
            BLOB=0x00FF10
            BOOLEAN=true
            """,
        _ when name == ProviderDialect.PostgreSql.Name => """
            smallint=-32768
            bigint=9223372036854775807
            numeric(20,4)=1234567890123456.1234
            real=0.1
            double precision=0.1
            boolean=true
            text=it's é 'x' @p0 $1
            character(5)=ab  é
            bytea=0x00FF10
            date=2026-01-31
            time without time zone=23:59:59.123456
            timestamp without time zone=2026-01-31 00:00:00
            timestamp with time zone=2026-01-31 10:00:00.123456+00:00
            uuid=123e4567-e89b-12d3-a456-426614174000
            json={"a": [1, null]}
            integer[]={1,2}
            """,
        _ when name == ProviderDialect.SqlServer.Name => SqlServerTypes,
        _ => """
            tinyint(1)=true
            tinyint(4)=-128
            smallint(5) unsigned=65535
            bigint(20) unsigned=18446744073709551615
            decimal(20,4)=1234567890123456.1234
            double=0.1
            varchar(40)=it's é 'x' \n @p0 ?
            varbinary(10)=0x00FF10
            date=2026-01-31
            time(6)=23:59:59.123456
            datetime(6)=2026-01-31 00:00:00
            timestamp(6)=2026-01-31 10:00:00.123456
            year(4)=2026
            enum('one','two')=two
            """,
    };

    /// <summary>Creates and fills the usual table.</summary>
    /// <param name="name">Source.</param>
    /// <returns>The source.</returns>
    private static async Task<RelationalSource> OpenPeopleAsync(string name)
    {
        var source = await RelationalSource.OpenAsync(name);
        _ = await source.ExecuteAsync(PeopleSql);
        if (source.Provider == ProviderDialect.SqlServer)
        {
            // The server gives a key without a name a new one each time.
            _ = await source.ExecuteAsync("""
                DECLARE @primary sysname = (SELECT name FROM sys.key_constraints WHERE type = 'PK' AND parent_object_id = OBJECT_ID('people'));
                DECLARE @unique sysname = (SELECT name FROM sys.key_constraints WHERE type = 'UQ' AND parent_object_id = OBJECT_ID('people'));
                EXEC sp_rename @primary, 'PRIMARY'; EXEC sp_rename @unique, 'code'
                """);
        }

        _ = await source.ExecuteAsync(PeopleRows);
        return source;
    }

    /// <summary>Describes the usual table.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The model.</returns>
    private static TableModel People(RelationalSource source)
    {
        var table = TestTable.Create("people", PeopleColumns, Id, source.Schema);
        return table with
        {
            Columns = Array.ConvertAll([.. table.Columns], static column => column.Name is "age" ? column with { Default = "30" } : column),
            Keys = [new("PRIMARY", true, [Id]), new(source.Provider == ProviderDialect.PostgreSql ? "people_code_key" : "code", false, ["code"])],
            Checks = [new("adult", "age > 0")],
        };
    }

    /// <summary>Creates an editor.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The editor.</returns>
    private static ServerRowEditor Editor(RelationalSource source) => new(source.Database, source.Provider, source.Dialect, ProviderCell.Read);

    /// <summary>Stores changes.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="changes">Changes.</param>
    /// <returns>The outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<ApplyOutcome> ApplyAsync(RelationalSource source, TableModel table, params RowChange[] changes) =>
        Editor(source).ApplyAsync(table, changes, CancellationToken.None);

    /// <summary>Reads a small table.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="count">Largest number of rows.</param>
    /// <returns>Rows in the order of the model.</returns>
    private static async Task<object?[][]> RowsAsync(RelationalSource source, TableModel table, int count = 100)
    {
        await using var reader = new ServerRelationReader(source.Database, source.Dialect, ProviderCell.Read);
        return await reader.ReadAsync(TestTable.Query(table, table.RowKey[0]), 0, count, CancellationToken.None);
    }
}
