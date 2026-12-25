// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Chooses the names of copied indexes, because most databases share these names between all tables, but not all of them do.</summary>
/// <param name="hasOthers">Whether the destination already has tables, whose indexes are not known.</param>
internal sealed class IndexNames(bool hasOthers)
{
    /// <summary>Names that are taken.</summary>
    private readonly HashSet<string> _used = NativeWords.Set();

    /// <summary>Marks the names of the indexes of a table as taken.</summary>
    /// <param name="table">Table.</param>
    internal void Reserve(TableModel table)
    {
        foreach (var index in table.Indexes)
        {
            _ = _used.Add(index.Name);
        }
    }

    /// <summary>Keeps the name of an index, or forms one from its table and columns when another table can use it.</summary>
    /// <param name="name">Name in the source.</param>
    /// <param name="table">Name of the new table.</param>
    /// <param name="columns">Columns and expressions of the index.</param>
    /// <returns>Name that is still free.</returns>
    internal string Choose(string name, string table, IReadOnlyList<string> columns)
    {
        var isFree = !_used.Contains(name) && (!hasOthers || name.Contains(table, StringComparison.OrdinalIgnoreCase));
        return UniqueNames.Add(_used, SqlName.Simple(isFree ? name : $"{table}_{string.Join('_', columns)}", table), SqlName.MaximumLength);
    }
}
