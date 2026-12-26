// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Edits one condition: a column, a comparison and the values that suit both.</summary>
internal sealed class FilterForm : UserControl
{
    /// <summary>Width of the comparisons.</summary>
    private const double OperatorWidth = 150;

    /// <summary>Accepts the condition.</summary>
    private readonly Action<FilterCondition> _apply;

    /// <summary>Checks a condition with the source.</summary>
    private readonly Func<FilterCondition, string?> _check;

    /// <summary>Column names.</summary>
    private readonly ColumnBox _columns;

    /// <summary>Names of the comparisons.</summary>
    private readonly ComboBox _operators = new() { Width = OperatorWidth, VerticalAlignment = VerticalAlignment.Stretch };

    /// <summary>Inputs of the present comparison.</summary>
    private readonly ConditionInputs _values = new();

    /// <summary>What to correct.</summary>
    private readonly TextBlock _error = Build.Text(string.Empty, Palette.Danger);

    /// <summary>Rows whose columns are offered.</summary>
    private TableRows _rows;

    /// <summary>Comparisons in the list.</summary>
    private List<FilterOperator> _offered = [];

    /// <summary>Position of the column, or -1 while its name is incomplete.</summary>
    private int _column = -1;

    /// <summary>Initializes a new instance of the <see cref="FilterForm"/> class.</summary>
    /// <param name="rows">Rows whose columns are offered.</param>
    /// <param name="column">First column.</param>
    /// <param name="check">Checks a condition with the source and returns what is wrong, or null.</param>
    /// <param name="apply">Accepts the condition.</param>
    private FilterForm(TableRows rows, int column, Func<FilterCondition, string?> check, Action<FilterCondition> apply)
    {
        _rows = rows;
        _check = check;
        _apply = apply;
        _columns = ColumnBox.Create(NamesOf(rows), column, position => ShowColumn(position, null));
    }

    /// <summary>Creates the form.</summary>
    /// <param name="rows">Rows whose columns are offered.</param>
    /// <param name="column">First column.</param>
    /// <param name="condition">Condition to change, or null for a new one.</param>
    /// <param name="check">Checks a condition with the source and returns what is wrong, or null.</param>
    /// <param name="apply">Accepts the condition.</param>
    /// <param name="cancel">Closes the form.</param>
    /// <returns>The form.</returns>
    internal static FilterForm Create(TableRows rows, int column, FilterCondition? condition, Func<FilterCondition, string?> check, Action<FilterCondition> apply, Action cancel)
    {
        var form = new FilterForm(rows, column, check, apply);
        AutomationProperties.SetName(form._operators, "Comparison");
        AutomationProperties.SetLiveSetting(form._error, AutomationLiveSetting.Assertive);
        form._error.IsVisible = false;
        form._operators.SelectionChanged += (_, _) => form.ShowInputs(null);
        form.ShowColumn(column, condition);
        var apart = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        var accept = Build.Action("Apply", "Show only the rows that meet this condition (Enter)", form.Apply);
        Build.Emphasize(accept);
        apart.Children.AddRange([form._columns, form._operators, form._values, accept, Build.Action("Cancel", "Close without a change (Esc)", cancel)]);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([apart, form._error]);
        form.Content = layout;
        form.KeyDown += (_, e) => form.OnKey(e, cancel);

        // The list of values uses Enter for the next line.
        form.AddHandler(KeyDownEvent, form.OnFirstKey, RoutingStrategies.Tunnel);
        return form;
    }

    /// <summary>
    /// Goes on with the same table after its structure changed. What the user typed and chose stays, and so does the keyboard. New inputs appear only when the column accepts other values now.
    /// </summary>
    /// <param name="rows">Rows whose columns are offered.</param>
    internal void Use(TableRows rows)
    {
        var (earlier, before) = (_rows, _column);
        _rows = rows;
        _columns.Offer(NamesOf(rows));
        var column = rows.IndexOf(_columns.Text);
        if (column < 0 || (before >= 0 && HaveSameValues(earlier, before, rows, column)))
        {
            _column = column;
            return;
        }

        var place = NamedPlace.Of(this);
        _column = -1;
        ShowColumn(column, null);
        UpdateLayout();
        _ = place?.Return();
    }

    /// <summary>Moves the keyboard to the first value, or to the comparison when there is none.</summary>
    internal void FocusValue()
    {
        UpdateLayout();
        _ = (_values.First ?? _operators).Focus(NavigationMethod.Tab);
    }

    /// <summary>Lists the names of the columns that can be used.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Names in the order of the table.</returns>
    private static List<string> NamesOf(TableRows rows)
    {
        var names = new List<string>(rows.Columns);
        for (var index = 0; index < rows.Columns; index++)
        {
            names.Add(rows.Table.Columns[index].Name);
        }

        return names;
    }

    /// <summary>Tells whether two columns accept the same values, so that the inputs of one also suit the other.</summary>
    /// <param name="earlier">Earlier rows.</param>
    /// <param name="before">Earlier column.</param>
    /// <param name="rows">Present rows.</param>
    /// <param name="column">Present column.</param>
    /// <returns>Whether their rules and their accepted values are the same.</returns>
    private static bool HaveSameValues(TableRows earlier, int before, TableRows rows, int column) =>
        earlier.Format(before) with { Choices = [] } == rows.Format(column) with { Choices = [] }
        && earlier.Choices(before).SequenceEqual(rows.Choices(column));

    /// <summary>Applies the condition with Ctrl+Enter wherever the keyboard is, and with Enter also from a closed list, which would open.</summary>
    /// <param name="sender">Form.</param>
    /// <param name="e">Key details.</param>
    private void OnFirstKey(object? sender, KeyEventArgs e)
    {
        var isClosedList = e.KeyModifiers == KeyModifiers.None && e.Source is ComboBox { IsDropDownOpen: false };
        if (e.Key is not Key.Enter || !(isClosedList || e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta))
        {
            return;
        }

        Apply();
        e.Handled = true;
    }

    /// <summary>Applies the condition with Enter and closes the form with Escape.</summary>
    /// <param name="e">Key details.</param>
    /// <param name="cancel">Closes the form.</param>
    private void OnKey(KeyEventArgs e, Action cancel)
    {
        if (e.Handled)
        {
            return;
        }

        if (ValueInput.IsOpening(e))
        {
            e.Handled = _values.Open();
            return;
        }

        if (e.KeyModifiers is not KeyModifiers.None)
        {
            return;
        }

        if (e.Key is Key.Escape)
        {
            cancel();
        }
        else if (e.Key is Key.Enter && e.Source is not Button)
        {
            Apply();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    /// <summary>Offers the comparisons of a column.</summary>
    /// <param name="column">Column position, or -1 while its name is incomplete.</param>
    /// <param name="condition">Condition to show, or null.</param>
    private void ShowColumn(int column, FilterCondition? condition)
    {
        if (column == _column)
        {
            return;
        }

        _column = column;
        if (column < 0)
        {
            return;
        }

        var before = _operators.SelectedIndex < 0 ? (FilterOperator?)null : _offered[_operators.SelectedIndex];
        var format = _rows.Format(column);
        var offered = FilterText.Operators(format, _rows.Choices(column).Count != 0);
        _offered = condition is null || SqlList.Contains(offered, condition.Operator) ? [.. offered] : [condition.Operator, .. offered];
        var names = new string[_offered.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = FilterText.Name(_offered[index], format.Kind);
        }

        var wanted = condition?.Operator ?? before;
        var selected = wanted is { } comparison ? Math.Max(0, _offered.IndexOf(comparison)) : 0;
        _operators.ItemsSource = names;
        _operators.SelectedIndex = selected;
        ShowInputs(condition);
    }

    /// <summary>Creates the inputs of the selected comparison. Texts that still fit stay.</summary>
    /// <param name="condition">Condition to show, or null.</param>
    private void ShowInputs(FilterCondition? condition)
    {
        if (_column < 0 || _operators.SelectedIndex < 0)
        {
            return;
        }

        _error.IsVisible = false;
        _values.Show(_rows.Table.Columns[_column].Name, _rows.Format(_column), _rows.Choices(_column), _offered[_operators.SelectedIndex], condition?.Inputs ?? _values.Texts());
    }

    /// <summary>Checks the inputs and hands the condition over.</summary>
    private void Apply()
    {
        if (_column < 0)
        {
            Reject($"There is no column named \"{_columns.Text}\".", _columns.Editor);
            return;
        }

        var (condition, error, position) = _values.IsMissing
            ? (null, "Choose at least one value.", 0)
            : FilterParser.Parse(_rows.Table.Columns[_column], _rows.Format(_column), _offered[_operators.SelectedIndex], _values.Texts());
        error ??= _check(condition!);
        if (error is not null)
        {
            Reject(error, _values.Editor(position));
            return;
        }

        _apply(condition!);
    }

    /// <summary>Explains what to correct.</summary>
    /// <param name="message">Explanation.</param>
    /// <param name="place">Input to correct, or null.</param>
    private void Reject(string message, Control? place)
    {
        _error.Text = message;
        _error.IsVisible = true;
        _ = place?.Focus(NavigationMethod.Tab);
    }
}
