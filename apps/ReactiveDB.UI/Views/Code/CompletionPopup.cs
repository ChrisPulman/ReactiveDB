// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Lists proposals below the caret while the keyboard stays in the editor.</summary>
internal sealed class CompletionPopup
{
    /// <summary>Radius of the corners.</summary>
    private const double Corner = 4;

    /// <summary>Largest height of the list.</summary>
    private const double ListHeight = 236;

    /// <summary>Smallest width of the list.</summary>
    private const double SmallestWidth = 260;

    /// <summary>Largest width of the list.</summary>
    private const double LargestWidth = 540;

    /// <summary>Rows that Page up and Page down pass.</summary>
    private const int Page = 8;

    /// <summary>Space around the text of a row.</summary>
    private static readonly Thickness RowInset = new(8, 3);

    /// <summary>Popup over the editor.</summary>
    private readonly Popup _popup;

    /// <summary>Visible proposals.</summary>
    private readonly ListBox _list = Build.Paint(new ListBox { MaxHeight = ListHeight, Focusable = false }, TemplatedControl.BackgroundProperty, Palette.Surface);

    /// <summary>Uses a proposal.</summary>
    private readonly Action<CompletionItem> _accept;

    /// <summary>Whether the user has moved the selection.</summary>
    private bool _isMoved;

    /// <summary>Initializes a new instance of the <see cref="CompletionPopup"/> class.</summary>
    /// <param name="owner">Editor.</param>
    /// <param name="accept">Uses a proposal.</param>
    private CompletionPopup(Control owner, Action<CompletionItem> accept)
    {
        _accept = accept;
        var border = new Border { Child = _list, MinWidth = SmallestWidth, MaxWidth = LargestWidth, BorderThickness = new(1), CornerRadius = new(Corner), ClipToBounds = true };
        _ = Build.Paint(border, Border.BackgroundProperty, Palette.Chrome);
        _ = Build.Paint(border, Border.BorderBrushProperty, Palette.Border);
        _popup = new()
        {
            Child = border,
            PlacementTarget = owner,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.BottomLeft,
            PlacementGravity = PopupGravity.BottomRight,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY | PopupPositionerConstraintAdjustment.SlideX,
            ShouldUseOverlayLayer = true,
            IsLightDismissEnabled = false,
        };
    }

    /// <summary>Gets the popup, which belongs to the tree of the editor.</summary>
    internal Control View => _popup;

    /// <summary>Gets a value indicating whether proposals are visible.</summary>
    internal bool IsOpen => _popup.IsOpen;

    /// <summary>Gets the visible proposals.</summary>
    internal CompletionList Proposals { get; private set; } = CompletionList.Empty;

    /// <summary>Gets the selected proposal, or null.</summary>
    internal CompletionItem? Selected => _list.SelectedItem as CompletionItem;

    /// <summary>Creates the list.</summary>
    /// <param name="owner">Editor.</param>
    /// <param name="accept">Uses a proposal.</param>
    /// <returns>The list.</returns>
    internal static CompletionPopup Create(Control owner, Action<CompletionItem> accept)
    {
        var popup = new CompletionPopup(owner, accept);
        AutomationProperties.SetName(popup._list, "Proposals");
        popup._list.ItemTemplate = new FuncDataTemplate<CompletionItem>(static (item, _) => item is null ? new Panel() : CreateRow(item));
        popup._list.Tapped += (_, _) => popup.Accept();
        return popup;
    }

    /// <summary>Shows proposals.</summary>
    /// <param name="proposals">Proposals.</param>
    /// <param name="area">Place of the replaced letters in the editor.</param>
    /// <param name="keepsChoice">Whether a proposal that the user has moved to stays selected.</param>
    internal void Show(CompletionList proposals, in Rect area, bool keepsChoice = false)
    {
        var chosen = keepsChoice && _isMoved && IsOpen ? Find(proposals.Items, Selected) : -1;
        _isMoved = chosen >= 0;
        Proposals = proposals;
        if (proposals.Items.Count == 0)
        {
            Close();
            return;
        }

        _list.ItemsSource = proposals.Items;
        _list.SelectedIndex = Math.Max(chosen, proposals.IsOptional ? -1 : 0);
        _popup.PlacementRect = area;
        _popup.IsOpen = true;
        _list.ScrollIntoView(Math.Max(chosen, 0));
    }

    /// <summary>Hides the proposals.</summary>
    internal void Close() => _popup.IsOpen = false;

    /// <summary>Handles a key while proposals are visible.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Modifiers.</param>
    /// <returns>Whether the editor must ignore the key.</returns>
    internal bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (!IsOpen || modifiers is not KeyModifiers.None)
        {
            return false;
        }

        int? step = key switch
        {
            Key.Down => 1,
            Key.Up => -1,
            Key.PageDown => Page,
            Key.PageUp => -Page,
            _ => null,
        };
        if (step is { } rows)
        {
            Move(rows);
            return true;
        }

        if (key is Key.Escape)
        {
            Close();
            return true;
        }

        if (key is Key.Tab && Selected is null)
        {
            _list.SelectedIndex = 0;
        }

        return key is Key.Tab or Key.Enter && Accept();
    }

    /// <summary>Finds a proposal of an earlier list.</summary>
    /// <param name="items">Proposals.</param>
    /// <param name="wanted">Earlier proposal, or null.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Find(IReadOnlyList<CompletionItem> items, CompletionItem? wanted)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].Kind == wanted?.Kind && items[index].Text == wanted.Text)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Selects the icon of a kind.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Shape and color.</returns>
    private static (Geometry Shape, string Color) Icon(CompletionKind kind) => kind switch
    {
        CompletionKind.Join => (Icons.ForeignKey, Palette.Accent),
        CompletionKind.Column => (Icons.Column, Palette.Type),
        CompletionKind.Table => (Icons.Table, Palette.Accent),
        CompletionKind.Source => (Icons.Table, Palette.Muted),
        CompletionKind.Schema => (Icons.Schema, Palette.Muted),
        CompletionKind.Function or CompletionKind.Macro => (Icons.Operation, Palette.Function),
        _ => (Icons.Command, Palette.Keyword),
    };

    /// <summary>Creates a row.</summary>
    /// <param name="item">Proposal.</param>
    /// <returns>The row.</returns>
    private static Grid CreateRow(CompletionItem item)
    {
        var (shape, color) = Icon(item.Kind);
        var name = Build.Label(item.Text);
        name.FontFamily = Build.Monospace;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var detail = Build.Label(item.Detail, Palette.Muted);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.HorizontalAlignment = HorizontalAlignment.Right;
        var row = new Grid { ColumnDefinitions = new("Auto,Auto,*"), ColumnSpacing = Build.Gap, Margin = RowInset };
        row.Children.AddRange([Build.Placed(Build.Icon(shape, color), 0, 0), Build.Placed(name, 0, 1), Build.Placed(detail, 0, 1 + 1)]);
        AutomationProperties.SetName(row, item.Detail.Length == 0 ? item.Text : $"{item.Text}, {item.Detail}");
        return row;
    }

    /// <summary>Moves the selection.</summary>
    /// <param name="rows">Rows to pass.</param>
    private void Move(int rows)
    {
        var count = Proposals.Items.Count;
        var next = _list.SelectedIndex + (_list.SelectedIndex < 0 && rows < 0 ? rows + 1 : rows);

        _isMoved = true;

        // Only a single step passes the end, so that Page down stops at the last proposal.
        _list.SelectedIndex = Math.Abs(rows) == 1 ? (next + count) % count : Math.Clamp(next, 0, count - 1);
        _list.ScrollIntoView(_list.SelectedIndex);
    }

    /// <summary>Uses the selected proposal.</summary>
    /// <returns>Whether it changes the text. A word that is written completely leaves the key to the editor.</returns>
    private bool Accept()
    {
        var item = Selected;
        Close();
        if (item is null || item.Insert.Equals(Proposals.Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        _accept(item);
        return true;
    }
}
