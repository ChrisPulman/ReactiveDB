// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks durable publication and rollback of projected live imports.</summary>
public sealed class SqliteProjectedDurableTests
{
    /// <summary>Number of source records and the final source key.</summary>
    private const int SourceRows = 2;

    /// <summary>Expected projected integer values.</summary>
    private static readonly int[] ExpectedRows = [1, SourceRows];

    /// <summary>Successful projected rows survive both journal and checkpoint recovery.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversProjectedRows(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("projected.dbrx");
        var table = new TableDefinition<int, int>("projected", static row => row);
        var schema = new DatabaseSchema().Register(table, StorageJsonContext.Default.Int32Array);
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            var source = new RelationalDatabase(static () => Source());
            var result = await SqliteLiveMigration.ImportProjectedAsync(
                database,
                source,
                ("main", "source_rows"),
                table,
                static row => row.GetInt32(0),
                checkpoint ? new() { Atomic = true, BatchRows = 1, ExpectedColumns = 1 } : null,
                token);
            await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, token);
        await Assert.That(restored.Current.Open(table).Current.Rows.Values).IsEquivalentTo(ExpectedRows);
    }

    /// <summary>A conversion failure after one staged batch leaves no durable imported rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConversionFailureRollsBackAtomically()
    {
        using var root = new TransferRoot();
        var path = root.Combine("rollback.dbrx");
        var table = new TableDefinition<int, int>("projected", static row => row);
        var schema = new DatabaseSchema().Register(table, StorageJsonContext.Default.Int32Array);
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            var source = new RelationalDatabase(static () => Source());
            await Assert.That(async () => await SqliteLiveMigration.ImportProjectedAsync(
                database,
                source,
                ("main", "source_rows"),
                table,
                static row => row.GetInt32(0) == 1 ? 1 : throw new FormatException("Rejected row."),
                new() { Atomic = true, BatchRows = 1 },
                token)).Throws<FormatException>();
            await Assert.That(() => database.Current.Open(table)).Throws<KeyNotFoundException>();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, token);
        await Assert.That(() => restored.Current.Open(table)).Throws<KeyNotFoundException>();
    }

    /// <summary>Creates two provider records for projection.</summary>
    /// <returns>Recording connection exposing integer records.</returns>
    private static RecordingConnection Source()
    {
        var rows = new DataTable();
        _ = rows.Columns.Add("id", typeof(int));
        _ = rows.Rows.Add(1);
        _ = rows.Rows.Add(SourceRows);
        return new RecordingConnection { Results = rows };
    }
}
