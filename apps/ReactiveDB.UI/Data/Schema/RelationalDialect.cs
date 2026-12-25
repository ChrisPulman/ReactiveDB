// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes SQL for a relational source, composed from its row syntax and its schema changes.</summary>
/// <param name="features">Schema features.</param>
/// <param name="types">Common types, most useful first.</param>
/// <param name="rows">Row syntax.</param>
/// <param name="design">Schema changes.</param>
internal sealed class RelationalDialect(DialectFeatures features, IReadOnlyList<string> types, SelectSyntax rows, RelationalDesign design) : ISqlDialect
{
    /// <inheritdoc/>
    public DialectFeatures Features { get; } = features;

    /// <inheritdoc/>
    public IReadOnlyList<string> Types { get; } = types;

    /// <inheritdoc/>
    public IReadOnlyList<string> Recovery => design.Recovery;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Relation(CatalogItem relation) => rows.Relation(relation);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Declared(string name) => rows.Column(name);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Column(string name) => Declared(name);

    /// <inheritdoc/>
    public string Shown(ColumnModel column) => rows.Shown(column) ?? Declared(column.Name);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Literal(object? value, string? type = null) => rows.Literal(value, type);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Select(TableQuery query, long offset = 0, int count = 0) => SqlSelect.Select(rows, query, offset, count);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Count(TableQuery query) => SqlSelect.Count(rows, query);

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Create(TableModel table) => table.Item.Kind is CatalogKind.View ? design.CreateView(table) : design.CreateTable(table);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Create(SchemaObject entry) => design.Create(entry);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<TableChange> Compare(TableModel before, TableModel after) => design.Compare(before, after).Changes;

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after) =>
        before.Item.Kind is CatalogKind.View ? design.AlterView(before, after) : design.AlterTable(before, after);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after) => design.Alter(before, after);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public DesignStep Drop(CatalogItem item) => design.Drop(item);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<DesignStep> Describe(TableModel? before, TableModel after) => design.Describe(before, after);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Script(IReadOnlyList<DesignStep> steps) => design.Script.Join(steps, (Features & DialectFeatures.TransactionalDesign) != 0);
}
