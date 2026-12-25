// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>One side of a comparison with its columns.</summary>
/// <param name="Input">What the user selected.</param>
/// <param name="Side">Reads the rows in the order of the key.</param>
internal sealed record CompareTable(CompareInput Input, CompareSide Side)
{
    /// <summary>Name that stands for a query until the query takes its place.</summary>
    private const string Placeholder = "compared_rows";

    /// <summary>Gets the reason why the rows cannot be changed, or null.</summary>
    internal string? Refusal
    {
        get
        {
            if (Input.Query is not null)
            {
                return "The rows of a query cannot be changed.";
            }

            if (Input.Pin is not null)
            {
                return "A pinned version cannot be changed.";
            }

            return Input.Session.Editor is null ? $"{Input.Session.Name} cannot be changed." : Side.Table.ReadOnlyReason;
        }
    }

    /// <summary>Reads the definition of a side.</summary>
    /// <param name="input">What the user selected.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Side with its columns.</returns>
    internal static async Task<CompareTable> OpenAsync(CompareInput input, CancellationToken cancellationToken)
    {
        if (input.Query is { } query)
        {
            return new(input, await QueryAsync(input.Label, query, cancellationToken).ConfigureAwait(false));
        }

        var described = await input.Session.DescribeAsync(input.Item!, cancellationToken).ConfigureAwait(false);
        if (input.Pin is { } pin)
        {
            return new(input, CompareSide.FromNamed(input.Label, described, input.Session.Dialect, pin.Snapshot.QuerySql));
        }

        var table = input.Session.Editor?.Prepare(described) ?? described;
        return new(input, CompareSide.For(input.Session, table));
    }

    /// <summary>Describes a query by its first rows.</summary>
    /// <param name="label">Name shown to the user.</param>
    /// <param name="query">Query.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Side.</returns>
    private static async Task<CompareSide> QueryAsync(string label, RowsOffer query, CancellationToken cancellationToken)
    {
        var (session, provider) = (query.Session, TransferSource.ProviderOf(query.Session));
        var rows = await TransferSource.FromQueryAsync(session, query.Name, query.Sql, query.Parameters, cancellationToken).ConfigureAwait(false);
        await using (var reader = rows.ReadAsync(cancellationToken).ConfigureAwait(false).GetAsyncEnumerator())
        {
            // The types are known by now. Closing the reader releases the source.
            _ = await reader.MoveNextAsync();
        }

        var columns = new ColumnModel[rows.Columns.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(rows.Columns[index].Name, TypeMap.For(rows.Columns[index].Format, provider, true));
        }

        var table = new TableModel(new(CatalogKind.View, Placeholder), columns, [], [], [], []);
        return new(label, table, provider, (key, token) => SortedAsync(query, table, key, token));
    }

    /// <summary>Runs a query in the order of a key.</summary>
    /// <param name="query">Query.</param>
    /// <param name="table">Columns of the query.</param>
    /// <param name="key">Columns that identify a row.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<object?[]> SortedAsync(
        RowsOffer query,
        TableModel table,
        IReadOnlyList<ColumnModel> key,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var dialect = query.Session.Dialect;
        var sorted = await OrderedSql.WriteAsync(table, key, dialect, TransferSource.ProviderOf(query.Session), AnyAsync, cancellationToken).ConfigureAwait(false);
        var text = query.Sql.TrimEnd().TrimEnd(';').TrimEnd();

        // A comment at the end of the query would hide the bracket behind it.
        var last = text.AsSpan(text.LastIndexOf('\n') + 1);
        var end = last.Contains("--", StringComparison.Ordinal) || last.Contains('#') ? "\n" : string.Empty;
        var sql = sorted.Replace($" FROM {dialect.Relation(table.Item)} ", $" FROM ({text}{end}) AS {Placeholder} ", StringComparison.Ordinal);
        var names = new ColumnNames();
        var projector = new RowProjector(table.Columns);
        await foreach (var row in TransferSource.ReadAsync(query.Session, sql, query.Parameters, names, cancellationToken).ConfigureAwait(false))
        {
            yield return projector.FromPositional(names.Current, row);
        }

        ValueTask<bool> AnyAsync(string question, CancellationToken token) => TransferSource.ReadAsync(query.Session, question, null, new(), token).AnyAsync(token);
    }
}
