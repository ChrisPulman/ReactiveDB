// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>The text behind a view.</summary>
/// <param name="View">Stored view.</param>
/// <param name="Text">Its query, or the whole statement when it says more than the query.</param>
/// <param name="IsQuery">Whether the text is only the query.</param>
internal sealed record ViewSource(TableModel View, string Text, bool IsQuery)
{
    /// <summary>Reads a view.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">View.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The view with its text.</returns>
    internal static async Task<ViewSource> ReadAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var view = await session.DescribeAsync(item, cancellationToken).ConfigureAwait(false);
        var text = (view.Definition ?? string.Empty).Trim().TrimEnd(';').TrimEnd();
        if (text.Length == 0)
        {
            return new(view, text, true);
        }

        var (options, body) = ViewText.Parse(text);
        var (names, query) = Split(body);
        var isQuery = options.Length == 0
            && query.Length != 0
            && (names.Length == 0 || (session is NativeSession native && await HasOwnNamesAsync(native, view, query, cancellationToken).ConfigureAwait(false)));
        return new(view, isQuery ? query : text, isQuery);
    }

    /// <summary>Splits the text after the name of a view.</summary>
    /// <param name="body">Column names, the word AS and the query.</param>
    /// <returns>The text before AS and the query.</returns>
    private static (string Names, string Query) Split(string body)
    {
        var tokens = new SqlTokens(body);
        return TokenSearch.Reach(ref tokens, "AS") ? (body[..tokens.Start].Trim(), body[tokens.End..].Trim()) : (body, string.Empty);
    }

    /// <summary>Reports whether the columns of a ReactiveDB view have the names that its query gives them. The database lists the names of every view.</summary>
    /// <param name="session">Source.</param>
    /// <param name="view">View.</param>
    /// <param name="query">Its query.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Whether the names can be left out.</returns>
    private static async Task<bool> HasOwnNamesAsync(NativeSession session, TableModel view, string query, CancellationToken cancellationToken)
    {
        var index = 0;
        await foreach (var row in session.Snapshot.QuerySql($"DESCRIBE {query}", cancellationToken).ConfigureAwait(false))
        {
            if (index == view.Columns.Count || CatalogRow.Text(row, "column_name") != view.Columns[index].Name)
            {
                return false;
            }

            index++;
        }

        return index == view.Columns.Count;
    }
}
