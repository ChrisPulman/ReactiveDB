// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>Open sources and their catalogs, read only when expanded and shown in a virtualized list.</summary>
internal sealed class ExplorerView : UserControl, IDisposable
{
    /// <summary>Visible entries in depth-first order.</summary>
    private readonly AvaloniaList<ExplorerNode> _nodes = [];

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Avalonia.Media.Brushes.Transparent };

    /// <summary>Stops catalog reads when the view closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Gets relations that should be queried.</summary>
    internal Signal<ExplorerNode> Activated { get; } = new();

    /// <summary>Gets or sets the actions for an entry.</summary>
    internal Func<ExplorerNode, IReadOnlyList<Control>>? Commands { get; set; }

    /// <summary>Gets the selected entry.</summary>
    internal ExplorerNode? Selected => _list.SelectedItem as ExplorerNode;

    /// <summary>Gets the visible entries.</summary>
    internal IReadOnlyList<ExplorerNode> Nodes => _nodes;

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
        Activated.Dispose();
    }

    /// <summary>Creates the explorer.</summary>
    /// <returns>The view.</returns>
    internal static ExplorerView Create()
    {
        var view = new ExplorerView();
        view._list.ItemsSource = view._nodes;
        view._list.ItemTemplate = new FuncDataTemplate<ExplorerNode>((_, _) => new ExplorerRow(node => _ = view.ToggleAsync(node)), true);
        view._list.DoubleTapped += (_, _) => view.Activate();
        view._list.KeyDown += view.OnKey;
        view._list.ContextRequested += view.OnContextRequested;
        AutomationProperties.SetName(view._list, "Data sources");
        view.Content = view._list;
        return view;
    }

    /// <summary>Adds an open source and reads its first level.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Completion of the first read.</returns>
    internal Task AddAsync(IDataSession session)
    {
        var node = new ExplorerNode(session, null, 0);
        _nodes.Add(node);
        _list.SelectedItem = node;
        return ExpandAsync(node);
    }

    /// <summary>Finds the relation of a source that has exactly one.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>The relation, or null.</returns>
    internal ExplorerNode? OnlyRelation(IDataSession session)
    {
        ExplorerNode? only = null;
        foreach (var node in _nodes)
        {
            if (!ReferenceEquals(node.Session, session) || node.Item is not { IsRelation: true })
            {
                continue;
            }

            if (only is not null)
            {
                return null;
            }

            only = node;
        }

        return only;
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
        _ = _nodes.Remove(node);
        node.Dispose();
    }

    /// <summary>Reads a changed catalog again.</summary>
    /// <param name="session">Changed source.</param>
    /// <returns>Completion of the read.</returns>
    internal Task RefreshAsync(IDataSession session)
    {
        if (Root(session) is not { } node)
        {
            return Task.CompletedTask;
        }

        Collapse(node);
        return ExpandAsync(node);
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

    /// <summary>Reads the children of an entry on a worker thread.</summary>
    /// <param name="node">Entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Child entries.</returns>
    private static async Task<List<ExplorerNode>> ReadAsync(ExplorerNode node, CancellationToken cancellationToken)
    {
        var children = new List<ExplorerNode>();
        await foreach (var item in node.Session.BrowseAsync(node.Item, cancellationToken).ConfigureAwait(false))
        {
            children.Add(new(node.Session, item, node.Depth + 1));
        }

        return children;
    }

    /// <summary>Shows the children of an entry.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Completion of the read.</returns>
    private async Task ExpandAsync(ExplorerNode node)
    {
        if (!node.HasChildren)
        {
            return;
        }

        node.Error = null;
        node.State.Value = NodeState.Loading;
        List<ExplorerNode> children;
        try
        {
            children = await Task.Run(() => ReadAsync(node, _closing.Token));
        }
        catch (Exception error)
        {
            if (_nodes.Contains(node))
            {
                node.Error = ErrorText.For(error);
                node.State.Value = NodeState.Failed;
            }

            return;
        }

        var index = _nodes.IndexOf(node);
        if (index < 0 || node.State.Value is not NodeState.Loading)
        {
            // The entry was collapsed, refreshed or closed while its children were being read.
            return;
        }

        _nodes.InsertRange(index + 1, children);
        node.State.Value = NodeState.Expanded;
        if (children is [{ Kind: CatalogKind.Schema } only])
        {
            await ExpandAsync(only);
        }
    }

    /// <summary>Hides the descendants of an entry.</summary>
    /// <param name="node">Entry.</param>
    private void Collapse(ExplorerNode node)
    {
        var start = _nodes.IndexOf(node) + 1;
        var end = start;
        while (end < _nodes.Count && _nodes[end].Depth > node.Depth)
        {
            _nodes[end].Dispose();
            end++;
        }

        _nodes.RemoveRange(start, end - start);
        node.State.Value = NodeState.Collapsed;
    }

    /// <summary>Finds a source.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Its entry, or null.</returns>
    private ExplorerNode? Root(IDataSession session)
    {
        foreach (var node in _nodes)
        {
            if (node.Item is null && ReferenceEquals(node.Session, session))
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Queries the selected relation, or toggles another entry.</summary>
    private void Activate()
    {
        if (Selected is not { } node)
        {
            return;
        }

        if (node.Item is { IsRelation: true })
        {
            Activated.OnNext(node);
        }
        else
        {
            _ = ToggleAsync(node);
        }
    }

    /// <summary>Handles tree navigation keys.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (Selected is not { } node)
        {
            return;
        }

        var expanded = node.State.Value is NodeState.Expanded or NodeState.Loading;
        switch (e.Key)
        {
            case Key.Enter:
            {
                Activate();
                break;
            }

            case Key.Right when !expanded:
            case Key.Left when expanded:
            {
                _ = ToggleAsync(node);
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Opens the actions for the selected entry.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if ((e.Source as Control)?.DataContext is ExplorerNode pointed)
        {
            _list.SelectedItem = pointed;
        }

        if (Selected is not { } node || Commands?.Invoke(node) is not { Count: > 0 } commands)
        {
            return;
        }

        new MenuFlyout { ItemsSource = commands }.ShowAt(_list, true);
        e.Handled = true;
    }
}
