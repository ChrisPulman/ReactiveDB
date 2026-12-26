// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Avalonia.Collections;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Holds the visible entries of all open sources. Children are read when an entry is expanded and forgotten when it is collapsed.</summary>
/// <param name="change">Runs each change of the rows below an entry, so that the marked row and the keyboard can stay. It receives the entry and the change.</param>
internal sealed class ExplorerTree(Action<ExplorerNode, Action> change) : IDisposable
{
    /// <summary>Text shown while children are being read.</summary>
    private const string LoadingText = "Loading…";

    /// <summary>Time before a read shows that it is running, so that fast reads do not flicker.</summary>
    private static readonly TimeSpan LoadingDelay = TimeSpan.FromMilliseconds(90);

    /// <summary>Schemas that most databases use when none is named.</summary>
    private static readonly FrozenSet<string> DefaultSchemas = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["main", "public", "dbo"]);

    /// <summary>Stops catalog reads when the application closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Number of the latest refresh.</summary>
    private int _refreshes;

    /// <summary>Gets the visible entries in depth-first order.</summary>
    internal AvaloniaList<ExplorerNode> Nodes { get; } = [];

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }

    /// <summary>Adds an open source.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Its entry.</returns>
    internal ExplorerNode Add(IDataSession session)
    {
        // Two files can have the same name, and in-memory databases share their location.
        var node = new ExplorerNode(session, null, 0, $"{session.Name}|{session.Location}");
        Nodes.Add(node);
        return node;
    }

    /// <summary>Removes a source.</summary>
    /// <param name="session">Source being closed.</param>
    internal void Remove(IDataSession session)
    {
        if (Root(session) is not { } node)
        {
            return;
        }

        Collapse(node);
        _ = Nodes.Remove(node);
        node.Dispose();
    }

    /// <summary>Finds a source.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Its entry, or null.</returns>
    internal ExplorerNode? Root(IDataSession session)
    {
        foreach (var node in Nodes)
        {
            if (node.Depth == 0 && ReferenceEquals(node.Session, session))
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Finds the visible entry of a catalog item.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="item">Catalog item, or null for the source.</param>
    /// <returns>The entry, or null.</returns>
    internal ExplorerNode? Find(IDataSession session, CatalogItem? item)
    {
        if (item is null)
        {
            return Root(session);
        }

        foreach (var node in Nodes)
        {
            if (ReferenceEquals(node.Session, session)
                && node.Item is { } candidate
                && candidate.Kind == item.Kind
                && candidate.Name == item.Name
                && candidate.Schema == item.Schema
                && candidate.Database == item.Database
                && candidate.Owner == item.Owner)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Finds an entry of a source by its path. Two connections to the same place have the same paths.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="path">Path of an entry.</param>
    /// <returns>The entry, or null.</returns>
    internal ExplorerNode? Find(IDataSession session, string path)
    {
        foreach (var node in Nodes)
        {
            if (node.Role is NodeRole.Entry && ReferenceEquals(node.Session, session) && node.Path == path)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Finds the entry that contains another one.</summary>
    /// <param name="node">Visible entry.</param>
    /// <returns>The parent, or null for a source.</returns>
    internal ExplorerNode? Parent(ExplorerNode node)
    {
        for (var index = Nodes.IndexOf(node) - 1; index >= 0; index--)
        {
            if (Nodes[index].Depth < node.Depth)
            {
                return Nodes[index];
            }
        }

        return null;
    }

    /// <summary>Finds the entry at a place below another one.</summary>
    /// <param name="parent">Visible entry.</param>
    /// <param name="index">Place in the list.</param>
    /// <returns>The entry at this place, or else the last one below the parent. A parent without entries is returned itself.</returns>
    internal ExplorerNode Near(ExplorerNode parent, int index)
    {
        var start = Nodes.IndexOf(parent) + 1;
        return Nodes[Math.Clamp(index, start - 1, End(start, parent.Depth) - 1)];
    }

    /// <summary>Expands or collapses an entry.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Completion of any catalog read.</returns>
    internal Task ToggleAsync(ExplorerNode node)
    {
        if (node.State.Value is NodeState.Collapsed or NodeState.Failed)
        {
            return ExpandAsync(node);
        }

        Collapse(node);
        return Task.CompletedTask;
    }

    /// <summary>Shows the children of an entry. The usual schema and the list of tables open with it.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Completion of the read, also of one that runs already.</returns>
    internal Task ExpandAsync(ExplorerNode node)
    {
        if (node.HasChildren && node.State.Value is NodeState.Collapsed or NodeState.Failed)
        {
            node.Reading = ShowChildrenAsync(node);
        }

        return node.Reading;
    }

    /// <summary>Hides the descendants of an entry.</summary>
    /// <param name="node">Entry.</param>
    internal void Collapse(ExplorerNode node)
    {
        Fill(node, []);
        node.State.Value = NodeState.Collapsed;
    }

    /// <summary>Reads a changed catalog again. Only rows that differ are replaced, so expansion, selection and scroll position stay. A collapsed source is read when the user expands it.</summary>
    /// <param name="session">Changed source.</param>
    /// <returns>Completion of the read.</returns>
    internal async Task RefreshAsync(IDataSession session)
    {
        if (Root(session) is not { } root)
        {
            return;
        }

        switch (root.State.Value)
        {
            case NodeState.Collapsed:
            {
                ShowFacts(root);
                return;
            }

            case NodeState.Failed:
            {
                await ExpandAsync(root);
                return;
            }

            case NodeState.Loading:
            {
                // This read can have passed the place of the change already.
                await root.Reading;
                break;
            }

            default:
            {
                break;
            }
        }

        _refreshes++;
        var refresh = _refreshes;

        // A read that started later can have ended earlier. It knows more changes.
        if (await ReadAgainAsync(root) is not { } children || refresh < root.Refresh)
        {
            return;
        }

        root.Refresh = refresh;
        Fill(root, children);
        ShowFacts(root);
    }

    /// <summary>Makes the row of a source show changed facts, such as a protection from changes. The row itself stays, and only a new state changes it.</summary>
    /// <param name="root">Source.</param>
    private static void ShowFacts(ExplorerNode root)
    {
        var state = root.State.Value;
        root.State.Value = NodeState.Loading;
        root.State.Value = state;
    }

    /// <summary>Selects the entries that open together with their parent.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="isOnly">Whether it has no siblings.</param>
    /// <returns>Whether to expand it.</returns>
    private static bool IsUsual(IDataSession session, CatalogItem item, bool isOnly) => item.Kind switch
    {
        CatalogKind.Schema => item.Database is null && (isOnly || DefaultSchemas.Contains(item.Name) || ProviderSession.IsNamedLikeDatabase(session, item.Name)),
        CatalogKind.Folder => item.Contents is CatalogKind.Table,
        _ => false,
    };

    /// <summary>Reads the visible descendants of an entry on a worker thread.</summary>
    /// <param name="node">Entry.</param>
    /// <param name="expanded">Paths to expand, or null to expand the usual entries.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Descendants in depth-first order.</returns>
    private static async Task<List<ExplorerNode>> ReadAsync(ExplorerNode node, HashSet<string>? expanded, CancellationToken cancellationToken)
    {
        var items = new List<CatalogItem>();
        await foreach (var item in node.Session.BrowseAsync(node.Item, cancellationToken).ConfigureAwait(false))
        {
            items.Add(item);
        }

        if (items.Count == 0)
        {
            return [new(node, NodeRole.Empty, EmptyText(node))];
        }

        var result = new List<ExplorerNode>(items.Count);
        foreach (var item in items)
        {
            var child = new ExplorerNode(node.Session, item, node.Depth + 1, node.Path);
            result.Add(child);
            if (child.HasChildren && (expanded?.Contains(child.Path) ?? IsUsual(node.Session, item, items.Count == 1)))
            {
                result.AddRange(await ReadNestedAsync(child, expanded, cancellationToken).ConfigureAwait(false));
            }
        }

        return result;
    }

    /// <summary>Reads an entry below the requested one. Its failure does not hide its siblings.</summary>
    /// <param name="child">Entry that is not visible yet.</param>
    /// <param name="expanded">Paths to expand.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Descendants, or the failure.</returns>
    private static async Task<List<ExplorerNode>> ReadNestedAsync(ExplorerNode child, HashSet<string>? expanded, CancellationToken cancellationToken)
    {
        try
        {
            var children = await ReadAsync(child, expanded, cancellationToken).ConfigureAwait(false);
            child.State.Value = NodeState.Expanded;
            return children;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            child.Error = ErrorText.For(error);
            child.State.Value = NodeState.Failed;
            return [new(child, NodeRole.Failure, child.Error)];
        }
    }

    /// <summary>Explains an entry without children.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Message.</returns>
    private static string EmptyText(ExplorerNode node) => node.Kind switch
    {
        CatalogKind.Source or CatalogKind.Schema or CatalogKind.Database => "No tables yet",
        CatalogKind.Table or CatalogKind.View => "No columns",
        _ => "Nothing here",
    };

    /// <summary>Reads the children of an entry and shows them.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Completion of the read.</returns>
    private async Task ShowChildrenAsync(ExplorerNode node)
    {
        Fill(node, []);
        node.Error = null;
        node.State.Value = NodeState.Loading;
        var reading = Task.Run(() => ReadAsync(node, null, _closing.Token));
        _ = await Task.WhenAny(reading, Task.Delay(LoadingDelay));
        if (!reading.IsCompleted && node.State.Value is NodeState.Loading && Nodes.IndexOf(node) is var position and >= 0)
        {
            Nodes.Insert(position + 1, new(node, NodeRole.Loading, LoadingText));
        }

        List<ExplorerNode> children;
        var state = NodeState.Expanded;
        try
        {
            children = await reading;
        }
        catch (Exception error)
        {
            node.Error = ErrorText.For(error);
            state = NodeState.Failed;
            children = [new(node, NodeRole.Failure, node.Error)];
        }

        if (!Nodes.Contains(node) || node.State.Value is not NodeState.Loading)
        {
            // The entry was collapsed, refreshed or closed while its children were being read.
            return;
        }

        Fill(node, children);
        node.State.Value = state;
    }

    /// <summary>Reads the visible descendants of a source again.</summary>
    /// <param name="root">Source.</param>
    /// <returns>Descendants or the failure, or null when the source does not show them any more.</returns>
    private async Task<List<ExplorerNode>?> ReadAgainAsync(ExplorerNode root)
    {
        List<ExplorerNode>? children = null;
        while (Nodes.Contains(root) && root.State.Value is NodeState.Expanded)
        {
            if (children is not null)
            {
                return children;
            }

            var expanded = Expanded(root);
            try
            {
                var read = await Task.Run(() => ReadAsync(root, expanded, _closing.Token));

                // The user can expand and collapse entries while a slow catalog is read. They are read again then.
                children = expanded.SetEquals(Expanded(root)) ? read : null;
            }
            catch (Exception error)
            {
                children = [new(root, NodeRole.Failure, ErrorText.For(error))];
            }
        }

        return null;
    }

    /// <summary>Lists the expanded entries below a source.</summary>
    /// <param name="root">Source.</param>
    /// <returns>Their paths.</returns>
    private HashSet<string> Expanded(ExplorerNode root)
    {
        var expanded = new HashSet<string>(StringComparer.Ordinal);
        var start = Nodes.IndexOf(root) + 1;
        for (var index = start; index < End(start, root.Depth); index++)
        {
            if (Nodes[index].State.Value is NodeState.Expanded or NodeState.Loading)
            {
                _ = expanded.Add(Nodes[index].Path);
            }
        }

        return expanded;
    }

    /// <summary>Shows other rows below an entry. The marked row and the keyboard stay, or move to the row that takes the place.</summary>
    /// <param name="node">Entry, which can have been removed meanwhile.</param>
    /// <param name="children">Rows to show.</param>
    private void Fill(ExplorerNode node, List<ExplorerNode> children)
    {
        if (Nodes.Contains(node))
        {
            change(node, () => Replace(node, children));
        }
    }

    /// <summary>Replaces the rows below an entry that differ from other ones.</summary>
    /// <param name="node">Visible entry.</param>
    /// <param name="children">Rows to show.</param>
    private void Replace(ExplorerNode node, List<ExplorerNode> children)
    {
        var start = Nodes.IndexOf(node) + 1;
        var count = End(start, node.Depth) - start;
        var head = 0;
        while (head < count && head < children.Count && Nodes[start + head].IsSame(children[head]))
        {
            head++;
        }

        var tail = 0;
        while (tail < count - head && tail < children.Count - head && Nodes[start + count - tail - 1].IsSame(children[^(tail + 1)]))
        {
            tail++;
        }

        for (var index = start + head; index < start + count - tail; index++)
        {
            Nodes[index].Dispose();
        }

        Nodes.RemoveRange(start + head, count - head - tail);
        Nodes.InsertRange(start + head, children.GetRange(head, children.Count - head - tail));
    }

    /// <summary>Finds the end of the descendants of an entry.</summary>
    /// <param name="start">Position after the entry.</param>
    /// <param name="depth">Level of the entry.</param>
    /// <returns>Position after the last descendant.</returns>
    private int End(int start, int depth)
    {
        var end = start;
        while (end < Nodes.Count && Nodes[end].Depth > depth)
        {
            end++;
        }

        return end;
    }
}
