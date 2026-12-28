// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>The private execution scope of one editor. It lets the engine read the tables of other sources.</summary>
/// <param name="hub">Combined sources.</param>
/// <param name="inner">Channel of the engine.</param>
internal sealed class HubChannel(HubSession hub, IQueryChannel inner) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => inner.InTransaction;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var statements = SqlScript.Split(sql);
        var bound = new string[statements.Count];
        var scans = hub.BeginScans();
        var isComplete = false;
        try
        {
            for (var index = 0; index < bound.Length; index++)
            {
                bound[index] = scans.Bind(statements[index], options);
            }

            // Each separator starts a new line because a statement can end with a comment.
            var position = 0;
            await foreach (var result in inner.ExecuteAsync(string.Join("\n;\n", bound), options, cancellationToken).ConfigureAwait(false))
            {
                var isKnown = position < bound.Length && result.Sql == bound[position];
                var rows = result.Rows;
                if (rows is not null && HubGuard.ListsTables(StoredToken.Read(result.Sql), out var hasSources))
                {
                    rows = await ListAsync(rows, hasSources, options.RowLimit, cancellationToken).ConfigureAwait(false);
                }

                yield return result with { Sql = isKnown ? statements[position] : result.Sql, Rows = rows is null ? null : scans.Follow(rows) };
                position++;
            }

            isComplete = true;
        }
        finally
        {
            if (isComplete)
            {
                scans.Complete();
            }
            else
            {
                scans.End();
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => inner.DisposeAsync();

    /// <summary>Finds attached catalogs that implement the selected hub aliases.</summary>
    /// <param name="tables">Selected hub tables.</param>
    /// <returns>Internal attachment names.</returns>
    private static HashSet<string> InternalAttachments(IReadOnlyList<HubTable> tables)
    {
        var attachments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            if (table.Attachment is { } attachment)
            {
                _ = attachments.Add(attachment);
            }
        }

        return attachments;
    }

    /// <summary>Returns the desktop listing with one extra row when the caller limits it.</summary>
    /// <param name="tables">Sorted table names and their sources.</param>
    /// <param name="hasSources">Whether to include source names.</param>
    /// <param name="rowLimit">Maximum rows the caller will keep, or zero for all.</param>
    /// <returns>Rows and column names.</returns>
    private static ResultSet CreateListing(SortedDictionary<string, string> tables, bool hasSources, int rowLimit)
    {
        var columns = new ColumnNames();
        columns.Set(hasSources ? ["name", "source"] : ["name"]);
        var count = rowLimit is > 0 and < int.MaxValue ? Math.Min(rowLimit + 1, tables.Count) : tables.Count;
        var rows = new object?[count][];
        var index = 0;
        foreach (var (name, source) in tables)
        {
            rows[index] = hasSources ? [name, source] : [name];
            index++;
            if (index == count)
            {
                break;
            }
        }

        return new(columns, rows.ToAsyncEnumerable());
    }

    /// <summary>Merges active engine catalog results with the selected external tables.</summary>
    /// <param name="result">Engine listing from this editor's connection.</param>
    /// <param name="hasSources">Whether to include source names.</param>
    /// <param name="rowLimit">Maximum rows the caller will keep, or zero for all.</param>
    /// <param name="cancellationToken">Stops reading metadata.</param>
    /// <returns>The desktop listing, ordered by name.</returns>
    private async ValueTask<ResultSet> ListAsync(ResultSet result, bool hasSources, int rowLimit, CancellationToken cancellationToken)
    {
        var external = hub.Tables;
        var attachments = InternalAttachments(external);
        var tables = new SortedDictionary<string, string>(StringComparer.Ordinal);
        await foreach (var row in result.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var fields = result.Columns.Current;
            var databaseIndex = Array.IndexOf(fields, "database");
            if (databaseIndex >= 0 && row[databaseIndex] is string database && attachments.Contains(database))
            {
                // These attachments implement selected hub aliases; their original names are not hub tables.
                continue;
            }

            var index = Array.IndexOf(fields, "name");
            if (index >= 0 && row[index] is string name)
            {
                tables[name] = hub.Name;
            }
        }

        foreach (var table in external)
        {
            tables[table.Name] = table.Source.Name;
        }

        return CreateListing(tables, hasSources, rowLimit);
    }
}
