// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Lists the differences between two structures with a check box for each one.</summary>
internal sealed class DifferenceList : UserControl
{
    /// <summary>Space around a row.</summary>
    private static readonly Thickness RowMargin = new(8, 4);

    /// <summary>Space inside a mark.</summary>
    private static readonly Thickness MarkPadding = new(6, 1);

    /// <summary>The list.</summary>
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Single };

    /// <summary>All rows.</summary>
    private readonly List<DifferenceRow> _rows = [];

    /// <summary>Listed rows.</summary>
    private readonly EntryList<DifferenceRow> _shown;

    /// <summary>Whether tables without differences are listed.</summary>
    private bool _showsSame;

    /// <summary>Initializes a new instance of the <see cref="DifferenceList"/> class.</summary>
    private DifferenceList() => _shown = EntryList<DifferenceRow>.Create(_list, static row => KeyOf(row.Difference), static () => { });

    /// <summary>Gets a value indicating whether anything differs.</summary>
    internal bool HasDifferences => _rows.Exists(static row => row.Difference.Kind is not DifferenceKind.Same);

    /// <summary>Gets the chosen differences.</summary>
    internal IReadOnlyList<StructureDifference> Chosen
    {
        get
        {
            var chosen = new List<StructureDifference>();
            foreach (var row in _rows)
            {
                if (row.IsChosen)
                {
                    chosen.Add(row.Difference);
                }
            }

            return chosen;
        }
    }

    /// <summary>Gets or sets the action after another choice, or null.</summary>
    internal Action? Changed { get; set; }

    /// <summary>Creates the list.</summary>
    /// <returns>The list.</returns>
    internal static DifferenceList Create()
    {
        var view = new DifferenceList();

        // A row that leaves the list asks for the view of nothing.
        view._list.ItemTemplate = new FuncDataTemplate<DifferenceRow?>((row, _) => row is null ? null : view.CreateRow(row));
        view._list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, (view._list.Items[e.Index] as DifferenceRow)?.Description ?? string.Empty);
        view._list.AddHandler(KeyDownEvent, view.OnKey, RoutingStrategies.Tunnel);
        _ = Build.Paint(view._list, BackgroundProperty, Palette.Surface);
        AutomationProperties.SetName(view._list, "Differences");
        view.Content = view._list;
        return view;
    }

    /// <summary>Shows differences. Choices of the same tables stay.</summary>
    /// <param name="differences">Differences.</param>
    internal void Show(IReadOnlyList<StructureDifference> differences)
    {
        var choices = new Dictionary<(CatalogKind Kind, string? Schema, string Name, DifferenceKind Difference), bool>();
        foreach (var row in _rows)
        {
            _ = row.Difference.CanChange && choices.TryAdd(KeyOf(row.Difference), row.IsChosen);
        }

        _rows.Clear();
        var hasSchemas = false;
        foreach (var difference in differences)
        {
            hasSchemas |= difference.Item.Schema != differences[0].Item.Schema;
        }

        foreach (var difference in differences)
        {
            var row = new DifferenceRow(difference, hasSchemas ? PartText.Name(difference.Item, null) : difference.Item.Name);
            row.IsChosen = choices.TryGetValue(KeyOf(difference), out var isChosen) ? isChosen && difference.CanChange : row.IsChosen;
            _rows.Add(row);
        }

        ShowRows();
    }

    /// <summary>Lists tables without differences or hides them.</summary>
    /// <param name="shows">Whether they are listed.</param>
    internal void ShowSame(bool shows)
    {
        _showsSame = shows;
        ShowRows();
    }

    /// <summary>Chooses every difference or none of them.</summary>
    /// <param name="isChosen">Whether they are chosen.</param>
    internal void ChooseAll(bool isChosen)
    {
        // Another row object is shown again.
        for (var index = 0; index < _rows.Count; index++)
        {
            var row = _rows[index];
            _rows[index] = new(row.Difference, row.Name) { IsChosen = isChosen && row.Difference.CanChange };
        }

        ShowRows();
    }

    /// <summary>Moves the focus into the list.</summary>
    internal void FocusList()
    {
        if (_list.SelectedIndex < 0 && _list.ItemCount > 0)
        {
            _list.SelectedIndex = 0;
        }

        // Rows exist only after layout.
        _list.UpdateLayout();

        _ = _list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex))?.Focus() ?? _list.Focus();
    }

    /// <summary>Gets what identifies a difference in another comparison of the same structures. A table that has to be deleted now is not the one that was missing before.</summary>
    /// <param name="difference">Difference.</param>
    /// <returns>The key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (CatalogKind Kind, string? Schema, string Name, DifferenceKind Difference) KeyOf(StructureDifference difference) =>
        (difference.Item.Kind, difference.Item.Schema, difference.Item.Name, difference.Kind);

    /// <summary>Creates a mark with the kind of difference.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The mark.</returns>
    private static Border CreateMark(DifferenceRow row)
    {
        var color = row.Difference.Kind switch
        {
            DifferenceKind.Missing => Palette.Added,
            DifferenceKind.Changed => Palette.Changed,
            _ => Palette.Border,
        };
        return Build.Paint(new Border { Child = Build.Label(row.State), Padding = MarkPadding, BorderThickness = new(1), CornerRadius = new(Build.Gap) }, Border.BorderBrushProperty, color);
    }

    /// <summary>Creates the view of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The view.</returns>
    private DockPanel CreateRow(DifferenceRow row)
    {
        var name = Build.Text(row.Name);
        name.FontWeight = FontWeight.SemiBold;
        var title = new WrapPanel { ItemSpacing = Build.Gap };
        title.Children.AddRange([name, CreateMark(row)]);
        var text = new StackPanel { Spacing = Build.Gap };
        text.Children.Add(title);
        if (row.Details.Length != 0)
        {
            text.Children.Add(Build.Text(row.Details, Palette.Muted));
        }

        if (row.Difference.Problem.Length != 0)
        {
            text.Children.Add(Build.Text($"Cannot be changed here. {row.Difference.Problem}", Palette.Danger));
        }

        var layout = new DockPanel { Margin = RowMargin };
        if (row.Difference.Kind is not DifferenceKind.Same)
        {
            layout.Children.Add(Build.Docked(CreateCheck(row), Dock.Left));
        }

        layout.Children.Add(text);
        return layout;
    }

    /// <summary>Creates the check box of a row. The keyboard uses the row itself.</summary>
    /// <param name="row">Row.</param>
    /// <returns>The check box.</returns>
    private CheckBox CreateCheck(DifferenceRow row)
    {
        var check = new CheckBox
        {
            IsChecked = row.IsChosen,
            IsEnabled = row.Difference.CanChange,
            Focusable = false,
            Margin = new(0, 0, Build.Gap, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        AutomationProperties.SetName(check, $"Change {row.Name}");
        check.IsCheckedChanged += (_, _) =>
        {
            Choose(row, check.IsChecked == true);
            if (check.FindAncestorOfType<ListBoxItem>() is { } item)
            {
                AutomationProperties.SetName(item, row.Description);
            }

            Changed?.Invoke();
        };
        return check;
    }

    /// <summary>Remembers the choice for a row. The list can show earlier rows while a mouse button is held down, so the choice also counts for the present row of the same difference.</summary>
    /// <param name="row">Row that is shown.</param>
    /// <param name="isChosen">Whether it is chosen.</param>
    private void Choose(DifferenceRow row, bool isChosen)
    {
        row.IsChosen = isChosen;
        if (_rows.Find(other => KeyOf(other.Difference) == KeyOf(row.Difference)) is { Difference.CanChange: true } present)
        {
            present.IsChosen = isChosen;
        }
    }

    /// <summary>Chooses the selected row or takes the choice back.</summary>
    /// <param name="sender">Unused.</param>
    /// <param name="e">Key.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        var check = e.Key is Key.Space && e.KeyModifiers is KeyModifiers.None ? _list.ContainerFromIndex(_list.SelectedIndex)?.FindDescendantOfType<CheckBox>() : null;
        if (check is not { IsEnabled: true })
        {
            return;
        }

        e.Handled = true;
        check.IsChecked = check.IsChecked != true;
    }

    /// <summary>Fills the list. The selected entry and the keyboard stay when the structures are compared again.</summary>
    private void ShowRows()
    {
        _shown.Fill(_rows.FindAll(row => _showsSame || row.Difference.Kind is not DifferenceKind.Same));
        Changed?.Invoke();
    }
}
