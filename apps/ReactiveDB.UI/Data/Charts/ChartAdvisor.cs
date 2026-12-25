// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Chooses a chart that suits the columns of a result.</summary>
internal static class ChartAdvisor
{
    /// <summary>Numbers drawn together at first.</summary>
    private const int FirstValues = 3;

    /// <summary>A smaller series becomes a flat line when another one is larger than this many times.</summary>
    private const double LargestRatio = 20;

    /// <summary>Groups that fit beside each other.</summary>
    private const int UprightGroups = 12;

    /// <summary>Length of names that fit below upright bars.</summary>
    private const int UprightLength = 14;

    /// <summary>Different values of a column that still makes a useful grouping.</summary>
    private const int UsefulGroups = 200;

    /// <summary>Suggests settings.</summary>
    /// <param name="columns">Columns of the rows.</param>
    /// <returns>The settings, or null when the rows have nothing to draw.</returns>
    internal static ChartSettings? Suggest(IReadOnlyList<ChartColumn> columns)
    {
        var filled = Array.FindAll([.. columns], static column => column.Filled != 0);
        var time = Array.Find(filled, static column => column.Kind is AxisKind.Time) ?? Array.Find(filled, static column => column.IsPeriod);
        var group = BestGroup(filled, static column => column.Kind is AxisKind.Category);
        var numbers = Array.FindAll(filled, static column => column is { Kind: AxisKind.Number, IsIdentifier: false, IsPeriod: false });
        return (numbers, time, group) switch
        {
            ([], { Kind: AxisKind.Time }, _) => CountRows(time),
            ([], _, _) => CountRows(group ?? time),
            (_, { }, _) => OverTime(time, numbers, group),
            (_, _, { }) => new(Upright(group), group.Name, [numbers[0].Name], Aggregate: Combine(numbers[0])),
            _ => OnlyNumbers(numbers),
        };
    }

    /// <summary>Creates useful settings when the user chooses another shape.</summary>
    /// <param name="current">Present settings.</param>
    /// <param name="kind">Chosen shape.</param>
    /// <param name="columns">Columns of the rows.</param>
    /// <returns>Settings that keep what still makes sense.</returns>
    internal static ChartSettings Change(ChartSettings current, ChartKind kind, IReadOnlyList<ChartColumn> columns)
    {
        var changed = current with { Kind = kind, IsStacked = current.IsStacked && kind is ChartKind.Bar or ChartKind.HorizontalBar or ChartKind.Area };
        var values = current.Values.Length != 0 ? current.Values : FirstNumber(columns);
        string[] first = values.Length == 0 ? [] : [values[0]];
        return kind switch
        {
            ChartKind.Histogram => changed with { X = null, Values = first, Split = null, Aggregate = ChartAggregate.None },
            ChartKind.Scatter => changed with { X = ScatterAxis(current, values, columns), Values = values, Aggregate = ChartAggregate.None },
            ChartKind.BoxPlot => changed with { X = current.X ?? Group(columns), Values = first, Split = null, Aggregate = ChartAggregate.None },
            ChartKind.HeatMap => HeatMap(changed, columns),
            ChartKind.Pie => Bars(changed with { Split = null, Values = Counted(current, first) }, columns),
            ChartKind.Bar or ChartKind.HorizontalBar => Bars(changed, columns),
            _ => changed with { X = current.X ?? Group(columns), Values = Counted(current, values) },
        };
    }

    /// <summary>Selects numbers unless only rows are counted.</summary>
    /// <param name="current">Present settings.</param>
    /// <param name="values">Numbers that can be drawn.</param>
    /// <returns>The numbers, or none.</returns>
    private static string[] Counted(ChartSettings current, string[] values) => current is { Aggregate: ChartAggregate.Count, Values.Length: 0 } ? [] : values;

    /// <summary>Chooses how the rows of a group become the length of a bar.</summary>
    /// <param name="settings">Settings of the bars or slices.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>The complete settings.</returns>
    private static ChartSettings Bars(ChartSettings settings, IReadOnlyList<ChartColumn> columns)
    {
        var usual = settings.Values is [var first, ..] ? Combine(ChartColumn.Find(columns, first)) : ChartAggregate.Count;
        return settings with { X = settings.X ?? Group(columns), Aggregate = settings.Aggregate is ChartAggregate.None ? usual : settings.Aggregate };
    }

    /// <summary>Chooses the horizontal axis of dots.</summary>
    /// <param name="current">Present settings.</param>
    /// <param name="values">Drawn numbers.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>A column with numbers or times, or null.</returns>
    private static string? ScatterAxis(ChartSettings current, string[] values, IReadOnlyList<ChartColumn> columns) =>
        ChartColumn.Find(columns, current.X) is { Kind: not AxisKind.Category } ? current.X : OtherNumber(columns, values);

    /// <summary>Finds the first column that separates the rows into a readable number of groups.</summary>
    /// <param name="columns">Columns with values.</param>
    /// <param name="accepts">Selects the candidates.</param>
    /// <returns>The best candidate, or null when there is none.</returns>
    private static ChartColumn? BestGroup(ChartColumn[] columns, Predicate<ChartColumn> accepts) =>
        Array.Find(columns, column => IsUseful(column) && accepts(column)) ?? Array.Find(columns, accepts);

    /// <summary>Tells whether a column separates the rows into a readable number of groups.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether it is a good grouping.</returns>
    private static bool IsUseful(ChartColumn column) => column.Distinct is > 1 and <= UsefulGroups;

    /// <summary>Counts the rows of each group.</summary>
    /// <param name="group">Grouping, or null.</param>
    /// <returns>The settings, or null without a grouping.</returns>
    private static ChartSettings? CountRows(ChartColumn? group) => group switch
    {
        null => null,
        { Kind: AxisKind.Time } => new(ChartKind.Line, group.Name, [], Aggregate: ChartAggregate.Count),
        _ => new(Upright(group), group.Name, [], Aggregate: ChartAggregate.Count),
    };

    /// <summary>Draws numbers along a time axis.</summary>
    /// <param name="axis">Time or period.</param>
    /// <param name="numbers">Numbers.</param>
    /// <param name="group">Grouping, or null.</param>
    /// <returns>The settings.</returns>
    private static ChartSettings OverTime(ChartColumn axis, ChartColumn[] numbers, ChartColumn? group)
    {
        if (axis.IsUnique)
        {
            return new(ChartKind.Line, axis.Name, Names(numbers));
        }

        // Several rows share one time, either because groups are mixed or because the rows are events that must be added up.
        // Rows without a name form another group.
        var isSplit = group is { Distinct: > 1 and <= ChartSettings.MaximumSeries };
        var isComplete = isSplit && axis.Distinct * (group!.Filled < axis.Filled ? group.Distinct + 1 : group.Distinct) >= axis.Filled;
        return new(
            axis.Kind is AxisKind.Time ? ChartKind.Line : ChartKind.Bar,
            axis.Name,
            [numbers[0].Name],
            isSplit ? group!.Name : null,
            isComplete && axis.Kind is AxisKind.Time ? ChartAggregate.None : Combine(numbers[0]));
    }

    /// <summary>Chooses how several rows become one value.</summary>
    /// <param name="number">Numbers, or null.</param>
    /// <returns>The average of temperatures and prices, and the sum of amounts.</returns>
    private static ChartAggregate Combine(ChartColumn? number) => number is { IsLevel: true } ? ChartAggregate.Average : ChartAggregate.Sum;

    /// <summary>Draws rows that hold only numbers.</summary>
    /// <param name="numbers">Numbers.</param>
    /// <returns>The settings.</returns>
    private static ChartSettings OnlyNumbers(ChartColumn[] numbers) => numbers switch
    {
        [var only] => new(ChartKind.Histogram, null, [only.Name]),
        [{ IsRising: true } axis, .. var others] => new(ChartKind.Line, axis.Name, Names(others)),
        [var x, var y, ..] => new(ChartKind.Scatter, x.Name, [y.Name]),
        _ => new(ChartKind.Line, null, Names(numbers)),
    };

    /// <summary>Chooses the direction of bars.</summary>
    /// <param name="group">Grouping.</param>
    /// <returns>Horizontal bars for many or long names.</returns>
    private static ChartKind Upright(ChartColumn group) => group is { Distinct: <= UprightGroups, Length: <= UprightLength } or { IsPeriod: true } ? ChartKind.Bar : ChartKind.HorizontalBar;

    /// <summary>Lists the first numbers that are readable on one axis.</summary>
    /// <param name="numbers">Numbers.</param>
    /// <returns>Their names.</returns>
    private static string[] Names(ReadOnlySpan<ChartColumn> numbers)
    {
        var names = new List<string>(FirstValues);
        foreach (var number in numbers)
        {
            var (small, large) = (Math.Min(number.Magnitude, numbers[0].Magnitude), Math.Max(number.Magnitude, numbers[0].Magnitude));
            if (names.Count < FirstValues && large <= small * LargestRatio)
            {
                names.Add(number.Name);
            }
        }

        return [.. names];
    }

    /// <summary>Finds a number to draw.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>One name, or none.</returns>
    private static string[] FirstNumber(IReadOnlyList<ChartColumn> columns) => OtherNumber(columns, []) is { } name ? [name] : [];

    /// <summary>Finds a number that is not drawn yet.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="used">Names in use.</param>
    /// <returns>The name, or null.</returns>
    private static string? OtherNumber(IReadOnlyList<ChartColumn> columns, string[] used)
    {
        string? identifier = null;
        foreach (var column in columns)
        {
            if (column.Kind is not AxisKind.Number || Array.IndexOf(used, column.Name) >= 0)
            {
                continue;
            }

            if (!column.IsIdentifier)
            {
                return column.Name;
            }

            identifier ??= column.Name;
        }

        return identifier;
    }

    /// <summary>Finds the best grouping.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="except">Column that is in use, or null.</param>
    /// <returns>The name, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? Group(IReadOnlyList<ChartColumn> columns, string? except = null) =>
        BestGroup([.. columns], column => column.Name != except && column.Filled != 0 && column is { Kind: not AxisKind.Number } or { IsPeriod: true })?.Name;

    /// <summary>Chooses two groupings.</summary>
    /// <param name="settings">Present settings.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>Settings of a heat map.</returns>
    private static ChartSettings HeatMap(ChartSettings settings, IReadOnlyList<ChartColumn> columns)
    {
        var x = settings.X ?? Group(columns) ?? OtherNumber(columns, []);
        var split = settings.Split ?? Group(columns, x) ?? OtherNumber(columns, x is null ? [] : [x]);
        var number = Array.Find(settings.Values, name => name != x && name != split && ChartColumn.Find(columns, name) is { Kind: AxisKind.Number });
        if (number is null || settings.Aggregate is ChartAggregate.Count)
        {
            return settings with { X = x, Split = split, Values = [], Aggregate = ChartAggregate.Count, IsStacked = false };
        }

        var usual = settings.Aggregate is ChartAggregate.None ? Combine(ChartColumn.Find(columns, number)) : settings.Aggregate;
        return settings with { X = x, Split = split, Values = [number], Aggregate = usual, IsStacked = false };
    }
}
