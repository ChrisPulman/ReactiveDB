// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Tells which settings apply to a kind of chart and how they are named.</summary>
/// <param name="Axis">Name of the grouping or horizontal axis, or null when there is none.</param>
/// <param name="Split">Name of the second grouping, or null when there is none.</param>
/// <param name="IsSingle">Whether only one column of numbers is drawn.</param>
/// <param name="CanCalculate">Whether the rows of a group are combined.</param>
internal sealed record ChartFields(string? Axis, string? Split, bool IsSingle, bool CanCalculate)
{
    /// <summary>Name of an axis from left to right.</summary>
    private const string Horizontal = "Horizontal axis";

    /// <summary>Name of a grouping.</summary>
    private const string Groups = "Groups";

    /// <summary>Name of a grouping by color.</summary>
    private const string Series = "One series for each";

    /// <summary>Gets a value indicating whether the marks can show single rows.</summary>
    internal bool CanBeRaw { get; private init; }

    /// <summary>Gets a value indicating whether the axis needs numbers or dates.</summary>
    internal bool IsContinuous { get; private init; }

    /// <summary>Gets a value indicating whether dates are grouped by a length of time.</summary>
    internal bool HasStep { get; private init; }

    /// <summary>Gets a value indicating whether the series can stand on each other.</summary>
    internal bool CanStack { get; private init; }

    /// <summary>Describes the fields for settings.</summary>
    /// <param name="settings">Settings.</param>
    /// <param name="columns">Columns of the result.</param>
    /// <returns>The fields.</returns>
    internal static ChartFields Of(ChartSettings settings, IReadOnlyList<ChartColumn> columns)
    {
        var fields = settings.Kind switch
        {
            ChartKind.Line => new(Horizontal, Series, false, true) { CanBeRaw = true, HasStep = settings.IsGrouped },
            ChartKind.Area => new(Horizontal, Series, false, true) { CanBeRaw = true, HasStep = settings.IsGrouped, CanStack = settings.IsGrouped },
            ChartKind.Scatter => new(Horizontal, Series, false, false) { IsContinuous = true },
            ChartKind.Histogram => new(null, null, true, false),
            ChartKind.BoxPlot => new(Groups, null, true, false) { HasStep = true },
            ChartKind.HeatMap => new(Horizontal, "Vertical axis", true, true),
            ChartKind.Pie => new(Groups, null, true, true) { HasStep = true },
            _ => new ChartFields(Groups, Series, false, true) { HasStep = true, CanStack = true },
        };
        return fields with
        {
            IsSingle = fields.IsSingle || settings.Split is not null,
            HasStep = fields.HasStep && ChartColumn.Find(columns, settings.X)?.Kind is AxisKind.Time,
            CanStack = fields.CanStack && (settings.Split is not null || settings.Values.Length > 1),
        };
    }
}
