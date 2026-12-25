// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>What a part of the overview shows. Empty members are left out.</summary>
internal sealed record OverviewContent
{
    /// <summary>Gets the facts.</summary>
    internal IReadOnlyList<AdminFact> Facts { get; init; } = [];

    /// <summary>Gets the remarks about the health of the source.</summary>
    internal IReadOnlyList<AdminFinding> Findings { get; init; } = [];

    /// <summary>Gets the first rows of a list, or null.</summary>
    internal AdminTable? Table { get; init; }

    /// <summary>Gets the text shown when there is nothing else.</summary>
    internal string Empty { get; init; } = string.Empty;
}
