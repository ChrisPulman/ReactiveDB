// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Sections of the task catalog, in display order.</summary>
internal enum GuideTopic
{
    /// <summary>Totals and distributions.</summary>
    Summaries = 0,

    /// <summary>Totals over ordered rows.</summary>
    Comparisons = 1,

    /// <summary>Calendars and moments.</summary>
    Dates = 2,

    /// <summary>Texts and documents.</summary>
    Texts = 3,

    /// <summary>Places, routes and similarity.</summary>
    Places = 4,

    /// <summary>Relations between rows.</summary>
    Structure = 5,

    /// <summary>Tasks that change rows.</summary>
    Changes = 6,
}
