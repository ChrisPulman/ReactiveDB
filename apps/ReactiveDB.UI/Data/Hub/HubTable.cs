// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>A table of an open source that the combined sources offer under a friendly name.</summary>
/// <param name="name">Name in queries.</param>
/// <param name="source">Source that owns the table.</param>
/// <param name="origin">Definition in that source.</param>
internal sealed class HubTable(string name, IDataSession source, TableModel origin)
{
    /// <summary>Rows read since the table was added.</summary>
    private long _total;

    /// <summary>Rows read by the latest script that used the table.</summary>
    private long _latest;

    /// <summary>Gets the name in queries.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the source that owns the table.</summary>
    internal IDataSession Source { get; } = source;

    /// <summary>Gets the definition in that source.</summary>
    internal TableModel Origin { get; } = origin;

    /// <summary>Gets the columns in queries.</summary>
    internal IReadOnlyList<HubColumn> Columns { get; } = HubColumn.Create(origin.Columns, source.Dialect == SqlDialects.MySql);

    /// <summary>Gets or sets the name under which its ReactiveDB database is attached, or null when its rows are read from the source.</summary>
    internal string? Attachment { get; set; }

    /// <summary>Gets the catalog entry.</summary>
    internal CatalogItem Item => new(CatalogKind.Table, Name, NativeNames.DefaultSchema, $"from {Source.Name}") { Rows = Origin.Rows, IsReadOnly = true };

    /// <summary>Gets the rows read since the table was added.</summary>
    internal long TotalRows => Volatile.Read(ref _total);

    /// <summary>Gets the rows read by the latest script that used the table.</summary>
    internal long LatestRows => Volatile.Read(ref _latest);

    /// <summary>Gets the full name in its own source.</summary>
    internal string OriginName => Origin.Item.Schema is { Length: > 0 } schema && Source is not FileSession ? $"{schema}.{Origin.Item.Name}" : Origin.Item.Name;

    /// <summary>Gets the definition of a column in queries.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Its name and type.</returns>
    internal ColumnModel Model(HubColumn column) => new(column.Name, Attachment is null ? column.Type : column.Origin.Type, column.Origin.Required, Original: column.Name);

    /// <summary>Records the rows that a script has read.</summary>
    /// <param name="rows">Rows read.</param>
    internal void Record(long rows)
    {
        Volatile.Write(ref _latest, rows);
        _ = Interlocked.Add(ref _total, rows);
    }

    /// <summary>Finds a column by its name in queries.</summary>
    /// <param name="column">Name in queries.</param>
    /// <returns>The column, or null.</returns>
    internal HubColumn? Column(string column)
    {
        foreach (var candidate in Columns)
        {
            if (candidate.Name.Equals(column, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }
}
