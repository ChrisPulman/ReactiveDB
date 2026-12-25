// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Lists what uses an entry, follows the uses further and opens them.</summary>
internal sealed class DependentsView : UserControl
{
    /// <summary>Title of the dialog. The text above the list names the entry, which can change.</summary>
    private const string Title = "What uses this?";

    /// <summary>Height of the list.</summary>
    private const double ListHeight = 220;

    /// <summary>Height of a row.</summary>
    private const double RowHeight = 24;

    /// <summary>Application that opens entries.</summary>
    private readonly AppShell _shell;

    /// <summary>Source of the entries.</summary>
    private readonly IDataSession _session;

    /// <summary>Earlier entries and the present one, with what uses them.</summary>
    private readonly Stack<(CatalogItem Item, IReadOnlyList<DependentModel> Uses)> _path = [];

    /// <summary>What uses the present entry.</summary>
    private readonly ListBox _list = new() { Height = ListHeight, BorderThickness = new(1) };

    /// <summary>Number of uses.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty);

    /// <summary>Returns to the earlier entry.</summary>
    private readonly Button _back;

    /// <summary>Follows the selected entry.</summary>
    private readonly Button _follow;

    /// <summary>Tells whether an entry can be opened.</summary>
    private readonly StateSignal<bool> _ready;

    /// <summary>Whether a double-click or the Enter key chose an entry.</summary>
    private bool _isChosen;

    /// <summary>Initializes a new instance of the <see cref="DependentsView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="ready">Receives whether an entry can be opened.</param>
    private DependentsView(AppShell shell, IDataSession session, StateSignal<bool> ready)
    {
        (_shell, _session, _ready) = (shell, session, ready);
        _back = Build.Action("Back", "Return to the earlier entry (Alt+Left)", Back);
        _follow = Build.Action("What uses this one?", "List what uses the selected entry (Alt+Right)", () => _ = FollowAsync());
    }

    /// <summary>Gets the selected entry.</summary>
    private DependentEntry? Selected => _list.SelectedItem as DependentEntry;

    /// <summary>Lists what uses an entry.</summary>
    /// <param name="target">Entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Item!);
        if (await ReadAsync(shell, session, item) is not { } uses)
        {
            return;
        }

        using var ready = new StateSignal<bool>(false);
        var view = new DependentsView(shell, session, ready);
        view.Load();
        view.Show(item, uses);
        var options = new DialogOptions { Ready = ready, Start = view.FocusList };
        var isOpened = await shell.Dialogs.ShowAsync(Title, view, "Open", static (_, _) => Task.CompletedTask, options);
        if ((isOpened || view._isChosen) && view.Selected is { } selected)
        {
            await OpenAsync(shell, session, selected.Item);
        }
    }

    /// <summary>Reads what uses an entry.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Dependent entries, or null when the read failed or the source cannot tell.</returns>
    private static async Task<IReadOnlyList<DependentModel>?> ReadAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        var (succeeded, uses) = await shell.Work.RunAsync(
            new($"Finding what uses {item.Name}"),
            (_, token) => session.Catalog!.DependentsAsync(item, token).AsTask());
        if (succeeded && uses is null)
        {
            await shell.Dialogs.MessageAsync(Title, $"{session.Adapter} does not record what uses this {NodeText.Kind(item.Kind)}.");
        }

        return uses;
    }

    /// <summary>Opens an entry, or the table that contains it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Completion of the command.</returns>
    private static Task OpenAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        shell.Explorer.Select(session, item);
        return item.Owner is { } owner && item is { IsRelation: false }
            ? shell.OpenAsync(session, new(CatalogKind.Table, owner, item.Schema, null, item.Database))
            : shell.OpenAsync(session, item);
    }

    /// <summary>Creates a row.</summary>
    /// <param name="entry">Entry.</param>
    /// <returns>The row.</returns>
    private static DockPanel CreateRow(DependentEntry entry)
    {
        var row = new DockPanel { HorizontalSpacing = Build.Gap, Height = RowHeight };
        var name = Build.Docked(Build.Label(entry.Name), Dock.Left);
        var detail = Build.Label(entry.Detail, Palette.Muted);
        detail.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(row, entry.ToString());
        row.Children.AddRange([name, detail]);
        return row;
    }

    /// <summary>Creates the content.</summary>
    private void Load()
    {
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        _list.Classes.Add(AppStyles.Dense);
        _list.ItemTemplate = new FuncDataTemplate<DependentEntry>(static (entry, _) => entry is null ? new Panel() : CreateRow(entry));
        _list.SelectionChanged += (_, _) => OnSelected();
        _list.DoubleTapped += (_, _) => Choose();
        AutomationProperties.SetName(_list, "Entries that use it");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _ = Build.Paint(_list, BorderBrushProperty, Palette.Border);
        _ = Build.Paint(_list, BackgroundProperty, Palette.Surface);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([_status, _list, Build.Row(_back, _follow)]);
        Content = layout;
    }

    /// <summary>Follows, returns and opens with keys, before the list uses them.</summary>
    /// <param name="sender">This view.</param>
    /// <param name="e">Pressed key.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.KeyModifiers, e.Key)
        {
            case (KeyModifiers.Alt, Key.Left):
            {
                Back();
                break;
            }

            case (KeyModifiers.Alt, Key.Right):
            {
                _ = FollowAsync();
                break;
            }

            case (KeyModifiers.None, Key.Enter) when FocusFinder.IsWithin(_list):
            {
                Choose();
                break;
            }

            default:
            {
                e.Handled = false;
                break;
            }
        }
    }

    /// <summary>Closes the dialog to open the selected entry.</summary>
    private void Choose()
    {
        _isChosen = Selected is not null;
        if (_isChosen)
        {
            _shell.Dialogs.Dismiss();
        }
    }

    /// <summary>Shows what uses an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="uses">Dependent entries.</param>
    private void Show(CatalogItem item, IReadOnlyList<DependentModel> uses)
    {
        _path.Push((item, uses));
        _status.Text = uses.Count switch
        {
            0 => $"Nothing uses {item.Name}.",
            1 => $"1 entry uses {item.Name}.",
            _ => $"{uses.Count:N0} entries use {item.Name}.",
        };
        _list.ItemsSource = SqlList.Map(uses, static use => new DependentEntry(use));
        _list.SelectedIndex = uses.Count == 0 ? -1 : 0;
        _back.IsEnabled = _path.Count > 1;
        OnSelected();
    }

    /// <summary>Moves the keyboard to the selected entry, or to a button when the list is empty.</summary>
    private void FocusList()
    {
        UpdateLayout();
        var target = _list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex)) ?? (Control)(_back.IsEnabled ? _back : _list);
        _ = target.Focus(NavigationMethod.Tab);
    }

    /// <summary>Enables what the selected entry allows.</summary>
    private void OnSelected()
    {
        _ready.Value = Selected is not null;
        _follow.IsEnabled = Selected is { Item.Kind: CatalogKind.Table or CatalogKind.View or CatalogKind.Column or CatalogKind.Routine or CatalogKind.Sequence };
    }

    /// <summary>Lists what uses the selected entry, unless the user has selected another one or gone back by the time that is known.</summary>
    /// <returns>Completion of the read.</returns>
    private async Task FollowAsync()
    {
        if (!_follow.IsEnabled || Selected is not { } selected || await ReadAsync(_shell, _session, selected.Item) is not { } uses || !ReferenceEquals(Selected, selected))
        {
            return;
        }

        // A user who has gone on to a button keeps the keyboard there, because Enter would open an entry in the list.
        var stays = _shell.Steps.IsLate && !FocusFinder.IsWithin(_list);
        Show(selected.Item, uses);
        if (!stays || FocusFinder.Current(this) is not { } current || !FocusFinder.Accepts(current))
        {
            FocusList();
        }
    }

    /// <summary>Returns to the earlier entry.</summary>
    private void Back()
    {
        if (_path.Count < 2)
        {
            return;
        }

        var (left, _) = _path.Pop();
        var (item, uses) = _path.Pop();
        Show(item, uses);

        // The entry that was followed is selected again, so that the list continues where it was left.
        _list.SelectedIndex = Math.Max(_list.SelectedIndex, DesignEdits.IndexOf(uses, use => use.Item == left));
        FocusList();
    }
}
