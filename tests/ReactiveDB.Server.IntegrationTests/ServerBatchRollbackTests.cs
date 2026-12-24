// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks atomic prepared batches against each supported server provider.</summary>
public sealed class ServerBatchRollbackTests
{
    /// <summary>Identifier inserted before the duplicate-key failure.</summary>
    private const int FirstId = 801;

    /// <summary>Later identifier that must not be inserted after the failure.</summary>
    private const int SecondId = 802;

    /// <summary>Number of bindings through the duplicate-key attempt.</summary>
    private const int FailureAttempt = 2;

    /// <summary>Device parameter maximum length.</summary>
    private const int DeviceLength = 128;

    /// <summary>Identifier parameter name.</summary>
    private const string IdParameter = "@id";

    /// <summary>Device parameter name.</summary>
    private const string DeviceParameter = "@device";

    /// <summary>Device value inserted by this test.</summary>
    private const string Device = "batch rollback";

    /// <summary>Duplicate-key failure rolls back the earlier prepared insert and leaves later input unexecuted.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DuplicateKeyRollsBackEarlierRows()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        try
        {
            await DeleteAsync(database, FirstId);
            await DeleteAsync(database, SecondId);
            int[] attempted = [FirstId, FirstId, SecondId];
            var bound = 0;
            DbException? observed = null;
            try
            {
                _ = await database.ExecuteBatchAsync(
                    Configure,
                    attempted.ToAsyncEnumerable(),
                    (parameters, id) =>
                    {
                        bound++;
                        Bind(parameters, id);
                    },
                    CancellationToken.None);
            }
            catch (DbException error)
            {
                observed = error;
            }

            await Assert.That(observed).IsNotNull();
            await Assert.That(bound).IsEqualTo(FailureAttempt);
            await Assert.That(await CountAsync(database, FirstId)).IsEqualTo(0L);
            await Assert.That(await CountAsync(database, SecondId)).IsEqualTo(0L);

            int[] retry = [FirstId, SecondId];
            var written = await database.ExecuteBatchAsync(Configure, retry.ToAsyncEnumerable(), Bind, CancellationToken.None);
            await Assert.That(written).IsEqualTo((long)retry.Length);
            await Assert.That(await CountAsync(database, FirstId)).IsEqualTo(1L);
            await Assert.That(await CountAsync(database, SecondId)).IsEqualTo(1L);
        }
        finally
        {
            await DeleteAsync(database, FirstId);
            await DeleteAsync(database, SecondId);
        }
    }

    /// <summary>Configures a reusable insert with explicitly typed parameters.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO rx_writes (id, device) VALUES (@id, @device)";
        var id = command.CreateParameter();
        id.ParameterName = IdParameter;
        id.DbType = DbType.Int32;
        id.Value = DBNull.Value;
        _ = command.Parameters.Add(id);
        var device = command.CreateParameter();
        device.ParameterName = DeviceParameter;
        device.DbType = DbType.String;
        device.Size = DeviceLength;
        device.Value = DBNull.Value;
        _ = command.Parameters.Add(device);
    }

    /// <summary>Binds one input to the prepared insert.</summary>
    /// <param name="parameters">Reusable provider parameters.</param>
    /// <param name="id">Input identifier.</param>
    private static void Bind(DbParameterCollection parameters, int id)
    {
        parameters[IdParameter].Value = id;
        parameters[DeviceParameter].Value = Device;
    }

    /// <summary>Deletes one test-owned identifier.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="id">Test-owned identifier.</param>
    /// <returns>The affected row count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<int> DeleteAsync(RelationalDatabase database, int id) =>
        database.ExecuteAsync(
            static command => command.CommandText = "DELETE FROM rx_writes WHERE id = @id",
            new Dictionary<string, object?> { [IdParameter] = id },
            CancellationToken.None);

    /// <summary>Counts rows for one test-owned identifier on a fresh connection.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="id">Test-owned identifier.</param>
    /// <returns>The committed row count.</returns>
    private static async Task<long> CountAsync(RelationalDatabase database, int id)
    {
        var row = await database.QueryAsync(
            static command => command.CommandText = "SELECT COUNT(*) AS n FROM rx_writes WHERE id = @id",
            new Dictionary<string, object?> { [IdParameter] = id },
            CancellationToken.None).SingleAsync();
        return Convert.ToInt64(row["n"], CultureInfo.InvariantCulture);
    }
}
