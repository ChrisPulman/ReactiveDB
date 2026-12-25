// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>What an input for one value accepts and offers.</summary>
/// <param name="Name">Accessible name, usually the column.</param>
/// <param name="Format">Rules of the value.</param>
/// <param name="Choices">Accepted texts, or an empty list when any value is possible.</param>
internal sealed record ValueField(string Name, ColumnFormat Format, IReadOnlyList<string> Choices)
{
    /// <summary>Gets a value indicating whether the value can only be read and copied.</summary>
    internal bool IsReadOnly { get; init; }

    /// <summary>Gets a value indicating whether the input must fit into a cell of a grid.</summary>
    internal bool IsCompact { get; init; }

    /// <summary>Gets a value indicating whether the text can have several lines.</summary>
    internal bool IsMultiLine { get; init; }

    /// <summary>Gets the name of the table whose rows can be chosen, or null.</summary>
    internal string? LookupName { get; init; }

    /// <summary>Gets the action that chooses a row of another table, or null.</summary>
    internal Action? Lookup { get; init; }

    /// <summary>Gets the action that opens a larger editor, or null.</summary>
    internal Action? Expand { get; init; }

    /// <summary>Gets the action that runs after every change by the user, or null.</summary>
    internal Action? Changed { get; init; }

    /// <summary>Describes the values of a column.</summary>
    /// <param name="rows">Rows of the table.</param>
    /// <param name="column">Column of the table.</param>
    /// <param name="lookUp">Chooses a row of the table to which a foreign key refers.</param>
    /// <param name="expand">Opens a value that can be long in a larger editor.</param>
    /// <returns>The field.</returns>
    internal static ValueField For(TableRows rows, int column, Action lookUp, Action expand)
    {
        var name = rows.Table.Columns[column].Name;
        var format = rows.Format(column);
        var choices = rows.Choices(column);
        var key = RelatedRows.KeyOf(rows.Table, name);
        var isText = format.Kind is ValueKind.Text or ValueKind.Json or ValueKind.Nested;
        return new(name, format, choices)
        {
            IsMultiLine = isText && format.Length is 0 or > byte.MaxValue,
            LookupName = key?.Target.Name,
            Lookup = key is null ? null : lookUp,
            Expand = choices.Count == 0 && (isText || format.Kind is ValueKind.Binary) ? expand : null,
        };
    }
}
