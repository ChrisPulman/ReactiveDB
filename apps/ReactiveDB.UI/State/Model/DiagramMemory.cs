// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Model;

/// <summary>What the user arranged in the diagrams of one source. It is kept until the application closes.</summary>
internal sealed class DiagramMemory
{
    /// <summary>Places of moved tables by diagram and name.</summary>
    private readonly Dictionary<(string Diagram, string? Schema, string Name), (double X, double Y)> _places = [];

    /// <summary>Chosen tables by diagram.</summary>
    private readonly Dictionary<string, IReadOnlyList<CatalogItem>> _tables = [];

    /// <summary>Gets or sets a value indicating whether only columns that belong to keys and references are listed.</summary>
    internal bool KeysOnly { get; set; }

    /// <summary>Remembers the place of a table.</summary>
    /// <param name="diagram">Identity of the diagram.</param>
    /// <param name="item">Table.</param>
    /// <param name="x">Left edge.</param>
    /// <param name="y">Top edge.</param>
    internal void Move(string diagram, CatalogItem item, double x, double y) => _places[(diagram, item.Schema, item.Name)] = (x, y);

    /// <summary>Gets the place that the user chose for a table.</summary>
    /// <param name="diagram">Identity of the diagram.</param>
    /// <param name="item">Table.</param>
    /// <returns>The place, or null.</returns>
    internal (double X, double Y)? PlaceOf(string diagram, CatalogItem item) => _places.TryGetValue((diagram, item.Schema, item.Name), out var place) ? place : null;

    /// <summary>Forgets the place of a table.</summary>
    /// <param name="diagram">Identity of the diagram.</param>
    /// <param name="item">Table.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Forget(string diagram, CatalogItem item) => _places.Remove((diagram, item.Schema, item.Name));

    /// <summary>Remembers the tables of a diagram.</summary>
    /// <param name="diagram">Identity of the diagram.</param>
    /// <param name="tables">Tables.</param>
    internal void Choose(string diagram, IReadOnlyList<CatalogItem> tables) => _tables[diagram] = tables;

    /// <summary>Gets the tables that the user chose for a diagram.</summary>
    /// <param name="diagram">Identity of the diagram.</param>
    /// <returns>Tables, or null when the user has not chosen any.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlyList<CatalogItem>? TablesOf(string diagram) => _tables.GetValueOrDefault(diagram);
}
