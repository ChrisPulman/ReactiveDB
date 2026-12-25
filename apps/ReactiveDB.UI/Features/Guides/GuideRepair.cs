// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Something that a query needs and that the user can create, or create again, with one button.</summary>
/// <param name="Title">What the script does, shown while it runs.</param>
/// <param name="Causes">Failures that it ends.</param>
/// <param name="Sql">Script that creates it.</param>
internal sealed record GuideRepair(string Title, IReadOnlyList<GuideCause> Causes, string Sql)
{
    /// <summary>Finds what a query needs.</summary>
    /// <param name="message">Message with which it failed, or null.</param>
    /// <returns>The cause, or null when the query succeeded or failed for another reason.</returns>
    internal GuideCause? Find(string? message)
    {
        foreach (var cause in Causes)
        {
            if (message?.Contains(cause.Failure, StringComparison.OrdinalIgnoreCase) is true)
            {
                return cause;
            }
        }

        return null;
    }
}
