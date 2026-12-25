// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests edits of ReactiveDB tables in memory and in a file.</summary>
public sealed class NativeEditorTests
{
    /// <summary>Creates a small table with a unique column and a check.</summary>
    private const string PeopleSql =
        "CREATE TABLE people (id INTEGER PRIMARY KEY, code VARCHAR UNIQUE, age INTEGER NOT NULL DEFAULT 30 CHECK (age > 0), note VARCHAR);"
        + "INSERT INTO people VALUES (1, 'a', 10, NULL), (2, 'b', 20, 'x'), (3, 'c', 30, 'y')";

    /// <summary>Reads the small table.</summary>
    private const string PeopleQuery = "SELECT * FROM people ORDER BY id";

    /// <summary>Column with a unique constraint.</summary>
    private const string Code = "code";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Rows of the small table.</summary>
    private static readonly object?[][] PeopleRows = Array.ConvertAll("1|a|10|NULL;2|b|20|x;3|c|30|y".Split(';'), SessionReader.Row);

    /// <summary>Definition of the small table.</summary>
    private static readonly TableModel People = TestTable.Create("people", "id INTEGER!;code VARCHAR;age INTEGER!;note VARCHAR", Id, "main") with
    {
        Keys = [new(null, true, [Id]), new(null, false, [Code])],
        Checks = [new(null, "age > 0")],
    };

    /// <summary>Inserts, updates and deletes are stored together, defaults apply and unchanged columns keep their values.</summary>
    /// <param name="onDisk">Whether the database is a file.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChangesAreStoredTogether(bool onDisk)
    {
        await using var source = await NativeSource.OpenAsync(onDisk, PeopleSql);
        var outcome = await ApplyAsync(
            source,
            People,
            Change.Update(PeopleRows[0], "note=new;code=a2"),
            Change.Update(PeopleRows[1], "age=DEFAULT;note=NULL"),
            Change.Delete(PeopleRows[^1]),
            Change.Insert("id=4;code=d"),
            Change.Insert("id=5;code=NULL;age=50;note=it's"));
        await Assert.That(Change.Text(outcome)).IsEqualTo("5 stored");
        await Assert.That(TestRows.Column(outcome.InsertedKeys, 0)).IsEqualTo("4,5");
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a2|10|new;2|b|30|NULL;4|d|30|NULL;5|NULL|50|it's");
    }

    /// <summary>Two rows exchange unique values and two rows exchange keys within one save.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowsExchangeUniqueValuesAndKeys()
    {
        await using var source = await NativeSource.OpenAsync(false, PeopleSql);
        var outcome = await ApplyAsync(source, People, Change.Update(PeopleRows[0], "code=b"), Change.Update(PeopleRows[1], "code=a"));
        await Assert.That(Change.Text(outcome)).IsEqualTo("2 stored");
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|b|10|NULL;2|a|20|x;3|c|30|y");
        _ = await ApplyAsync(source, People, Change.Update(SessionReader.Row("1|b|10|NULL"), "id=3;note=was 1"), Change.Update(PeopleRows[^1], "id=1"));
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|c|30|y;2|a|20|x;3|b|10|was 1");
    }

    /// <summary>Rows changed or removed by another writer are reported with their current values, and nothing is stored.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ConflictsStoreNothing()
    {
        await using var source = await NativeSource.OpenAsync(false, PeopleSql);
        _ = await source.ExecuteAsync("UPDATE people SET note = 'other' WHERE id = 1");
        _ = await source.ExecuteAsync("DELETE FROM people WHERE id = 3");
        var outcome = await ApplyAsync(
            source,
            People,
            Change.Update(PeopleRows[1], "note=mine"),
            Change.Update(PeopleRows[0], "age=11"),
            Change.Delete(PeopleRows[^1]));
        await Assert.That(Change.Text(outcome)).IsEqualTo("0 stored, conflict 1 with 1|a|10|other, conflict 2 with missing");
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a|10|other;2|b|20|x");
    }

    /// <summary>A refused value names its row and column, and the changes before it are undone.</summary>
    /// <param name="change">Refused change.</param>
    /// <param name="expected">Position, column and message.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("code=a", "2 code: Another row already has this value in 'code'.")]
    [Arguments("id=1", "2 id: Another row already has this value in 'id'.")]
    [Arguments("age=NULL", "2 age: 'age' needs a value.")]
    [Arguments("age=-1", "2 age: The row breaks the rule age > 0.")]
    [Arguments("id=x", "2 id: The value in 'id' does not fit the type of the column.")]
    [Arguments("other=x", "2 other: The table has no column 'other'.")]
    public async Task RefusedValueNamesCell(string change, string expected)
    {
        await using var source = await NativeSource.OpenAsync(false, PeopleSql);
        var error = await Assert.That(async () => await ApplyAsync(
            source,
            People,
            Change.Delete(PeopleRows[1]),
            Change.Update(PeopleRows[0], "note=first"),
            Change.Update(PeopleRows[^1], change))).Throws<RowChangeException>();
        await Assert.That(Change.Text(error)).IsEqualTo(expected);
        await Assert.That(await source.TextAsync(PeopleQuery)).IsEqualTo("1|a|10|NULL;2|b|20|x;3|c|30|y");
    }

    /// <summary>References to missing rows and rows that others use are explained.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ReferencesAreExplained()
    {
        await using var source = await NativeSource.OpenAsync(false, $"{PeopleSql}; CREATE TABLE pets (id INTEGER PRIMARY KEY, owner INTEGER REFERENCES people(id)); INSERT INTO pets VALUES (1, 2)");
        var pets = TestTable.Create("pets", "id INTEGER!;owner INTEGER", Id) with { ForeignKeys = [new(null, ["owner"], People.Item, [Id])] };
        var missing = await Assert.That(async () => await ApplyAsync(source, pets, Change.Insert("id=2;owner=99"))).Throws<RowChangeException>();
        await Assert.That(Change.Text(missing)).IsEqualTo("0 owner: There is no matching row in 'people'.");
        var used = await Assert.That(async () => await ApplyAsync(source, People, Change.Delete(PeopleRows[0]), Change.Delete(PeopleRows[1]))).Throws<RowChangeException>();
        await Assert.That(Change.Text(used)).IsEqualTo("1 : Rows in 'pets' still use this row.");
    }

    /// <summary>Keys of any type find their rows, including several columns, text with quotes, UUID, timestamps and binary values.</summary>
    /// <param name="columns">Key columns with their types, separated by semicolons.</param>
    /// <param name="first">Key literals of the first row, separated by semicolons.</param>
    /// <param name="second">Key literals of the second row.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("a VARCHAR!", "'it''s ?'", "'It''s ?'")]
    [Arguments("a UUID!", "'123e4567-e89b-12d3-a456-426614174000'", "'123e4567-e89b-12d3-a456-426614174001'")]
    [Arguments("a TIMESTAMP!", "'2026-01-31 10:00:00.000001'", "'2026-01-31 10:00:00.000002'")]
    [Arguments("a TIMESTAMPTZ!", "'2026-01-31 10:00:00+01'", "'2026-01-31 10:00:00+00'")]
    [Arguments("a BLOB!", "'ab'", "'ac'")]
    [Arguments("a DECIMAL(38,10)!", "1234567890123456789012345678.1234567891", "1234567890123456789012345678.1234567892")]
    [Arguments("a HUGEINT!", "1", "99999999999999999999999999999999999999")]
    [Arguments("a DOUBLE!", "0.1", "0.2")]
    [Arguments("a INTEGER!;b VARCHAR!", "1;'a'", "1;'b'")]
    [Arguments("a DATE!;b INTEGER!;c UUID!", "'2026-01-31';1;'123e4567-e89b-12d3-a456-426614174000'", "'2026-01-31';2;'123e4567-e89b-12d3-a456-426614174000'")]
    public async Task KeysOfEveryTypeWork(string columns, string first, string second)
    {
        var names = string.Join(',', Array.ConvertAll(columns.Split(';'), static column => column[..1]));
        await using var source = await NativeSource.OpenAsync(
            false,
            $"CREATE TABLE t ({columns.Replace("!", string.Empty, StringComparison.Ordinal).Replace(';', ',')}, note VARCHAR, PRIMARY KEY ({names}));"
            + $"INSERT INTO t VALUES ({first.Replace(';', ',')}, 'one'), ({second.Replace(';', ',')}, 'two')");
        var table = TestTable.Create("t", $"{columns};note VARCHAR", names);
        var rows = await RowsAsync(source, table);
        await Assert.That(Change.Text(await ApplyAsync(source, table, Change.Update(rows[0], "note=changed"), Change.Delete(rows[1])))).IsEqualTo("2 stored");
        await Assert.That(await source.TextAsync("SELECT note FROM t")).IsEqualTo("changed");
        await Assert.That(Change.Text(await ApplyAsync(source, table, Change.Update(rows[1], "note=again")))).IsEqualTo("0 stored, conflict 0 with missing");
    }

    /// <summary>A composite key can change, also when its columns are named like SQL clauses.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CompositeKeyChanges()
    {
        await using var source = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE ways (from INTEGER, where INTEGER, tags VARCHAR[], PRIMARY KEY (from, where)); INSERT INTO ways VALUES (1, 2, ['a', 'b']), (2, 1, NULL)");
        var table = TestTable.Create("ways", "from INTEGER!;where INTEGER!;tags VARCHAR[]", "from,where");
        var rows = await RowsAsync(source, table);
        _ = await ApplyAsync(source, table, Change.Update(rows[0], "from=2;where=1"), Change.Update(rows[1], "from=1;where=2"));
        await Assert.That(await source.TextAsync("SELECT * FROM ways ORDER BY 1")).IsEqualTo("1|2|NULL;2|1|[\"a\", \"b\"]");
    }

    /// <summary>Lists, structures, maps and unions stay as they are when another column changes, and typed ones are stored.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NestedValuesAreKept()
    {
        const string Query = "SELECT * FROM n";
        await using var source = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE n (id INTEGER PRIMARY KEY, name VARCHAR DEFAULT 'none', list INTEGER[], part STRUCT(a INTEGER, b VARCHAR), pairs MAP(INTEGER, VARCHAR),"
            + "either UNION(num INTEGER, str VARCHAR));"
            + "INSERT INTO n VALUES (1, 'x', [1, 2], {'a': 1, 'b': 'y'}, MAP {1: 'z'}, union_value(num := 5))");
        var table = TestTable.Create(
            "n",
            "id INTEGER!;name VARCHAR;list INTEGER[];part STRUCT(a INTEGER, b VARCHAR);pairs MAP(INTEGER, VARCHAR);either UNION(num INTEGER, str VARCHAR)",
            Id);
        table = table with { Columns = Array.ConvertAll([.. table.Columns], static column => column.Name is "name" ? column with { Default = "'none'" } : column) };
        var rows = await RowsAsync(source, table);
        var before = await source.TextAsync(Query);
        _ = await ApplyAsync(source, table, Change.Update(rows[0], "name=renamed"));
        await Assert.That(await source.TextAsync(Query)).IsEqualTo(before.Replace("|x|", "|renamed|", StringComparison.Ordinal));
        rows = await RowsAsync(source, table);
        var typed = Change.Update(rows[0], "name=DEFAULT");
        foreach (var (column, text) in new[] { ("list", "[7, null]"), ("part", "{\"a\": 2, \"b\": \"é\"}"), ("pairs", "{\"3\": \"q\"}") })
        {
            typed = Change.With(typed, column, Parse(table, column, text));
        }

        _ = await ApplyAsync(source, table, typed, Change.With(Change.Insert("id=2"), "list", Parse(table, "list", "[]")));
        await Assert.That(await source.TextAsync("SELECT name, list, part, pairs FROM n ORDER BY id")).IsEqualTo("none|[7, null]|{\"a\": 2, \"b\": \"é\"}|{3: \"q\"};none|[]|NULL|NULL");
    }

    /// <summary>A key that the database assigns is returned.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task AssignedKeysAreReturned()
    {
        await using var source = await NativeSource.OpenAsync(false, "CREATE SEQUENCE ids START 7; CREATE TABLE s (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), data BLOB, day DATE)");
        var table = TestTable.Create("s", "id BIGINT!;data BLOB;day DATE", Id);
        var full = Change.With(Change.With(Change.Insert(string.Empty), "day", DateOnly.MinValue), "data", "é"u8.ToArray());
        var outcome = await ApplyAsync(source, table, full, Change.Insert(string.Empty), Change.Insert("id=DEFAULT"));
        await Assert.That(TestRows.Column(outcome.InsertedKeys, 0)).IsEqualTo("7,8,9");
        await Assert.That(await source.TextAsync("SELECT id, data IS NULL, day FROM s ORDER BY id")).IsEqualTo("7|false|0001-01-01;8|true|NULL;9|true|NULL");
    }

    /// <summary>A thousand mixed edits of a large table take little time.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [NotInParallel]
    public async Task ManyEditsOfLargeTableAreFast()
    {
        const int Edits = 1000;
        const int Step = 293;
        const int Limit = 20;
        const double Price = 0.5;
        string[] edits = ["delete", "insert", "code={0}", "name=edited"];
        await using var source = await NativeSource.OpenAsync(
            true,
            "CREATE TABLE big (id INTEGER PRIMARY KEY, name VARCHAR, amount DOUBLE, code INTEGER UNIQUE); INSERT INTO big SELECT i, 'name ' || i, i * 0.5, -i FROM range(300000) AS t(i)");
        var table = TestTable.Create("big", "id INTEGER!;name VARCHAR;amount DOUBLE;code INTEGER", Id);
        table = table with { Keys = [.. table.Keys, new(null, false, [Code])] };
        var changes = new RowChange[Edits];
        for (var index = 0; index < Edits; index++)
        {
            var id = index * Step;
            object?[] original = [id, $"name {id}", id * Price, -id];
            var edit = string.Format(CultureInfo.InvariantCulture, edits[index % edits.Length], index + 1);
            changes[index] = edit switch
            {
                "delete" => Change.Delete(original),
                "insert" => Change.With(Change.Insert("name=new"), Id, -1 - index),
                _ => Change.Update(original, edit),
            };
        }

        var start = Stopwatch.GetTimestamp();
        var outcome = await ApplyAsync(source, table, changes);
        await Assert.That(Stopwatch.GetElapsedTime(start)).IsLessThan(TimeSpan.FromSeconds(Limit));
        await Assert.That(outcome.Applied).IsEqualTo(Edits);
        await Assert.That(await source.TextAsync("SELECT count(*), sum(CASE WHEN name = 'edited' THEN 1 ELSE 0 END), sum(CASE WHEN code > 0 THEN 1 ELSE 0 END) FROM big")).IsEqualTo("300000|250|250");
    }

    /// <summary>Tables that cannot be edited say why, and the preview is a readable script.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task PreviewIsReadable()
    {
        await using var source = await NativeSource.OpenAsync(false, PeopleSql);
        var editor = new NativeRowEditor(source.WriteAsync, SqlDialects.Native);
        var script = editor.Preview(People, [Change.Update(PeopleRows[0], "note=it's;age=DEFAULT"), Change.Delete(PeopleRows[1]), Change.Insert("id=4"), Change.Insert(string.Empty)]);
        await Assert.That(script.ReplaceLineEndings("\n")).IsEqualTo(
            """
            BEGIN;
            DELETE FROM main.people WHERE id = 2;
            UPDATE main.people SET age = DEFAULT, note = 'it''s' WHERE id = 1;
            INSERT INTO main.people (id) VALUES (4);
            INSERT INTO main.people DEFAULT VALUES;
            COMMIT;
            """.ReplaceLineEndings("\n"));
        await Assert.That(editor.Prepare(People).ReadOnlyReason).IsNull();
        await Assert.That(editor.Prepare(People with { Keys = [] }).ReadOnlyReason).StartsWith("This table has no primary key");
        await Assert.That(editor.Prepare(People with { Item = People.Item with { Database = "side" } }).ReadOnlyReason).StartsWith("The rows of an attached database");
        await Assert.That(async () => await editor.ApplyAsync(People with { Keys = [] }, [], CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Changing a row twice is refused, and a value that stays the same stores nothing.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RepeatedChangesAreRefused()
    {
        await using var source = await NativeSource.OpenAsync(false, PeopleSql);
        var twice = await Assert.That(async () => await ApplyAsync(source, People, Change.Update(PeopleRows[0], "note=1"), Change.Delete(PeopleRows[0]))).Throws<RowChangeException>();
        await Assert.That(twice!.Index).IsEqualTo(1);
        await Assert.That(Change.Text(await ApplyAsync(source, People, Change.Update(PeopleRows[0], "note=NULL")))).IsEqualTo("0 stored");
    }

    /// <summary>Stores changes.</summary>
    /// <param name="source">Database.</param>
    /// <param name="table">Table.</param>
    /// <param name="changes">Changes.</param>
    /// <returns>The outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<ApplyOutcome> ApplyAsync(NativeSource source, TableModel table, params RowChange[] changes) =>
        new NativeRowEditor(source.WriteAsync, SqlDialects.Native).ApplyAsync(table, changes, CancellationToken.None);

    /// <summary>Reads a small table.</summary>
    /// <param name="source">Database.</param>
    /// <param name="table">Table.</param>
    /// <returns>Rows in the order of the model.</returns>
    private static async Task<object?[][]> RowsAsync(NativeSource source, TableModel table)
    {
        const int Limit = 100;
        await using var reader = new NativeRelationReader(_ => source.Current, SqlDialects.Native);
        return await reader.ReadAsync(TestTable.Query(table, string.Join(',', table.RowKey)), 0, Limit, CancellationToken.None);
    }

    /// <summary>Converts typed text for a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="text">Typed text.</param>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Parse(TableModel table, string column, string text) => ValueParser.Parse(text, ColumnFormats.For(null, table.Column(column)!.Type)).Value;
}
