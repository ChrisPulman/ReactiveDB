// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>The inputs for the values of a condition: none, one, two, a list of lines or a check box for each accepted value.</summary>
internal sealed class ConditionInputs : WrapPanel
{
    /// <summary>Width of an input.</summary>
    private const double InputWidth = 190;

    /// <summary>Largest height of a list of values.</summary>
    private const double ListHeight = 110;

    /// <summary>Separators between texts of a list, which can contain commas themselves.</summary>
    private static readonly char[] Lines = ['\n', '\r', '\t'];

    /// <summary>Separators between numbers of a list, where a comma can start the decimals.</summary>
    private static readonly char[] LinesAndSemicolons = [.. Lines, ';'];

    /// <summary>Separators between other values of a list.</summary>
    private static readonly char[] Separators = [.. LinesAndSemicolons, ','];

    /// <summary>Inputs for single values.</summary>
    private readonly List<ValueInput> _inputs = [];

    /// <summary>Selected values of a column with a few accepted ones.</summary>
    private readonly List<CheckBox> _choices = [];

    /// <summary>Input for a list of typed values, or null.</summary>
    private TextBox? _list;

    /// <summary>Rules of the column.</summary>
    private ColumnFormat? _format;

    /// <summary>Initializes a new instance of the <see cref="ConditionInputs"/> class.</summary>
    internal ConditionInputs()
    {
        ItemSpacing = Build.Gap;
        LineSpacing = Build.Gap;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    /// <summary>Gets a value indicating whether several values are chosen from a list and none is.</summary>
    internal bool IsMissing => _inputs.Count == 0 && (_list is not null || _choices.Count != 0) && Texts().Count == 0;

    /// <summary>Gets the first control that takes the keyboard, or null when the comparison needs no value.</summary>
    internal Control? First
    {
        get
        {
            if (_inputs.Count != 0)
            {
                return _inputs[0].Editor;
            }

            return _choices.Count != 0 ? _choices[0] : _list;
        }
    }

    /// <summary>Creates the inputs of a comparison.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="format">Rules of the column.</param>
    /// <param name="choices">Accepted values, or an empty list.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="texts">First texts.</param>
    internal void Show(string column, ColumnFormat format, IReadOnlyList<string> choices, FilterOperator comparison, IReadOnlyList<string> texts)
    {
        Children.Clear();
        _inputs.Clear();
        _choices.Clear();
        _list = null;
        _format = format;
        switch (comparison)
        {
            case FilterOperator.OneOf when choices.Count == 0:
            {
                ShowLines(texts);
                break;
            }

            case FilterOperator.OneOf:
            {
                ShowChoices(choices, texts);
                break;
            }

            case FilterOperator.Contains or FilterOperator.StartsWith or FilterOperator.EndsWith:
            {
                ShowInput(new($"Value of {column}", new(ValueKind.Text, typeof(string)), []), "Value", texts);
                break;
            }

            case FilterOperator.Between:
            {
                ShowInput(new($"{column} from", format, choices), "From", texts);
                ShowInput(new($"{column} to", format, choices), "To", texts);
                break;
            }

            default:
            {
                if (FilterText.Inputs(comparison) != 0)
                {
                    ShowInput(new($"Value of {column}", format, choices), "Value", texts);
                }

                break;
            }
        }
    }

    /// <summary>Lists the present texts.</summary>
    /// <returns>Typed texts or selected values.</returns>
    internal List<string> Texts()
    {
        if (_list is { } list)
        {
            return SplitLines(list.Text ?? string.Empty);
        }

        var texts = new List<string>(_inputs.Count);
        foreach (var input in _inputs)
        {
            texts.Add(input.Text);
        }

        foreach (var choice in _choices)
        {
            if (choice.IsChecked is true)
            {
                texts.Add(AutomationProperties.GetName(choice)!);
            }
        }

        return texts;
    }

    /// <summary>Finds the input of a text.</summary>
    /// <param name="position">Position of the text.</param>
    /// <returns>The control that takes the keyboard, or null.</returns>
    internal Control? Editor(int position) => position < _inputs.Count ? _inputs[position].Editor : First;

    /// <summary>Opens the list or calendar of the input that has the keyboard.</summary>
    /// <returns>Whether there is something to open.</returns>
    internal bool Open()
    {
        var input = _inputs.Find(static input => input.IsKeyboardFocusWithin);
        return input is not null && input.Open();
    }

    /// <summary>Separates the values of a list.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The values.</returns>
    private List<string> SplitLines(string text) => _format!.Kind switch
    {
        ValueKind.Text or ValueKind.Untyped or ValueKind.Converted => [.. text.Split(Lines, StringSplitOptions.RemoveEmptyEntries)],
        ValueKind.Number or ValueKind.Real => [.. text.Split(LinesAndSemicolons, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
        _ => [.. text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
    };

    /// <summary>Adds an input for one value.</summary>
    /// <param name="field">What it accepts.</param>
    /// <param name="placeholder">Explanation while it is empty.</param>
    /// <param name="texts">First texts of all inputs.</param>
    private void ShowInput(ValueField field, string placeholder, IReadOnlyList<string> texts)
    {
        var input = ValueInput.Create(field);
        input.Width = InputWidth;
        input.Text = _inputs.Count < texts.Count ? texts[_inputs.Count] : string.Empty;
        input.SetPlaceholder(placeholder);
        _inputs.Add(input);
        Children.Add(input);
    }

    /// <summary>Adds an input with one value on each line.</summary>
    /// <param name="texts">First values.</param>
    private void ShowLines(IReadOnlyList<string> texts)
    {
        _list = new() { AcceptsReturn = true, Width = InputWidth, MaxHeight = ListHeight, Text = string.Join(Environment.NewLine, texts), PlaceholderText = "One value on each line" };
        AutomationProperties.SetName(_list, Gestures.Local("Values, one on each line. Press Ctrl+Enter to apply."));
        Children.Add(_list);
    }

    /// <summary>Adds a check box for each accepted value.</summary>
    /// <param name="choices">Accepted values.</param>
    /// <param name="texts">Selected values.</param>
    private void ShowChoices(IReadOnlyList<string> choices, IReadOnlyList<string> texts)
    {
        var panel = new WrapPanel { ItemSpacing = Build.Gap };
        foreach (var choice in choices)
        {
            var check = new CheckBox { Content = Build.Label(choice), IsChecked = NameList.Contains(texts, choice), MinWidth = 0 };
            AutomationProperties.SetName(check, choice);
            _choices.Add(check);
            panel.Children.Add(check);
        }

        Children.Add(new ScrollViewer { Content = panel, MaxHeight = ListHeight, Focusable = false });
    }
}
