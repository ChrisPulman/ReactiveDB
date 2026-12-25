// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>A column of the source with its destination.</summary>
/// <param name="offered">Destination that was suggested.</param>
/// <param name="example">Value from the source.</param>
/// <param name="types">Types offered for a new table.</param>
internal sealed class MappingEntry(ImportColumn offered, string example, IReadOnlyList<string> types)
{
    /// <summary>Destination that was suggested.</summary>
    private ImportColumn _offered = offered;

    /// <summary>Types offered for a new table.</summary>
    private IReadOnlyList<string> _types = types;

    /// <summary>Gets the name in the source.</summary>
    internal string Source => _offered.Source;

    /// <summary>Gets a value from the source.</summary>
    internal string Example { get; private set; } = example;

    /// <summary>Gets or sets the current state.</summary>
    internal ImportColumn Column { get; set; } = offered;

    /// <summary>Gets or sets the action that shows the current state in the controls of the row.</summary>
    internal Action? Shown { get; set; }

    /// <inheritdoc/>
    public override string ToString() => Source;

    /// <summary>Applies what the user changed here to the suggestion for the same column, after the source was read in another way.</summary>
    /// <param name="offered">New suggestion.</param>
    /// <param name="table">Existing destination, or null for a new table.</param>
    /// <param name="types">Types offered now. A chosen type stays only as long as they are the same.</param>
    /// <returns>The suggestion with the changes of the user.</returns>
    internal ImportColumn Carry(ImportColumn offered, TableModel? table, IReadOnlyList<string> types)
    {
        var result = Column.IsKey == _offered.IsKey ? offered : offered.WithKey(Column.IsKey);
        return table is null ? CarryNew(result, types) : CarryExisting(result, table);
    }

    /// <summary>Takes over the state of another entry for the same column, so that its controls stay.</summary>
    /// <param name="other">Entry with the state.</param>
    internal void Take(MappingEntry other)
    {
        (_offered, _types) = (other._offered, other._types);
        (Example, Column) = (other.Example, other.Column);
    }

    /// <summary>Applies the changes to a column of a new table.</summary>
    /// <param name="offered">New suggestion.</param>
    /// <param name="types">Types offered now.</param>
    /// <returns>The suggestion with the changes of the user.</returns>
    private ImportColumn CarryNew(ImportColumn offered, IReadOnlyList<string> types)
    {
        var isTyped = Column.Type != _offered.WithKey(Column.IsKey).Type && types.SequenceEqual(_types);
        return offered with
        {
            Name = Column.Name == _offered.Name ? offered.Name : Column.Name,
            Type = isTyped ? Column.Type : offered.Type,
            IsIncluded = Column.IsIncluded == _offered.IsIncluded ? offered.IsIncluded : Column.IsIncluded,
        };
    }

    /// <summary>Applies the chosen column of an existing table, if the table still has it.</summary>
    /// <param name="offered">New suggestion.</param>
    /// <param name="table">Destination.</param>
    /// <returns>The suggestion with the changes of the user.</returns>
    private ImportColumn CarryExisting(ImportColumn offered, TableModel table)
    {
        if (Column.Name == _offered.Name && Column.IsIncluded == _offered.IsIncluded)
        {
            return offered;
        }

        var target = table.Column(Column.Name);
        return target is not null || Column.Name.Length == 0
            ? offered with { Name = Column.Name, Type = target?.Type ?? string.Empty, IsIncluded = Column.IsIncluded }
            : offered;
    }
}
