// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks live SQLite foreign key catalog access.</summary>
public sealed class SqliteAccessLiveReferenceTests
{
    /// <summary>Foreign key target column name.</summary>
    private const string TargetColumn = "table";

    /// <summary>Foreign key target table value.</summary>
    private const string TargetTable = "parent";

    /// <summary>Streams rows and binds literal names to the foreign key catalog query.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ForeignKeysBindLiteralNames()
    {
        const string table = "odd'\".child";
        const string schema = "odd'\".schema";
        var results = new DataTable();
        _ = results.Columns.Add(TargetColumn, typeof(string));
        _ = results.Rows.Add(TargetTable);
        var connection = new RecordingConnection { Results = results };
        var database = SqliteLive.Connect(() => connection);

        var rows = await SqliteLive.ForeignKeysAsync(database, table, schema, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][TargetColumn]).IsEqualTo(TargetTable);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(
            "SELECT id, seq, \"table\", \"from\", \"to\", on_update, on_delete, \"match\" FROM temp.pragma_foreign_key_list(@table, @schema) ORDER BY id, seq");
        const int parameterCount = 2;
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        await Assert.That(command.Parameters["@table"].Value).IsEqualTo(table);
        await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(schema);
    }
}
