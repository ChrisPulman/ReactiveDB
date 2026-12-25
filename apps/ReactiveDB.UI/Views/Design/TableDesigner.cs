// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows a table definition and collects changes. Only visible lines have controls, so that tables with a thousand columns stay quick.</summary>
internal sealed class TableDesigner : UserControl
{
    /// <summary>Space around the content.</summary>
    private const double Space = 10;

    /// <summary>Space between two lines.</summary>
    private const double LineGap = 4;

    /// <summary>Smallest width with buttons that jump to each kind of part.</summary>
    private const double JumpWidth = 900;

    /// <summary>Text while nothing is wrong.</summary>
    private const string Collected = "Nothing is stored until you review the changes and run them.";

    /// <summary>The lines.</summary>
    private readonly AvaloniaList<DesignLine> _lines = [];

    /// <summary>List of the lines.</summary>
    private readonly ItemsControl _list = new() { ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()) };

    /// <summary>State of the changes.</summary>
    private readonly TextBlock _status = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Buttons that jump to a kind of part.</summary>
    private readonly StackPanel _jumps = Build.Row();

    /// <summary>Services of the owner.</summary>
    private readonly DesignerActions _actions;

    /// <summary>Goes back one step.</summary>
    private readonly Button _undo;

    /// <summary>Makes the last undone step again.</summary>
    private readonly Button _redo;

    /// <summary>Drops every change.</summary>
    private readonly Button _discard;

    /// <summary>Shows the statements.</summary>
    private readonly Button _review;

    /// <summary>Creates the buttons that jump to a kind of part again.</summary>
    private readonly Rebuilder _jumpButtons;

    /// <summary>Waits with a newer table while the user holds a control down.</summary>
    private readonly PressGuard _guard;

    /// <summary>The latest newer table, which can still wait.</summary>
    private Task _renewal = Task.CompletedTask;

    /// <summary>Why the last review was not possible, or null.</summary>
    private string? _failure;

    /// <summary>Mistakes in column names, by position.</summary>
    private Dictionary<int, string> _problems = [];

    /// <summary>Initializes a new instance of the <see cref="TableDesigner"/> class.</summary>
    /// <param name="design">Design.</param>
    /// <param name="actions">Services of the owner.</param>
    private TableDesigner(TableDesign design, DesignerActions actions)
    {
        Design = design;
        _actions = actions;
        _undo = Build.IconAction(DesignIcons.Undo, "Undo (Ctrl+Z)", Undo);
        _redo = Build.IconAction(DesignIcons.Redo, "Redo (Ctrl+Y)", Redo);
        _discard = Build.Action("Discard", "Go back to the stored table", design.Discard);
        _review = Build.Action(actions.ReviewText, "Show the SQL before anything changes (Ctrl+S)", () => _ = actions.Review());
        _guard = PressGuard.Create(this);
        _jumpButtons = Rebuilder.Create(_jumps, FocusTools);
        Types = SqlList.Map(design.Dialect.Types, type => new FormChoice(type, null, TypeMeaning.Of(type, design.Dialect)));
        Visible = DesignWidths.Visible(0, HasComments);
    }

    /// <summary>Gets the design.</summary>
    internal TableDesign Design { get; }

    /// <summary>Gets a value indicating whether the table can be changed.</summary>
    internal bool CanEdit => _actions.Reason is null;

    /// <summary>Gets the types of the source with their meaning.</summary>
    internal IReadOnlyList<FormChoice> Types { get; }

    /// <summary>Gets the places of a column line that fit.</summary>
    internal DesignCell Visible { get; private set; }

    /// <summary>Gets a value indicating whether the source has descriptions.</summary>
    private bool HasComments => Design.Has(DialectFeatures.Comments);

    /// <summary>Creates a designer.</summary>
    /// <param name="design">Design.</param>
    /// <param name="actions">Services of the owner.</param>
    /// <returns>The view.</returns>
    internal static TableDesigner Create(TableDesign design, DesignerActions actions)
    {
        var view = new TableDesigner(design, actions);
        view._list.ItemTemplate = new FuncDataTemplate<DesignLine>((line, _) => line is null ? new Panel() : view.CreateRow(line));
        view._list.ItemsSource = view._lines;
        var layout = new DockPanel { Margin = new(Space, Space, Space, 0) };
        layout.Children.Add(Build.Docked<Panel>(actions.Reason is { } reason ? CreateReason(reason) : view.CreateTools(), Dock.Top));
        var scroll = new ScrollViewer { Content = view._list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        view._list.Margin = new(0, 0, Space + LineGap, Space);
        layout.Children.Add(scroll);
        view.Content = layout;
        view.AddHandler(KeyDownEvent, view.OnKey, RoutingStrategies.Tunnel);
        view._list.SizeChanged += (_, e) => view.Fit(e.NewSize.Width);
        view.SizeChanged += (_, e) => view._jumps.IsVisible = e.NewSize.Width >= JumpWidth;
        design.Changed = view.Refresh;
        view.Refresh();
        return view;
    }

    /// <summary>Shows why the changes cannot be stored. The next change removes the message.</summary>
    /// <param name="message">Message, or null to remove it.</param>
    internal void Fail(string? message)
    {
        _failure = message;
        RefreshTools();
    }

    /// <summary>Gets the mistake in the name of a column.</summary>
    /// <param name="index">Column position.</param>
    /// <returns>The message, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string? ProblemOf(int index) => _problems.GetValueOrDefault(index);

    /// <summary>Handles a shortcut that was pressed beside the designer.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether the key was used. Without anything to undo, others can use the key.</returns>
    internal bool HandleKey(Key key, KeyModifiers modifiers) =>
        CanEdit && Gestures.IsCommand(modifiers) && (key is Key.S || Design.CanUndo || Design.CanRedo) && HandleCommand(key, modifiers, null);

    /// <summary>Moves the keyboard focus to the first column without a name, or to the first line.</summary>
    internal void FocusStart()
    {
        var blank = DesignEdits.IndexOf(Design.Current.Columns, static column => string.IsNullOrWhiteSpace(column.Name));
        Focus(new(DesignPart.Columns, Math.Max(0, blank)));
    }

    /// <summary>Scrolls to a line and moves the keyboard focus there.</summary>
    /// <param name="line">Line.</param>
    /// <param name="cell">Wanted place of a column line.</param>
    internal void Focus(DesignLine line, DesignCell cell = DesignCell.Name)
    {
        var index = _lines.IndexOf(line);
        if (index < 0)
        {
            return;
        }

        if (Reveal(index) is not IDesignRow row || !row.Focus(cell))
        {
            _ = FocusFinder.Focus(this);
        }
    }

    /// <summary>Takes over a table that was read again, now or as soon as the user has let go of a control. The keyboard stays at the same part, whose place can change.</summary>
    /// <param name="change">Changes the design. It reads the present design when it runs.</param>
    /// <returns>Completion when the designer shows the table.</returns>
    internal Task RenewAsync(Action<TableDesign> change)
    {
        _renewal = RenewAsync(_renewal, change);
        return _renewal;
    }

    /// <summary>Takes over a table at once. The keyboard stays at the same part, whose place can change.</summary>
    /// <param name="change">Changes the design.</param>
    internal void Renew(Action change)
    {
        var focus = DesignFocus.Of(_list);
        var before = focus is null ? null : Source(focus.Line);
        change();
        if (focus is null)
        {
            return;
        }

        // The controls of a line are created again when lines before and after it are new.
        var line = PartEdits.Follow(before!, focus.Line, Source(focus.Line));
        if (line != focus.Line || !focus.HasKeyboard)
        {
            Return(focus, line);
        }
    }

    /// <summary>Adds a part.</summary>
    /// <param name="part">Kind of part.</param>
    internal void Add(DesignPart part)
    {
        var line = new DesignLine(part, DesignLine.Count(Design, part));
        if (part is DesignPart.Columns)
        {
            AddColumn(line.Index);
        }
        else
        {
            Open(line);
        }
    }

    /// <summary>Shows the settings of a part.</summary>
    /// <param name="line">Line of the part.</param>
    internal void Open(DesignLine line)
    {
        if (line.Part is DesignPart.ReferencedBy)
        {
            _actions.Open(Design.Stored!.ReferencedBy[line.Index].Item);
            return;
        }

        _ = OpenAsync(line);
    }

    /// <summary>Removes a part.</summary>
    /// <param name="line">Line of the part.</param>
    internal void Remove(DesignLine line)
    {
        var index = line.Index;
        Design.Edit(null, table => PartEdits.Remove(table, line, Design.Dialect));
        Focus(line with { Index = Math.Min(index, DesignLine.Count(Design, line.Part) - 1) });
    }

    /// <summary>Creates the menu of a column.</summary>
    /// <param name="line">Line of the column.</param>
    /// <returns>The entries.</returns>
    internal IReadOnlyList<Control> ColumnMenu(DesignLine line)
    {
        var (table, index) = (Design.Current, line.Index);
        var canMove = Design.CanPlaceColumns;
        var up = Create("Move up", place => Move(place, -1), index > 0 && canMove);
        up.InputGesture = new(Key.Up, KeyModifiers.Alt);
        var down = Create("Move down", place => Move(place, 1), index < table.Columns.Count - 1 && canMove);
        down.InputGesture = new(Key.Down, KeyModifiers.Alt);
        var remove = Create("Remove column", Remove);
        remove.InputGesture = new(Key.Delete, KeyModifiers.Control | KeyModifiers.Shift);
        return
        [
            Create("All settings…", Open),
            Create("Insert column above", place => AddColumn(place.Index), canMove),
            up,
            down,
            new Separator(),
            remove,
        ];

        // The table can be read again while the menu is open, and then the column can be at another place.
        MenuItem Create(string text, Action<DesignLine> run, bool isEnabled = true) => Build.Command(
            text,
            () =>
            {
                if (PartEdits.Follow(table, line, Design.Current) is { } place)
                {
                    run(place);
                }
                else
                {
                    Fail($"{PartText.Column(table.Columns[index].Name)} is not a column of this table any more.");
                }
            },
            isEnabled);
    }

    /// <summary>Creates the explanation why the table cannot be changed.</summary>
    /// <param name="reason">Reason.</param>
    /// <returns>The line.</returns>
    private static DockPanel CreateReason(string reason)
    {
        var line = new DockPanel { HorizontalSpacing = DesignWidths.Gap };
        line.Children.Add(Build.Docked(Build.Icon(Icons.Lock, Palette.Muted), Dock.Left));
        line.Children.Add(Build.Text(reason, Palette.Muted));
        return line;
    }

    /// <summary>Gets the line inside a container.</summary>
    /// <param name="container">Container.</param>
    /// <returns>The line, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Control? Row(Control? container) => (container as ContentPresenter)?.Child;

    /// <summary>Takes over a table after the ones that still wait.</summary>
    /// <param name="previous">The renewal before.</param>
    /// <param name="change">Changes the design.</param>
    /// <returns>Completion when the designer shows the table.</returns>
    private async Task RenewAsync(Task previous, Action<TableDesign> change)
    {
        await previous;
        var renewed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _guard.Run(() =>
        {
            Renew(() => change(Design));
            renewed.SetResult();
        });
        await renewed.Task;
    }

    /// <summary>Returns to the previous definition.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Undo() => Step(Design.Undo);

    /// <summary>Makes the change that was undone last again.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Redo() => Step(Design.Redo);

    /// <summary>Goes a step back or forward. When the line with the keyboard disappears, its neighbor takes the keyboard.</summary>
    /// <param name="step">Changes the design.</param>
    private void Step(Action step)
    {
        var focus = DesignFocus.Of(_list);
        step();
        if (focus is { HasKeyboard: false })
        {
            Return(focus, _lines.Contains(focus.Line) ? focus.Line : null);
        }
    }

    /// <summary>Gives the keyboard back after the lines have changed.</summary>
    /// <param name="focus">Place of the keyboard before.</param>
    /// <param name="line">Present line of the same part, or null when the part is gone.</param>
    private void Return(DesignFocus focus, DesignLine? line)
    {
        if (line is null)
        {
            // The neighbor takes the keyboard at a place where a key that was meant for the other part changes nothing.
            Focus(focus.Line with { Index = Math.Min(focus.Line.Index, DesignLine.Count(Design, focus.Line.Part) - 1) }, DesignCell.More);
        }
        else if (Reveal(_lines.IndexOf(line)) is not { } row || !focus.MoveTo(row))
        {
            Focus(line);
        }

        if (!FocusFinder.IsWithin(this))
        {
            FocusTools();
        }
    }

    /// <summary>Moves the keyboard to the first button. The list stays where it is, and a key that is pressed once more changes nothing.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void FocusTools() => _ = FocusFinder.Focus(this);

    /// <summary>Gets the table that a line describes.</summary>
    /// <param name="line">Line.</param>
    /// <returns>The requested table, or the stored one for the tables that refer to it.</returns>
    private TableModel Source(DesignLine line) => line.Part is DesignPart.ReferencedBy ? Design.Stored! : Design.Current;

    /// <summary>Scrolls to a line.</summary>
    /// <param name="index">Position of the line.</param>
    /// <returns>The line, or null when it has no controls.</returns>
    private Control? Reveal(int index)
    {
        UpdateLayout();
        _list.ScrollIntoView(index);
        UpdateLayout();
        return Row(_list.ContainerFromIndex(index));
    }

    /// <summary>Creates the toolbar.</summary>
    /// <returns>The toolbar.</returns>
    private StackPanel CreateTools()
    {
        var parts = new MenuFlyout();
        foreach (var part in (ReadOnlySpan<DesignPart>)[DesignPart.Columns, DesignPart.Keys, DesignPart.References, DesignPart.Checks, DesignPart.Indexes, DesignPart.Triggers])
        {
            if (PartText.Supports(Design.Dialect, Design.Current.Item, part))
            {
                _ = parts.Items.Add(Build.Command(PartText.Add(part), () => Add(part)));
            }
        }

        var add = new DropDownButton { Content = "Add", Flyout = parts };
        ToolTip.SetTip(add, "Add a column, key, reference, check or index");
        Build.Emphasize(_review);

        // The Tab key follows the order of the controls, so the button that ends the work comes last.
        var tools = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = DesignWidths.Gap };
        _jumps.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        Grid.SetColumn(_jumps, 1);
        Grid.SetColumn(_review, 1 + 1);
        tools.Children.AddRange([Build.Row(add, _undo, _redo, _discard), _jumps, _review]);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var panel = new StackPanel { Spacing = LineGap };
        panel.Children.AddRange([tools, _status]);
        return panel;
    }

    /// <summary>Creates a line.</summary>
    /// <param name="line">Place that it shows.</param>
    /// <returns>The line.</returns>
    private UserControl CreateRow(DesignLine line)
    {
        UserControl row = line switch
        {
            { Part: DesignPart.Table } => DesignTableRow.Create(this, line),
            { IsHeading: true } => DesignHeading.Create(this, line),
            { Part: DesignPart.Columns } when CanEdit => DesignColumnRow.Create(this, line),
            { Part: DesignPart.Columns } => DesignColumnText.Create(this, line),
            _ => DesignPartRow.Create(this, line),
        };
        if (!line.IsHeading)
        {
            row.Margin = new(0, 0, 0, LineGap);
        }

        return row;
    }

    /// <summary>Chooses the places of column lines that fit.</summary>
    /// <param name="width">Width of the list.</param>
    private void Fit(double width)
    {
        var visible = DesignWidths.Visible(width, HasComments);
        if (visible == Visible)
        {
            return;
        }

        Visible = visible;
        RefreshRows();
    }

    /// <summary>Shows the current definition.</summary>
    private void Refresh()
    {
        _failure = null;
        _problems = DesignProblems.Find(Design.Current, Design.Dialect);
        var lines = CreateLines();
        var start = 0;
        while (start < lines.Count && start < _lines.Count && lines[start] == _lines[start])
        {
            start++;
        }

        var end = 0;
        while (end < lines.Count - start && end < _lines.Count - start && lines[^(end + 1)] == _lines[^(end + 1)])
        {
            end++;
        }

        if (_lines.Count - end > start)
        {
            _lines.RemoveRange(start, _lines.Count - end - start);
        }

        if (lines.Count - end > start)
        {
            _lines.InsertRange(start, lines.GetRange(start, lines.Count - end - start));
        }

        RefreshRows();
        RefreshTools();
    }

    /// <summary>Lists the lines of the current definition.</summary>
    /// <returns>The lines.</returns>
    private List<DesignLine> CreateLines()
    {
        var lines = new List<DesignLine>();
        foreach (var part in Enum.GetValues<DesignPart>())
        {
            var count = DesignLine.Count(Design, part);
            var isShown = part switch
            {
                DesignPart.ReferencedBy => count != 0,
                DesignPart.Table => HasComments,
                DesignPart.Columns => true,
                _ => count != 0 || (CanEdit && PartText.Supports(Design.Dialect, Design.Current.Item, part)),
            };
            if (!isShown)
            {
                continue;
            }

            lines.Add(new(part));
            for (var index = 0; index < count; index++)
            {
                lines.Add(new(part, index));
            }
        }

        return lines;
    }

    /// <summary>Shows the current definition in the lines that have controls.</summary>
    private void RefreshRows()
    {
        foreach (var container in _list.GetRealizedContainers())
        {
            (Row(container) as IDesignRow)?.Refresh();
        }
    }

    /// <summary>Shows what can be done now.</summary>
    private void RefreshTools()
    {
        var focused = FocusFinder.Current(this);
        _undo.IsEnabled = Design.CanUndo;
        _redo.IsEnabled = Design.CanRedo;
        _discard.IsEnabled = Design.IsChanged;
        _review.IsEnabled = Design.IsChanged || _actions.IsNew;
        if (focused is Button { IsEnabled: false })
        {
            // A button without a use loses the keyboard, and then no key would do anything.
            FocusTools();
        }

        var problem = _failure;
        foreach (var message in _problems.Values)
        {
            problem ??= message;
        }

        _ = Build.Paint(_status, TextBlock.ForegroundProperty, problem is null ? Palette.Muted : Palette.Danger);

        // The line is always there, so that nothing moves with the first change.
        _status.Text = problem ?? Collected;
        _jumpButtons.Run(CreateJumps);
    }

    /// <summary>Creates the buttons that jump to a kind of part.</summary>
    private void CreateJumps()
    {
        _jumps.Children.Clear();
        foreach (var line in _lines)
        {
            if (line is not { IsHeading: true, Part: not DesignPart.Table })
            {
                continue;
            }

            var jump = Build.Action($"{PartText.Title(line.Part)} {DesignLine.Count(Design, line.Part):N0}", $"Go to: {PartText.Title(line.Part)}", () => Show(line));
            jump.Background = Brushes.Transparent;
            jump.BorderThickness = default;
            _jumps.Children.Add(jump);
        }
    }

    /// <summary>Scrolls to a heading.</summary>
    /// <param name="line">Line of the heading.</param>
    private void Show(DesignLine line)
    {
        _list.ScrollIntoView(_lines.Count - 1);
        UpdateLayout();
        Focus(DesignLine.Count(Design, line.Part) == 0 ? line : line with { Index = 0 });
        _list.ScrollIntoView(_lines.IndexOf(line));
    }

    /// <summary>Asks for the settings of a part and then goes to its line. The dialog can come from a menu, which has nothing to return to.</summary>
    /// <param name="line">Line of the part.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task OpenAsync(DesignLine line)
    {
        if (await _actions.Edit(line) is { } place && DesignLine.Count(Design, place.Part) > place.Index)
        {
            Focus(place);
        }
    }

    /// <summary>Adds a column and starts typing its name.</summary>
    /// <param name="index">Position.</param>
    private void AddColumn(int index)
    {
        Design.Edit(null, table => DesignEdits.AddColumn(table, index, Design.Dialect.Types));
        Focus(new(DesignPart.Columns, index));
    }

    /// <summary>Moves a column and keeps the keyboard focus in it.</summary>
    /// <param name="line">Line of the column.</param>
    /// <param name="offset">Places to move.</param>
    /// <param name="cell">Place that keeps the focus.</param>
    private void Move(DesignLine line, int offset, DesignCell cell = DesignCell.Name)
    {
        var target = line.Index + offset;
        if (!Design.CanPlaceColumns || target < 0 || target >= Design.Current.Columns.Count)
        {
            return;
        }

        Design.Edit(null, table => DesignEdits.Move(table, line.Index, offset));
        Focus(line with { Index = target }, cell);
    }

    /// <summary>Handles the keys of the designer before the fields see them.</summary>
    /// <param name="sender">Designer.</param>
    /// <param name="e">Pressed key.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (!CanEdit || e.Source is not Control source)
        {
            return;
        }

        var row = source.FindAncestorOfType<DesignColumnRow>(true);
        e.Handled = Gestures.IsCommand(e.KeyModifiers) ? HandleCommand(e.Key, e.KeyModifiers, row) : row is not null && HandleMove(e, source, row);
    }

    /// <summary>Handles keys that are pressed together with Ctrl.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <param name="row">Column line with the focus, or null.</param>
    /// <returns>Whether the key was used.</returns>
    private bool HandleCommand(Key key, KeyModifiers modifiers, DesignColumnRow? row)
    {
        var shift = (modifiers & KeyModifiers.Shift) != 0;
        switch (key)
        {
            case Key.Z when !shift:
            {
                Undo();
                return true;
            }

            case Key.Y or Key.Z:
            {
                Redo();
                return true;
            }

            case Key.S when !shift:
            {
                // Without a change there is nothing to review, but the key must not save something else.
                _ = _review.IsEnabled ? _actions.Review() : null;
                return true;
            }

            case Key.Delete or Key.Back when shift && row is not null && Gestures.IsDelete(key):
            {
                Remove(row.Line);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Handles keys that move between columns.</summary>
    /// <param name="e">Pressed key.</param>
    /// <param name="source">Control with the focus.</param>
    /// <param name="row">Column line with the focus.</param>
    /// <returns>Whether the key was used.</returns>
    private bool HandleMove(KeyEventArgs e, Control source, DesignColumnRow row)
    {
        var (cell, field) = row.Find(source);
        if (field is null or ComboBox { IsDropDownOpen: true })
        {
            return false;
        }

        if (e.Key is Key.Enter && e.KeyModifiers is KeyModifiers.None && field is TextBox or ComboBox)
        {
            GoNext(row.Line, cell);
            return true;
        }

        // A list uses the arrow keys to change its value.
        var offset = e.Key switch { Key.Up => -1, Key.Down => 1, _ => 0 };
        return offset != 0 && field is not ComboBox && HandleArrow(row.Line, offset, cell, e.KeyModifiers);
    }

    /// <summary>Goes to another column, or moves the column with Alt.</summary>
    /// <param name="line">Line of the current column.</param>
    /// <param name="offset">Direction.</param>
    /// <param name="cell">Place with the focus.</param>
    /// <param name="modifiers">Pressed modifiers.</param>
    /// <returns>Whether the key was used.</returns>
    private bool HandleArrow(DesignLine line, int offset, DesignCell cell, KeyModifiers modifiers)
    {
        if (modifiers == KeyModifiers.Alt)
        {
            Move(line, offset, cell);
            return true;
        }

        var target = line.Index + offset;
        if (modifiers != KeyModifiers.None || target < 0 || target >= Design.Current.Columns.Count)
        {
            return false;
        }

        Focus(line with { Index = target }, cell);
        return true;
    }

    /// <summary>Goes to the same place of the next column. After the last one, a new column starts.</summary>
    /// <param name="line">Line of the current column.</param>
    /// <param name="cell">Place.</param>
    private void GoNext(DesignLine line, DesignCell cell)
    {
        if (line.Index + 1 < Design.Current.Columns.Count)
        {
            Focus(line with { Index = line.Index + 1 }, cell);
        }
        else if (!string.IsNullOrWhiteSpace(Design.Current.Columns[line.Index].Name))
        {
            AddColumn(line.Index + 1);
        }
    }
}
