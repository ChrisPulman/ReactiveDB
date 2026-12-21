// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks durable retry behavior for callback failures.</summary>
public sealed class WriteRetryStorageFailureTests
{
    /// <summary>Number of attempts permitted by the retry policy.</summary>
    private const int MaximumAttempts = 3;

    /// <summary>Retry policy time limit in seconds.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Query proving the published data remains unchanged.</summary>
    private const string Query = "SELECT id FROM items ORDER BY id";

    /// <summary>An I/O failure from the callback is propagated without replay or durable publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CallbackIoFailureIsNotRetried() => WithPathAsync(static async path =>
    {
        long originalVersion;
        var calls = 0;
        var failure = new IOException("callback failure");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            originalVersion = database.Current.Version;
            var options = new DatabaseWriteRetryOptions(MaximumAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds));
            var thrown = await Assert.That(async () => await database.WriteWithRetryAsync(
                async (transaction, attempt, token) =>
                {
                    calls++;
                    _ = await transaction.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
                    throw failure;
                },
                options,
                CancellationToken.None)).Throws<IOException>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
            await Assert.That(calls).IsEqualTo(1);
            await Assert.That(database.Current.Version).IsEqualTo(originalVersion);
            await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("1");
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(reopened.Current.Version).IsEqualTo(originalVersion);
        await Assert.That(await ReadAsync(reopened.Current, Query)).IsEqualTo("1");
    });
}
