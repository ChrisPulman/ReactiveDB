// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Computes bars, shares and lines whose rows are combined by a name, number or length of time.</summary>
internal static class GroupChart
{
    /// <summary>Name of the group that holds the remaining ones.</summary>
    internal const string Other = "Other";

    /// <summary>Largest number of bars.</summary>
    internal const int MaximumBars = 50;

    /// <summary>Largest number of bars over time or numbers, which are narrower because their names can be left out.</summary>
    internal const int MaximumOrderedBars = 120;

    /// <summary>Largest number of slices, including the remaining ones.</summary>
    internal const int MaximumSlices = 6;

    /// <summary>Size of the combined groups, as a multiple of the largest one, up to which they are drawn beside it. A longer bar would make all others too short to compare.</summary>
    private const double LargestOther = 2;

    /// <summary>Largest number of places on a line.</summary>
    private const int MaximumPlaces = 2000;

    /// <summary>Groups of time that are drawn when the length is chosen automatically.</summary>
    private const int AutomaticBars = 45;

    /// <summary>Places on a line when the length of time is chosen automatically.</summary>
    private const int AutomaticPlaces = 370;

    /// <summary>Computes the chart.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    internal static async Task<ChartModel> BuildAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var settings = request.Settings.Aggregate is ChartAggregate.None && request.Settings.Kind is not (ChartKind.Line or ChartKind.Area)
            ? request.Settings with { Aggregate = request.Settings.Values.Length == 0 ? ChartAggregate.Count : ChartAggregate.Sum }
            : request.Settings;
        request = request with { Settings = settings };
        return request.X?.Kind switch
        {
            AxisKind.Time => await ByTimeAsync(request, cancellationToken).ConfigureAwait(false),
            AxisKind.Number => await ByNumberAsync(request, cancellationToken).ConfigureAwait(false),
            _ => await ByNameAsync(request, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>Tells whether the marks are bars or slices, which need one place for each group.</summary>
    /// <param name="settings">Settings.</param>
    /// <returns>Whether the groups are places beside each other.</returns>
    private static bool HasPlaces(ChartSettings settings) => settings.Kind is not (ChartKind.Line or ChartKind.Area);

    /// <summary>Combines rows by a length of time.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    private static async Task<ChartModel> ByTimeAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var column = request.X!;
        var step = await ChartScan.StepAsync(request, column, HasPlaces(request.Settings) ? AutomaticBars : AutomaticPlaces, cancellationToken).ConfigureAwait(false);
        var (split, groups, rows) = await CollectAsync(
            request,
            row => ChartValue.Seconds(ChartValue.Cell(row, column)) is var seconds && double.IsNaN(seconds) ? double.NaN : ChartTime.Start(seconds, step),
            cancellationToken).ConfigureAwait(false);
        var list = groups.List(place => ChartTime.Name(place, step), static place => place);
        _ = list.RemoveAll(static group => double.IsNaN(group.Place));
        list.Sort(static (left, right) => left.Place.CompareTo(right.Place));
        if (HasPlaces(request.Settings) && request.Settings.Kind is not ChartKind.Pie)
        {
            FillGaps(list, step);
        }

        var model = Finish(request, split, list, groups.IsFull ? groups.Rest : null, rows);
        return model with { X = model.X with { Title = $"{column.Name} ({ChartText.Rate(step)})", Step = ChartTime.Length(step) } };
    }

    /// <summary>Combines rows by a number.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    private static async Task<ChartModel> ByNumberAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var column = request.X!;
        var (split, groups, rows) = await CollectAsync(request, row => ChartValue.Number(ChartValue.Cell(row, column)), cancellationToken).ConfigureAwait(false);
        var list = groups.List(static place => place.ToString("G15", CultureInfo.InvariantCulture), static place => place);
        _ = list.RemoveAll(static group => double.IsNaN(group.Place));
        list.Sort(static (left, right) => left.Place.CompareTo(right.Place));
        return Finish(request, split, list, groups.IsFull ? groups.Rest : null, rows);
    }

    /// <summary>Combines rows by a name.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The chart.</returns>
    private static async Task<ChartModel> ByNameAsync(ChartRequest request, CancellationToken cancellationToken)
    {
        var column = request.X;
        var (split, groups, rows) = await CollectAsync(request, row => column is null ? "All rows" : ChartValue.Name(ChartValue.Cell(row, column)), cancellationToken).ConfigureAwait(false);
        var list = groups.List(static name => name, static _ => 0);
        var limit = Limit(request.Settings, false);
        if (HasPlaces(request.Settings) && (groups.IsCombined || list.Count > limit || request.Settings.Kind is ChartKind.Pie))
        {
            // Rows that the query has already combined keep the order of the query.
            var aggregate = request.Settings.Aggregate;
            list.Sort((left, right) => right.Weight(aggregate).CompareTo(left.Weight(aggregate)));
        }

        return Finish(request, split, list, groups.IsFull ? groups.Rest : null, rows);
    }

    /// <summary>Reads the rows into groups.</summary>
    /// <typeparam name="TKey">What tells groups apart.</typeparam>
    /// <param name="request">Chart.</param>
    /// <param name="key">Returns the group of a row.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Series, groups and the number of rows.</returns>
    private static async Task<(ChartSplit Split, ChartGroups<TKey> Groups, long Rows)> CollectAsync<TKey>(ChartRequest request, Func<object?[], TKey> key, CancellationToken cancellationToken)
        where TKey : notnull
    {
        var split = new ChartSplit(request);
        var groups = new ChartGroups<TKey>();
        Action<int, double> add = groups.Add;
        var rows = await ChartScan.RunAsync(
            request,
            (row, _) =>
            {
                groups.Select(key(row));
                split.Add(row, add);
            },
            cancellationToken).ConfigureAwait(false);
        return (split, groups, rows);
    }

    /// <summary>Returns the largest number of groups of a shape.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="isOrdered">Whether the groups are numbers or times.</param>
    /// <returns>The limit.</returns>
    private static int Limit(ChartSettings settings, bool isOrdered) => settings.Kind switch
    {
        ChartKind.Pie => MaximumSlices,
        ChartKind.Line or ChartKind.Area => MaximumPlaces,
        _ => isOrdered ? MaximumOrderedBars : MaximumBars,
    };

    /// <summary>Adds empty groups, so that the distance between bars shows the time between them.</summary>
    /// <param name="groups">Groups in ascending order.</param>
    /// <param name="step">Length of a group.</param>
    private static void FillGaps(List<ChartGroup> groups, ChartStep step)
    {
        if (groups.Count < 2 || (groups[^1].Place - groups[0].Place) / ChartTime.Length(step) > MaximumPlaces)
        {
            return;
        }

        ChartGroup[] filled = [.. groups];
        groups.Clear();
        var place = filled[0].Place;
        foreach (var group in filled)
        {
            while (place < group.Place)
            {
                groups.Add(new(ChartTime.Name(place, step), place, []));
                place = ChartTime.Next(place, step);
            }

            groups.Add(group);
            place = ChartTime.Next(group.Place, step);
        }
    }

    /// <summary>Limits the groups and creates the marks.</summary>
    /// <param name="request">Chart.</param>
    /// <param name="split">Series.</param>
    /// <param name="groups">Groups in display order.</param>
    /// <param name="rest">Values that were not grouped, or null.</param>
    /// <param name="rows">Number of rows.</param>
    /// <returns>The chart.</returns>
    private static ChartModel Finish(ChartRequest request, ChartSplit split, List<ChartGroup> groups, ChartTotal?[]? rest, long rows)
    {
        var settings = request.Settings;
        var isOrdered = request.X is { Kind: not AxisKind.Category };
        var limit = Limit(settings, isOrdered);
        var all = groups.Count;
        string? note = null;
        if (all > limit || rest is not null)
        {
            note = Shorten(groups, limit, rest, settings, isOrdered);
        }

        var isContinuous = isOrdered && !HasPlaces(settings);
        var series = new ChartSeries[split.Names.Count];
        for (var index = 0; index < series.Length; index++)
        {
            series[index] = new(split.Names[index], Points(groups, index, settings.Aggregate, isContinuous));
        }

        // Nothing was combined when each mark stands for one row.
        var isPlain = settings.Aggregate is not ChartAggregate.Count
            && Array.TrueForAll(series, static entry => Array.TrueForAll(entry.Points, static point => !point.IsFilled || point.Count == 1));
        var title = split.Title(isPlain ? ChartAggregate.None : settings.Aggregate);
        var x = isContinuous ? Continuous(request.X!, groups) : ChartAxis.Of(request.X?.Name ?? string.Empty, [.. groups.ConvertAll(static group => group.Name)]);
        return new(settings, x, ChartStack.Axis(title, series, settings), series) { Rows = rows, Note = ChartText.Join(split.Note, note) };
    }

    /// <summary>Creates the axis of a line over numbers or time.</summary>
    /// <param name="column">Column of the axis.</param>
    /// <param name="groups">Groups in ascending order.</param>
    /// <returns>The axis.</returns>
    private static ChartAxis Continuous(ChartColumn column, List<ChartGroup> groups)
    {
        var domain = new ChartDomain();
        foreach (var group in groups)
        {
            domain.Add(group.Place);
        }

        return domain.Axis(column.Kind, column.Name);
    }

    /// <summary>Creates the marks of one series.</summary>
    /// <param name="groups">Groups in display order.</param>
    /// <param name="series">Series.</param>
    /// <param name="aggregate">How values are combined.</param>
    /// <param name="isContinuous">Whether the place of a group is its number or time.</param>
    /// <returns>One mark for each group.</returns>
    private static ChartPoint[] Points(List<ChartGroup> groups, int series, ChartAggregate aggregate, bool isContinuous)
    {
        var points = new ChartPoint[groups.Count];
        for (var index = 0; index < points.Length; index++)
        {
            var group = groups[index];
            var x = isContinuous ? group.Place : index;
            points[index] = series < group.Totals.Length && group.Totals[series] is { } total ? total.Point(x, aggregate) : new(x, double.NaN, double.NaN, double.NaN, 0);
        }

        return points;
    }

    /// <summary>Removes groups that do not fit and combines them when that has a meaning.</summary>
    /// <param name="groups">Groups in display order.</param>
    /// <param name="limit">Largest number of groups.</param>
    /// <param name="rest">Values that were not grouped, or null.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="isOrdered">Whether the groups are numbers or times.</param>
    /// <returns>A sentence about the change.</returns>
    private static string Shorten(List<ChartGroup> groups, int limit, ChartTotal?[]? rest, ChartSettings settings, bool isOrdered)
    {
        var all = rest is null ? $"{groups.Count:N0}" : $"more than {groups.Count:N0}";
        if (isOrdered && settings.Kind is not ChartKind.Pie)
        {
            groups.RemoveRange(0, Math.Max(0, groups.Count - limit));
            return $"Only the last {groups.Count:N0} of {all} groups are shown.";
        }

        if (isOrdered)
        {
            // Slices show the largest groups, not the first ones of the axis.
            groups.Sort((left, right) => right.Weight(settings.Aggregate).CompareTo(left.Weight(settings.Aggregate)));
        }

        var kept = Math.Min(groups.Count, limit - 1);
        var totals = new ChartTotal?[ChartSettings.MaximumSeries];
        Combine(totals, rest ?? []);
        for (var index = kept; index < groups.Count; index++)
        {
            Combine(totals, groups[index].Totals);
        }

        var remaining = new ChartGroup(Other, 0, totals);
        if (settings.Kind is not ChartKind.Pie && kept != 0 && Math.Abs(remaining.Weight(settings.Aggregate)) > Math.Abs(groups[0].Weight(settings.Aggregate)) * LargestOther)
        {
            kept = Math.Min(groups.Count, limit);
            groups.RemoveRange(kept, groups.Count - kept);
            return $"The largest {kept:N0} of {all} groups are shown. The remaining ones are left out, because together they are much larger than each of these.";
        }

        groups.RemoveRange(kept, groups.Count - kept);
        groups.Add(remaining);
        return $"The largest {kept:N0} of {all} groups are shown. {Other} combines the remaining rows.";
    }

    /// <summary>Adds the values of a group to another one.</summary>
    /// <param name="target">Receives the values.</param>
    /// <param name="source">Values by series.</param>
    private static void Combine(ChartTotal?[] target, ChartTotal?[] source)
    {
        for (var series = 0; series < source.Length; series++)
        {
            if (source[series] is not { } total)
            {
                continue;
            }

            var combined = target[series] ??= new();
            combined.Add(total);
        }
    }
}
