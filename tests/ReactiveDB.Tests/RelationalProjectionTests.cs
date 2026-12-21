// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks typed streaming projections and their owned provider resources.</summary>
public sealed class RelationalProjectionTests
{
    /// <summary>The provider command text.</summary>
    private const string Query = "SELECT Name, Value FROM items WHERE Value >= @minimum OR Value IS NULL";

    /// <summary>The bound parameter name.</summary>
    private const string Parameter = "@minimum";

    /// <summary>The typed bound value.</summary>
    private const int Minimum = 42;

    /// <summary>The second row's value.</summary>
    private const int SecondValue = 43;

    /// <summary>Maps typed columns and binds values while keeping the reader alive until completion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedProjectionBindsAndStreams()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        var parameters = new Dictionary<string, object?> { [Parameter] = Minimum, ["@optional"] = null };
        var stream = database.QueryAsync(static command => command.CommandText = Query, parameters, Project, CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await using var iterator = stream.GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current).IsEqualTo(("first", (int?)null));
        await Assert.That(connection.Disposed).IsFalse();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsFalse();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current).IsEqualTo(("second", (int?)SecondValue));
        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(Query);
        await Assert.That(command.Parameters[Parameter].Value).IsEqualTo(Minimum);
        await Assert.That(command.Parameters["@optional"].Value).IsSameReferenceAs(DBNull.Value);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Disposing a partially consumed stream closes the reader, command and connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalReleasesResources()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        var iterator = database.QueryAsync(static command => command.CommandText = Query, null, Project, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(connection.Disposed).IsFalse();
        await iterator.DisposeAsync();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Projection failures propagate and release all owned provider resources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionFailureReleasesResources()
    {
        var failure = new DataException("projection");
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        var stream = database.QueryAsync<int>(static command => command.CommandText = Query, null, _ => throw failure, CancellationToken.None);
        var thrown = await Assert.That(async () => await stream.ToArrayAsync()).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Provider execution failures propagate while disposing the command and connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProviderFailureReleasesResources()
    {
        var failure = new DataException("execute");
        var connection = new RecordingConnection { ExecuteFailure = failure };
        var database = new RelationalDatabase(() => connection);
        var stream = database.QueryAsync(static command => command.CommandText = Query, null, Project, CancellationToken.None);
        var thrown = await Assert.That(async () => await stream.ToArrayAsync()).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Missing delegates are rejected before the connection factory is invoked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullDelegates()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return CreateRows();
        });
        Action<DbCommand> configure = static command => command.CommandText = Query;
        await Assert.That(() => database.QueryAsync(null!, null, static _ => 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => database.QueryAsync<int>(configure, null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Cancellation before enumeration prevents connection acquisition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledQueryDoesNotAcquireConnection()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return CreateRows();
        });
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var stream = database.QueryAsync(static command => command.CommandText = Query, null, Project, source.Token);
        await Assert.That(async () => await stream.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Maps the provider record to a detached tuple.</summary>
    /// <param name="record">Current provider row.</param>
    /// <returns>Typed name and nullable value.</returns>
    private static (string Name, int? Value) Project(IDataRecord record) =>
        (record.GetString(0), record.IsDBNull(1) ? null : record.GetInt32(1));

    /// <summary>Creates a recording connection with two typed rows.</summary>
    /// <returns>The owned connection.</returns>
    private static RecordingConnection CreateRows()
    {
        var table = new DataTable();
        _ = table.Columns.Add("Name", typeof(string));
        _ = table.Columns.Add("Value", typeof(int));
        _ = table.Rows.Add("first", DBNull.Value);
        _ = table.Rows.Add("second", SecondValue);
        return new RecordingConnection { Results = table };
    }
}
