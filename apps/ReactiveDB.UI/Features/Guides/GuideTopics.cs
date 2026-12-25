// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Describes the sections of the task catalog.</summary>
internal static class GuideTopics
{
    /// <summary>Names a section.</summary>
    /// <param name="topic">Section.</param>
    /// <returns>Display text.</returns>
    internal static string Name(GuideTopic topic) => topic switch
    {
        GuideTopic.Summaries => "Summaries",
        GuideTopic.Comparisons => "Comparisons",
        GuideTopic.Dates => "Dates and times",
        GuideTopic.Texts => "Texts and documents",
        GuideTopic.Places => "Places and similarity",
        GuideTopic.Structure => "Relations between rows",
        _ => "Changes",
    };

    /// <summary>Selects the picture of a section.</summary>
    /// <param name="topic">Section.</param>
    /// <returns>The picture.</returns>
    internal static Geometry Icon(GuideTopic topic) => topic switch
    {
        GuideTopic.Summaries => Icons.Sequence,
        GuideTopic.Comparisons => Icons.Index,
        GuideTopic.Dates => Icons.Recent,
        GuideTopic.Texts => Icons.Page,
        GuideTopic.Places => Icons.Search,
        GuideTopic.Structure => Icons.ForeignKey,
        _ => Icons.Check,
    };
}
