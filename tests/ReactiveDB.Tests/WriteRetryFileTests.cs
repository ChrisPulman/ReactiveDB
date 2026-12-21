// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable retry isolation and recovery following an optimistic conflict.</summary>
public sealed class WriteRetryFileTests
{
    /// <summary>A conflicted attempt is discarded and its replacement commits on the newer snapshot.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConflictRetriesAndRecoversOnce()
    {
        const int maximumAttempts = 2;
        const int discarded = 9;
        const long finalVersion = 2;
        using var root = new TransferRoot();
        var path = root.Combine("retry.dbrx");
        var table = new TableDefinition<int, int>("items", static row => row);
        var schema = new DatabaseSchema().Register(table, StorageJsonContext.Default.Int32Array);
        var token = CancellationToken.None;
        var attempts = new List<DatabaseWriteAttempt>();
        await using (var database = await DatabaseFile.OpenAsync(path, schema, token))
        {
            var version = await database.WriteWithRetryAsync(
                async (transaction, attempt, cancellationToken) =>
                {
                    attempts.Add(attempt);
                    var rows = attempt.Number == 1 ? transaction.Create(table) : transaction.Open(table);
                    if (attempt.Number == 1)
                    {
                        await Assert.That(rows.Current.Rows).IsEmpty();
                        _ = await rows.InsertAsync([discarded], cancellationToken);
                        _ = await database.WriteAsync(
                            async (competing, competingToken) => _ = await competing.Create(table).InsertAsync([1], competingToken),
                            cancellationToken);
                    }
                    else
                    {
                        await Assert.That(rows.Current.Rows.ContainsKey(1)).IsTrue();
                        await Assert.That(rows.Current.Rows.ContainsKey(discarded)).IsFalse();
                        _ = await rows.InsertAsync([maximumAttempts], cancellationToken);
                    }
                },
                new(maximumAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1)),
                token);
            await Assert.That(version).IsEqualTo(finalVersion);
            await Assert.That(attempts.Count).IsEqualTo(maximumAttempts);
            await Assert.That(attempts[0].Number).IsEqualTo(1);
            await Assert.That(attempts[1].Number).IsEqualTo(maximumAttempts);
            await Assert.That(attempts[0].BaseVersion).IsEqualTo(0L);
            await Assert.That(attempts[1].BaseVersion).IsEqualTo(1L);
            await Assert.That(attempts[0].DatabaseId).IsNotEqualTo(Guid.Empty);
            await Assert.That(attempts[1].DatabaseId).IsEqualTo(attempts[0].DatabaseId);
            await Assert.That(attempts[0].AttemptId).IsNotEqualTo(Guid.Empty);
            await Assert.That(attempts[1].AttemptId).IsNotEqualTo(attempts[0].AttemptId);
            await Assert.That(Directory.GetFiles(root.Path, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
        }

        await using var restored = await DatabaseFile.OpenAsync(path, schema, token);
        await Assert.That(restored.Current.Version).IsEqualTo(finalVersion);
        var recovered = restored.Current.Open(table).Current.Rows;
        await Assert.That(recovered.Count).IsEqualTo(maximumAttempts);
        await Assert.That(recovered.ContainsKey(1)).IsTrue();
        await Assert.That(recovered.ContainsKey(maximumAttempts)).IsTrue();
        await Assert.That(recovered.ContainsKey(discarded)).IsFalse();
    }
}
