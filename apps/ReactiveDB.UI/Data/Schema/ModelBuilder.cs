// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Combines the rows of a few catalog queries into table definitions.</summary>
/// <param name="progress">Receives the number of rows read so far, or null.</param>
internal sealed class ModelBuilder(IProgress<long>? progress)
{
    /// <summary>Rows between two progress reports.</summary>
    private const int ReportRows = 1000;

    /// <summary>Tables in the order in which they were found.</summary>
    private readonly List<TableDraft> _drafts = [];

    /// <summary>Tables by exact schema and name.</summary>
    private readonly Dictionary<(string? Schema, string Name), TableDraft> _index = [];

    /// <summary>Rows read so far.</summary>
    private long _rows;

    /// <summary>Gets the tables found so far.</summary>
    internal IReadOnlyList<TableDraft> Drafts => _drafts;

    /// <summary>Gets or sets the function that quotes names in constraints, or null when the source writes them itself.</summary>
    internal Func<string, string>? Quote { get; set; }

    /// <summary>Adds a table, or finds it when it is already known.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <returns>The table.</returns>
    internal TableDraft Add(CatalogItem item)
    {
        if (_index.TryGetValue((item.Schema, item.Name), out var known))
        {
            return known;
        }

        var draft = new TableDraft(item);
        _drafts.Add(draft);
        _index.Add((item.Schema, item.Name), draft);
        return draft;
    }

    /// <summary>Finds a table.</summary>
    /// <param name="schema">Exact schema, or null when the source has none.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>The table, or null when it was not requested or is hidden.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal TableDraft? Find(string? schema, string name) => _index.GetValueOrDefault((schema, name));

    /// <summary>Counts a catalog row and reports progress from time to time.</summary>
    internal void Count()
    {
        _rows++;
        if (_rows % ReportRows == 0)
        {
            progress?.Report(_rows);
        }
    }

    /// <summary>Completes every definition.</summary>
    /// <returns>Tables and views ordered by schema and name.</returns>
    internal IReadOnlyList<TableModel> Build()
    {
        var tables = new TableModel[_drafts.Count];
        for (var index = 0; index < tables.Length; index++)
        {
            tables[index] = _drafts[index].Build(Quote);
        }

        Array.Sort(tables, static (left, right) => CatalogOrder.CompareAcrossSchemas(left.Item, right.Item));
        progress?.Report(_rows);
        return tables;
    }
}
