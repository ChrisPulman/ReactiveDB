// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the messages for changes that a source cannot make.</summary>
public sealed class DialectMessageTests
{
    /// <summary>Whole number type that every source knows.</summary>
    private const string Whole = "INTEGER";

    /// <summary>Text type that every source knows.</summary>
    private const string Text = "VARCHAR(20)";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Text column.</summary>
    private const string Name = "name";

    /// <summary>Number column.</summary>
    private const string Size = "size";

    /// <summary>Stored index.</summary>
    private const string Index = "ix_items";

    /// <summary>Table that refers to the changed one.</summary>
    private const string Parts = "parts";

    /// <summary>New column.</summary>
    private const string Extra = "extra";

    /// <summary>Stored rows.</summary>
    private const long Rows = 3;

    /// <summary>Gets the stored definition.</summary>
    private static TableModel Stored { get; } = new(
        new(CatalogKind.Table, "items", "main"),
        [new(Id, Whole, true), new(Name, Text), new(Size, Whole)],
        [new("pk_items", true, [Id])],
        [],
        [new("ck_items", "size > 0")],
        [new(Index, false, [Name])])
    {
        Rows = Rows,
        ReferencedBy =
        [
            new(new(CatalogKind.Table, Parts, "main"), [new("item_id", Whole)], [], [new("fk_parts", ["item_id"], new(CatalogKind.Table, "items", "main"), [Id])], [], []),
        ],
    };

    /// <summary>Gets the definition that a form starts with.</summary>
    private static TableModel Edited => DialectEdit.Start(Stored);

    /// <summary>Gets every source with a design.</summary>
    private static ISqlDialect[] All => [SqlDialects.Native, SqlDialects.Sqlite, SqlDialects.PostgreSql, SqlDialects.MySql, SqlDialects.SqlServer];

    /// <summary>Mistakes that every source reports.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MistakesAreExplained()
    {
        foreach (var dialect in All)
        {
            await RefuseAsync(dialect, DialectEdit.Add(Edited, new(" ", Whole)), "name");
            await RefuseAsync(dialect, DialectEdit.Add(Edited, new(Name, Whole)), Name);
            await RefuseAsync(dialect, DialectEdit.Add(Edited, new(Extra, Whole, true)), "Enter a default for extra");
            await RefuseAsync(dialect, DialectEdit.Drop(Edited, Size), Size);
            await RefuseAsync(dialect, DialectEdit.Drop(Edited, Name), Name);
            await RefuseAsync(dialect, Edited with { Columns = [] }, "column");
            await RefuseAsync(dialect, Edited with { Indexes = [.. Edited.Indexes, new("ix_missing", false, ["missing"])] }, "missing");
            await RefuseAsync(dialect, DialectEdit.Drop(Edited, Id) with { Keys = [] }, Parts);
            await RefuseAsync(dialect, Edited with { Keys = [] }, Parts);
            await RefuseAsync(dialect, Edited with { ForeignKeys = [new("fk_self", [Size], Stored.Item, [Id], "EXPLODE")] }, "EXPLODE");
        }
    }

    /// <summary>Limits of single sources are named.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitsAreExplained()
    {
        var numbered = DialectEdit.Edit(Edited, Size, static column => column with { IsIdentity = true });
        var partial = Edited with { Indexes = [new(Index, false, [Name], Filter: "size > 1")] };
        var expression = Edited with { Indexes = [new(Index, false, ["lower(name)"])] };
        var moved = DialectEdit.Rotate(Edited, 1);
        await RefuseAsync(SqlDialects.Native, DialectEdit.Add(Edited, new(Extra, "BANANA")), "BANANA is not a type");
        await RefuseAsync(SqlDialects.Native, DialectEdit.Rename(Edited, Name, "full name"), "letters, digits and underscores");
        await RefuseAsync(SqlDialects.Native, DialectEdit.Rename(Edited, Name, "from"), "from");
        await RefuseAsync(SqlDialects.Native, numbered, Size);
        await RefuseAsync(SqlDialects.Native, partial, Index);
        await RefuseAsync(SqlDialects.Native, DialectEdit.Add(Edited, new(Extra, Whole, Computed: "size * 2")), Extra);
        await RefuseAsync(SqlDialects.Sqlite, numbered, "primary key");
        await RefuseAsync(SqlDialects.Sqlite, DialectEdit.Retype(Edited, Name, "TEXT NOT NULL"), "is not a type");
        await RefuseAsync(SqlDialects.PostgreSql, moved, "cannot change the order");
        await RefuseAsync(SqlDialects.PostgreSql, DialectEdit.Insert(Edited, new(Extra, Whole)), "at the end");
        await RefuseAsync(SqlDialects.MySql, numbered, "numbers rows only in a key");
        await RefuseAsync(SqlDialects.MySql, partial, "condition");
        await RefuseAsync(SqlDialects.MySql, Edited with { ForeignKeys = [new("fk_self", [Size], Stored.Item, [Id], "SET DEFAULT")] }, "cannot set the default");
        await RefuseAsync(SqlDialects.SqlServer, numbered, "cannot start or stop numbering");
        await RefuseAsync(SqlDialects.SqlServer, expression, "contain only columns");
        await RefuseAsync(SqlDialects.SqlServer, moved, "cannot change the order");
    }

    /// <summary>Values without a form in a source are refused.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedValuesAreExplained()
    {
        await ThrowsAsync(static () => SqlDialects.PostgreSql.Literal("a\0b"), "zero character");
        await ThrowsAsync(static () => SqlDialects.MySql.Literal(double.NaN), "infinity");
        await ThrowsAsync(static () => SqlDialects.SqlServer.Literal(double.PositiveInfinity), "infinity");
        await ThrowsAsync(static () => SqlDialects.SqlServer.Literal(TimeSpan.FromDays(1)), "24 hours");
        await ThrowsAsync(static () => SqlDialects.MySql.Literal(new()), "no SQL form");
    }

    /// <summary>Files and links read rows, and say why they have no design.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlySourcesHaveNoDesign()
    {
        var file = new CatalogItem(CatalogKind.Table, "/data/it's.parquet");
        var files = SqlDialects.Files(static item => FileFormats.SqlSource(item.Name)!);
        await Assert.That(files.Relation(file)).IsEqualTo("read_parquet('/data/it''s.parquet')");
        foreach (var dialect in (ISqlDialect[])[files, SqlDialects.Link])
        {
            await Assert.That(dialect.Features & DialectFeatures.Design).IsEqualTo(DialectFeatures.None);
            await ThrowsAsync(() => dialect.Create(Stored), "can");
            await ThrowsAsync(() => dialect.Alter(Stored, Edited), "can");
            await ThrowsAsync(() => dialect.Drop(file), "can");
        }
    }

    /// <summary>Entries that nobody can remove are refused.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FoldersCannotBeRemoved()
    {
        foreach (var dialect in All)
        {
            await ThrowsAsync(() => dialect.Drop(new(CatalogKind.Folder, "Tables")), "cannot be removed");
        }
    }

    /// <summary>Expects a change to be refused.</summary>
    /// <param name="dialect">Dialect.</param>
    /// <param name="after">Requested definition.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RefuseAsync(ISqlDialect dialect, TableModel after, string message) =>
        ThrowsAsync(() => dialect.Alter(Stored, after), message);

    /// <summary>Expects a message for a form.</summary>
    /// <param name="action">Action that fails.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Completion.</returns>
    private static async Task ThrowsAsync(Func<object> action, string message)
    {
        string? text = null;
        try
        {
            _ = action();
        }
        catch (ArgumentException error)
        {
            text = error.Message;
        }

        await Assert.That(text ?? $"accepted: {message}").Contains(message).And.DoesNotContain("accepted").And.DoesNotContain("Parameter");
    }
}
