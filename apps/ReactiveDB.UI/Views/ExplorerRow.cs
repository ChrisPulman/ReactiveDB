// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Views;

/// <summary>A recycled explorer row.</summary>
/// <param name="toggle">Expands or collapses the displayed entry.</param>
internal sealed class ExplorerRow(Action<ExplorerNode> toggle) : UserControl
{
    /// <summary>Indentation of each level.</summary>
    private const double Indent = 14;

    /// <summary>Space around the expansion marker.</summary>
    private const double MarkerPadding = 2;

    /// <summary>Updates the expansion marker.</summary>
    private IDisposable? _state;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _state?.Dispose();
        _state = null;
        if (DataContext is ExplorerNode node)
        {
            Show(node);
        }
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _state?.Dispose();
        _state = null;
    }

    /// <summary>Selects an icon.</summary>
    /// <param name="kind">Entry kind.</param>
    /// <returns>The shape.</returns>
    private static Avalonia.Media.Geometry IconFor(CatalogKind kind) => kind switch
    {
        CatalogKind.Source => Icons.Database,
        CatalogKind.Schema => Icons.Schema,
        CatalogKind.Table => Icons.Table,
        CatalogKind.View => Icons.View,
        _ => Icons.Column,
    };

    /// <summary>Displays an entry and follows its state.</summary>
    /// <param name="node">Entry.</param>
    private void Show(ExplorerNode node)
    {
        var marker = Build.IconAction(Icons.Collapsed, $"Expand {node.Name}", () => toggle(node));
        marker.IsVisible = node.HasChildren;
        marker.Padding = new(MarkerPadding);
        var detail = Build.Label(node.Detail, Palette.Muted);
        detail.FontSize--;
        var row = Build.Row(marker, Build.Icon(IconFor(node.Kind), node.Kind is CatalogKind.Source ? Palette.Accent : Palette.Muted), Build.Label(node.Name), detail);
        row.Margin = new(node.Depth * Indent, 0, 0, 0);
        row.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(row, node.Item is null ? node.Session.Location : $"{node.Name}\n{node.Detail}");
        Content = row;
        _state = node.State.Subscribe(state =>
        {
            marker.Content = Build.Icon(state is NodeState.Expanded or NodeState.Loading ? Icons.Expanded : Icons.Collapsed, Palette.Muted);
            detail.Text = state is NodeState.Loading ? "Loading…" : node.Detail;
            _ = Build.Paint(detail, TextBlock.ForegroundProperty, state is NodeState.Failed ? Palette.Danger : Palette.Muted);
        });
    }
}
