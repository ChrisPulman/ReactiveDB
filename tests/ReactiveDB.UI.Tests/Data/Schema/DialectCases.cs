// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Changes that every source must carry out on the tables of <see cref="DialectTables"/>.</summary>
internal static class DialectCases
{
    /// <summary>New column.</summary>
    private const string City = "city";

    /// <summary>New name of the quantity.</summary>
    private const string Amount = "amount";

    /// <summary>New name of the code.</summary>
    private const string ShortCode = "short_code";

    /// <summary>New name of the label.</summary>
    private const string Title = "title";

    /// <summary>New name of the table.</summary>
    private const string Sales = "sales";

    /// <summary>Default of the new column.</summary>
    private const string Fallback = "'none'";

    /// <summary>Length of longer text.</summary>
    private const int Longer = 60;

    /// <summary>Columns moved to the end.</summary>
    private const int Moved = 2;

    /// <summary>Gets every change.</summary>
    internal static IReadOnlyList<DialectCase> All { get; } = [.. Columns(), .. Types(), .. Values(), .. Constraints(), .. Whole()];

    /// <summary>Creates changes that add, remove, rename and move columns.</summary>
    /// <returns>The changes.</returns>
    private static DialectCase[] Columns() =>
    [
        new("add optional column", DialectTables.Orders, static (table, source) => DialectEdit.Add(table, new(City, source.TextOf(DialectTables.Short)))),
        new("add required column", DialectTables.Orders, static (table, source) => DialectEdit.Add(table, new(City, source.TextOf(DialectTables.Short), true, Fallback))),
        new("add several columns", DialectTables.Orders, static (table, source) => DialectEdit.Add(DialectEdit.Add(table, new(City, source.Integer)), new("weight", source.Integer, false, "5"))),
        new("add column between others", DialectTables.Orders, static (table, source) => DialectEdit.Insert(table, new(City, source.Integer)), DialectFeatures.ColumnOrder),
        new("add computed column", DialectTables.Orders, static (table, source) => DialectEdit.Add(table, new("total", source.Integer, Computed: "quantity * 2")), DialectFeatures.ComputedColumns),
        new("drop plain column", DialectTables.Orders, static (table, _) => DialectEdit.Drop(table, DialectTables.Note)),
        new("drop indexed column", DialectTables.Orders, static (table, _) => DialectEdit.Drop(table, DialectTables.Label) with { Indexes = [] }),
        new("drop column with a check", DialectTables.Orders, static (table, _) => DialectEdit.Drop(table, DialectTables.Quantity) with { Checks = [] }),
        new("drop unique column", DialectTables.Orders, static (table, _) => DialectEdit.Drop(table, DialectTables.Code) with { Keys = [table.Keys[0]] }) { Keeps = DialectTables.Label },
        new("replace column with the same name", DialectTables.Orders, Replace),
        new("rename plain column", DialectTables.Orders, static (table, _) => DialectEdit.Rename(table, DialectTables.Note, "remark")),
        new("rename referenced key column", DialectTables.Orders, static (table, _) => DialectEdit.Rename(table, DialectTables.Id, "number")),
        new("rename indexed column", DialectTables.Orders, static (table, _) => DialectEdit.Rename(table, DialectTables.Label, Title)) { Keeps = Title },
        new("rename checked column", DialectTables.Orders, static (table, _) => DialectEdit.Rename(table, DialectTables.Quantity, Amount)),
        new("exchange column names", DialectTables.Orders, static (table, _) => Exchange(table)) { Keeps = DialectTables.Note },
        new("reorder columns", DialectTables.Orders, static (table, _) => DialectEdit.Rotate(table, Moved), DialectFeatures.ColumnOrder),
    ];

    /// <summary>Creates changes of types, defaults and requirements.</summary>
    /// <returns>The changes.</returns>
    private static DialectCase[] Types() =>
    [
        new("widen plain number", DialectTables.Orders, static (table, source) => DialectEdit.Retype(table, DialectTables.Quantity, source.Long)),
        new("lengthen indexed text", DialectTables.Orders, static (table, source) => DialectEdit.Retype(table, DialectTables.Label, source.TextOf(Longer))),
        new("lengthen unique text", DialectTables.Orders, static (table, source) => DialectEdit.Retype(table, DialectTables.Code, source.TextOf(Longer))),
        new("change number to text", DialectTables.Orders, static (table, source) => DialectEdit.Retype(table, DialectTables.Price, source.TextOf(Longer))),
        new("widen referenced key", DialectTables.Orders, static (table, source) => DialectEdit.Retype(table, DialectTables.Id, source.Long)),
        new("widen key with two levels of references", DialectTables.Customers, static (table, source) => DialectEdit.Retype(table, DialectTables.Id, source.Long)) { Keeps = DialectTables.Name },
        new("widen key that the table itself refers to", DialectTables.Parts, WidenOwnKey) { Keeps = DialectTables.Name },
        new("require values", DialectTables.Orders, static (table, _) => DialectEdit.Require(table, DialectTables.Label, true)),
        new("allow missing values", DialectTables.Orders, static (table, _) => DialectEdit.Require(table, DialectTables.Code, false)),
        new("set default", DialectTables.Orders, static (table, _) => DialectEdit.Default(table, DialectTables.Note, "'it''s new'")),
        new("change default", DialectTables.Orders, static (table, _) => DialectEdit.Default(table, DialectTables.Quantity, "7")),
        new("remove default", DialectTables.Orders, static (table, _) => DialectEdit.Default(table, DialectTables.Quantity, null)),
        new("change type and default", DialectTables.Orders, RetypeWithDefault),
    ];

    /// <summary>Creates changes of numbered and computed columns.</summary>
    /// <returns>The changes.</returns>
    private static DialectCase[] Values() =>
    [
        new("start numbering rows", DialectTables.Parts, static (table, _) => Number(table, true), DialectFeatures.IdentityChanges) { Keeps = DialectTables.Name },
        new("stop numbering rows", DialectTables.Tickets, static (table, _) => Number(table, false), DialectFeatures.IdentityChanges) { Keeps = DialectTables.Name },
        new("rename numbered column", DialectTables.Tickets, static (table, _) => DialectEdit.Rename(table, DialectTables.Id, "number"), DialectFeatures.Identity) { Keeps = DialectTables.Name },
        new("change default beside a numbered column", DialectTables.Tickets, static (table, _) => DialectEdit.Default(table, DialectTables.Size, "4")) { Keeps = DialectTables.Name },
        new("change computed column", DialectTables.Tickets, static (table, _) => Compute(table, "size * 3"), DialectFeatures.ComputedColumns) { Keeps = DialectTables.Name },
        new("keep computed values", DialectTables.Tickets, static (table, _) => Compute(table, null), DialectFeatures.ComputedColumns) { Keeps = DialectTables.Name },
        new("drop computed column", DialectTables.Tickets, static (table, _) => DialectEdit.Drop(table, DialectTables.Total)) { Keeps = DialectTables.Name },
        new("rename column of a computed column", DialectTables.Tickets, static (table, _) => RenameSize(table), DialectFeatures.ComputedColumns) { Keeps = DialectTables.Name },
        new("widen column of a computed column", DialectTables.Tickets, WidenSize, DialectFeatures.ComputedColumns) { Keeps = DialectTables.Name },
        new("require column of a computed column", DialectTables.Tickets, RequireSize, DialectFeatures.ComputedColumns) { Keeps = DialectTables.Name },
    ];

    /// <summary>Creates changes of keys, references, checks and indexes.</summary>
    /// <returns>The changes.</returns>
    private static DialectCase[] Constraints() =>
    [
        new("add unique key", DialectTables.Orders, static (table, _) => table with { Keys = [.. table.Keys, new("uq_orders_label", false, [DialectTables.Label, DialectTables.Quantity])] }),
        new("drop unique key", DialectTables.Orders, static (table, _) => table with { Keys = [table.Keys[0]] }),
        new("rename unique key", DialectTables.Orders, static (table, _) => table with { Keys = [table.Keys[0], table.Keys[1] with { Name = "uq_code" }] }),
        new("replace primary key", DialectTables.Parts, static (table, _) => ReplaceKey(table)) { Keeps = DialectTables.Name },
        new("replace primary key that another table refers to", DialectTables.Orders, static (table, _) => table with
        {
            Keys = [new("pk_orders_both", true, [DialectTables.Code, DialectTables.Id]), table.Keys[1], new("uq_orders_id", false, [DialectTables.Id])],
        }),
        new("drop primary key", DialectTables.Lines, static (table, _) => table with { Keys = [] }) { Keeps = DialectTables.Label },
        new("change index that a reference uses", DialectTables.Lines, ChangeOrderIndex) { Keeps = DialectTables.Label },
        new("add check", DialectTables.Orders, static (table, _) => table with { Checks = [.. table.Checks, new("ck_orders_price", "price >= 0")] }),
        new("drop check", DialectTables.Orders, static (table, _) => table with { Checks = [] }),
        new("add reference", DialectTables.Orders, AddReference),
        new("drop reference", DialectTables.Orders, static (table, _) => table with { ForeignKeys = [] }),
        new("change action of a reference", DialectTables.Orders, static (table, _) => ChangeAction(table), DialectFeatures.ReferenceActions),
        new("add unique index", DialectTables.Orders, static (table, _) => AddIndex(table, new("ix_orders_both", true, [DialectTables.Code, DialectTables.Quantity]))),
        new("add partial index", DialectTables.Orders, AddPartialIndex, DialectFeatures.PartialIndexes),
        new("drop index", DialectTables.Orders, static (table, _) => table with { Indexes = [] }),
        new("change index", DialectTables.Orders, static (table, _) => table with { Indexes = [new(table.Indexes[0].Name, false, [DialectTables.Label, DialectTables.Code])] }),
        new("rename index", DialectTables.Orders, static (table, _) => table with { Indexes = [table.Indexes[0] with { Name = "ix_label" }] }),
    ];

    /// <summary>Creates changes of the table as a whole.</summary>
    /// <returns>The changes.</returns>
    private static DialectCase[] Whole() =>
    [
        new("rename table", DialectTables.Orders, static (table, _) => table with { Item = table.Item with { Name = Sales } }),
        new("move to another schema", DialectTables.Orders, static (table, source) => table with { Item = table.Item with { Schema = source.OtherSchema } }, DialectFeatures.Schemas),
        new("rename and change everything", DialectTables.Orders, Everything) { Keeps = ShortCode },
    ];

    /// <summary>Replaces a column with another one of the same name, at the end where the source cannot move columns.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel Replace(TableModel table, DialectSource source)
    {
        var column = new ColumnModel(DialectTables.Note, source.Integer);
        return source.Has(DialectFeatures.ColumnOrder) ? DialectEdit.Edit(table, column.Name, _ => column) : DialectEdit.Add(DialectEdit.Drop(table, column.Name), column);
    }

    /// <summary>Changes the type of a key and of the column that refers to it.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel WidenOwnKey(TableModel table, DialectSource source) =>
        DialectEdit.Retype(DialectEdit.Retype(table, DialectTables.Id, source.Long), DialectTables.Parent, source.Long);

    /// <summary>Replaces the primary key while the table still refers to the old one.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel ReplaceKey(TableModel table) =>
        table with { Keys = [new("pk_parts_both", true, [DialectTables.Id, DialectTables.Name]), new("uq_parts_id", false, [DialectTables.Id])] };

    /// <summary>Adds a column to the index that supports a reference.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel ChangeOrderIndex(TableModel table, DialectSource source) =>
        table with { Indexes = [table.Indexes[0] with { Parts = [.. table.Indexes[0].Parts, DialectTables.Label], Definition = null }] };

    /// <summary>Adds a reference to another table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel AddReference(TableModel table, DialectSource source) =>
        table with { ForeignKeys = [.. table.ForeignKeys, new("fk_orders_parts", [DialectTables.Quantity], source.Table(DialectTables.Parts), [DialectTables.Id])] };

    /// <summary>Adds an index.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="index">Index.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel AddIndex(TableModel table, IndexModel index) => table with { Indexes = [.. table.Indexes, index] };

    /// <summary>Adds an index on some rows. ReactiveDB knows only a few conditions.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel AddPartialIndex(TableModel table, DialectSource source) =>
        AddIndex(table, new("ix_orders_part", false, [DialectTables.Code], Filter: source.Dialect == SqlDialects.Native ? "quantity = 1" : "quantity > 1"));

    /// <summary>Removes referring rows together with the row they refer to.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel ChangeAction(TableModel table) => table with { ForeignKeys = [table.ForeignKeys[0] with { OnDelete = "CASCADE" }] };

    /// <summary>Changes the type, default and requirement of the quantity at once.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel RetypeWithDefault(TableModel table, DialectSource source) =>
        DialectEdit.Edit(table, DialectTables.Quantity, column => column with { Type = source.Long, Default = "9", Required = true });

    /// <summary>Changes whether the key numbers new rows.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="isIdentity">Whether it does.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel Number(TableModel table, bool isIdentity) => DialectEdit.Edit(table, DialectTables.Id, column => column with { IsIdentity = isIdentity });

    /// <summary>Renames the column that the total uses.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel RenameSize(TableModel table) => DialectEdit.Rename(Compute(table, "volume * 2"), DialectTables.Size, "volume");

    /// <summary>Widens the column that the total uses, and the total.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel WidenSize(TableModel table, DialectSource source) => DialectEdit.Retype(DialectEdit.Retype(table, DialectTables.Size, source.Long), DialectTables.Total, source.Long);

    /// <summary>Requires a value in the column that the total uses.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel RequireSize(TableModel table, DialectSource source) => DialectEdit.Require(table, DialectTables.Size, true);

    /// <summary>Changes how the total is computed.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="expression">New expression, or null for an ordinary column.</param>
    /// <returns>The changed definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableModel Compute(TableModel table, string? expression) => DialectEdit.Edit(table, DialectTables.Total, column => column with { Computed = expression });

    /// <summary>Exchanges the names of the code and the note.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel Exchange(TableModel table) => table with
    {
        Columns = SqlList.Map(table.Columns, static column => column.Name switch
        {
            DialectTables.Code => column with { Name = DialectTables.Note },
            DialectTables.Note => column with { Name = DialectTables.Code },
            _ => column,
        }),
        Keys = [table.Keys[0], table.Keys[1] with { Columns = [DialectTables.Note] }],
    };

    /// <summary>Combines many changes.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="source">Source.</param>
    /// <returns>The changed definition.</returns>
    private static TableModel Everything(TableModel table, DialectSource source)
    {
        var changed = DialectEdit.Edit(table, DialectTables.Code, column => column with { Name = ShortCode, Type = source.TextOf(Longer) });
        changed = DialectEdit.Edit(changed, DialectTables.Quantity, column => column with { Name = Amount, Type = source.Long, Default = "3" });
        changed = DialectEdit.Add(DialectEdit.Drop(changed, DialectTables.Note), new(City, source.TextOf(DialectTables.Short), true, Fallback));
        return changed with
        {
            Item = table.Item with { Name = Sales },
            Keys = [table.Keys[0], new("uq_sales", false, [ShortCode, Amount])],
            Checks = [new("ck_sales", "amount > 0")],
            ForeignKeys = [],
            Indexes = [new("ix_sales_city", false, [City, DialectTables.Label])],
        };
    }
}
