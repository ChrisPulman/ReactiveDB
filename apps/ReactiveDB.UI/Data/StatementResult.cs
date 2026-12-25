// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>The outcome of one statement in a script.</summary>
/// <param name="Sql">Statement text, or the whole script when the source runs it as one unit.</param>
/// <param name="Rows">Lazy rows, or null for a command. Finish or abandon them before requesting the next result.</param>
/// <param name="Affected">Rows changed by a command.</param>
/// <param name="Message">Text reported by the source, or null.</param>
internal sealed record StatementResult(string Sql, ResultSet? Rows, long Affected, string? Message = null)
{
    /// <summary>Gets a value indicating whether the text belongs to the outcome before. Some servers send it only after the last row.</summary>
    internal bool IsNote { get; init; }
}
