// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Stands in for a server: keeps the statements of a catalog, checks that their markers have values and answers the queries that lead to others.</summary>
/// <param name="database">Name of another database on the server.</param>
internal sealed class RecordingQuery(string database)
{
    /// <summary>Letters and digits of a marker.</summary>
    private static readonly System.Buffers.SearchValues<char> Characters = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789");

    /// <summary>Gets the statements in the order in which they were sent.</summary>
    internal List<string> Statements { get; } = [];

    /// <summary>Gets the markers without a value.</summary>
    internal List<string> Missing { get; } = [];

    /// <summary>Records a statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="parameters">Values by marker, or null.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Catalog rows.</returns>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> RunAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Statements.Add(sql);
        for (var start = sql.IndexOf('@', StringComparison.Ordinal); start >= 0; start = sql.IndexOf('@', start + 1))
        {
            var length = sql.AsSpan(start + 1).IndexOfAnyExcept(Characters);
            var marker = length < 0 ? sql[start..] : sql.Substring(start, length + 1);
            if (parameters?.ContainsKey(marker) is not true)
            {
                Missing.Add($"{marker}: {sql}");
            }
        }

        return Answer(sql).ToAsyncEnumerable();
    }

    /// <summary>Answers the queries for other databases and for the numbers of sequences and functions.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Catalog rows.</returns>
    private IReadOnlyDictionary<string, object?>[] Answer(string sql)
    {
        if (sql.Contains("sys.databases", StringComparison.Ordinal))
        {
            return [new Dictionary<string, object?> { ["name"] = database }];
        }

        return sql.Contains("AS sequences", StringComparison.Ordinal) ? [new Dictionary<string, object?> { ["sequences"] = 1, ["routines"] = 1 }] : [];
    }
}
