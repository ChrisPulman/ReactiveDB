// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests unsaved changes over the rows of a table.</summary>
public sealed class EditBufferTests
{
    /// <summary>Position of the key.</summary>
    private const int Id = 0;

    /// <summary>Position of the required text.</summary>
    private const int Name = 1;

    /// <summary>Position of the optional number with a default.</summary>
    private const int Amount = 2;

    /// <summary>Position of the optional text.</summary>
    private const int Note = 3;

    /// <summary>Position of the computed column.</summary>
    private const int Double = 4;

    /// <summary>Two stored rows.</summary>
    private const string TwoRows = "1|a|5|x|10;2|b|NULL|y|NULL";

    /// <summary>Table of the tests.</summary>
    private static readonly TableModel Table = CreateTable();

    /// <summary>Typed text becomes a value, wrong text stays with a message, and every step can be undone and repeated.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CellsAreEdited()
    {
        using var rows = Rows(TwoRows);
        using var buffer = new EditBuffer(Table, rows, null);
        var marks = new EditMarks(buffer);
        await Assert.That(buffer.HasChanges.Value).IsFalse();
        await Assert.That(ReferenceEquals(buffer.Row(1), rows.Rows[1])).IsTrue();
        await Assert.That(buffer.Type(0, Amount, " 7 ")).IsNull();
        await Assert.That(buffer.Type(0, Amount, "seven")).IsEqualTo("Enter a whole number from -2,147,483,648 to 2,147,483,647.");
        await Assert.That(buffer.Text(0, Amount)).IsEqualTo("seven");
        await Assert.That(buffer.Set(1, Note, null)).IsNull();
        await Assert.That(buffer.Set(1, Amount, DefaultValue.Instance)).IsNull();
        await Assert.That(buffer.Type(1, Name, string.Empty)).IsNull();
        await Assert.That(buffer.Set(1, Name, null)).IsEqualTo("'name' needs a value.");
        await Assert.That(buffer.Type(1, Double, "1")).IsEqualTo("The source computes 'double', so it cannot be changed.");
        await Assert.That(Text(buffer)).IsEqualTo("1|a|seven|x|10;2||DEFAULT|NULL|NULL");
        await Assert.That($"{marks.Cell(0, Amount)} {marks.Cell(0, Name)} {marks.Cell(1, Note)} {marks.Cell(1, Name)} {marks.Row(0)}").IsEqualTo("Invalid Normal Changed Invalid Normal");
        await Assert.That(buffer.Summary.Value).IsEqualTo(new(0, rows.Count, 0, rows.Count));
        await Assert.That(buffer.Changes).Throws<InvalidOperationException>().WithMessage("Row 1 cannot be saved. Enter a whole number from -2,147,483,648 to 2,147,483,647.");
        buffer.Undo();
        await Assert.That(buffer.Type(0, Amount, "8")).IsNull();
        await Assert.That(buffer.CanRedo).IsFalse();
        await Assert.That(Describe(buffer.Changes())).IsEqualTo("Update 1: amount=8; Update 2: amount=DEFAULT, name=, note=NULL");
        while (buffer.CanUndo)
        {
            buffer.Undo();
        }

        await Assert.That(buffer.HasChanges.Value).IsFalse();
        await Assert.That(ReferenceEquals(buffer.Row(1), rows.Rows[1])).IsTrue();
        buffer.Redo();
        await Assert.That(buffer.Text(0, Amount)).IsEqualTo("7");
        await Assert.That(buffer.Type(0, Amount, "5")).IsNull();
        await Assert.That(buffer.HasChanges.Value).IsFalse();
        await Assert.That(buffer.CanUndo).IsTrue();
    }

    /// <summary>A change that was canceled does not land when its rows arrive nevertheless.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CanceledChangesDoNotLand()
    {
        using var rows = Rows(TwoRows);
        using var buffer = new EditBuffer(Table, rows, null);
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();
        await Assert.That(async () => await buffer.DeleteAsync(0, rows.Count, stopping.Token)).Throws<OperationCanceledException>();
        await Assert.That(buffer.HasChanges.Value).IsFalse();
        await Assert.That(buffer.Steps).IsEqualTo(0);
    }

    /// <summary>A new row is the same one after others above it were removed, and also after its removal was undone. No other one receives its values.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NewRowsKeepTheirIdentity()
    {
        using var rows = Rows(TwoRows);
        using var buffer = new EditBuffer(Table, rows, null);
        var (first, second) = (buffer.Add(), buffer.Add());
        var (removed, chosen) = (buffer.At(first)!, buffer.At(second)!);
        await Assert.That(removed.IsSame(chosen)).IsFalse();
        _ = await buffer.DeleteAsync(first, 1, CancellationToken.None);
        await Assert.That(buffer.Type(chosen, Name, "c")).IsNull();
        await Assert.That(buffer.Type(removed, Name, "x")).IsEqualTo("The new row does not exist any more, so the value was not changed.");
        await Assert.That(Text(buffer)).IsEqualTo($"{TwoRows};NULL|c|DEFAULT|NULL|DEFAULT");
        await Assert.That($"{buffer.Find(chosen.Key, second)} {buffer.Find(removed.Key, first)}").IsEqualTo($"{first} -1");
        rows.Replace([rows.Rows[0]]);
        await Assert.That(buffer.Find(chosen.Key, second)).IsEqualTo(1);
        buffer.Undo();
        buffer.Undo();
        await Assert.That(buffer.Type(removed, Name, "b")).IsNull();
        await Assert.That(buffer.At(1)!.IsSame(removed)).IsTrue();
        await Assert.That(buffer.Row(1)![Name]).IsEqualTo("b");
    }

    /// <summary>New rows follow the stored ones, also when more stored rows arrive, and deleted rows stay visible.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowsAreAddedAndDeleted()
    {
        using var rows = Rows(TwoRows);
        using var buffer = new EditBuffer(Table, rows, null);
        var marks = new EditMarks(buffer);
        var added = buffer.Add();
        var copy = buffer.Duplicate(0);
        await Assert.That($"{added} {copy} {buffer.Count}").IsEqualTo("2 3 4");
        await Assert.That(Text(buffer)).IsEqualTo($"{TwoRows};NULL|NULL|DEFAULT|NULL|DEFAULT;NULL|a|5|x|DEFAULT");
        await Assert.That(buffer.Problem()).IsEqualTo((added, Id, "'id' needs a value."));
        _ = buffer.Type(added, Id, "3");
        _ = buffer.Type(added, Name, "c");
        _ = buffer.Type(copy, Id, "4");
        await Assert.That(await buffer.DeleteAsync(1, 1, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(buffer.Type(1, Name, "z")).IsEqualTo("This row will be deleted. Undo the deletion to change it.");
        await Assert.That($"{marks.Row(0)} {marks.Row(1)} {marks.Row(added)} {marks.Cell(added, Name)} {marks.Cell(added, Note)}").IsEqualTo("Normal Deleted New Changed Normal");
        await Assert.That(Describe(buffer.Changes())).IsEqualTo("Delete 2: ; Insert: id=3, name=c; Insert: amount=5, id=4, name=a, note=x");
        await Assert.That(buffer.Summary.Value.Total).IsEqualTo(buffer.Count - 1);

        var announced = new List<int>();
        using var subscription = buffer.Changed!.Subscribe(announced.Add);
        rows.Replace([[0, "new", null, null, null], .. rows.Rows]);
        await Assert.That(announced[^1]).IsEqualTo(IRowSource.Everything);
        await Assert.That($"{marks.Row(1)} {marks.Row(added)} {marks.Row(added + 1)} {buffer.Row(added + 1)![Name]}").IsEqualTo("Normal Deleted New c");
        await Assert.That(await buffer.DeleteAsync(added, copy, CancellationToken.None)).IsEqualTo(copy);
        await Assert.That(Describe(buffer.Changes())).IsEqualTo("Delete 2: ");
        await Assert.That(await buffer.RevertAsync(0, buffer.Count, CancellationToken.None)).IsEqualTo(buffer.Count);
        await Assert.That(buffer.HasChanges.Value).IsFalse();
        buffer.Undo();
        buffer.Undo();
        await Assert.That(buffer.Summary.Value).IsEqualTo(new(1 + 1, 0, 1, 0));
        buffer.Clear();
        await Assert.That($"{buffer.CanUndo} {buffer.CanRedo} {buffer.Count}").IsEqualTo("False False 3");
    }

    /// <summary>A copied block fills cells in the shown column order, waits for rows that are not loaded and adds rows.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task BlocksArePasted()
    {
        using var rows = Rows("1|a|5|x|10;2|b|NULL|y|NULL;3|c|NULL|z|NULL", 1);
        using var buffer = new EditBuffer(Table, rows, null);
        var outcome = await buffer.PasteAsync(1, [Note, Amount, Double], "\"two\nlines\"\t7\t1\textra\r\n\tmany\r\nnew\t9\n", CancellationToken.None);
        await Assert.That(outcome).IsEqualTo(new(rows.Count, 1, 1, 1 + 1));
        await Assert.That(await SessionReader.TextAsync(buffer.ScanAsync(0, buffer.Count, CancellationToken.None)))
            .IsEqualTo("1|a|5|x|10;2|b|7|two\nlines|NULL;3|c|many|NULL|NULL;NULL|NULL|9|new|DEFAULT");
        await Assert.That(await buffer.FillAsync(0, buffer.Count, [Name, Double], "all", CancellationToken.None)).IsEqualTo(buffer.Count);
        await Assert.That(buffer.Row(rows.Count)![Name]).IsEqualTo("all");
        buffer.Undo();
        buffer.Undo();
        await Assert.That(buffer.HasChanges.Value).IsFalse();
        var lines = TestRows.Generate(EditBuffer.MaximumRows + 1, "\n", static index => index.ToString(CultureInfo.InvariantCulture));
        await Assert.That(async () => await buffer.PasteAsync(0, [Id], lines, CancellationToken.None)).Throws<InvalidOperationException>()
            .WithMessage($"Paste at most {EditBuffer.MaximumRows:N0} rows here. Import larger data instead.");
    }

    /// <summary>While the source still counts its rows, a pasted block changes the rows after the last known one, and it adds rows only after the real end.</summary>
    /// <param name="total">Stored rows.</param>
    /// <param name="added">Lines of the block after the last stored row.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(250, 0)]
    [Arguments(202, 1)]
    public async Task BlocksContinueInUncountedRows(int total, int added)
    {
        const string Block = "new\nnew\nnew";
        var lines = Block.Split('\n').Length;
        var counting = new Gate();
        var table = TestTable.Create("items", "id INTEGER!;name VARCHAR", "id");
        await using var pages = new TablePages(() => new GeneratedReader(total) { WaitCount = counting.Opened }, TestTable.Query(table));
        using var buffer = new EditBuffer(table, pages, null);
        await Eventually.HoldsAsync(() => pages.Status.Value is { IsLoading: false });
        await Assert.That(pages.HasMore).IsTrue();
        await Assert.That(await buffer.PasteAsync(pages.Count - 1, [Name], Block, CancellationToken.None)).IsEqualTo(new(lines, added, 0, 0));
        await Assert.That(buffer.Summary.Value).IsEqualTo(new(added, lines - added, 0, 0));
        counting.Open();
        await Eventually.HoldsAsync(() => !pages.HasMore);
        await Assert.That(buffer.Count).IsEqualTo(total + added);
    }

    /// <summary>A refused change is marked with the message of the source, and conflicts keep either change.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RefusalsAndConflictsAreShown()
    {
        const string Message = "Another row already has this value in 'name'.";
        using var rows = Rows("1|a|5|x|10;2|b|NULL|y|NULL;3|c|6|z|12;4|d|6|z|12");
        using var buffer = new EditBuffer(Table, rows, null);
        for (var index = 0; index < rows.Count - 1; index++)
        {
            _ = buffer.Type(index, Name, $"new {index}");
        }

        _ = await buffer.DeleteAsync(rows.Count - 1, 1, CancellationToken.None);
        _ = buffer.Changes();
        await Assert.That(buffer.Reject(new(Message) { Index = 1, Column = "name" })!.Index).IsEqualTo(1);
        await Assert.That(buffer.Error(1, Name)).IsEqualTo(Message);
        await Assert.That(buffer.Error(1, Note)).IsNull();
        await Assert.That(buffer.Problem()).IsNull();
        _ = buffer.Type(1, Name, "other");
        await Assert.That(buffer.Error(1, Name)).IsNull();
        await Assert.That(buffer.Reject(new(Message) { Index = -1 })).IsNull();

        _ = buffer.Changes();
        buffer.Resolve(new(0, SessionReader.Row("1|changed|9|x|18")), true);
        buffer.Resolve(new(1, null), true);
        buffer.Resolve(new(1 + 1, SessionReader.Row("3|c|7|z|14")), false);
        buffer.Resolve(new(rows.Count - 1, SessionReader.Row("4|d|7|z|14")), true);
        rows.Replace([.. Array.ConvertAll("1|changed|9|x|18;3|c|7|z|14;4|d|7|z|14".Split(';'), SessionReader.Row)]);
        await Assert.That(Text(buffer)).IsEqualTo("1|new 0|9|x|18;3|c|7|z|14;4|d|7|z|14;2|other|NULL|y|NULL");
        var changes = buffer.Changes();
        await Assert.That(TestRows.Text(changes[0].Original)).IsEqualTo("1|changed|9|x|18");
        await Assert.That(Describe(changes)).IsEqualTo("Update 1: name=new 0; Delete 4: ; Insert: amount=NULL, id=2, name=other, note=y");
    }

    /// <summary>Lists of accepted values are read from the column type and from checks as each source stores them.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="check">Condition, or empty.</param>
    /// <param name="expected">Values separated by commas.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("BOOLEAN", "", "true,false")]
    [Arguments("VARCHAR", "size IN ('S', 'it''s', 'L')", "S,it's,L")]
    [Arguments("VARCHAR", "((size)::text = ANY ((ARRAY['S'::character varying, 'M'::character varying])::text[]))", "S,M")]
    [Arguments("VARCHAR", "(size = ANY (ARRAY['S'::text, 'M'::text]))", "S,M")]
    [Arguments("VARCHAR", "([size]='M' OR [size]='S')", "M,S")]
    [Arguments("VARCHAR", "`size` in ('S','M')", "S,M")]
    [Arguments("INTEGER", "size IN (1, -2, 30)", "1,-2,30")]
    [Arguments("VARCHAR", "size IN ('S') OR size LIKE 'X%'", "")]
    [Arguments("VARCHAR", "size NOT IN ('S', 'M')", "")]
    [Arguments("VARCHAR", "other IN ('S', 'M')", "")]
    [Arguments("INTEGER", "size > 0", "")]
    public async Task ChoicesAreFound(string type, string check, string expected)
    {
        var table = TestTable.Create("shirts", $"id INTEGER!;size {type}", "id") with { Checks = check.Length == 0 ? [] : [new(null, check)] };
        using var rows = new MemoryRows(["id", "size"], []);
        using var buffer = new EditBuffer(table, rows, null);
        await Assert.That(string.Join(',', buffer.Choices(1))).IsEqualTo(expected);
    }

    /// <summary>Rows of a large table are pasted, changed and removed, saved together, and shown from the new state.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ChangesAreSavedFromPages()
    {
        const int Pasted = 500;
        const int Far = 9000;
        await using var source = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR, amount INTEGER); INSERT INTO items SELECT i, 'item ' || i, -i FROM range(10000) AS t(i)");
        var editor = new NativeRowEditor(source.WriteAsync, SqlDialects.Native);
        var table = editor.Prepare(TestTable.Create("items", "id INTEGER!;name VARCHAR;amount INTEGER", "id"));
        await using var pages = new TablePages(
            () => new NativeRelationReader(_ => source.Current, SqlDialects.Native),
            TestTable.Query(table, "id"));
        using var buffer = new EditBuffer(table, pages, null);
        await Eventually.HoldsAsync(() => pages.Status.Value is { IsExact: true, IsLoading: false });
        var pasted = await buffer.PasteAsync(Far, [Name, Amount], TestRows.Generate(Pasted, "\n", static index => $"pasted\t{index}"), CancellationToken.None);
        await Assert.That(pasted.Rows).IsEqualTo(Pasted);
        _ = await buffer.DeleteAsync(0, Pasted, CancellationToken.None);
        var added = await buffer.PasteAsync(buffer.Count, [Id, Name], TestRows.Generate(Pasted, "\n", static index => $"{-1 - index}\tadded"), CancellationToken.None);
        await Assert.That(added.Added).IsEqualTo(Pasted);
        var outcome = await editor.ApplyAsync(table, buffer.Changes(), CancellationToken.None);
        await Assert.That(outcome.Applied).IsEqualTo(buffer.Summary.Value.Total);
        buffer.Clear();
        pages.Refresh();
        await Eventually.HoldsAsync(() => pages.Status.Value is { IsExact: true, IsLoading: false } && buffer.Row(0)?[Id] is -Pasted);
        await Assert.That(await source.TextAsync("SELECT name, COUNT(*) FROM items WHERE name NOT LIKE 'item %' GROUP BY name ORDER BY name"))
            .IsEqualTo("added|500;pasted|500");
    }

    /// <summary>Creates the table of the tests.</summary>
    /// <returns>The table.</returns>
    private static TableModel CreateTable()
    {
        var table = TestTable.Create("things", "id INTEGER!;name VARCHAR!;amount INTEGER;note VARCHAR;double INTEGER", "id");
        return table with
        {
            Columns = Array.ConvertAll([.. table.Columns], static column => column.Name switch
            {
                "amount" => column with { Default = "1" },
                "double" => column with { Computed = "amount * 2" },
                _ => column,
            }),
        };
    }

    /// <summary>Creates stored rows.</summary>
    /// <param name="text">Rows separated by semicolons and values by vertical bars.</param>
    /// <param name="loaded">Number of rows in memory.</param>
    /// <returns>The rows.</returns>
    private static MemoryRows Rows(string text, int loaded = int.MaxValue) => new(RowProjector.Names(Table.Columns), Array.ConvertAll(text.Split(';'), SessionReader.Row), loaded);

    /// <summary>Formats every row.</summary>
    /// <param name="source">Rows.</param>
    /// <returns>Rows separated by semicolons.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(EditBuffer source) => TestRows.Generate(source.Count, ";", index => TestRows.Text(source.Row(index)));

    /// <summary>Describes changes.</summary>
    /// <param name="changes">Changes.</param>
    /// <returns>Kind, key and values of each change, with the columns in alphabetical order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Describe(IReadOnlyList<RowChange> changes) => TestRows.Generate(changes.Count, "; ", index =>
    {
        var change = changes[index];
        var values = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (name, value) in change.Values)
        {
            values.Add(name, value);
        }

        var parts = new List<string>();
        foreach (var (name, value) in values)
        {
            parts.Add($"{name}={TestRows.Text([value])}");
        }

        return $"{change.Kind}{(change.Original is null ? string.Empty : $" {change.Original[0]}")}: {string.Join(", ", parts)}";
    });
}
