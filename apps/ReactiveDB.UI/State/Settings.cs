// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Preferences kept between runs.</summary>
/// <param name="Theme">Color theme.</param>
/// <param name="RowLimit">Rows fetched by a query, or zero for all.</param>
/// <param name="AssociateFiles">Whether startup makes this application the default for database files.</param>
/// <param name="Recent">Recently opened sources, newest first.</param>
internal sealed record Settings(ThemeChoice Theme, int RowLimit, bool AssociateFiles, IReadOnlyList<RecentSource> Recent)
{
    /// <summary>Rows fetched before the user changes the limit.</summary>
    internal const int DefaultRowLimit = 1000;

    /// <summary>Recent sources kept.</summary>
    private const int RecentCount = 12;

    /// <summary>Gets the first-run preferences.</summary>
    internal static Settings Default { get; } = new(ThemeChoice.System, DefaultRowLimit, true, []);

    /// <summary>Moves a source to the front of the recent list.</summary>
    /// <param name="source">Opened source.</param>
    /// <returns>Updated preferences.</returns>
    internal Settings WithRecent(RecentSource source)
    {
        var recent = new List<RecentSource>(RecentCount) { source };
        foreach (var item in Recent)
        {
            if (recent.Count < RecentCount && item != source)
            {
                recent.Add(item);
            }
        }

        return this with { Recent = recent };
    }
}
