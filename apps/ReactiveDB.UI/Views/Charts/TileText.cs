// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Writes the sentences of a tile.</summary>
internal static class TileText
{
    /// <summary>Describes the change of a number.</summary>
    /// <param name="result">Rows of the tile.</param>
    /// <returns>A sentence such as <c>Up 12 from 1,222</c>, or empty text for the first number.</returns>
    internal static string Trend(TileResult result)
    {
        if (result is not { Value: { } value, Trend: [.., var earlier, _] })
        {
            return string.Empty;
        }

        var change = value - earlier;
        return change == 0 ? "No change" : $"{(change > 0 ? "Up" : "Down")} {ChartTicks.Full(Math.Abs(change))} from {ChartTicks.Full(earlier)}";
    }

    /// <summary>Describes the state of a tile.</summary>
    /// <param name="state">State.</param>
    /// <param name="source">Source of the tile.</param>
    /// <returns>A short sentence.</returns>
    internal static string Status(TileState state, TileSource source) => state switch
    {
        { IsMissing: true } => $"{source.Name} is not open.",
        { Error: { } error } => error,
        { Updated: { } updated, Result: { } result } => ChartText.Join($"Updated {updated.ToLocalTime():T}", result.IsPart ? $"first {StatusText.Rows(result.Rows.Length)}" : null) ?? string.Empty,
        _ => "Waiting for the first result…",
    };

    /// <summary>Describes a tile for a screen reader.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="state">State.</param>
    /// <returns>Title, content and state.</returns>
    internal static string Accessible(DashboardTile tile, TileState state)
    {
        var content = (tile.Kind, state.Result) switch
        {
            (_, null) => null,
            (TileKind.Number, { } result) => $"{result.Number ?? "no value"}. {Trend(result)}",
            (TileKind.Chart, { Chart: { } chart }) => ChartInfo.Title(chart),
            (_, { } result) => $"{StatusText.Rows(result.Rows.Length)}, {StatusText.Count(result.Columns.Length, "column")}",
        };
        return $"{tile.Title}, {Kind(tile.Kind)}{(content is null ? string.Empty : $", {content}")}. {Status(state, tile.Source)}";
    }

    /// <summary>Names a kind.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>A word.</returns>
    private static string Kind(TileKind kind) => kind switch
    {
        TileKind.Number => "number",
        TileKind.Chart => "chart",
        _ => "table",
    };
}
