// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Admin;

/// <summary>Everything that administration offers for a source.</summary>
/// <param name="Parts">Parts of the overview in display order.</param>
/// <param name="Sections">Lists by section identity.</param>
/// <param name="Commands">Commands offered on the overview, the most useful first. Those that do not exist are left out.</param>
internal sealed record AdminProfile(
    IReadOnlyList<OverviewPart> Parts,
    IReadOnlyDictionary<string, IReadOnlyList<AdminReport>> Sections,
    IReadOnlyList<string> Commands)
{
    /// <summary>Finds the section that contains a list.</summary>
    /// <param name="report">Identity of the list.</param>
    /// <returns>The section identity, or null.</returns>
    internal string? SectionOf(string report)
    {
        foreach (var (section, reports) in Sections)
        {
            foreach (var candidate in reports)
            {
                if (candidate.Id == report)
                {
                    return section;
                }
            }
        }

        return null;
    }
}
