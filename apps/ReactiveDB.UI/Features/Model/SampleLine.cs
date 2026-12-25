// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Model;

/// <summary>One column in the dialog for sample data: its name, how values are made, the setting and the share without a value.</summary>
internal sealed class SampleLine
{
    /// <summary>Largest share.</summary>
    private const int AllRows = 100;

    /// <summary>Choices in the order of the list, with an example of their setting.</summary>
    private static readonly (SampleKind Kind, string Text, string Example)[] Choices =
    [
        (SampleKind.Default, "Set by the database", string.Empty),
        (SampleKind.Sequence, "Following numbers", "1"),
        (SampleKind.Number, "Number", "1 to 100"),
        (SampleKind.Date, "Date", "2025-01-01 to 2025-12-31"),
        (SampleKind.Time, "Time of day", string.Empty),
        (SampleKind.Boolean, "Yes or no", string.Empty),
        (SampleKind.Choice, "From a list", "new, paid, sent"),
        (SampleKind.Reference, "Existing key", string.Empty),
        (SampleKind.Words, "Words", string.Empty),
        (SampleKind.FirstName, "First name", string.Empty),
        (SampleKind.LastName, "Last name", string.Empty),
        (SampleKind.FullName, "Full name", string.Empty),
        (SampleKind.Email, "Email address", string.Empty),
        (SampleKind.Company, "Company", string.Empty),
        (SampleKind.Street, "Street", string.Empty),
        (SampleKind.City, "City", string.Empty),
        (SampleKind.Country, "Country", string.Empty),
        (SampleKind.Phone, "Telephone number", string.Empty),
        (SampleKind.Identifier, "Unique identifier", string.Empty),
        (SampleKind.Empty, "No value", string.Empty),
    ];

    /// <summary>The filled column.</summary>
    private readonly SampleColumn _column;

    /// <summary>Position among the lines.</summary>
    private readonly int _position;

    /// <summary>Offered kinds.</summary>
    private readonly List<(SampleKind Kind, string Text, string Example)> _offered;

    /// <summary>Runs after every change.</summary>
    private readonly Action _changed;

    /// <summary>Position of the chosen kind.</summary>
    private int _chosen;

    /// <summary>First number, range or list.</summary>
    private string _setting;

    /// <summary>Percentage of rows without a value.</summary>
    private string _share;

    /// <summary>Initializes a new instance of the <see cref="SampleLine"/> class.</summary>
    /// <param name="column">Column.</param>
    /// <param name="position">Position among the lines.</param>
    /// <param name="changed">Runs after every change.</param>
    internal SampleLine(SampleColumn column, int position, Action changed)
    {
        (_column, _position, _changed) = (column, position, changed);
        _offered = [.. Array.FindAll(Choices, choice => Applies(column, choice.Kind))];
        _chosen = Math.Max(_offered.FindIndex(choice => choice.Kind == column.Suggestion.Kind), 0);
        _setting = SuggestedSetting();
        _share = column.Suggestion.EmptyShare.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Gets the kind of values.</summary>
    private SampleKind Kind => _offered[_chosen].Kind;

    /// <summary>Gets a value indicating whether the kind has a setting.</summary>
    private bool HasSetting => _offered[_chosen].Example.Length != 0;

    /// <summary>Gets a value indicating whether some rows can stay without a value.</summary>
    private bool HasShare => !_column.IsRequired && !_column.IsAutomatic && Kind is not (SampleKind.Empty or SampleKind.Default);

    /// <summary>Creates the controls. A list does that for visible columns only, and again when they return.</summary>
    /// <param name="columns">Widths of name, kind, setting and share.</param>
    /// <returns>The controls beside each other.</returns>
    internal Grid CreateView(string columns)
    {
        var name = _column.Column.Name;
        var label = Build.Label(name);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(label, $"{name} ({(_column.Column.Type.Length == 0 ? "any type" : _column.Column.Type)}{(_column.IsRequired ? ", required" : string.Empty)})");
        var values = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = _offered.ConvertAll(static choice => choice.Text), SelectedIndex = _chosen };
        var setting = new TextBox();
        var share = new TextBox { TextAlignment = TextAlignment.Right, Text = _share };
        AutomationProperties.SetName(values, $"Values of {name}");
        AutomationProperties.SetName(setting, $"Setting of {name}");
        AutomationProperties.SetName(share, $"Empty rows of {name} in percent");
        Show(setting, share);
        values.SelectionChanged += (_, _) =>
        {
            if (values.SelectedIndex < 0 || values.SelectedIndex == _chosen)
            {
                return;
            }

            _chosen = values.SelectedIndex;
            _setting = SuggestedSetting();
            Show(setting, share);
            _changed();
        };
        setting.TextChanged += (_, _) => Change(ref _setting, setting.Text);
        share.TextChanged += (_, _) => Change(ref _share, share.Text);
        var view = new Grid { ColumnDefinitions = new(columns), ColumnSpacing = Build.Gap };
        Control[] cells = [label, values, setting, share];
        for (var column = 0; column < cells.Length; column++)
        {
            // The list reuses lines in any order, so the order of its controls does not guide the Tab key.
            KeyboardNavigation.SetTabIndex(cells[column], (_position * cells.Length) + column);
            view.Children.Add(Build.Placed(cells[column], 0, column));
        }

        return view;
    }

    /// <summary>Reads the line.</summary>
    /// <returns>The rule.</returns>
    /// <exception cref="InputException">The share is not a percentage.</exception>
    internal SampleRule Read()
    {
        var text = HasShare && !string.IsNullOrWhiteSpace(_share) ? _share.Trim() : "0";
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var share) && share <= AllRows
            ? new(Kind, _setting, share)
            : throw new InputException($"{_column.Column.Name}: enter the share of empty rows as a number from 0 to 100.");
    }

    /// <summary>Reports whether a kind can fill a column.</summary>
    /// <param name="column">Column.</param>
    /// <param name="kind">Kind.</param>
    /// <returns>Whether it is offered.</returns>
    private static bool Applies(SampleColumn column, SampleKind kind) => kind switch
    {
        SampleKind.Default => column.IsAutomatic || column.Column.Default is not null || !column.IsRequired,
        SampleKind.Reference => column.Reference is not null,
        SampleKind.Empty => !column.IsRequired,
        SampleKind.Choice => column.Shape.Family is not TypeFamily.Binary,
        _ => SampleValue.Accepts(column.Shape, kind),
    };

    /// <summary>Keeps an entered text.</summary>
    /// <param name="value">Present text.</param>
    /// <param name="entered">Entered text.</param>
    private void Change(ref string value, string? entered)
    {
        if (value == (entered ?? string.Empty))
        {
            return;
        }

        value = entered ?? string.Empty;
        _changed();
    }

    /// <summary>Selects the first setting of the kind.</summary>
    /// <returns>The setting.</returns>
    private string SuggestedSetting()
    {
        if (Kind == _column.Suggestion.Kind)
        {
            return _column.Suggestion.Setting;
        }

        return Kind is SampleKind.Sequence ? _column.Next.ToString(CultureInfo.InvariantCulture) : _offered[_chosen].Example;
    }

    /// <summary>Shows the setting and the share when the kind needs them.</summary>
    /// <param name="setting">Input of the setting.</param>
    /// <param name="share">Input of the share.</param>
    private void Show(TextBox setting, TextBox share)
    {
        var example = _offered[_chosen].Example;
        setting.IsVisible = HasSetting;
        setting.PlaceholderText = example;
        ToolTip.SetTip(setting, HasSetting ? $"For example {example}" : null);
        setting.Text = _setting;
        share.IsVisible = HasShare;
    }
}
