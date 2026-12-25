// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Applies the rules of the columns of one table to edited rows.</summary>
internal sealed class EditColumns
{
    /// <summary>Relational adapter, or null for ReactiveDB.</summary>
    private readonly ProviderDialect? _provider;

    /// <summary>Rules for typed text.</summary>
    private readonly ColumnFormat[] _formats;

    /// <summary>Positions of the key columns.</summary>
    private readonly int[] _key;

    /// <summary>Initializes a new instance of the <see cref="EditColumns"/> class.</summary>
    /// <param name="table">Table prepared by a row editor.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <exception cref="InvalidOperationException">The table cannot be edited.</exception>
    internal EditColumns(TableModel table, ProviderDialect? provider)
    {
        if (table.ReadOnlyReason is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        Table = table;
        _provider = provider;
        _formats = Array.ConvertAll([.. table.Columns], column => ColumnFormats.For(provider, column));
        _key = ChangePlan.KeyOrdinals(table, ChangePlan.Ordinals(table));
    }

    /// <summary>Gets the table.</summary>
    internal TableModel Table { get; }

    /// <summary>Gets the key of a stored row.</summary>
    /// <param name="row">Row as it was read.</param>
    /// <returns>The key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal RowKey KeyOf(object?[] row) => RowKey.Of(row, _key);

    /// <summary>Creates a row whose values are the defaults of the table.</summary>
    /// <param name="index">Position of the row.</param>
    /// <returns>The new row.</returns>
    internal RowEdit Create(int index)
    {
        var values = new object?[Table.Columns.Count];
        for (var column = 0; column < values.Length; column++)
        {
            values[column] = IsAssigned(column) ? DefaultValue.Instance : null;
        }

        return new(index, new([]), null, values);
    }

    /// <summary>Creates a row with the values of another one, except for values that the source assigns and keys that must be new.</summary>
    /// <param name="index">Position of the row.</param>
    /// <param name="values">Values to copy.</param>
    /// <returns>The new row.</returns>
    internal RowEdit Copy(int index, object?[] values)
    {
        var row = Create(index);
        for (var column = 0; column < row.Current.Length; column++)
        {
            var model = Table.Columns[column];
            if (!model.IsIdentity && model.Computed is null && Array.IndexOf(_key, column) < 0)
            {
                row.Current[column] = ValueComparer.At(values, column);
            }
        }

        return row;
    }

    /// <summary>Explains why a value cannot be changed.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>The reason, or null when it can.</returns>
    internal string? Refusal(int column) => Table.Columns[column].Computed is null ? null : $"The source computes '{Table.Columns[column].Name}', so it cannot be changed.";

    /// <summary>Gets the text to edit.</summary>
    /// <param name="edit">Row.</param>
    /// <param name="column">Column position.</param>
    /// <returns>Text that is converted back to the same value.</returns>
    internal string Text(RowEdit edit, int column) => edit.Current[column] switch
    {
        DefaultValue => string.Empty,
        RejectedText text => text.ToString(),
        var value => ValueText.For(value, _formats[column]),
    };

    /// <summary>Replaces a value with typed text.</summary>
    /// <param name="edit">Row.</param>
    /// <param name="column">Column position.</param>
    /// <param name="text">Typed text. Empty text means a missing value, except in a text column.</param>
    /// <returns>The row with the value, or with the text when it is not a value of the column.</returns>
    internal RowEdit Type(RowEdit edit, int column, string text)
    {
        if (text.Length == 0 && _formats[column].Kind is not (ValueKind.Text or ValueKind.Untyped or ValueKind.Converted))
        {
            return Assign(edit, column, null);
        }

        var parsed = ValueParser.Parse(text, _formats[column], edit.Original is null ? null : ValueComparer.At(edit.Original, column));
        return edit.With(column, parsed.Error is { } error ? new RejectedText(text, error) : parsed.Value);
    }

    /// <summary>Replaces a value with a cell of a spreadsheet, where an empty cell means a missing value.</summary>
    /// <param name="edit">Row.</param>
    /// <param name="column">Column position.</param>
    /// <param name="text">Cell text.</param>
    /// <returns>The row with the value or the text.</returns>
    internal RowEdit Paste(RowEdit edit, int column, string text) =>
        text.Length == 0 && !Table.Columns[column].Required ? Assign(edit, column, null) : Type(edit, column, text);

    /// <summary>Replaces a value.</summary>
    /// <param name="edit">Row.</param>
    /// <param name="column">Column position.</param>
    /// <param name="value">Typed value, null, or <see cref="DefaultValue"/>.</param>
    /// <returns>The row with the value. A missing value in a required column is marked as wrong.</returns>
    internal RowEdit Assign(RowEdit edit, int column, object? value)
    {
        var plain = value is DefaultValue && !IsAssigned(column) ? null : value;
        return edit.With(column, plain is null && Table.Columns[column].Required ? new RejectedText(string.Empty, Needed(column)) : plain);
    }

    /// <summary>Finds the first value that cannot be saved.</summary>
    /// <param name="edit">Row.</param>
    /// <returns>The column and the reason, or null when the row can be saved.</returns>
    internal (int Column, string Message)? Problem(RowEdit edit)
    {
        for (var column = 0; column < edit.Current.Length && !edit.IsDeleted; column++)
        {
            if (edit.Current[column] is RejectedText rejected)
            {
                return (column, rejected.Error);
            }

            if (edit.Original is null && edit.Current[column] is null && Table.Columns[column].Required)
            {
                return (column, Needed(column));
            }
        }

        return null;
    }

    /// <summary>Lists the values that a column accepts.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Texts to choose from, or an empty list when any value is possible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlyList<string> Choices(int column) => ValueChoices.For(Table, column, _formats[column]);

    /// <summary>Explains a missing value.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>The message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Needed(int column) => ConstraintText.Required(Table.Columns[column].Name).Message;

    /// <summary>Reports whether the source supplies a value when none is given.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Whether the column has a default, a number or an expression.</returns>
    private bool IsAssigned(int column)
    {
        var model = Table.Columns[column];

        // SQLite numbers rows itself when their only key column has exactly this type.
        return model.Default is not null || model.IsIdentity || model.Computed is not null
            || (ReferenceEquals(_provider, ProviderDialect.Sqlite) && _key is [var key] && key == column && model.Type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase));
    }
}
