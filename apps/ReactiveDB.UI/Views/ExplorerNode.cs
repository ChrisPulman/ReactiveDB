// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>One explorer entry.</summary>
/// <param name="session">Owning source.</param>
/// <param name="item">Catalog entry, or null for the source.</param>
/// <param name="depth">Nesting level.</param>
internal sealed class ExplorerNode(IDataSession session, CatalogItem? item, int depth) : IDisposable
{
    /// <summary>Gets the owning source.</summary>
    internal IDataSession Session { get; } = session;

    /// <summary>Gets the catalog entry, or null for the source.</summary>
    internal CatalogItem? Item { get; } = item;

    /// <summary>Gets the nesting level.</summary>
    internal int Depth { get; } = depth;

    /// <summary>Gets the expansion state.</summary>
    internal StateSignal<NodeState> State { get; } = new(NodeState.Collapsed);

    /// <summary>Gets or sets the reason that children are missing.</summary>
    internal string? Error { get; set; }

    /// <summary>Gets the entry kind.</summary>
    internal CatalogKind Kind => Item?.Kind ?? CatalogKind.Source;

    /// <summary>Gets the name.</summary>
    internal string Name => Item?.Name ?? Session.Name;

    /// <summary>Gets the secondary text.</summary>
    internal string Detail => Error ?? (Item is null ? Session.Adapter : Item.Detail ?? string.Empty);

    /// <summary>Gets a value indicating whether the entry can be expanded.</summary>
    internal bool HasChildren => Item?.HasChildren ?? true;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => State.Dispose();
}
