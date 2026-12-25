// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks execution of SQL supplied as text.</summary>
public sealed class RelationalSqlTextTests
{
    /// <summary>Command text passed through unchanged.</summary>
    private const string Sql = "SELECT Value FROM items WHERE Value = @value";

    /// <summary>Bound parameter name.</summary>
    private const string Parameter = "@value";

    /// <summary>Bound and returned value.</summary>
    private const int Value = 42;

    /// <summary>Queries bind values, project records and release their connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueriesText()
    {
        var table = new DataTable();
        _ = table.Columns.Add(nameof(Value), typeof(int));
        _ = table.Rows.Add(Value);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        var parameters = new Dictionary<string, object?> { [Parameter] = Value };
        var values = await database.QuerySqlAsync(Sql, parameters, static record => record.GetInt32(0), CancellationToken.None).ToArrayAsync();
        await Assert.That(values).IsEquivalentTo([Value]);
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo(Sql);
        await Assert.That(connection.Commands[0].Parameters[Parameter].Value).IsEqualTo(Value);
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>An abandoned query is canceled before its reader closes, and a completed query is not.</summary>
    /// <param name="abandon">Whether to stop after the first row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancelsAbandonedQueries(bool abandon)
    {
        var table = new DataTable();
        _ = table.Columns.Add(nameof(Value), typeof(int));
        _ = table.Rows.Add(Value);
        var projected = new RecordingConnection { Results = table };
        await foreach (var value in new RelationalDatabase(() => projected).QuerySqlAsync(Sql, null, static record => record.GetInt32(0), CancellationToken.None))
        {
            await Assert.That(value).IsEqualTo(Value);
            if (abandon)
            {
                break;
            }
        }

        var detached = new RecordingConnection { Results = table };
        await foreach (var row in new RelationalDatabase(() => detached).QueryAsync(static command => command.CommandText = Sql, null, CancellationToken.None))
        {
            await Assert.That(row.Count).IsEqualTo(1);
            if (abandon)
            {
                break;
            }
        }

        await Assert.That(projected.Events.Contains(nameof(DbCommand.Cancel))).IsEqualTo(abandon);
        await Assert.That(detached.Events.Contains(nameof(DbCommand.Cancel))).IsEqualTo(abandon);
    }

    /// <summary>Commands bind values, return the provider count and release their connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExecutesText()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var parameters = new Dictionary<string, object?> { [Parameter] = null };
        await Assert.That(await database.ExecuteSqlAsync(Sql, parameters, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo(Sql);
        await Assert.That(connection.Commands[0].Parameters[Parameter].Value).IsSameReferenceAs(DBNull.Value);
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Invalid arguments and earlier cancellation never acquire a connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidInputBeforeConnecting()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return new RecordingConnection();
        });
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => database.ExecuteSqlAsync(" ", null, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => database.ExecuteSqlAsync(Sql, null, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => database.QuerySqlAsync(" ", null, static record => record.FieldCount, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => database.QuerySqlAsync<int>(Sql, null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(acquired).IsFalse();
    }
}
