// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>One explorer row.</summary>
/// <param name="session">Owning source.</param>
/// <param name="item">Catalog entry, or null for the source.</param>
/// <param name="depth">Nesting level.</param>
/// <param name="parentPath">Path of the parent, or an empty string.</param>
internal sealed class ExplorerNode(IDataSession session, CatalogItem? item, int depth, string parentPath = "") : IDisposable
{
    /// <summary>Text of a row that is not a catalog entry.</summary>
    private readonly string _text = string.Empty;

    /// <summary>Initializes a new instance of the <see cref="ExplorerNode"/> class for a message below an entry.</summary>
    /// <param name="parent">Entry that the message is about.</param>
    /// <param name="role">Kind of message.</param>
    /// <param name="text">Message.</param>
    internal ExplorerNode(ExplorerNode parent, NodeRole role, string text)
        : this(parent.Session, null, parent.Depth + 1, parent.Path)
    {
        Role = role;
        _text = text;
    }

    /// <summary>Gets the owning source.</summary>
    internal IDataSession Session { get; } = session;

    /// <summary>Gets the catalog entry, or null for the source and for messages.</summary>
    internal CatalogItem? Item { get; } = item;

    /// <summary>Gets the nesting level.</summary>
    internal int Depth { get; } = depth;

    /// <summary>Gets what the row stands for.</summary>
    internal NodeRole Role { get; }

    /// <summary>Gets the position in the catalog, which identifies the entry after a refresh.</summary>
    internal string Path { get; } = $"{parentPath}/{item?.Kind}:{item?.Contents}:{item?.Database}:{item?.Schema}:{item?.Owner}:{item?.Name}";

    /// <summary>Gets the expansion state.</summary>
    internal StateSignal<NodeState> State { get; } = new(NodeState.Collapsed);

    /// <summary>Gets the place of a search result, or an empty string.</summary>
    internal string Context { get; init; } = string.Empty;

    /// <summary>Gets or sets the reason that children are missing.</summary>
    internal string? Error { get; set; }

    /// <summary>Gets or sets the latest read of the children, which can still run.</summary>
    internal Task Reading { get; set; } = Task.CompletedTask;

    /// <summary>Gets or sets the number of the refresh whose rows are shown.</summary>
    internal int Refresh { get; set; }

    /// <summary>Gets the entry kind.</summary>
    internal CatalogKind Kind => Item?.Kind ?? CatalogKind.Source;

    /// <summary>Gets the name, or the message.</summary>
    internal string Name => Role is NodeRole.Entry ? Item?.Name ?? Session.Name : _text;

    /// <summary>Gets the secondary text.</summary>
    internal string Detail => Item is null ? $"{Session.Adapter}{(Session.IsReadOnly ? ", read-only" : string.Empty)}" : Item.Detail ?? string.Empty;

    /// <summary>Gets a value indicating whether the row can be expanded.</summary>
    internal bool HasChildren => Role is NodeRole.Entry && Context.Length == 0 && (Item?.HasChildren ?? true);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => State.Dispose();

    /// <summary>Returns the accessible name, which list controls read from the row content.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => NodeText.Accessible(this);

    /// <summary>Reports whether another node would look the same.</summary>
    /// <param name="other">Node read later.</param>
    /// <returns>Whether the row can stay.</returns>
    internal bool IsSame(ExplorerNode other) =>
        Role == other.Role && Depth == other.Depth && State.Value == other.State.Value && Path == other.Path && Item == other.Item && _text == other._text;
}
