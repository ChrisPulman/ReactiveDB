// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>The unsaved state of one row. Instances never change.</summary>
/// <param name="Index">Position of the row when it was edited.</param>
/// <param name="Key">Key of the stored row, or an empty key for a new row.</param>
/// <param name="Original">Values as they were read, or null for a new row.</param>
/// <param name="Current">Values to show, which can be <see cref="DefaultValue"/> or <see cref="RejectedText"/>.</param>
internal sealed record RowEdit(int Index, RowKey Key, object?[]? Original, object?[] Current)
{
    /// <summary>Gets a value indicating whether the row will be removed.</summary>
    internal bool IsDeleted { get; init; }

    /// <summary>Gets the reason why the source refused the row, and the column that it named.</summary>
    internal (string? Column, string Message)? Refusal { get; init; }

    /// <summary>Gets a value indicating whether the row was added for the next values that somebody may type.</summary>
    internal bool IsOffered { get; init; }

    /// <summary>Gets a value indicating whether the row was only offered and got no value, so that it is not stored.</summary>
    internal bool IsBlank => IsOffered && Array.TrueForAll(Current, static value => value is null or DefaultValue);

    /// <summary>Gets a value indicating whether the row differs from the stored one.</summary>
    internal bool IsChanged => IsDeleted || Original is null || !ValueComparer.SameRow(Original, Current, Current.Length);

    /// <summary>Gets a value indicating whether a cell keeps text that is not a value.</summary>
    internal bool IsInvalid => !IsDeleted && Array.Exists(Current, static value => value is RejectedText);

    /// <summary>Replaces one value.</summary>
    /// <param name="column">Column position.</param>
    /// <param name="value">New value.</param>
    /// <returns>Another state. The message of the source no longer applies to it.</returns>
    internal RowEdit With(int column, object? value)
    {
        var current = (object?[])Current.Clone();
        current[column] = value;
        return this with { Current = current, Refusal = null };
    }

    /// <summary>Reports whether a value is not saved.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Whether the value differs from the stored one, or was given to a new row.</returns>
    internal bool Changes(int column) => Original is null
        ? Current[column] is not (null or DefaultValue)
        : !ValueComparer.Same(ValueComparer.At(Original, column), Current[column]);

    /// <summary>Converts the state for an editor.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The change with its original values.</returns>
    internal RowChange ToChange(TableModel table)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var column = 0; column < Current.Length && !IsDeleted; column++)
        {
            // An empty cell of a new row is left out, unless it replaces a default.
            var isSet = Original is null ? Current[column] is not DefaultValue && (Current[column] is not null || table.Columns[column].Default is not null) : Changes(column);
            if (isSet)
            {
                values.Add(table.Columns[column].Name, Current[column]);
            }
        }

        var kind = Original is null ? RowChangeKind.Insert : RowChangeKind.Update;
        return new(IsDeleted ? RowChangeKind.Delete : kind, Original, values);
    }
}
