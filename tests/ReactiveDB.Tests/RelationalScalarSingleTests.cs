// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks single scalar commands against a recording provider.</summary>
public sealed class RelationalScalarSingleTests
{
    /// <summary>Provider command text.</summary>
    private const string Query = "SELECT scalar values";

    /// <summary>Parameter carrying a typed value.</summary>
    private const string Parameter = "@id";

    /// <summary>Parameter carrying a database null.</summary>
    private const string Optional = "@optional";

    /// <summary>Value bound to the identifier parameter.</summary>
    private const int ParameterValue = 42;

    /// <summary>First field of the first provider row.</summary>
    private const int First = 17;

    /// <summary>Other value in the provider result.</summary>
    private const int Other = 99;

    /// <summary>Number of repeated scalar commands.</summary>
    private const int Calls = 2;

    /// <summary>Repeated database calls use separate connections and return the first field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseCallsBindAndDisposeIndependently()
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = Connection();
            connections.Add(connection);
            return connection;
        });
        var parameters = Parameters();
        var first = await database.ExecuteScalarAsync(Configure, parameters, CancellationToken.None);
        var second = await database.ExecuteScalarAsync(Configure, parameters, CancellationToken.None);

        await CheckValueAsync(first);
        await CheckValueAsync(second);
        await Assert.That(connections.Count).IsEqualTo(Calls);
        await Assert.That(connections[0]).IsNotSameReferenceAs(connections[1]);
        foreach (var connection in connections)
        {
            await Assert.That(connection.Commands.Count).IsEqualTo(1);
            await CheckCommandAsync(connection.Commands[0]);
            await Assert.That(connection.Disposed).IsTrue();
        }
    }

    /// <summary>Repeated session calls share the transaction and release each command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionCallsBindAndDisposeBeforeCommit()
    {
        var connection = Connection();
        var database = new RelationalDatabase(() => connection);
        var parameters = Parameters();
        await database.TransactionAsync(
            async (session, token) =>
            {
                var first = await session.ExecuteScalarAsync(Configure, parameters, token);
                var second = await session.ExecuteScalarAsync(Configure, parameters, token);
                await CheckValueAsync(first);
                await CheckValueAsync(second);
                await Assert.That(connection.Commands.Count).IsEqualTo(Calls);
                foreach (var command in connection.Commands)
                {
                    await CheckCommandAsync(command);
                    await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
                }

                await Assert.That(connection.Disposed).IsFalse();
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Creates a result with multiple rows and fields.</summary>
    /// <returns>Recording provider connection.</returns>
    private static RecordingConnection Connection()
    {
        var table = new DataTable();
        _ = table.Columns.Add("first", typeof(int));
        _ = table.Columns.Add("second", typeof(int));
        _ = table.Rows.Add(First, Other);
        _ = table.Rows.Add(Other, First);
        return new RecordingConnection { Results = table };
    }

    /// <summary>Creates the values bound to each command.</summary>
    /// <returns>Named scalar parameters.</returns>
    private static Dictionary<string, object?> Parameters() => new() { [Parameter] = ParameterValue, [Optional] = null };

    /// <summary>Configures the provider command.</summary>
    /// <param name="command">Command to configure.</param>
    private static void Configure(DbCommand command) => command.CommandText = Query;

    /// <summary>Checks the first provider value and its exact type.</summary>
    /// <param name="result">Scalar result.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckValueAsync(RelationalScalar result)
    {
        await Assert.That(result.HasRow).IsTrue();
        await Assert.That(result.IsNull).IsFalse();
        await Assert.That(result.Value).IsEqualTo(First);
        await Assert.That((int)result.Value!).IsEqualTo(First);
    }

    /// <summary>Checks bound values and command reader cleanup.</summary>
    /// <param name="command">Executed recording command.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckCommandAsync(RecordingCommand command)
    {
        await Assert.That(command.CommandText).IsEqualTo(Query);
        await Assert.That(command.Parameters.Count).IsEqualTo(Calls);
        await Assert.That(command.Parameters[Parameter].Value).IsEqualTo(ParameterValue);
        await Assert.That(command.Parameters[Optional].Value).IsSameReferenceAs(DBNull.Value);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
    }
}
