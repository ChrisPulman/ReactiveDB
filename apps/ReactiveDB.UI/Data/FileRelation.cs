// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Data;

/// <summary>Rows in a file that can be queried. The engine reads some files in place; the application decodes the others.</summary>
/// <param name="Name">Name shown in the explorer.</param>
/// <param name="Detail">Format name.</param>
/// <param name="Source">SQL written after FROM.</param>
/// <param name="Open">Starts a fresh pass over a file that the application decodes, or null when the engine reads it in place.</param>
internal sealed record FileRelation(string Name, string Detail, string Source, Func<CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>? Open)
{
    /// <summary>Column names and observed types, kept after the first discovery.</summary>
    private CatalogItem[]? _columns;

    /// <summary>Gets the text file behind the relation, or null for other formats.</summary>
    internal TextFile? Text { get; init; }

    /// <summary>Gets the files and the part of them that is read.</summary>
    internal required FileOrigin Origin { get; init; }

    /// <summary>Gets the number of rows recorded in the file, or null when it is not known.</summary>
    internal long? Rows { get; init; }

    /// <summary>Gets the explorer entry.</summary>
    internal CatalogItem Item => new(CatalogKind.Table, Name, null, Detail) { Rows = Rows, IsReadOnly = true };

    /// <summary>Creates a relation for a text file.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="detail">Format name.</param>
    /// <param name="text">The file and its options.</param>
    /// <param name="origin">Files behind the relation.</param>
    /// <returns>The relation, which the engine reads in place whenever it can.</returns>
    internal static FileRelation FromText(string name, string detail, TextFile text, FileOrigin origin) => text.IsReadInPlace
        ? new(name, detail, text.Source, null) { Text = text, Origin = origin }
        : new(name, detail, SqlName.Simple(FileCompression.Stem(text.File), "file"), token => TextStream.ReadAsync(text.File, text.Options, token)) { Text = text, Origin = origin };

    /// <summary>Creates a relation that the application decodes. It is shown under its SQL name.</summary>
    /// <param name="name">Simple SQL name.</param>
    /// <param name="detail">Format name.</param>
    /// <param name="origin">Files behind the relation.</param>
    /// <returns>The relation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FileRelation Decoded(string name, string detail, FileOrigin origin) => Decoded(name, name, detail, origin);

    /// <summary>Creates a relation that the application decodes.</summary>
    /// <param name="name">Name shown in the explorer.</param>
    /// <param name="source">Simple SQL name.</param>
    /// <param name="detail">Format name.</param>
    /// <param name="origin">Files behind the relation.</param>
    /// <returns>The relation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FileRelation Decoded(string name, string source, string detail, FileOrigin origin) =>
        new(name, detail, source, token => FileRows.ReadAsync(origin, token)) { Origin = origin };

    /// <summary>Forgets the columns, which happens after a file has changed.</summary>
    /// <returns>The relation without columns.</returns>
    internal FileRelation Fresh() => this with { _columns = null };

    /// <summary>Discovers columns from a bounded sample.</summary>
    /// <param name="snapshot">Database state that runs file functions.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <param name="cancellationToken">Stops sampling.</param>
    /// <returns>Columns in first-seen order.</returns>
    internal async ValueTask<CatalogItem[]> ColumnsAsync(DatabaseSnapshot snapshot, string folder, CancellationToken cancellationToken) =>
        _columns ??= Open is null
            ? await DescribeAsync(snapshot, folder, cancellationToken).ConfigureAwait(false)
            : await SampleAsync(Text is null ? Open(cancellationToken) : TextStream.ReadAsync(Text.File, Tolerant(Text).Options, cancellationToken), cancellationToken).ConfigureAwait(false);

    /// <summary>Runs one SELECT against a fresh pass over a file that the application decodes.</summary>
    /// <param name="sql">Single-source query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Projected rows.</returns>
    internal async ValueTask<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> QueryAsync(string sql, CancellationToken cancellationToken)
    {
        var columns = _columns ??= await SampleAsync(Open!(cancellationToken), cancellationToken).ConfigureAwait(false);
        var accessors = NativeWords.Map<Func<IReadOnlyDictionary<string, object?>, object?>>();
        foreach (var column in columns)
        {
            var key = column.Name;
            accessors.Add(key, row => row.TryGetValue(key, out var value) ? RowShape.Normalize(value) : null);
        }

        return Open!(cancellationToken).QuerySql(sql, accessors, cancellationToken);
    }

    /// <summary>Leaves out lines that do not fit, because the other lines still tell the columns. Reading the rows reports these lines.</summary>
    /// <param name="text">Text file.</param>
    /// <returns>The file with other options.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextFile Tolerant(TextFile text) => text with { Options = text.Options with { IgnoreBadRows = true } };

    /// <summary>Asks the engine for the columns of a file that it reads.</summary>
    /// <param name="snapshot">Database state that runs file functions.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Columns.</returns>
    private async ValueTask<CatalogItem[]> DescribeAsync(DatabaseSnapshot snapshot, string folder, CancellationToken cancellationToken)
    {
        var columns = new List<CatalogItem>();
        await foreach (var row in FileQuery.RunAsync(snapshot, $"DESCRIBE SELECT * FROM {(Text is null ? Source : Tolerant(Text).Source)}", folder, cancellationToken).ConfigureAwait(false))
        {
            columns.Add(new(CatalogKind.Column, CellText.Format(row["column_name"]), null, CellText.Format(row["column_type"])) { Owner = Name });
        }

        return [.. columns];
    }

    /// <summary>Reads the first rows and remembers the names and types that occur in them.</summary>
    /// <param name="rows">Fresh pass over the file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Columns in first-seen order.</returns>
    private async ValueTask<CatalogItem[]> SampleAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, CancellationToken cancellationToken)
    {
        var types = new OrderedDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        await foreach (var row in rows.Take(RowShape.SampleRows).WithCancellation(cancellationToken).ConfigureAwait(false))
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
            columns[index] = new(CatalogKind.Column, name, null, type) { Owner = Name };
        }

        return columns;
    }
}
