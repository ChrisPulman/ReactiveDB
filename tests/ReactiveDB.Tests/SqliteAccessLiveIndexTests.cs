// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite live index metadata queries and literal parameter binding.</summary>
public sealed class SqliteAccessLiveIndexTests
{
    /// <summary>Fixture output column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Verifies the query, bindings and streamed rows for both index metadata operations.</summary>
    /// <param name="columns">Whether to query index columns instead of table indexes.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IndexCatalogBindsLiteralNames(bool columns)
    {
        const string name = "odd'\".index];--";
        const string schema = "attached'\".schema";
        const string value = "recorded";
        var results = new DataTable();
        _ = results.Columns.Add(ValueColumn, typeof(string));
        _ = results.Rows.Add(value);
        var connection = new RecordingConnection { Results = results };
        var database = SqliteLive.Connect(() => connection);

        var rows = await (columns
            ? SqliteLive.IndexColumnsAsync(database, name, schema, CancellationToken.None)
            : SqliteLive.IndexesAsync(database, name, schema, CancellationToken.None)).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(value);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        var sql = columns
            ? "SELECT seqno, cid, name, \"desc\", coll, \"key\" FROM temp.pragma_index_xinfo(@index, @schema) ORDER BY seqno"
            : "SELECT seq, name, \"unique\", origin, partial FROM temp.pragma_index_list(@table, @schema) ORDER BY seq";
        await Assert.That(command.CommandText).IsEqualTo(sql);
        const int parameterCount = 2;
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters[columns ? "@index" : "@table"].Value).IsEqualTo(name);
        await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(schema);
    }
}
