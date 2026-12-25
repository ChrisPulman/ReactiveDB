// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Fields that change how a chart is drawn.</summary>
internal sealed class ChartOptions : StackPanel
{
    /// <summary>Space between two fields.</summary>
    private const double Gap = 10;

    /// <summary>Largest height of the list of numbers.</summary>
    private const double ListHeight = 170;

    /// <summary>Label of the length of time.</summary>
    private const string StepLabel = "Group dates by";

    /// <summary>Choice without a column.</summary>
    private const string None = "None";

    /// <summary>Kinds in the order of the list.</summary>
    private static readonly ChartKind[] Kinds = Enum.GetValues<ChartKind>();

    /// <summary>Calculations in the order of the list.</summary>
    private static readonly ChartAggregate[] Aggregates = Enum.GetValues<ChartAggregate>();

    /// <summary>Lengths of time in the order of the list.</summary>
    private static readonly ChartStep[] Steps = Enum.GetValues<ChartStep>();

    /// <summary>Kind of the chart.</summary>
    private readonly ComboBox _kind = Box(Array.ConvertAll(Kinds, static kind => new FormChoice(ChartText.Name(kind), kind)));

    /// <summary>Column of the horizontal axis.</summary>
    private readonly ComboBox _x = Box([]);

    /// <summary>Column that separates the series.</summary>
    private readonly ComboBox _split = Box([]);

    /// <summary>Calculation for the rows of a group.</summary>
    private readonly ComboBox _aggregate = Box([]);

    /// <summary>Length of time of a group.</summary>
    private readonly ComboBox _step = Box(Array.ConvertAll(Steps, static step => new FormChoice(ChartText.Name(step), step)));

    /// <summary>Whether the series stand on each other.</summary>
    private readonly CheckBox _stacked = new() { Content = "Stack the series" };

    /// <summary>Columns with numbers.</summary>
    private readonly StackPanel _values = new();

    /// <summary>Fields with their labels.</summary>
    private readonly Dictionary<Control, StackPanel> _fields = [];

    /// <summary>Columns of the result.</summary>
    private IReadOnlyList<ChartColumn> _columns = [];

    /// <summary>Present settings, or null.</summary>
    private ChartSettings? _settings;

    /// <summary>Whether the fields are changed by this class.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="ChartOptions"/> class.</summary>
    internal ChartOptions()
    {
        Spacing = Gap;
        var list = new ScrollViewer { Content = _values, MaxHeight = ListHeight };
        foreach (var (label, control) in new (string, Control)[]
        {
            ("Chart type", _kind), ("Horizontal axis", _x), ("Values", list), ("Calculation", _aggregate), ("Series", _split), (StepLabel, _step),
        })
        {
            var field = Build.Field(label, control);
            _fields.Add(control, field);
            Children.Add(field);
        }

        _fields.Add(_values, _fields[list]);
        Children.Add(_stacked);
        _kind.SelectionChanged += (_, _) => Change(settings => ChartAdvisor.Change(settings, Value(_kind, settings.Kind), _columns));
        _x.SelectionChanged += (_, _) => Change(settings => settings with { X = Value<string?>(_x, null) });
        _split.SelectionChanged += (_, _) => Change(settings => settings with { Split = Value<string?>(_split, null) });
        _aggregate.SelectionChanged += (_, _) => Change(settings => settings with { Aggregate = Value(_aggregate, settings.Aggregate) });
        _step.SelectionChanged += (_, _) => Change(settings => settings with { Step = Value(_step, settings.Step) });
        _stacked.IsCheckedChanged += (_, _) => Change(settings => settings with { IsStacked = _stacked.IsChecked == true });
    }

    /// <summary>Gets or sets the action after the user changed a field.</summary>
    internal Action<ChartSettings>? Changed { get; set; }

    /// <summary>Gets the list of chart types.</summary>
    internal ComboBox Kind => _kind;

    /// <summary>Shows settings.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="columns">Columns of the result.</param>
    internal void Show(ChartSettings settings, IReadOnlyList<ChartColumn> columns)
    {
        _isUpdating = true;
        _settings = settings;
        if (!OffersSame(columns))
        {
            _values.Children.Clear();
        }

        _columns = columns;
        var fields = ChartFields.Of(settings, columns);
        Select(_kind, settings.Kind);
        ShowColumns(settings, fields);
        ShowNumbers(settings, fields);
        ShowGroups(settings, fields);
        _isUpdating = false;
    }

    /// <summary>Creates a list.</summary>
    /// <param name="choices">Entries.</param>
    /// <returns>The control.</returns>
    private static ComboBox Box(FormChoice[] choices) => new() { ItemsSource = choices, HorizontalAlignment = HorizontalAlignment.Stretch };

    /// <summary>Returns the selected value of a list.</summary>
    /// <typeparam name="T">Type of the value.</typeparam>
    /// <param name="box">List.</param>
    /// <param name="usual">Value without a selection.</param>
    /// <returns>The value.</returns>
    private static T Value<T>(ComboBox box, T usual) => box.SelectedItem is FormChoice { Value: T value } ? value : usual;

    /// <summary>Selects a value in a list.</summary>
    /// <param name="box">List.</param>
    /// <param name="value">Value.</param>
    private static void Select(ComboBox box, object? value) =>
        box.SelectedIndex = box.ItemsSource is FormChoice[] choices ? Array.FindIndex(choices, choice => Equals(choice.Value, value)) : -1;

    /// <summary>Replaces the entries of a list when they differ.</summary>
    /// <param name="box">List.</param>
    /// <param name="choices">Entries.</param>
    /// <param name="value">Selected value.</param>
    private static void Fill(ComboBox box, FormChoice[] choices, object? value)
    {
        if (box.ItemsSource is not FormChoice[] present || !present.AsSpan().SequenceEqual(choices))
        {
            box.ItemsSource = choices;
        }

        Select(box, value);
    }

    /// <summary>Returns a calculation that fits numbers.</summary>
    /// <param name="settings">Settings before a number was added.</param>
    /// <returns>The present calculation, or a sum in place of the number of rows.</returns>
    private static ChartAggregate Usual(ChartSettings settings) =>
        settings is { Aggregate: ChartAggregate.Count, Values.Length: 0 } ? ChartAggregate.Sum : settings.Aggregate;

    /// <summary>Creates entries for columns.</summary>
    /// <param name="other">Entry without a column, or null.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>The entries.</returns>
    private static FormChoice[] Choices(string? other, IReadOnlyList<ChartColumn> columns)
    {
        var choices = new List<FormChoice>();
        if (other is not null)
        {
            choices.Add(new(other));
        }

        foreach (var column in columns)
        {
            choices.Add(new(column.Name, column.Name));
        }

        return [.. choices];
    }

    /// <summary>Tells whether other columns have the names of the check boxes. After a repeated query only the values differ, and the user can be using a box.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether the check boxes can stay.</returns>
    private bool OffersSame(IReadOnlyList<ChartColumn> columns)
    {
        if (columns.Count != _columns.Count)
        {
            return false;
        }

        for (var index = 0; index < columns.Count; index++)
        {
            if (columns[index].Name != _columns[index].Name)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Changes the text above a field.</summary>
    /// <param name="control">Field.</param>
    /// <param name="text">Label, or null when the field does not apply.</param>
    private void Label(Control control, string? text)
    {
        var field = _fields[control];
        field.IsVisible = text is not null;
        if (text is null)
        {
            return;
        }

        ((TextBlock)field.Children[0]).Text = text;
        AutomationProperties.SetName(control, text);
    }

    /// <summary>Shows the columns of the axis and of the series.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="fields">Fields that apply.</param>
    private void ShowColumns(ChartSettings settings, ChartFields fields)
    {
        var isMap = settings.Kind is ChartKind.HeatMap;
        var other = fields.CanBeRaw || fields.IsContinuous ? "Row number" : "All rows together";
        ChartColumn[] all = [.. _columns];
        Fill(_x, Choices(isMap ? null : other, fields.IsContinuous ? Array.FindAll(all, static column => column.Kind is not AxisKind.Category) : all), settings.X);
        Fill(_split, Choices(isMap ? null : None, _columns), settings.Split);
        Label(_x, fields.Axis);
        Label(_split, fields.Split);
    }

    /// <summary>Shows the columns with numbers.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="fields">Fields that apply.</param>
    private void ShowNumbers(ChartSettings settings, ChartFields fields)
    {
        if (_values.Children.Count == 0)
        {
            foreach (var column in _columns)
            {
                var (name, check) = (column.Name, new CheckBox { Content = Build.Shown(column.Name) });
                AutomationProperties.SetName(check, name);
                check.IsCheckedChanged += (_, _) => Choose(name, check.IsChecked == true);
                _values.Children.Add(check);
            }
        }

        var hasNumbers = false;
        for (var index = 0; index < _columns.Count; index++)
        {
            var (check, column) = ((CheckBox)_values.Children[index], _columns[index]);
            check.IsVisible = column.Kind is AxisKind.Number || (column.Kind is AxisKind.Time && settings.Kind is ChartKind.Histogram);
            check.IsChecked = Array.IndexOf(settings.Values, column.Name) >= 0;
            hasNumbers |= check.IsVisible;
        }

        Label(_values, (hasNumbers, fields.IsSingle) switch
        {
            (false, _) => null,
            (_, true) => "Value",
            _ => "Values",
        });
    }

    /// <summary>Shows the fields that combine rows.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="fields">Fields that apply.</param>
    private void ShowGroups(ChartSettings settings, ChartFields fields)
    {
        var choices = new List<FormChoice>();
        foreach (var aggregate in Aggregates)
        {
            var applies = aggregate switch
            {
                ChartAggregate.None => fields.CanBeRaw,
                ChartAggregate.Count => true,
                _ => settings.Values.Length != 0,
            };
            if (applies)
            {
                choices.Add(new(aggregate is ChartAggregate.None ? "Every row" : ChartText.Name(aggregate), aggregate));
            }
        }

        Fill(_aggregate, [.. choices], settings.Aggregate);
        Label(_aggregate, fields.CanCalculate ? "Calculation" : null);
        Select(_step, settings.Step);
        Label(_step, fields.HasStep ? StepLabel : null);
        _stacked.IsChecked = settings.IsStacked;
        _stacked.IsVisible = fields.CanStack;
    }

    /// <summary>Adds or removes a column with numbers.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="isChosen">Whether it is drawn.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Choose(string name, bool isChosen) => Change(settings =>
    {
        var others = ChartFields.Of(settings, _columns).IsSingle ? [] : settings.Values;
        var values = isChosen ? [.. others, name] : Array.FindAll(settings.Values, value => value != name);
        return ChartAdvisor.Change(settings with { Values = values, Aggregate = values.Length == 0 ? ChartAggregate.Count : Usual(settings) }, settings.Kind, _columns);
    });

    /// <summary>Applies a change of the user.</summary>
    /// <param name="change">Creates the new settings.</param>
    private void Change(Func<ChartSettings, ChartSettings> change)
    {
        if (_isUpdating || _settings is not { } settings)
        {
            return;
        }

        var changed = change(settings);
        if (changed.Split is not null && changed.Values.Length > 1)
        {
            changed = changed with { Values = [changed.Values[0]] };
        }

        Show(changed, _columns);
        Changed?.Invoke(changed);
    }
}
