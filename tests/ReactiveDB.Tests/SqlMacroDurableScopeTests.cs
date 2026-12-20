// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies that durable recovery preserves persistent macro scope.</summary>
public sealed class SqlMacroDurableScopeTests
{
    /// <summary>The original typed persistent definition.</summary>
    private const string PersistentDefinition = "CREATE MACRO scoped(x INTEGER) AS x + 1";

    /// <summary>The replacement persistent definition.</summary>
    private const string ReplacementDefinition = "CREATE OR REPLACE MACRO scoped(x INTEGER) AS x + 10";

    /// <summary>The temporary definition that shadows the persistent macro.</summary>
    private const string ShadowDefinition = "CREATE TEMP MACRO scoped(x INTEGER) AS x + 100";

    /// <summary>A macro that exists exclusively in temporary scope.</summary>
    private const string TemporaryDefinition = "CREATE TEMP MACRO ephemeral(x INTEGER) AS x + 1000";

    /// <summary>The query used to distinguish persistent and temporary definitions.</summary>
    private const string ScopedQuery = "SELECT scoped(2) AS v";

    /// <summary>The query used to detect temporary definitions after recovery.</summary>
    private const string TemporaryQuery = "SELECT ephemeral(2) AS v";

    /// <summary>Replay and checkpoint recover the latest persistent definition beneath a temporary shadow.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoveryRetainsPersistentScope(bool checkpoint) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(PersistentDefinition, token);
            _ = await database.ExecuteSqlAsync(ShadowDefinition, token);
            _ = await database.ExecuteSqlAsync(TemporaryDefinition, token);
            await Assert.That(await ReadAsync(database.Current, ScopedQuery)).IsEqualTo("102");
            await Assert.That(await ReadAsync(database.Current, TemporaryQuery)).IsEqualTo("1002");
            _ = await database.ExecuteSqlAsync(ReplacementDefinition, token);
            await Assert.That(await ReadAsync(database.Current, ScopedQuery)).IsEqualTo("102");
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, ScopedQuery)).IsEqualTo("12");
        _ = await Assert.That(async () => await ReadAsync(reopened.Current, TemporaryQuery)).Throws<Exception>();
    });
}
