// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Creates a recording provider with multiple result sets.</summary>
internal static class RelationalResultsFixture
{
    /// <summary>Text assigned to the recording command.</summary>
    private const string Query = "SELECT multiple results";

    /// <summary>Creates a fresh connection that returns three result sets.</summary>
    /// <returns>A recording connection.</returns>
    internal static RecordingConnection Create() => new() { ReaderFactory = static _ => CreateReader() };

    /// <summary>Configures the recording command.</summary>
    /// <param name="command">Command to configure.</param>
    internal static void Configure(DbCommand command) => command.CommandText = Query;

    /// <summary>Creates two populated result sets separated by an empty set.</summary>
    /// <returns>A reader over the fixture tables.</returns>
    private static DataTableReader CreateReader()
    {
        const int firstValue = 10;
        const int secondValue = 20;
        var first = new DataTable();
        _ = first.Columns.Add("Id", typeof(int));
        _ = first.Rows.Add(firstValue);
        _ = first.Rows.Add(secondValue);

        var empty = new DataTable();
        _ = empty.Columns.Add("Blank", typeof(int));

        var last = new DataTable();
        _ = last.Columns.Add("Name", typeof(string));
        _ = last.Rows.Add("third");
        _ = last.Rows.Add(DBNull.Value);
        return new([first, empty, last]);
    }
}
