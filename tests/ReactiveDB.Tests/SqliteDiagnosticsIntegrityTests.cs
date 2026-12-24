// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite integrity diagnostic commands through a recording provider.</summary>
public sealed class SqliteDiagnosticsIntegrityTests
{
    /// <summary>Schema name containing SQL punctuation.</summary>
    private const string Schema = "aux'\";--";

    /// <summary>Maximum diagnostic count passed to SQLite.</summary>
    private const int MaximumErrors = 13;

    /// <summary>Diagnostic output column.</summary>
    private const string Message = "message";

    /// <summary>First provider diagnostic.</summary>
    private const string First = "first problem";

    /// <summary>Second provider diagnostic.</summary>
    private const string Second = "second problem";

    /// <summary>Both checks quote the schema and stream every diagnostic row.</summary>
    /// <param name="quick">Whether to run the quick check.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChecksQuoteSchemaAndLimitAndReturnAllMessages(bool quick)
    {
        var table = new DataTable();
        _ = table.Columns.Add(quick ? "quick_check" : "integrity_check", typeof(string));
        _ = table.Rows.Add(First);
        _ = table.Rows.Add(Second);
        var connection = new RecordingConnection { Results = table };
        var acquired = false;
        var database = SqliteLive.Connect(() =>
        {
            acquired = true;
            return connection;
        });
        var query = quick
            ? SqliteLive.QuickCheckAsync(database, Schema, MaximumErrors, CancellationToken.None)
            : SqliteLive.IntegrityCheckAsync(database, Schema, MaximumErrors, CancellationToken.None);
        await Assert.That(acquired).IsFalse();

        var rows = await query.ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][Message]).IsEqualTo(First);
        await Assert.That(rows[1]["MESSAGE"]).IsEqualTo(Second);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        var expected = quick
            ? "PRAGMA \"aux'\"\";--\".quick_check(13)"
            : "PRAGMA \"aux'\"\";--\".integrity_check(13)";
        await Assert.That(command.CommandText).IsEqualTo(expected);
        await Assert.That(command.Parameters.Count).IsEqualTo(0);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
