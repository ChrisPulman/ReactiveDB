// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Rows decoded from a file and queried directly from their stream.</summary>
/// <param name="name">Simple SQL name.</param>
/// <param name="detail">Format name.</param>
/// <param name="open">Starts a fresh pass over the file.</param>
internal sealed class FileRelation(
    string name,
    string detail,
    Func<CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> open)
{
    /// <summary>Column names and observed types, kept after the first discovery.</summary>
    private CatalogItem[]? _columns;

    /// <summary>Gets the simple SQL name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the explorer entry.</summary>
    internal CatalogItem Item { get; } = new(CatalogKind.Table, name, null, detail);

    /// <summary>Creates the same relation under another name.</summary>
    /// <param name="other">Distinct simple name.</param>
    /// <returns>The renamed relation.</returns>
    internal FileRelation Rename(string other) => new(other, detail, open);

    /// <summary>Discovers columns from a bounded sample.</summary>
    /// <param name="cancellationToken">Stops sampling.</param>
    /// <returns>Columns in first-seen order.</returns>
    internal async ValueTask<CatalogItem[]> ColumnsAsync(CancellationToken cancellationToken)
    {
        if (_columns is { } known)
        {
            return known;
        }

        var types = new OrderedDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        await foreach (var row in open(cancellationToken).Take(RowShape.SampleRows).ConfigureAwait(false))
        {
            foreach (var (column, value) in row)
            {
                var type = RowShape.Normalize(value)?.GetType().Name;
                if (!types.TryGetValue(column, out var current) || current is null)
                {
                    types[column] = type;
                }
            }
        }

        var columns = new CatalogItem[types.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            var (name, type) = types.GetAt(index);
            columns[index] = new(CatalogKind.Column, name, null, type);
        }

        return _columns = columns;
    }

    /// <summary>Runs one SELECT against a fresh pass over the file.</summary>
    /// <param name="sql">Single-source query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Projected rows.</returns>
    internal async ValueTask<ResultSet> QueryAsync(string sql, CancellationToken cancellationToken)
    {
        var columns = await ColumnsAsync(cancellationToken).ConfigureAwait(false);
        var accessors = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(columns.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            var key = column.Name;
            accessors.Add(key, row => row.TryGetValue(key, out var value) ? RowShape.Normalize(value) : null);
        }

        return ResultSet.FromNamed(open(cancellationToken).QuerySql(sql, accessors, cancellationToken), cancellationToken);
    }
}
