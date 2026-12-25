// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.State.Charts;

/// <summary>A query on a dashboard.</summary>
/// <param name="Id">Identity inside the dashboard.</param>
/// <param name="Title">Heading.</param>
/// <param name="Kind">How the rows are shown.</param>
/// <param name="Source">Source of the rows.</param>
/// <param name="Sql">Query that changes nothing.</param>
/// <param name="Chart">Settings of a chart, or null for a suggestion.</param>
/// <param name="Width">Number of columns.</param>
/// <param name="Height">Number of rows.</param>
/// <param name="Seconds">Time between two runs for sources that do not report changes.</param>
internal sealed record DashboardTile(
    string Id,
    string Title,
    TileKind Kind,
    TileSource Source,
    string Sql,
    ChartSettings? Chart = null,
    int Width = 1,
    int Height = 1,
    int Seconds = DashboardTile.UsualSeconds)
{
    /// <summary>Largest number of columns.</summary>
    internal const int MostColumns = 4;

    /// <summary>Largest number of rows.</summary>
    internal const int MostRows = 4;

    /// <summary>Usual time between two runs.</summary>
    internal const int UsualSeconds = 30;

    /// <summary>Shortest time between two runs.</summary>
    internal const int FewestSeconds = 2;

    /// <summary>Longest time between two runs.</summary>
    internal const int MostSeconds = 86_400;

    /// <summary>Creates an identity.</summary>
    /// <returns>A new text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>Changes the size.</summary>
    /// <param name="width">Number of columns.</param>
    /// <param name="height">Number of rows.</param>
    /// <returns>The tile with a size inside the limits.</returns>
    internal DashboardTile Resize(int width, int height) => this with { Width = Math.Clamp(width, 1, MostColumns), Height = Math.Clamp(height, 1, MostRows) };
}
