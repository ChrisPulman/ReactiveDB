// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Arranges the rows of a table with their tools, notices, form and status. A narrow page shows the form in place of the grid.</summary>
internal sealed class TableLayout : UserControl
{
    /// <summary>Width below which the grid and the form no longer fit beside each other.</summary>
    private const double NarrowWidth = 700;

    /// <summary>Smallest width of the grid and of the form while both are visible.</summary>
    private const double SmallestPart = 220;

    /// <summary>Default share of the grid.</summary>
    private const double GridShare = 1.6;

    /// <summary>Width of the splitter.</summary>
    private const double SplitterWidth = 5;

    /// <summary>Width of the search text.</summary>
    private const double FindWidth = 200;

    /// <summary>Space between the parts of the status.</summary>
    private const double StatusGap = 16;

    /// <summary>Column of the form.</summary>
    private const int FormColumn = 2;

    /// <summary>Space around the tools.</summary>
    private static readonly Thickness ToolMargin = new(8, 6);

    /// <summary>Space around the status.</summary>
    private static readonly Thickness StatusMargin = new(12, 5);

    /// <summary>Space around a message.</summary>
    private static readonly Thickness NoteMargin = new(24, 48, 24, 24);

    /// <summary>Space below a failure.</summary>
    private static readonly Thickness FailureMargin = new(16, 0);

    /// <summary>Grid and form.</summary>
    private readonly Grid _split = new() { ColumnDefinitions = new("*,Auto,*") };

    /// <summary>Changes the widths of the grid and the form.</summary>
    private readonly GridSplitter _splitter = new() { Width = SplitterWidth, ResizeDirection = GridResizeDirection.Columns };

    /// <summary>Message in place of rows.</summary>
    private readonly StackPanel _note = new()
    {
        Spacing = Build.Gap,
        Margin = NoteMargin,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top,
        IsVisible = false,
    };

    /// <summary>Text of the message.</summary>
    private readonly TextBlock _noteText = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Actions of the message.</summary>
    private readonly StackPanel _noteActions = Build.Row();

    /// <summary>Explanation of a failure in place of the rows.</summary>
    private readonly ErrorPanel _error = new();

    /// <summary>Actions after a failure.</summary>
    private readonly WrapPanel _errorActions = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap, Margin = FailureMargin };

    /// <summary>Failure with its actions.</summary>
    private readonly ScrollViewer _failure = new() { IsVisible = false, Focusable = false };

    /// <summary>Holds the conditions, which leave with the rows.</summary>
    private readonly Decorator _conditions = new();

    /// <summary>Whether the grid and the form are beside each other.</summary>
    private bool _isSplit;

    /// <summary>Widths of the grid and the form while they are beside each other.</summary>
    private (GridLength Grid, GridLength Form) _widths = (new(GridShare, GridUnitType.Star), new(1, GridUnitType.Star));

    /// <summary>Initializes a new instance of the <see cref="TableLayout"/> class.</summary>
    /// <param name="panel">Rows.</param>
    /// <param name="form">Current row as a form.</param>
    private TableLayout(GridPanel panel, RowForm form)
    {
        Panel = panel;
        Form = form;
        Notice = NoticeBar.Create(() => _ = panel.Grid.Focus());
    }

    /// <summary>Gets the rows.</summary>
    internal GridPanel Panel { get; }

    /// <summary>Gets the current row as a form.</summary>
    internal RowForm Form { get; }

    /// <summary>Gets the tools.</summary>
    internal WrapPanel Tools { get; } = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Gets the text searched in every column.</summary>
    internal TextBox Find { get; } = new() { PlaceholderText = "Find in all columns", Width = FindWidth, VerticalContentAlignment = VerticalAlignment.Center };

    /// <summary>Gets the notice below the rows. It appears while the user is working, and must not move the row below the pointer.</summary>
    internal NoticeBar Notice { get; }

    /// <summary>Gets the number of rows and what is shown of them.</summary>
    internal TextBlock Status { get; } = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Gets the time that the source needs so far. It is apart from the status, because a screen reader would read it each second.</summary>
    internal TextBlock Elapsed { get; } = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Gets the button that stops a slow source while earlier rows are visible.</summary>
    internal Button Cancel { get; } = Build.TipAbove(Build.Action("Cancel", "Stop loading and keep the present rows (Escape)", static () => { }));

    /// <summary>Gets why the rows cannot be edited.</summary>
    internal TextBlock Restriction { get; } = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Gets a value indicating whether the current row is shown as a form.</summary>
    internal bool ShowsForm { get; private set; }

    /// <summary>Gets a value indicating whether the form has taken the place of the grid.</summary>
    internal bool ShowsOnlyForm => ShowsForm && !_isSplit;

    /// <summary>Gets the displayed message, or an empty string.</summary>
    internal string Note => _note.IsVisible ? _noteText.Text ?? string.Empty : string.Empty;

    /// <summary>Gets a value indicating whether a failure is shown in place of the rows.</summary>
    internal bool ShowsFailure => _failure.IsVisible;

    /// <summary>Creates the view.</summary>
    /// <param name="panel">Rows.</param>
    /// <param name="form">Current row as a form.</param>
    /// <param name="filters">Conditions.</param>
    /// <param name="edits">Changes that are not saved.</param>
    /// <param name="settings">Remembers the width of the form.</param>
    /// <returns>The view.</returns>
    internal static TableLayout Create(GridPanel panel, RowForm form, FilterBar filters, EditBar edits, SettingsStore settings)
    {
        var view = new TableLayout(panel, form);
        AutomationProperties.SetName(view.Find, "Find in all columns");
        AutomationProperties.SetName(panel.Grid, "Rows");
        AutomationProperties.SetLiveSetting(view.Status, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(view._noteText, AutomationLiveSetting.Polite);
        view.Restriction.IsVisible = false;
        view.Cancel.IsVisible = false;
        view.Cancel.Padding = new(Build.Gap, 0);
        view.Tools.Margin = ToolMargin;
        view._noteText.TextAlignment = Avalonia.Media.TextAlignment.Center;
        view._noteActions.HorizontalAlignment = HorizontalAlignment.Center;
        view._note.Children.AddRange([view._noteText, view._noteActions]);
        var failure = new StackPanel { Spacing = Build.Gap };
        failure.Children.AddRange([view._error, view._errorActions]);
        view._failure.Content = failure;
        view._split.Children.AddRange([panel, view._note, view._failure, Build.Placed(view._splitter, 0, 1), Build.Placed(form, 0, FormColumn)]);
        SplitMemory.Follow(view._split, view._splitter, "row-form", "Width of the form", settings);
        if (settings.State.Value.Window.Splits?.ContainsKey("row-form") is true)
        {
            view._widths = (view._split.ColumnDefinitions[0].Width, view._split.ColumnDefinitions[FormColumn].Width);
        }

        var status = new WrapPanel { ItemSpacing = StatusGap, Margin = StatusMargin };
        status.Children.AddRange([view.Status, view.Elapsed, view.Cancel, panel.Summary, view.Restriction]);
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(view.Tools, Dock.Top));
        view._conditions.Child = filters;
        layout.Children.Add(Build.Docked(view._conditions, Dock.Top));
        layout.Children.Add(Build.Docked(status, Dock.Bottom));
        layout.Children.Add(Build.Docked(edits, Dock.Bottom));
        layout.Children.Add(Build.Docked(view.Notice, Dock.Bottom));
        layout.Children.Add(view._split);
        view.Content = layout;
        view.SizeChanged += (_, _) => view.Divide();
        view.Notice.PropertyChanged += (_, e) => view.OnNotice(e);
        view.Divide();
        return view;
    }

    /// <summary>Shows or hides the form.</summary>
    /// <param name="isShown">Whether the current row is shown as a form.</param>
    internal void ShowForm(bool isShown)
    {
        ShowsForm = isShown;
        Divide();
    }

    /// <summary>Shows or hides the button that stops a slow source.</summary>
    /// <param name="isShown">Whether the source is slow.</param>
    internal void ShowCancel(bool isShown)
    {
        var hadKeyboard = FocusFinder.IsWithin(this);
        Cancel.IsVisible = isShown;
        KeepKeyboard(hadKeyboard);
    }

    /// <summary>Shows a message in place of rows.</summary>
    /// <param name="text">Message, or null to remove it.</param>
    /// <param name="actions">Buttons.</param>
    internal void ShowNote(string? text, params ReadOnlySpan<Control> actions)
    {
        var hadKeyboard = FocusFinder.IsWithin(this);
        _note.IsVisible = text is not null;
        if (text is not null && (_noteText.Text != text || _noteActions.Children.Count != actions.Length))
        {
            _noteText.Text = text;
            _noteActions.Children.Clear();
            foreach (var action in actions)
            {
                _noteActions.Children.Add(action);
            }
        }

        KeepKeyboard(hadKeyboard);
    }

    /// <summary>Explains a failure in place of the rows.</summary>
    /// <param name="details">Explanation, or null to show the rows again.</param>
    /// <param name="actions">Buttons.</param>
    internal void ShowError(ErrorDetails? details, params ReadOnlySpan<Control> actions)
    {
        var hadKeyboard = FocusFinder.IsWithin(this);
        _failure.IsVisible = details is not null;
        if (details is not null)
        {
            _error.Show(details, null);
            _errorActions.Children.Clear();
            foreach (var action in actions)
            {
                _errorActions.Children.Add(action);
            }
        }

        Divide();
        KeepKeyboard(hadKeyboard);
    }

    /// <summary>
    /// Gives the keyboard to what is visible now, when the part that had it is gone: to the first action after a failure, to the form that takes the place of the rows, or to the rows.
    /// </summary>
    /// <param name="hadKeyboard">Whether the keyboard was in the view before the change.</param>
    private void KeepKeyboard(bool hadKeyboard)
    {
        if (!hadKeyboard || FocusFinder.IsWithin(this))
        {
            return;
        }

        if (_failure.IsVisible)
        {
            // The actions join the window during layout.
            UpdateLayout();
            _ = FocusFinder.Focus(_errorActions) || FocusFinder.Focus(_failure);
        }
        else if (ShowsOnlyForm)
        {
            Form.FocusField(Panel.Grid.Current?.Column ?? -1);
        }
        else
        {
            _ = Panel.Grid.Focus();
        }
    }

    /// <summary>Arranges the rows above a notice that appears. The row below the pointer stays there, although rows at the end go out of view.</summary>
    /// <param name="change">Changed property of the notice.</param>
    private void OnNotice(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property != IsVisibleProperty || !Notice.IsVisible)
        {
            return;
        }

        Panel.Grid.StaysStill = true;
        UpdateLayout();
        Panel.Grid.StaysStill = false;
    }

    /// <summary>Divides the space between the grid and the form. A narrow window shows only one of them.</summary>
    private void Divide()
    {
        var hasForm = ShowsForm && !_failure.IsVisible;
        var splits = hasForm && Bounds.Width >= NarrowWidth;
        var replaces = hasForm && !splits;
        var focused = FocusFinder.IsWithin(this);
        Panel.IsVisible = !replaces && !_failure.IsVisible;
        Find.IsVisible = !replaces;
        _conditions.IsVisible = !replaces;
        _splitter.IsVisible = splits;
        Form.IsVisible = hasForm;
        Resize(splits, replaces);
        KeepKeyboard(focused);
    }

    /// <summary>Changes the widths of the grid and the form, and remembers them while both are visible.</summary>
    /// <param name="splits">Whether both are visible.</param>
    /// <param name="replaces">Whether only the form is.</param>
    private void Resize(bool splits, bool replaces)
    {
        var columns = _split.ColumnDefinitions;
        if (_isSplit && !splits)
        {
            _widths = (columns[0].Width, columns[FormColumn].Width);
        }

        _isSplit = splits;
        columns[0].MinWidth = splits ? SmallestPart : 0;
        columns[FormColumn].MinWidth = splits ? SmallestPart : 0;
        var none = new GridLength(0);
        (columns[0].Width, columns[FormColumn].Width) = (splits, replaces) switch
        {
            (true, _) => _widths,
            (_, true) => (none, GridLength.Star),
            _ => (GridLength.Star, none),
        };
    }
}
