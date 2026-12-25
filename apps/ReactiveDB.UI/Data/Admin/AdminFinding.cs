// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A remark about the health of a source and what can be done.</summary>
/// <param name="Level">Importance.</param>
/// <param name="Title">What was found, in a few words.</param>
/// <param name="Text">Consequence and advice.</param>
internal sealed record AdminFinding(FindingLevel Level, string Title, string Text)
{
    /// <summary>Gets the list that shows more, or an empty string.</summary>
    internal string Report { get; init; } = string.Empty;

    /// <summary>Gets the command that helps, or an empty string.</summary>
    internal string Command { get; init; } = string.Empty;
}
