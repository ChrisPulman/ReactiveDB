// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Turns the rows that maintenance statements return into text for people.</summary>
internal static class MaintenanceAnswer
{
    /// <summary>Most lines of an answer.</summary>
    private const int MaximumLines = 200;

    /// <summary>Position of the kind of message in <see cref="TableColumns"/>.</summary>
    private const int KindPosition = 2;

    /// <summary>Columns of the answer to merging the write-ahead log of SQLite.</summary>
    private static readonly string[] LogColumns = ["busy", "log", "checkpointed"];

    /// <summary>Columns in which MySQL and MariaDB answer to the maintenance of tables.</summary>
    private static readonly string[] TableColumns = ["Table", "Op", "Msg_type", "Msg_text"];

    /// <summary>Reads an answer.</summary>
    /// <param name="result">Rows of the last statement.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>What the user has to know, or an empty string when the statement had nothing to say.</returns>
    internal static async Task<string> ReadAsync(ResultSet result, CancellationToken cancellationToken)
    {
        var rows = new List<string[]>();
        await foreach (var row in result.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count == MaximumLines)
            {
                rows.Add(["…"]);
                break;
            }

            rows.Add(Array.ConvertAll(row, static value => AdminText.Format(value, AdminFormat.Text)));
        }

        var columns = result.Columns.Current;
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        if (columns.SequenceEqual(LogColumns))
        {
            return rows[0][0] == "0" ? string.Empty : "The file is in use, so its log could not be merged completely. Run this again later.";
        }

        var isPlain = columns.SequenceEqual(TableColumns);
        var lines = rows.ConvertAll(row => isPlain && row.Length == TableColumns.Length ? Describe(row) : string.Join("  ", row));
        if (columns.Length > 1 && !isPlain)
        {
            lines.Insert(0, string.Join("  ", columns));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Writes what MySQL or MariaDB says about a table.</summary>
    /// <param name="row">Table, operation, kind of message and message.</param>
    /// <returns>One line. The kind is only named when it is a problem.</returns>
    private static string Describe(string[] row)
    {
        var (table, kind, message) = (row[0], row[KindPosition], row[^1]);
        return kind is "status" or "note" ? $"{table}: {message}" : $"{table}: {kind}: {message}";
    }
}
