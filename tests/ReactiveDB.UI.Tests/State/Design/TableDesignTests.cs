// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Tests changes of a table definition before they are written.</summary>
public sealed class TableDesignTests
{
    /// <summary>Column of most tests.</summary>
    private const string Label = "label";

    /// <summary>New name of the renamed column.</summary>
    private const string Title = "title";

    /// <summary>Column that refers to another row.</summary>
    private const string Parent = "parent";

    /// <summary>Name of the index.</summary>
    private const string LabelIndex = "orders_label_idx";

    /// <summary>Verifies that typing in one field is one step that can be undone and made again.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task TypingIsOneStep()
    {
        var design = Create();
        foreach (var name in (string[])["t", "ti", "tit", Title])
        {
            design.Edit("name:1", table => DesignEdits.Rename(table, 1, name, design.Dialect));
        }

        await Assert.That(design.Current.Columns[1].Name).IsEqualTo(Title);
        await Assert.That(design.Current.Indexes[0].Parts).IsEquivalentTo([Title]);
        await Assert.That(design.Current.Checks[0].Expression).IsEqualTo("length(title) > 1");
        design.Undo();
        await Assert.That(design.Current).IsSameReferenceAs(design.Stored);
        await Assert.That(design.IsChanged).IsFalse();
        design.Redo();
        await Assert.That(design.Current.Columns[1].Name).IsEqualTo(Title);
        design.Discard();
        await Assert.That((design.IsChanged, design.CanRedo)).IsEqualTo((false, false));
    }

    /// <summary>Verifies that keys, references, checks and indexes go away with their column.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RemovedColumnsTakeTheirPartsAlong()
    {
        var design = Create();
        design.Edit(null, static table => DesignEdits.RemoveColumn(table, 1));
        var table = design.Current;
        await Assert.That(SqlList.Join(table.Columns, static column => column.Name)).IsEqualTo("id, parent");
        await Assert.That((table.Keys.Count, table.Checks.Count, table.Indexes.Count)).IsEqualTo((1, 0, 0));
        design.Edit(null, static other => DesignEdits.RemoveColumn(other, 1));
        await Assert.That(design.Current.ForeignKeys).IsEmpty();
        await Assert.That(DesignSteps.Write(design.Dialect, design.Stored, design.Current, []).Count).IsGreaterThan(0);
    }

    /// <summary>Verifies that a name typed twice by mistake can be corrected or removed without losing the key and the index of the first column.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SharedNamesKeepTheirParts()
    {
        var design = Create();
        design.Edit(null, table => DesignEdits.AddColumn(table, 0, design.Dialect.Types));
        design.Edit(null, table => DesignEdits.Rename(table, 0, Label, design.Dialect));
        design.Edit(null, table => DesignEdits.Rename(table, 0, Title, design.Dialect));
        await Assert.That(design.Current.Columns[0].Name).IsEqualTo(Title);
        await Assert.That(design.Current.Indexes[0].Parts).IsEquivalentTo([Label]);
        await Assert.That(design.Current.Checks[0].Expression).IsEqualTo("length(label) > 1");
        design.Edit(null, table => DesignEdits.Rename(table, 0, "id", design.Dialect));
        design.Edit(null, static table => DesignEdits.RemoveColumn(table, 0));
        await Assert.That(design.Current.Keys[0].Columns).IsEquivalentTo(["id"]);
    }

    /// <summary>Verifies the switches for the primary key, unique values and order.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SwitchesChangeKeys()
    {
        var design = Create();
        design.Edit(null, static table => DesignEdits.SetPrimary(table, 1, true, null));
        await Assert.That(design.Current.Keys[0].Columns).IsEquivalentTo(["id", Label]);
        await Assert.That(design.Current.Columns[1].Required).IsTrue();
        design.Edit(null, static table => DesignEdits.SetPrimary(table, 0, false, null));
        design.Edit(null, static table => DesignEdits.SetPrimary(table, 1, false, null));
        await Assert.That(DesignEdits.IndexOf(design.Current.Keys, static key => key.IsPrimary)).IsEqualTo(-1);
        design.Edit(null, static table => DesignEdits.SetUnique(table, 1, true));
        await Assert.That(DesignEdits.IsUnique(design.Current, Label)).IsTrue();
        design.Edit(null, static table => DesignEdits.SetUnique(table, 1, false));
        await Assert.That(DesignEdits.IsUnique(design.Current, Label)).IsFalse();
        design.Edit(null, static table => DesignEdits.Move(table, 1, -1));
        await Assert.That(design.Current.Columns[0].Name).IsEqualTo(Label);
        var before = design.Current;
        design.Edit(null, static table => DesignEdits.Move(table, 0, -1));
        await Assert.That(design.Current).IsSameReferenceAs(before);
    }

    /// <summary>Verifies that keys follow a column that gets its name after its other settings.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ColumnsCanBeNamedLast()
    {
        const int first = 3;
        const int added = 3;
        const int last = first + 1;
        const int keys = 2;
        var design = Create();
        for (var index = first; index < first + added; index++)
        {
            design.Edit(null, table => DesignEdits.AddColumn(table, table.Columns.Count, design.Dialect.Types));
        }

        design.Edit(null, static table => DesignEdits.SetPrimary(table, first, true, null));
        design.Edit(null, static table => DesignEdits.SetUnique(table, last, true));
        var columns = design.Current.Columns;
        await Assert.That((DesignEdits.IsPrimary(design.Current, columns[last].Name), DesignEdits.IsUnique(design.Current, columns[first].Name))).IsEqualTo((false, false));
        design.Edit(null, table => DesignEdits.Rename(table, first, "region", design.Dialect));
        await Assert.That(design.Current.Keys[0].Columns).IsEquivalentTo(["id", "region"]);

        // The columns that never got a name are left out together with their keys.
        var table = DesignEdits.WithoutBlanks(design.Current);
        await Assert.That(SqlList.Join(table.Columns, static column => column.Name)).IsEqualTo("id, label, parent, region");
        await Assert.That(table.Keys.Count).IsEqualTo(keys);
    }

    /// <summary>Verifies that everything follows a column whose name is cleared before the new one is typed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NamesCanBeClearedFirst()
    {
        var design = Create();
        foreach (var name in (string[])[string.Empty, Title])
        {
            design.Edit(null, table => DesignEdits.Rename(table, 1, name, design.Dialect));
            await Assert.That(design.Current.Columns[1].Name.Trim()).IsEqualTo(name);
        }

        await Assert.That(design.Current.Keys[1].Columns).IsEquivalentTo([Title, "id"]);
        await Assert.That(design.Current.Indexes[0].Parts).IsEquivalentTo([Title]);
        await Assert.That(design.Current.Checks[0].Expression).IsEqualTo("length(title) > 1");
    }

    /// <summary>Verifies which names a column can have.</summary>
    /// <param name="name">Name.</param>
    /// <param name="problem">Expected problem, or an empty text.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("order", "")]
    [Arguments("größe", "")]
    [Arguments("2nd", "")]
    [Arguments("from", "from is a reserved word. Choose another name.")]
    [Arguments("first name", "first name can contain only letters, digits and underscores.")]
    [Arguments("ID", "Two columns are named ID.")]
    [Arguments("", "Enter a name for label.")]
    public async Task NamesAreChecked(string name, string problem)
    {
        var design = Create();
        design.Edit(null, table => DesignEdits.Rename(table, 1, name, design.Dialect));
        await Assert.That(DesignProblems.Find(design.Current, design.Dialect).GetValueOrDefault(1, string.Empty)).IsEqualTo(problem);
    }

    /// <summary>Verifies that changes stay when the stored table changed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ChangesSurviveAnotherStoredTable()
    {
        var design = Create();
        design.Edit(null, table => DesignEdits.Rename(table, 1, Title, design.Dialect));
        design.Edit(null, static table => DesignEdits.Set(table, 1, table.Columns[1] with { Type = "TEXT" }));
        var renamed = DesignEdits.Rename(design.Stored!, 1, Title, design.Dialect);
        design.Rebase(renamed with { Columns = SqlList.Map(renamed.Columns, static column => column with { Original = column.Name }) });
        await Assert.That(design.Current.Columns[1].Original).IsEqualTo(Title);
        await Assert.That(design.Current.Columns[1].Type).IsEqualTo("TEXT");
        await Assert.That(design.IsChanged).IsTrue();
        design.Discard();
        await Assert.That(design.Current).IsSameReferenceAs(design.Stored);
    }

    /// <summary>Verifies that a request takes over what the source or somebody else changed in a column, and keeps only its own changes.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OnlyRequestedChangesOfAColumnStay()
    {
        var design = Create();
        design.Edit(null, static table => DesignEdits.Set(table, 1, table.Columns[1] with { Required = true }));
        var stored = design.Stored!;
        design.Rebase(stored with { Columns = SqlList.Map(stored.Columns, static column => column with { Type = "TEXT", Default = "'none'" }) });
        foreach (var column in design.Current.Columns)
        {
            await Assert.That((column.Type, column.Default)).IsEqualTo(("TEXT", "'none'"));
        }

        await Assert.That(design.Current.Columns[1].Required).IsTrue();
    }

    /// <summary>Verifies suggested types.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="family">Expected kind of value.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("id", "Integer")]
    [Arguments("customerId", "Integer")]
    [Arguments("unit_price", "Decimal")]
    [Arguments("created_at", "Timestamp")]
    [Arguments("birthday", "Date")]
    [Arguments("opened_on", "Date")]
    [Arguments("is_active", "Boolean")]
    [Arguments("name", "Text")]
    [Arguments("", "Text")]
    public async Task NamesSuggestTypes(string name, string family)
    {
        foreach (var dialect in (ISqlDialect[])[SqlDialects.Native, SqlDialects.PostgreSql, SqlDialects.MySql, SqlDialects.SqlServer])
        {
            var type = TypeSuggestion.For(name, dialect.Types);
            await Assert.That(TypeMeaning.Shape(type).Family.ToString()).IsEqualTo(family);
            await Assert.That(TypeMeaning.Of(type, dialect)).IsNotEmpty();
        }
    }

    /// <summary>Verifies suggested index names.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task IndexNamesAreUnique()
    {
        const int longest = 60;
        var table = Create().Current;
        await Assert.That(DesignNames.Index(table, ["lower(\"Label\")", "id DESC"])).IsEqualTo("orders_lower_label_id_desc_idx");
        await Assert.That(DesignNames.Index(table, [Label])).IsEqualTo("orders_label_idx_2");
        await Assert.That(DesignNames.Index(table, [Label], LabelIndex)).IsEqualTo(LabelIndex);
        var wide = table with { Item = table.Item with { Name = new('t', longest) } };
        var name = DesignNames.Index(wide, [Label]);
        await Assert.That(name).EndsWith("_label_idx");
        await Assert.That(name.Length).IsLessThanOrEqualTo(longest);
    }

    /// <summary>Creates a stored table with every kind of part.</summary>
    /// <returns>The design.</returns>
    private static TableDesign Create()
    {
        var item = new CatalogItem(CatalogKind.Table, "orders", "main");
        var table = new TableModel(
            item,
            [new("id", "INTEGER", true, Original: "id"), new(Label, "VARCHAR", Original: Label), new(Parent, "INTEGER", Original: Parent)],
            [new(null, true, ["id"]), new(null, false, [Label, "id"])],
            [new(null, [Parent], item, ["id"], null, null)],
            [new(null, $"length({Label}) > 1")],
            [new(LabelIndex, false, [Label], null, null, null)]);
        return new(SqlDialects.Native, table, table);
    }
}
