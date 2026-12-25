// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Questions about one part of a table and what the answers change.</summary>
/// <param name="Title">Title of the dialog.</param>
/// <param name="Action">Text of the button that accepts the answers.</param>
/// <param name="Fields">Questions.</param>
/// <param name="Apply">Creates the changed table.</param>
internal sealed record PartForm(string Title, string Action, IReadOnlyList<FormField> Fields, Func<TableModel, FormValues, TableModel> Apply)
{
    /// <summary>Gets an explanation above the questions.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the dialog is wide.</summary>
    internal bool IsWide { get; init; }

    /// <summary>Creates the dialog without SQL, for a table that is being designed.</summary>
    /// <returns>The description of the dialog.</returns>
    internal FormSpec ToSpec() => new(Title, Action, Fields) { Text = Text, IsWide = IsWide };
}
