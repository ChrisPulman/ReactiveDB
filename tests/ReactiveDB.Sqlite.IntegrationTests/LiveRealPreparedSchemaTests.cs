// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks schema changes during a real provider's prepared command lifetime.</summary>
public sealed class LiveRealPreparedSchemaTests
{
    /// <summary>Rebinding a prepared command follows the named column after its storage ordinal changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedQueryRebindsAfterColumnIsReplaced()
    {
        const int Executions = 2;
        const long OriginalValue = 11;
        const long ReplacementValue = 22;
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items (id INTEGER PRIMARY KEY, obsolete INTEGER, target INTEGER, decoy INTEGER); "
            + "INSERT INTO items VALUES (1, 99, 11, 777)");
        var database = LiveRealFixture.Database(anchor);
        DbCommand? prepared = null;
        var configurations = 0;
        var received = new List<(string Name, long Value)>();
        var executed = await database.ExecuteReturningBatchAsync(
            command =>
            {
                configurations++;
                prepared = command;
                command.CommandText = "SELECT target FROM items WHERE id = @id";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@id";
                parameter.Value = 1;
                _ = command.Parameters.Add(parameter);
            },
            Inputs(() => prepared!),
            static (parameters, id) => parameters["@id"].Value = id,
            (_, record) => received.Add((record.GetName(0), record.GetInt64(0))),
            CancellationToken.None);

        await Assert.That(configurations).IsEqualTo(1);
        await Assert.That(executed).IsEqualTo((long)Executions);
        await Assert.That(received.Count).IsEqualTo(Executions);
        await Assert.That(received[0].Name).IsEqualTo("target");
        await Assert.That(received[0].Value).IsEqualTo(OriginalValue);
        await Assert.That(received[1].Name).IsEqualTo("target");
        await Assert.That(received[1].Value).IsEqualTo(ReplacementValue);
    }

    /// <summary>Changes the schema between two executions on the prepared command's transaction.</summary>
    /// <param name="getPrepared">Retrieves the command configured before enumeration begins.</param>
    /// <returns>Two lookup keys separated by the schema change.</returns>
    private static async IAsyncEnumerable<int> Inputs(Func<DbCommand> getPrepared)
    {
        yield return 1;
        var prepared = getPrepared();
        await using var change = prepared.Connection!.CreateCommand();
        change.Transaction = prepared.Transaction;
        change.CommandText = "ALTER TABLE items DROP COLUMN obsolete; "
            + "ALTER TABLE items RENAME COLUMN target TO former_target; "
            + "ALTER TABLE items ADD COLUMN target INTEGER; UPDATE items SET target = 22 WHERE id = 1";
        _ = await change.ExecuteNonQueryAsync(CancellationToken.None);
        yield return 1;
    }
}
