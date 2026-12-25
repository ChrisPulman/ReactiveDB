// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Window size and panel positions kept between runs. Zero means that the user has not chosen a value.</summary>
/// <param name="Width">Window width when it is not maximized.</param>
/// <param name="Height">Window height when it is not maximized.</param>
/// <param name="IsMaximized">Whether the window fills the screen.</param>
/// <param name="ExplorerWidth">Explorer width.</param>
/// <param name="HidesExplorer">Whether the explorer is hidden in a wide window.</param>
/// <param name="Splits">Share of the first panel for each named splitter, from zero to one.</param>
internal sealed record WindowLayout(
    double Width = 0,
    double Height = 0,
    bool IsMaximized = false,
    double ExplorerWidth = 0,
    bool HidesExplorer = false,
    IReadOnlyDictionary<string, double>? Splits = null)
{
    /// <summary>Gets the layout of the first run.</summary>
    internal static WindowLayout Default { get; } = new();

    /// <summary>Remembers a splitter.</summary>
    /// <param name="name">Splitter name.</param>
    /// <param name="share">Share of the first panel.</param>
    /// <returns>Updated layout.</returns>
    internal WindowLayout WithSplit(string name, double share)
    {
        var splits = Splits is null ? [] : new Dictionary<string, double>(Splits, StringComparer.Ordinal);
        splits[name] = share;
        return this with { Splits = splits };
    }
}
