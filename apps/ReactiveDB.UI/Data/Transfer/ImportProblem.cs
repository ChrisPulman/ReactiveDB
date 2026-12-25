// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A row that does not fit the destination.</summary>
/// <param name="Row">Number of the row in the source, starting at one.</param>
/// <param name="Column">Source column, or an empty string when the whole row is damaged.</param>
/// <param name="Value">Value in the source.</param>
/// <param name="Reason">Explanation.</param>
internal sealed record ImportProblem(long Row, string Column, string Value, string Reason)
{
    /// <summary>Gets a sentence for the user.</summary>
    internal string Text => (Column, Value) switch
    {
        ({ Length: 0 }, _) => $"Row {Row:N0}: {Reason}",
        (_, { Length: 0 }) => $"Row {Row:N0}, column '{Column}': {Reason}",
        _ => $"Row {Row:N0}, column '{Column}', value \"{Value}\": {Reason}",
    };
}
