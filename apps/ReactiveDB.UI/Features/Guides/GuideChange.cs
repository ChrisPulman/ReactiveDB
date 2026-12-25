// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>A change of rows or of the structure that a task makes after the user has confirmed it.</summary>
/// <param name="Table">Changed table.</param>
/// <param name="Verb">What the button does, such as "Delete", or the complete text for a change of the structure.</param>
/// <param name="Statements">Statements that run together.</param>
internal sealed record GuideChange(TableModel Table, string Verb, IReadOnlyList<string> Statements)
{
    /// <summary>Gets the statement that creates what the change needs, or an empty string. It runs first, because some sources cannot undo it.</summary>
    internal string Before { get; init; } = string.Empty;

    /// <summary>Gets another table that receives rows, or null.</summary>
    internal TableModel? Receiver { get; init; }

    /// <summary>Gets the query that returns the number of rows that change, or an empty string for a change of the structure.</summary>
    internal string Count { get; init; } = string.Empty;

    /// <summary>Gets what has happened, such as "deleted", which follows the number of rows, or the complete text for a change of the structure.</summary>
    internal string Outcome { get; init; } = "changed";

    /// <summary>Gets an explanation for the question that is asked before the change.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether rows are removed.</summary>
    internal bool IsDanger { get; init; }

    /// <summary>Gets a value indicating whether the statements change the structure, which the undo log cannot restore.</summary>
    internal bool IsDesign => Count.Length == 0;

    /// <summary>Gets the complete script.</summary>
    internal string Sql => $"{(Before.Length == 0 ? string.Empty : $"{Before};\n")}{string.Join(";\n", Statements)};";
}
