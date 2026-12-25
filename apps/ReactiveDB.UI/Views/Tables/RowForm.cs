// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Shows one row as a form with all of its columns, which can be edited and searched. The fields are virtualized, so wide tables stay fast.</summary>
internal sealed class RowForm : UserControl
{
    /// <summary>Number of columns from which a search helps.</summary>
    private const int SearchedColumns = 10;

    /// <summary>Height below which the related rows are offered in a menu.</summary>
    private const double ShortHeight = 360;

    /// <summary>Largest height of the list of related rows.</summary>
    private const double LinksHeight = 116;

    /// <summary>Largest width of a link.</summary>
    private const double LinkWidth = 360;

    /// <summary>Space around the form.</summary>
    private static readonly Thickness FormMargin = new(10, 4, 4, 6);

    /// <summary>Space around a field, which leaves room for the scroll bar.</summary>
    private static readonly Thickness FieldMargin = new(0, 0, 14, 8);

    /// <summary>Actions of the owner.</summary>
    private readonly RowFormActions _actions;

    /// <summary>Columns whose fields are listed.</summary>
    private readonly AvaloniaList<int> _listed = [];

    /// <summary>Fields that exist now.</summary>
    private readonly HashSet<RowField> _fields = [];

    /// <summary>Number of the row.</summary>
    private readonly TextBlock _title = Build.Label(string.Empty);

    /// <summary>Search text.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find a column", IsVisible = false };

    /// <summary>Links to related rows.</summary>
    private readonly WrapPanel _links = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Creates the links again without taking the keyboard or a click from the user.</summary>
    private readonly Rebuilder _rebuilder;

    /// <summary>Related rows with their heading.</summary>
    private readonly StackPanel _related = new() { Spacing = Build.Gap, IsVisible = false, Margin = new(0, Build.Gap, 0, 0) };

    /// <summary>Virtualized fields.</summary>
    private readonly ItemsControl _items = new() { ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()) };

    /// <summary>Offers the related rows while there is no space to list them.</summary>
    private Button? _menu;

    /// <summary>Rows with their unsaved changes.</summary>
    private TableRows? _rows;

    /// <summary>Columns in display order.</summary>
    private IReadOnlyList<int> _columns = [];

    /// <summary>Links of the displayed row.</summary>
    private IReadOnlyList<RowLink> _linked = [];

    /// <summary>Displayed row, or -1.</summary>
    private int _row = -1;

    /// <summary>Initializes a new instance of the <see cref="RowForm"/> class.</summary>
    /// <param name="actions">Actions of the owner.</param>
    private RowForm(RowFormActions actions)
    {
        _actions = actions;
        _rebuilder = Rebuilder.Create(_links, () => FocusField());
    }

    /// <summary>Gets a value indicating whether typed text has not been written into the row.</summary>
    internal bool HasInput
    {
        get
        {
            foreach (var shown in _fields)
            {
                if (shown.HasInput)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Gets a value indicating whether the user is changing a value, with typed text or with an open list or calendar.</summary>
    internal bool IsUsed
    {
        get
        {
            foreach (var shown in _fields)
            {
                if (shown.IsUsed)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Creates the form.</summary>
    /// <param name="actions">Actions of the owner.</param>
    /// <returns>The form.</returns>
    internal static RowForm Create(RowFormActions actions)
    {
        var form = new RowForm(actions) { Margin = FormMargin };
        AutomationProperties.SetName(form, "Row as a form");
        AutomationProperties.SetName(form._search, "Find a column of this row");
        AutomationProperties.SetName(form._items, "Values of the row");
        AutomationProperties.SetHeadingLevel(form._title, Build.SectionLevel);
        AutomationProperties.SetLiveSetting(form._title, AutomationLiveSetting.Polite);
        form._search.Margin = new(0, 0, 0, Build.Gap);
        form._search.TextChanged += (_, _) => form.List();
        form._items.ItemsSource = form._listed;
        form._items.ItemTemplate = new FuncDataTemplate<int>((column, _) => form.CreateField(column));
        form._related.Children.AddRange([Build.Label("Related rows", Palette.Muted), new ScrollViewer { Content = form._links, MaxHeight = LinksHeight, Focusable = false }]);
        form._menu = Build.Action("Related rows", "List the rows of other tables that belong to this one", form.OpenMenu);
        var heading = new DockPanel { Margin = new(0, 0, 0, Build.Gap) };
        heading.Children.Add(Build.Docked(
            Build.Row(
                form._menu,
                Build.IconAction(Icons.Up, "Previous row (Ctrl+Up)", () => form.Move(-1)),
                Build.IconAction(Icons.Down, "Next row (Ctrl+Down)", () => form.Move(1)),
                Build.IconAction(Icons.Close, "Close the form (Alt+Enter)", actions.Close)),
            Dock.Right));
        heading.Children.Add(form._title);
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(heading, Dock.Top));
        layout.Children.Add(Build.Docked(form._search, Dock.Top));
        layout.Children.Add(Build.Docked(form._related, Dock.Bottom));
        layout.Children.Add(new ScrollViewer { Content = form._items, Focusable = false });
        form.Content = layout;

        form.SizeChanged += (_, _) => form.PlaceLinks();

        // A text input would use the keys to move its caret.
        form.AddHandler(KeyDownEvent, form.OnKey, RoutingStrategies.Tunnel);
        return form;
    }

    /// <summary>Shows a row of a table.</summary>
    /// <param name="rows">Rows with their unsaved changes.</param>
    /// <param name="columns">Columns in display order.</param>
    /// <param name="row">Row, or -1 when there is none.</param>
    internal void Show(TableRows rows, IReadOnlyList<int> columns, int row)
    {
        string? focused = null;
        if (!ReferenceEquals(rows, _rows) || !columns.SequenceEqual(_columns))
        {
            focused = FocusedColumn();
            _rows = rows;
            _columns = [.. columns];
            _search.IsVisible = columns.Count > SearchedColumns;
            _row = -1;
            _listed.Clear();
            _fields.Clear();
            List();
        }

        if (row != _row)
        {
            Commit();
            _row = row;
        }

        Update();
        if (focused is null || !_items.IsVisible)
        {
            return;
        }

        // Other fields took the place of the earlier ones. The user goes on in the one of the same column.
        var column = _listed.IndexOf(rows.IndexOf(focused));
        if (column >= 0)
        {
            FocusField(_listed[column]);
            return;
        }

        // Text that is meant for a lost field must not reach another one, so the first button of the form receives the keyboard.
        UpdateLayout();
        _ = FocusFinder.Focus(this);
    }

    /// <summary>Goes on with the same row at another place. What the user is typing or choosing stays as it is.</summary>
    /// <param name="before">Earlier place of the row.</param>
    /// <param name="row">Present place of the row.</param>
    internal void Follow(int before, int row)
    {
        if (_row != before)
        {
            return;
        }

        _row = row;
        foreach (var field in _fields)
        {
            field.Follow(row);
        }
    }

    /// <summary>Shows changed values.</summary>
    internal void Update()
    {
        var total = _rows?.Rows.Count ?? 0;
        var isShown = _row >= 0 && _row < total;
        _title.Text = isShown ? $"Row {_row + 1:N0} of {total:N0}" : "No row";
        if (!isShown)
        {
            foreach (var field in _fields)
            {
                field.Leave();
            }
        }

        _items.IsVisible = isShown;
        if (!isShown)
        {
            _linked = [];
            PlaceLinks();
            return;
        }

        foreach (var field in _fields)
        {
            field.Show(_row);
        }

        ShowLinks();
    }

    /// <summary>Writes the text of the field that has the keyboard into the row.</summary>
    internal void Commit()
    {
        foreach (var field in _fields)
        {
            field.Commit();
        }
    }

    /// <summary>Moves the keyboard to the field of a column.</summary>
    /// <param name="column">Column of the table, or -1 for the first field.</param>
    internal void FocusField(int column = -1)
    {
        // A list that was not arranged yet cannot scroll.
        UpdateLayout();
        var position = Math.Max(0, _listed.IndexOf(column));
        if (_listed.Count != 0)
        {
            _items.ScrollIntoView(position);
        }

        UpdateLayout();
        var field = _items.ContainerFromIndex(position);
        _ = (field is not null && FocusFinder.Focus(field)) || FocusFinder.Focus(_items) || FocusFinder.Focus(this);
        field?.BringIntoView();
    }

    /// <summary>Compares the titles of links.</summary>
    /// <param name="left">First links.</param>
    /// <param name="right">Second links.</param>
    /// <returns>Whether the same buttons can be used for both.</returns>
    private static bool HaveSameTitles(IReadOnlyList<RowLink> left, IReadOnlyList<RowLink> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].Title != right[index].Title)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the name of the column whose field has the keyboard.</summary>
    /// <returns>The name, or null when the keyboard is not in a field.</returns>
    private string? FocusedColumn()
    {
        foreach (var field in _fields)
        {
            if (FocusFinder.IsWithin(field))
            {
                return _rows!.Table.Columns[field.Column].Name;
            }
        }

        return null;
    }

    /// <summary>Creates a field that follows the row while it is visible.</summary>
    /// <param name="column">Column of the table.</param>
    /// <returns>The field.</returns>
    private RowField CreateField(int column)
    {
        var field = RowField.Create(_rows!, column, _actions);
        field.Margin = FieldMargin;
        field.AttachedToVisualTree += (_, _) =>
        {
            _ = _fields.Add(field);
            field.Show(_row);
        };
        field.DetachedFromVisualTree += (_, _) =>
        {
            field.Commit();
            _ = _fields.Remove(field);
        };
        return field;
    }

    /// <summary>Lists the columns whose name contains the search text.</summary>
    private void List()
    {
        if (_rows is not { } rows)
        {
            return;
        }

        var text = _search.IsVisible ? _search.Text?.Trim() ?? string.Empty : string.Empty;
        var listed = new List<int>(_columns.Count);
        foreach (var column in _columns)
        {
            if (rows.Table.Columns[column].Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            {
                listed.Add(column);
            }
        }

        _listed.Clear();
        _listed.AddRange(listed);
    }

    /// <summary>Stores the present text and shows another row.</summary>
    /// <param name="distance">Distance from the present row.</param>
    private void Move(int distance)
    {
        Commit();
        _actions.Move(distance);
    }

    /// <summary>Moves between rows and closes the form with the keyboard. A text of several lines would take the Enter key.</summary>
    /// <param name="sender">Form.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e is { Handled: false, Key: Key.Enter, KeyModifiers: KeyModifiers.Alt })
        {
            e.Handled = true;
            _actions.Close();
            return;
        }

        if (e.Handled || !Gestures.IsCommand(e.KeyModifiers) || e.Key is not (Key.Up or Key.Down))
        {
            return;
        }

        Move(e.Key is Key.Up ? -1 : 1);
        e.Handled = true;
    }

    /// <summary>Shows the links as a list, or as a menu when the form is short. When the button of the menu goes away, the keyboard stays in the form.</summary>
    private void PlaceLinks()
    {
        var isShort = Bounds.Height < ShortHeight;
        var hadKeyboard = FocusFinder.IsWithin(_menu!);
        _related.IsVisible = !isShort && _linked.Count != 0;
        _menu!.IsVisible = isShort && _linked.Count != 0;
        if (hadKeyboard && !_menu.IsVisible && _items.IsVisible)
        {
            FocusField();
        }
    }

    /// <summary>Lists the links of the row in a menu.</summary>
    private void OpenMenu()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var link in _linked)
        {
            _ = menu.Items.Add(Build.Command(link.Title.Replace("_", "__", StringComparison.Ordinal), () => Dispatcher.UIThread.Post(FollowLater, link)));
        }

        menu.ShowAt(_menu!);
    }

    /// <summary>Opens related rows after the menu has closed.</summary>
    /// <param name="link">Related rows.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void FollowLater(object? link) => _actions.Follow((RowLink)link!);

    /// <summary>Opens related rows. While the button was held down, other links can have arrived, so the one with the same title counts.</summary>
    /// <param name="title">Title of the link.</param>
    /// <param name="position">Position at which the link was shown.</param>
    private void FollowLink(string title, int position)
    {
        if (position < _linked.Count && _linked[position].Title == title)
        {
            _actions.Follow(_linked[position]);
            return;
        }

        foreach (var link in _linked)
        {
            if (link.Title != title)
            {
                continue;
            }

            _actions.Follow(link);
            return;
        }
    }

    /// <summary>Shows the links of the row.</summary>
    private void ShowLinks()
    {
        var links = _actions.Links(_row);
        var isSame = HaveSameTitles(_linked, links);
        _linked = links;
        if (isSame)
        {
            // The buttons keep the keyboard while the user moves from row to row.
            PlaceLinks();
            return;
        }

        _rebuilder.Run(CreateLinks);
    }

    /// <summary>Creates a button for each link, and hides their list when there is none.</summary>
    private void CreateLinks()
    {
        _links.Children.Clear();
        for (var index = 0; index < _linked.Count; index++)
        {
            var position = index;
            var title = _linked[index].Title;
            var button = Build.Action(title, title, () => FollowLink(title, position));
            button.Content = Build.Label(title);
            button.MaxWidth = LinkWidth;
            AutomationProperties.SetName(button, title);
            _links.Children.Add(button);
        }

        PlaceLinks();
    }
}
