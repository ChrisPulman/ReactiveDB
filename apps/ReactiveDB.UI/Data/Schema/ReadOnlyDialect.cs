// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes reads for sources whose structure cannot be changed: data files and database links.</summary>
/// <param name="relation">Formats a relation.</param>
/// <param name="reason">Explains why nothing can be changed.</param>
internal sealed class ReadOnlyDialect(Func<CatalogItem, string> relation, string reason) : ISqlDialect
{
    /// <summary>Row syntax. Every such source uses the ReactiveDB engine to answer queries.</summary>
    private readonly SelectSyntax _syntax = new(relation, NativeNames.Column, NativeLiteral.Format, NativeSearch.Text, SqlPaging.Limit) { Like = "ILIKE", IsOrderable = NativeSearch.IsOrderable };

    /// <inheritdoc/>
    public DialectFeatures Features => DialectFeatures.None;

    /// <inheritdoc/>
    public IReadOnlyList<string> Types => [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Relation(CatalogItem relation) => _syntax.Relation(relation);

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
    public string Select(TableQuery query, long offset = 0, int count = 0) => SqlSelect.Select(_syntax, query, offset, count);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Count(TableQuery query) => SqlSelect.Count(_syntax, query);

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Create(TableModel table) => throw new ArgumentException(reason);

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Create(SchemaObject entry) => throw new ArgumentException(reason);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<TableChange> Compare(TableModel before, TableModel after) => NativeTables.Compare(before, after).Changes;

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after) => throw new ArgumentException(reason);

    /// <inheritdoc/>
    public IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after) => throw new ArgumentException(reason);

    /// <inheritdoc/>
    public DesignStep Drop(CatalogItem item) => throw new ArgumentException(reason);
}
