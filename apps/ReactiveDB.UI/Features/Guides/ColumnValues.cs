// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Reads the values that forms offer for a column.</summary>
internal static class ColumnValues
{
    /// <summary>Longest value that is offered.</summary>
    private const int MaximumLength = 200;

    /// <summary>Reads the first different values in order.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="column">Column name.</param>
    /// <param name="limit">Largest number of values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices without missing and very long values.</returns>
    internal static async Task<IReadOnlyList<FormChoice>> ReadAsync(GuideSource source, TableModel table, string column, int limit, CancellationToken cancellationToken)
    {
        const string alias = "t";
        const string label = "v";
        var question = new Question([new(alias, table.Item.Name, table.Item.Schema, table.Item.Database)])
        {
            Fields = [new(label) { Column = new(alias, column) }],
            Filters = [new(FilterOperator.IsNotEmpty, []) { Column = new(alias, column) }],
            Sorts = [new(label, false)],
            IsDistinct = true,
            Limit = limit,
        };
        var sql = QuestionSql.Write(source, question, new Dictionary<string, TableModel>(StringComparer.Ordinal) { [alias] = table });
        return await ListAsync(source.Session, sql, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the first column of a query.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query that returns few rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices without missing and very long values.</returns>
    internal static async Task<List<FormChoice>> ListAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>();
        if (result.Rows is not { } rows)
        {
            return choices;
        }

        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var text = CellText.Format(row[0]);
            if (text.Length is > 0 and <= MaximumLength)
            {
                choices.Add(new(text));
            }
        }

        return choices;
    }
}
