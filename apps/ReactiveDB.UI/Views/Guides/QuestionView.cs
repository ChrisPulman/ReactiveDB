// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Lists the parts of a question. Every part can be added, changed and removed with the mouse or the keyboard.</summary>
internal sealed class QuestionView : UserControl
{
    /// <summary>Space between two sections.</summary>
    private const double SectionGap = 14;

    /// <summary>Space between the rows of a section.</summary>
    private const double RowGap = 3;

    /// <summary>Mark of the button that has the keyboard first.</summary>
    private const string FirstMark = "field:add";

    /// <summary>Suggested tables that are visible at once.</summary>
    private const int VisibleHints = 6;

    /// <summary>Space around the sections.</summary>
    private static readonly Thickness Margins = new(12, 8);

    /// <summary>Space around the text of a row.</summary>
    private static readonly Thickness RowPadding = new(8, 4);

    /// <summary>Limits offered for the answer. Zero returns every row.</summary>
    private static readonly int[] Limits = [0, 1, 5, 10, 20, 50, 100, 1000];

    /// <summary>Changes the question.</summary>
    private readonly IQuestionEditor _editor;

    /// <summary>Sections in display order.</summary>
    private readonly StackPanel _sections = new() { Spacing = SectionGap, Margin = Margins };

    /// <summary>Scrolls the sections.</summary>
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    /// <summary>Creates the parts again, unless the user holds one down or has its list open.</summary>
    private readonly PressGuard _guard;

    /// <summary>Displayed question.</summary>
    private Question _question = new([]);

    /// <summary>Tables that are suggested for the question.</summary>
    private IReadOnlyList<RelationHint> _hints = [];

    /// <summary>List of tables while none was chosen.</summary>
    private SearchList? _chooser;

    /// <summary>Tables that the list offers.</summary>
    private IReadOnlyList<TableModel> _offered = [];

    /// <summary>Initializes a new instance of the <see cref="QuestionView"/> class.</summary>
    /// <param name="editor">Changes the question.</param>
    private QuestionView(IQuestionEditor editor)
    {
        _editor = editor;
        _guard = PressGuard.Create(this);
    }

    /// <summary>Creates the view.</summary>
    /// <param name="editor">Changes the question.</param>
    /// <returns>The view.</returns>
    internal static QuestionView Create(IQuestionEditor editor)
    {
        var view = new QuestionView(editor) { Content = Build.Text("Reading the tables…", Palette.Muted), Padding = Margins, Focusable = true, IsTabStop = false, FocusAdorner = null };
        AutomationProperties.SetName(view, "Question");
        view._scroll.Content = view._sections;
        return view;
    }

    /// <summary>Shows a question. The parts of the same question stay as they are. The keyboard stays on the same part, or moves to the button that adds a part when it was removed.</summary>
    /// <param name="question">Question.</param>
    /// <param name="database">Every table of the source.</param>
    internal void Show(Question question, IReadOnlyList<TableModel> database)
    {
        var isSame = ReferenceEquals(question, _question);
        _question = question;
        if (question.Tables.Count == 0)
        {
            ShowChooser(database);
            return;
        }

        var hints = RelationHints.Find(question, database);
        isSame &= HasHints(hints);
        _hints = hints;
        if (!ReferenceEquals(Content, _scroll))
        {
            _chooser = null;
            _guard.RunNow(() => ShowParts(true));
        }
        else if (!isSame)
        {
            _guard.Run(() => ShowParts(false));
        }
    }

    /// <summary>Explains why the tables cannot be listed.</summary>
    /// <param name="error">Failure.</param>
    internal void ShowProblem(Exception error)
    {
        _chooser = null;
        Padding = Margins;
        Content = Build.Text($"The tables cannot be listed. {ErrorText.For(error)} Press F5 to try again.", Palette.Danger);
    }

    /// <summary>Moves the keyboard to the first choice.</summary>
    internal void FocusFirst()
    {
        if (_chooser is { } chooser)
        {
            chooser.FocusSearch();
            return;
        }

        // The view keeps the keyboard itself while the tables are read.
        _ = (Find(FirstMark) ?? this).Focus(NavigationMethod.Tab);
    }

    /// <summary>Compares two tables with their connections.</summary>
    /// <param name="earlier">First table.</param>
    /// <param name="later">Second table.</param>
    /// <returns>Whether both are the same.</returns>
    private static bool AreSame(QuestionTable earlier, QuestionTable later)
    {
        for (var index = 0; index < later.Links.Count && later.Links.Count == earlier.Links.Count; index++)
        {
            if (earlier.Links[index] != later.Links[index])
            {
                return false;
            }
        }

        // The records compare their lists by reference.
        return later.Links.Count == earlier.Links.Count && earlier with { Links = later.Links } == later;
    }

    /// <summary>Creates a section.</summary>
    /// <param name="title">Heading.</param>
    /// <param name="rows">Parts and buttons.</param>
    /// <returns>The panel.</returns>
    private static StackPanel CreateSection(string title, IReadOnlyList<Control> rows)
    {
        var heading = Build.Text(title);
        heading.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
        var section = new StackPanel { Spacing = RowGap };
        section.Children.Add(heading);
        section.Children.AddRange(rows);
        return section;
    }

    /// <summary>Lays out buttons that continue on the next line when necessary.</summary>
    /// <param name="buttons">Buttons.</param>
    /// <returns>The panel.</returns>
    private static WrapPanel Wrap(params Control[] buttons)
    {
        var panel = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap, Margin = new(0, RowGap, 0, 0) };
        panel.Children.AddRange(buttons);
        return panel;
    }

    /// <summary>Marks a control so that the keyboard finds it again after a change.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="control">Control.</param>
    /// <param name="mark">Section, position and action.</param>
    /// <returns>The same control.</returns>
    private static T Tagged<T>(T control, string mark)
        where T : Control
    {
        control.Tag = mark;
        return control;
    }

    /// <summary>Creates the row of a part.</summary>
    /// <param name="text">Description of the part.</param>
    /// <param name="mark">Section and position.</param>
    /// <param name="edit">Changes the part.</param>
    /// <param name="others">Other actions.</param>
    /// <returns>The row.</returns>
    private static DockPanel CreateRow(string text, string mark, Action edit, params Control[] others)
    {
        var button = Build.Action(text, $"Change: {text}", edit);
        button.Content = Build.Label(text);
        button.Padding = RowPadding;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(button, text);
        var row = new DockPanel { HorizontalSpacing = 1 };
        for (var index = others.Length - 1; index >= 0; index--)
        {
            row.Children.Add(Build.Docked(others[index], Dock.Right));
        }

        row.Children.Add(Tagged(button, mark));
        return row;
    }

    /// <summary>Creates a button that removes a part.</summary>
    /// <param name="text">Description of the part.</param>
    /// <param name="mark">Section and position.</param>
    /// <param name="remove">Removes the part.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button CreateRemove(string text, string mark, Action remove) => Tagged(Build.IconAction(Icons.Close, $"Remove {text}", remove), $"{mark}:remove");

    /// <summary>Describes a limit.</summary>
    /// <param name="limit">Rows, or zero.</param>
    /// <returns>Display text.</returns>
    private static string LimitText(int limit) => limit switch
    {
        0 => "All rows",
        1 => "First row",
        _ => $"First {limit:N0} rows",
    };

    /// <summary>Shows the list of tables instead of the parts. A list that is visible keeps the searched text and the selected table.</summary>
    /// <param name="database">Every table of the source.</param>
    private void ShowChooser(IReadOnlyList<TableModel> database)
    {
        _offered = database;
        Padding = Margins;
        if (database.Count == 0)
        {
            _chooser = null;
            Content = Build.Text("This source has no tables yet. Import a file or create a table first.", Palette.Muted);
            return;
        }

        if (_chooser is { } visible)
        {
            visible.Refresh();
            return;
        }

        var focused = FocusFinder.IsWithin(this);
        _chooser = TableChooser.Create(() => _offered, _editor.Choose);
        var heading = Build.Text("What is your question about?");
        heading.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
        var layout = new DockPanel { VerticalSpacing = Build.Gap };
        var hint = Build.Text("Choose the table that holds one row for each thing you want to count or add up.", Palette.Muted);
        layout.Children.AddRange([Build.Docked(heading, Dock.Top), Build.Docked(hint, Dock.Top), _chooser]);
        Content = layout;
        if (!focused)
        {
            return;
        }

        UpdateLayout();
        _chooser.FocusSearch();
    }

    /// <summary>Creates the parts of the present question.</summary>
    /// <param name="isFirst">Whether something else was visible before, so that the keyboard starts here when nothing has it.</param>
    private void ShowParts(bool isFirst)
    {
        if (_question.Tables.Count == 0)
        {
            // The list of tables is visible since then.
            return;
        }

        var owned = FocusFinder.IsWithin(this);
        var focused = owned ? FindMark() : null;
        Padding = default;
        Content = _scroll;
        _sections.Children.Clear();
        _sections.Children.AddRange([CreateTables(), CreateFields(), CreateFilters(), CreateOrder()]);
        if (!owned && (!isFirst || FocusFinder.Current(this) is not null))
        {
            return;
        }

        UpdateLayout();
        _ = Find(focused ?? FirstMark)?.Focus(NavigationMethod.Tab);
    }

    /// <summary>Tells whether tables are suggested already, with the same connections.</summary>
    /// <param name="hints">Suggestions.</param>
    /// <returns>Whether the visible suggestions are right.</returns>
    private bool HasHints(IReadOnlyList<RelationHint> hints)
    {
        for (var index = 0; index < hints.Count && hints.Count == _hints.Count; index++)
        {
            if (!AreSame(_hints[index].Table, hints[index].Table))
            {
                return false;
            }
        }

        return hints.Count == _hints.Count;
    }

    /// <summary>Finds the mark of the part that has the keyboard. An entry of an open list belongs to the part of the list.</summary>
    /// <returns>The mark, or null.</returns>
    private string? FindMark()
    {
        for (ILogical? element = FocusFinder.Current(this); element is not null && !ReferenceEquals(element, this); element = element.LogicalParent)
        {
            if (element is Control { Tag: string mark })
            {
                return mark;
            }
        }

        return null;
    }

    /// <summary>Finds a marked control, or the button that adds a part to its section when it is gone.</summary>
    /// <param name="wanted">Mark.</param>
    /// <returns>The control, or null.</returns>
    private Control? Find(string wanted)
    {
        var marked = new Dictionary<string, Control>(StringComparer.Ordinal);
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(_sections))
        {
            if (visual is Control { Tag: string mark } control)
            {
                marked[mark] = control;
            }
        }

        return marked.GetValueOrDefault(wanted) ?? marked.GetValueOrDefault($"{wanted.AsSpan(0, wanted.IndexOf(':', StringComparison.Ordinal))}:add");
    }

    /// <summary>Creates the section with the tables and their suggestions.</summary>
    /// <returns>The section.</returns>
    private StackPanel CreateTables()
    {
        var rows = new List<Control>();
        for (var index = 0; index < _question.Tables.Count; index++)
        {
            rows.Add(CreateTable(_question.Tables[index], index));
        }

        for (var index = 0; index < Math.Min(_hints.Count, VisibleHints); index++)
        {
            rows.Add(CreateHint(_hints[index], index));
        }

        rows.Add(Wrap(Tagged(Build.Action("Other table…", "Add any table and choose the columns that connect it", _editor.Join), "table:add")));
        return CreateSection("Tables", rows);
    }

    /// <summary>Creates the row of a table.</summary>
    /// <param name="table">Table of the question.</param>
    /// <param name="index">Position.</param>
    /// <returns>The row.</returns>
    private StackPanel CreateTable(QuestionTable table, int index)
    {
        var mark = $"table:{index}";
        var name = Build.Row(Build.Icon(Icons.Table, Palette.Muted), Build.Label(table.Alias));
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        var remove = index == 0
            ? Tagged(Build.IconAction(Icons.Close, "Start again with another table", () => _editor.Change(new([]))), $"{mark}:remove")
            : CreateRemove(table.Alias, mark, () => _editor.Change(_question.RemoveTable(table.Alias)));
        row.Children.AddRange([Build.Docked(remove, Dock.Right), name]);
        var panel = new StackPanel();
        panel.Children.Add(row);
        if (index == 0)
        {
            return panel;
        }

        var keep = Tagged(new CheckBox { Content = Build.Text($"Also show rows without {table.Alias}"), IsChecked = table.KeepsAll }, $"{mark}:keep");
        AutomationProperties.SetName(keep, $"Also show rows without {table.Alias}");
        keep.IsCheckedChanged += (_, _) => _editor.Change(_question with { Tables = _question.Tables.Put(index, table with { KeepsAll = keep.IsChecked is true }) });
        panel.Children.Add(keep);
        return panel;
    }

    /// <summary>Creates the button that adds a suggested table.</summary>
    /// <param name="hint">Suggestion.</param>
    /// <param name="index">Position.</param>
    /// <returns>The button.</returns>
    private Button CreateHint(RelationHint hint, int index)
    {
        var name = GuideTables.Name(new(CatalogKind.Table, hint.Table.Name, hint.Table.Schema, hint.Table.Database), _question.Tables[0].Schema);
        var button = Build.Action(name, $"Add {name}, connected by {hint.Detail}", () => _editor.Change(_question with { Tables = [.. _question.Tables, hint.Table] }));
        var content = new DockPanel { HorizontalSpacing = Build.Gap };
        content.Children.AddRange([Build.Docked(Build.Label($"+ {name}"), Dock.Left), Build.Label(hint.Detail, Palette.Muted)]);
        button.Content = content;
        button.Padding = RowPadding;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(button, $"Add {name}");
        return Tagged(button, $"table:hint{index}");
    }

    /// <summary>Creates the section with the columns of the answer.</summary>
    /// <returns>The section.</returns>
    private StackPanel CreateFields()
    {
        var rows = new List<Control>();
        for (var index = 0; index < _question.Fields.Count; index++)
        {
            var position = index;
            var mark = $"field:{index}";
            var field = _question.Fields[index];
            var up = Tagged(Build.IconAction(Icons.Up, $"Move {field.Label} up", () => _editor.Change(_question.RaiseField(position))), $"{mark}:up");
            up.IsVisible = index != 0;
            rows.Add(CreateRow(
                QuestionText.Field(field),
                mark,
                () => _editor.EditField(position, TotalKind.None),
                up,
                CreateRemove(field.Label, mark, () => _editor.Change(_question.RemoveField(position)))));
        }

        if (rows.Count == 0)
        {
            rows.Add(Build.Text("Every column. Add a total to combine rows into groups.", Palette.Muted));
        }

        rows.Add(Wrap(
            Tagged(Build.Action("Columns…", "Choose columns. In an answer with totals they form the groups.", _editor.AddColumns), FirstMark),
            Tagged(Build.Action("Total…", "Count rows, or add up, average or compare values", () => _editor.EditField(-1, TotalKind.Sum)), "field:total"),
            Tagged(Build.Action("Calculation…", "Calculate a column from other values", () => _editor.EditField(-1, TotalKind.None)), "field:calculation")));
        if (!_question.HasTotals && (_question.Fields.Count != 0 || _question.IsDistinct))
        {
            var distinct = Tagged(new CheckBox { Content = Build.Text("Show equal rows only once"), IsChecked = _question.IsDistinct }, "field:distinct");
            AutomationProperties.SetName(distinct, "Show equal rows only once");
            distinct.IsCheckedChanged += (_, _) => _editor.Change(_question with { IsDistinct = distinct.IsChecked is true });
            rows.Add(distinct);
        }

        return CreateSection("Show", rows);
    }

    /// <summary>Creates the section with the conditions.</summary>
    /// <returns>The section.</returns>
    private StackPanel CreateFilters()
    {
        var rows = new List<Control>();
        for (var index = 0; index < _question.Filters.Count; index++)
        {
            var position = index;
            var mark = $"filter:{index}";
            var text = QuestionText.Filter(_question.Filters[index]);
            rows.Add(CreateRow(text, mark, () => _editor.EditFilter(position), CreateRemove(text, mark, () => _editor.Change(_question with { Filters = _question.Filters.Without(position) }))));
        }

        rows.Add(Wrap(Tagged(Build.Action("Condition…", "Use only some of the rows", () => _editor.EditFilter(-1)), "filter:add")));
        return CreateSection("Only rows where", rows);
    }

    /// <summary>Creates the section with the order and the number of rows.</summary>
    /// <returns>The section.</returns>
    private StackPanel CreateOrder()
    {
        var rows = new List<Control>();
        for (var index = 0; index < _question.Sorts.Count; index++)
        {
            var position = index;
            var mark = $"sort:{index}";
            var text = QuestionText.Sort(_question.Sorts[index]);
            rows.Add(CreateRow(text, mark, () => _editor.EditSort(position), CreateRemove(text, mark, () => _editor.Change(_question with { Sorts = _question.Sorts.Without(position) }))));
        }

        var limits = Array.IndexOf(Limits, _question.Limit) < 0 ? [.. Limits, _question.Limit] : Limits;
        var limit = Tagged(new ComboBox { ItemsSource = Array.ConvertAll(limits, LimitText), SelectedIndex = Array.IndexOf(limits, _question.Limit) }, "sort:limit");
        AutomationProperties.SetName(limit, "Number of rows");
        limit.SelectionChanged += (_, _) => _editor.Change(_question with { Limit = limits[Math.Max(0, limit.SelectedIndex)] });
        rows.Add(Wrap(Tagged(Build.Action("Sorting…", "Choose what comes first", () => _editor.EditSort(-1)), "sort:add"), limit));
        return CreateSection("Order and number of rows", rows);
    }
}
