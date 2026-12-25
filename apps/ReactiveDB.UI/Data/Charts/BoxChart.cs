// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes the spread of the values of each group.</summary>
internal sealed class BoxChart
{
    /// <summary>Largest number of groups.</summary>
    internal const int MaximumBoxes = 30;

    /// <summary>Groups that are kept apart while reading.</summary>
    private const int MaximumGroups = 500;

    /// <summary>Groups by name, with their place on an axis of numbers or times.</summary>
    private readonly Dictionary<string, (double Place, ValueSample Values)> _groups = [];

    /// <summary>Whether some groups did not fit.</summary>
    private bool _isFull;

    /// <summary>Computes the chart.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var chart = new BoxChart();
        if (request.Values is not [var value, ..])
        {
            return new(request.Settings, ChartAxis.Of(string.Empty, []), new(AxisKind.Number, string.Empty, 0, 1), []) { Note = "Choose a column with numbers." };
        }

        var group = request.X;
        var step = group is { Kind: AxisKind.Time } ? await ChartScan.StepAsync(request, group, MaximumBoxes - 1, cancellationToken).ConfigureAwait(false) : ChartStep.Automatic;
        var rows = await ChartScan.RunAsync(
            request,
            (row, _) =>
            {
                var (name, place) = group is null ? (value.Name, 0) : Group(ChartValue.Cell(row, group), group.Kind, step);
                chart.Add(name, place, ChartValue.Number(ChartValue.Cell(row, value)));
            },
            cancellationToken).ConfigureAwait(false);
        var title = step is ChartStep.Automatic ? group?.Name : $"{group!.Name} ({ChartText.Rate(step)})";
        return chart.Finish(request.Settings, group, title ?? string.Empty, value.Name) with { Rows = rows };
    }

    /// <summary>Finds the group of a value.</summary>
    /// <param name="value">Value, or null.</param>
    /// <param name="kind">Kind of the grouping column.</param>
    /// <param name="step">Length of time that forms a group.</param>
    /// <returns>Name and place. Rows without a value come last.</returns>
    private static (string Name, double Place) Group(object? value, AxisKind kind, ChartStep step)
    {
        var place = kind is AxisKind.Category ? 0 : ChartValue.Place(kind, value);
        if (double.IsNaN(place))
        {
            return (ChartValue.Name(value), double.PositiveInfinity);
        }

        if (kind is not AxisKind.Time)
        {
            return (ChartValue.Name(value), place);
        }

        place = ChartTime.Start(place, step);
        return (ChartTime.Name(place, step), place);
    }

    /// <summary>Adds a value.</summary>
    /// <param name="name">Group.</param>
    /// <param name="place">Place of the group on an axis of numbers or times.</param>
    /// <param name="value">Number, or not a number for a missing one.</param>
    private void Add(string name, double place, double value)
    {
        if (double.IsNaN(value))
        {
            return;
        }

        if (_groups.Count == MaximumGroups && !_groups.ContainsKey(name))
        {
            _isFull = true;
            return;
        }

        ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(_groups, name, out var isKnown);
        entry = isKnown ? entry : (place, new());
        entry.Values.Add(value);
    }

    /// <summary>Creates the chart.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="group">Grouping, or null.</param>
    /// <param name="axis">Title of the groups.</param>
    /// <param name="title">Name of the numbers.</param>
    /// <returns>The chart.</returns>
    private ChartModel Finish(ChartSettings settings, ChartColumn? group, string axis, string title)
    {
        var groups = new List<(string Name, double Place, ValueSample Values)>(_groups.Count);
        foreach (var (name, (place, values)) in _groups)
        {
            groups.Add((name, place, values));
        }

        var isOrdered = group is { Kind: not AxisKind.Category };
        groups.Sort((left, right) => isOrdered ? left.Place.CompareTo(right.Place) : right.Values.Count.CompareTo(left.Values.Count));
        var all = groups.Count;
        groups.RemoveRange(Math.Min(MaximumBoxes, all), Math.Max(0, all - MaximumBoxes));
        var domain = new ChartDomain();
        var points = new ChartPoint[groups.Count];
        var isSample = false;
        for (var index = 0; index < points.Length; index++)
        {
            var sample = groups[index].Values;
            var (lower, median, upper) = sample.Quartiles();
            points[index] = new(index, median, sample.Minimum, sample.Maximum, sample.Count) { Lower = lower, Upper = upper };
            domain.Add(sample.Minimum);
            domain.Add(sample.Maximum);
            isSample |= sample.IsSample;
        }

        var hidden = all > MaximumBoxes || _isFull ? $"The {(isOrdered ? "first" : "largest")} {MaximumBoxes:N0} of {(_isFull ? "more than " : string.Empty)}{all:N0} groups are shown." : null;
        var note = isSample ? $"Quartiles come from an even sample of {ValueSample.Capacity:N0} rows of each group." : null;
        var names = groups.ConvertAll(static entry => entry.Name);
        return new(settings, ChartAxis.Of(axis, [.. names]), domain.Axis(AxisKind.Number, title), [new(title, points)]) { Note = ChartText.Join(hidden, note) };
    }
}
