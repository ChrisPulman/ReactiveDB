// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Views;

/// <summary>A recycled explorer row.</summary>
internal sealed class ExplorerRow : UserControl
{
    /// <summary>Indentation of each level.</summary>
    private const double Indent = 14;

    /// <summary>Width and height reserved for the expansion marker, so that names of one level line up.</summary>
    private const double MarkerSize = 20;

    /// <summary>Space around the expansion marker.</summary>
    private const double MarkerPadding = 2;

    /// <summary>Smallest row height.</summary>
    private const double RowHeight = 22;

    /// <summary>Width and height of a badge icon.</summary>
    private const double BadgeSize = 12;

    /// <summary>Space between the parts of a row.</summary>
    private const double PartGap = 4;

    /// <summary>Column of the text.</summary>
    private const int TextColumn = 2;

    /// <summary>Column of the badges.</summary>
    private const int BadgeColumn = 3;

    /// <summary>Expands or collapses the displayed entry.</summary>
    private readonly Action<ExplorerNode> _toggle;

    /// <summary>Expansion marker.</summary>
    private readonly Button _marker;

    /// <summary>Kind of the entry.</summary>
    private readonly Glyph _icon = Build.Icon(Icons.Table, Palette.Muted);

    /// <summary>Name of the entry.</summary>
    private readonly Run _name = new();

    /// <summary>Secondary text.</summary>
    private readonly Run _detail = new();

    /// <summary>Shortens a long name and detail together.</summary>
    private readonly TextBlock _text = Build.Label(string.Empty);

    /// <summary>Facts drawn as small icons.</summary>
    private readonly StackPanel _badges = Build.Row();

    /// <summary>Reads missing children again.</summary>
    private readonly Button _retry;

    /// <summary>Follows the displayed entry.</summary>
    private IDisposable? _state;

    /// <summary>Initializes a new instance of the <see cref="ExplorerRow"/> class.</summary>
    /// <param name="toggle">Expands or collapses the displayed entry.</param>
    /// <param name="retry">Reads the children of the entry above a failure again.</param>
    private ExplorerRow(Action<ExplorerNode> toggle, Action<ExplorerNode> retry)
    {
        _toggle = toggle;
        _marker = Build.IconAction(Icons.Collapsed, "Expand", Toggle);
        _retry = Build.Action("Retry", "Read this part of the catalog again", () =>
        {
            if (DataContext is ExplorerNode node)
            {
                retry(node);
            }
        });
    }

    /// <summary>Creates a row.</summary>
    /// <param name="toggle">Expands or collapses the displayed entry.</param>
    /// <param name="retry">Reads the children of the entry above a failure again.</param>
    /// <returns>The row, which shows its data context.</returns>
    internal static ExplorerRow Create(Action<ExplorerNode> toggle, Action<ExplorerNode> retry)
    {
        var row = new ExplorerRow(toggle, retry);
        row._marker.Padding = new(MarkerPadding);
        row._marker.Focusable = false;
        row._retry.Padding = new(Build.Gap, 0);
        row._text.Inlines = [row._name, row._detail];
        _ = Build.Paint(row._detail, TextElement.ForegroundProperty, Palette.Muted);
        row._badges.Spacing = MarkerPadding;
        row._badges.Children.Add(row._retry);
        var marker = new Panel { Width = MarkerSize, Height = MarkerSize, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        marker.Children.Add(row._marker);
        var layout = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto"), ColumnSpacing = PartGap, MinHeight = RowHeight };
        layout.Children.Add(marker);
        layout.Children.Add(Build.Placed(row._icon, 0, 1));
        layout.Children.Add(Build.Placed(row._text, 0, TextColumn));
        layout.Children.Add(Build.Placed(row._badges, 0, BadgeColumn));
        row.Content = layout;

        // Below the pointer the tooltip would cover the next entries and take their first click.
        ToolTip.SetPlacement(row, PlacementMode.Right);
        return row;
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Follow();
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Follow();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _state?.Dispose();
        _state = null;
    }

    /// <summary>Selects the text color.</summary>
    /// <param name="role">Row kind.</param>
    /// <returns>Palette key.</returns>
    private static string TextKey(NodeRole role) => role switch
    {
        NodeRole.Entry => Palette.Text,
        NodeRole.Failure => Palette.Danger,
        _ => Palette.Muted,
    };

    /// <summary>Selects an icon.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>The shape.</returns>
    private static Geometry IconFor(ExplorerNode node) => node.Kind switch
    {
        CatalogKind.Source => Icons.Database,
        CatalogKind.Schema or CatalogKind.Folder => Icons.Schema,
        CatalogKind.Table => Icons.Table,
        CatalogKind.View => Icons.View,
        CatalogKind.Column => ColumnIcon(node.Item!.Traits),
        CatalogKind.Key => Icons.Key,
        CatalogKind.ForeignKey => Icons.ForeignKey,
        CatalogKind.Check => Icons.Check,
        CatalogKind.Index => Icons.Index,
        CatalogKind.Trigger => Icons.Trigger,
        CatalogKind.Sequence => Icons.Sequence,
        CatalogKind.Routine => Icons.Routine,
        CatalogKind.Database => Icons.Server,
        _ => Icons.Operation,
    };

    /// <summary>Selects the icon of a column.</summary>
    /// <param name="traits">Facts about the column.</param>
    /// <returns>The shape.</returns>
    private static Geometry ColumnIcon(ColumnTraits traits)
    {
        if ((traits & ColumnTraits.PrimaryKey) != 0)
        {
            return Icons.Key;
        }

        return (traits & ColumnTraits.ForeignKey) != 0 ? Icons.ForeignKey : Icons.Column;
    }

    /// <summary>Creates a small text badge.</summary>
    /// <param name="text">One or two words.</param>
    /// <returns>The badge.</returns>
    private static TextBlock Badge(string text)
    {
        var badge = Build.Label(text, Palette.Muted);
        badge.FontSize--;
        return badge;
    }

    /// <summary>Displays the entry and follows its state while the row is on the screen.</summary>
    private void Follow()
    {
        _state?.Dispose();
        _state = null;
        if (DataContext is not ExplorerNode node || !this.IsAttachedToVisualTree())
        {
            return;
        }

        Margin = new(node.Depth * Indent, 0, 0, 0);
        _icon.IsVisible = node.Role is NodeRole.Entry;
        _icon.Data = IconFor(node);
        _ = Build.Paint(_icon, Glyph.FillProperty, node.Kind is CatalogKind.Source ? Palette.Accent : Palette.Muted);
        _name.Text = node.Name;
        _ = Build.Paint(_text, TextBlock.ForegroundProperty, TextKey(node.Role));
        ShowBadges(node);
        ToolTip.SetTip(this, NodeText.Tip(node));
        _state = node.State.Subscribe(_ => ShowState(node));
    }

    /// <summary>Displays facts beside the text.</summary>
    /// <param name="node">Entry.</param>
    private void ShowBadges(ExplorerNode node)
    {
        _badges.Children.RemoveRange(1, _badges.Children.Count - 1);
        _retry.IsVisible = node.Role is NodeRole.Failure;
        if (node.Item is not { } item)
        {
            return;
        }

        if ((item.Traits & ColumnTraits.Unique) != 0)
        {
            _badges.Children.Add(Badge("unique"));
        }

        if ((item.Traits & (ColumnTraits.Required | ColumnTraits.PrimaryKey)) == ColumnTraits.Required)
        {
            _badges.Children.Add(Badge("required"));
        }

        if (!item.IsReadOnly)
        {
            return;
        }

        var locked = Build.Icon(Icons.Lock, Palette.Muted);
        locked.Width = BadgeSize;
        locked.Height = BadgeSize;
        _badges.Children.Add(locked);
    }

    /// <summary>Displays the expansion state and the accessible name.</summary>
    /// <param name="node">Entry.</param>
    private void ShowState(ExplorerNode node)
    {
        var expanded = node.State.Value is NodeState.Expanded or NodeState.Loading or NodeState.Failed;
        _marker.IsVisible = node.HasChildren;
        ((Glyph)_marker.Content!).Data = expanded ? Icons.Expanded : Icons.Collapsed;
        var action = $"{(expanded ? "Collapse" : "Expand")} {node.Name}";
        AutomationProperties.SetName(_marker, action);
        ToolTip.SetTip(_marker, action);
        var facts = NodeText.Detail(node);
        var detail = node.Context.Length == 0 || facts.Length == 0 ? $"{facts}{node.Context}" : $"{facts}, {node.Context}";
        _detail.Text = detail.Length == 0 || node.Role is not NodeRole.Entry ? string.Empty : $"  {detail}";
        if (this.FindAncestorOfType<ListBoxItem>() is { } container)
        {
            AutomationProperties.SetName(container, NodeText.Accessible(node));
        }
    }

    /// <summary>Expands or collapses the displayed entry.</summary>
    private void Toggle()
    {
        if (DataContext is ExplorerNode node)
        {
            _toggle(node);
        }
    }
}
