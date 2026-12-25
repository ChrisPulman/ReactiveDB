// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes SQL for the ReactiveDB engine.</summary>
internal sealed class NativeDialect : ISqlDialect
{
    /// <summary>Row syntax.</summary>
    private static readonly SelectSyntax Syntax = new(NativeNames.Relation, NativeNames.Column, NativeLiteral.Format, NativeSearch.Text, SqlPaging.Limit)
    {
        Like = "ILIKE",
        IsOrderable = NativeSearch.IsOrderable,
        Seek = NativeSearch.Seek,
    };

    /// <inheritdoc/>
    public DialectFeatures Features =>
        DialectFeatures.Design | DialectFeatures.Schemas | DialectFeatures.TransactionalDesign | DialectFeatures.Sequences | DialectFeatures.Macros | DialectFeatures.ColumnOrder
        | DialectFeatures.PartialIndexes | DialectFeatures.ExpressionIndexes;

    /// <inheritdoc/>
    public IReadOnlyList<string> Types => NativeTypes.Common;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Relation(CatalogItem relation) => NativeNames.Relation(relation);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Declared(string name) => NativeNames.Declared(name);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Column(string name) => NativeNames.Column(name);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Literal(object? value, string? type = null) => NativeLiteral.Format(value, type);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Select(TableQuery query, long offset = 0, int count = 0) => SqlSelect.Select(Syntax, query, offset, count);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Count(TableQuery query) => SqlSelect.Count(Syntax, query);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Create(TableModel table) => Apart(table.Item, table.Item.Kind is CatalogKind.View ? [NativeTables.CreateView(table)] : NativeTables.Create(table));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Create(SchemaObject entry) => Apart(entry.Item, [NativeObjects.Write(entry)]);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<TableChange> Compare(TableModel before, TableModel after) => NativeTables.Compare(before, after).Changes;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after) =>
        Apart(before.Item, before.Item.Kind is CatalogKind.View ? NativeTables.AlterView(before, after) : NativeTables.Alter(before, after));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after) => NativeObjects.Alter(before, after);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public DesignStep Drop(CatalogItem item) => NativeObjects.Drop(item) with { OutsideTransaction = item.Database is not null };

    /// <summary>Takes changes of an attached database out of the transaction, because a transaction covers only the database of the session.</summary>
    /// <param name="item">Changed entry.</param>
    /// <param name="steps">Steps.</param>
    /// <returns>The steps.</returns>
    private static IReadOnlyList<DesignStep> Apart(CatalogItem item, IReadOnlyList<DesignStep> steps) =>
        item.Database is null ? steps : SqlList.Map(steps, static step => step with { OutsideTransaction = true });
}
