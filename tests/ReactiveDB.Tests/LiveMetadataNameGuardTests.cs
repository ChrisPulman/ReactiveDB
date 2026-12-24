// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager validation of table and index names in new metadata APIs.</summary>
public sealed class LiveMetadataNameGuardTests
{
    /// <summary>Valid table name.</summary>
    private const string Table = "items";

    /// <summary>Valid index name.</summary>
    private const string Index = "item_index";

    /// <summary>Valid schema name.</summary>
    private const string Schema = "main";

    /// <summary>Rejects invalid table names synchronously across all new table-scoped methods.</summary>
    /// <param name="name">Invalid table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments("bad\0name")]
    public async Task TableNamesAreValidatedBeforeConnection(string? name)
    {
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] calls =
        [
            () => SqliteLive.TriggersAsync(database, name!, Schema, CancellationToken.None),
            () => SqliteLive.CheckForeignKeysAsync(database, name!, Schema, CancellationToken.None),
            () => PostgreSqlLive.TriggersAsync(database, name!, Schema, CancellationToken.None),
            () => PostgreSqlLive.IndexesAsync(database, name!, Schema, CancellationToken.None),
            () => PostgreSqlLive.IndexColumnsAsync(database, name!, Index, Schema, CancellationToken.None),
            () => PostgreSqlLive.ForeignKeysAsync(database, name!, Schema, CancellationToken.None),
            () => MySqlLive.TriggersAsync(database, name!, Schema, CancellationToken.None),
            () => MySqlLive.IndexesAsync(database, name!, Schema, CancellationToken.None),
            () => MySqlLive.IndexColumnsAsync(database, name!, Index, Schema, CancellationToken.None),
            () => MySqlLive.ForeignKeysAsync(database, name!, Schema, CancellationToken.None),
            () => SqlServerLive.TriggersAsync(database, name!, Schema, CancellationToken.None),
            () => SqlServerLive.IndexesAsync(database, name!, Schema, CancellationToken.None),
            () => SqlServerLive.IndexColumnsAsync(database, name!, Index, Schema, CancellationToken.None),
            () => SqlServerLive.ForeignKeysAsync(database, name!, Schema, CancellationToken.None),
        ];
        foreach (var call in calls)
        {
            await RejectAsync(call, name);
        }

        await Assert.That(opened).IsFalse();
    }

    /// <summary>Rejects invalid index names synchronously across new index-column methods.</summary>
    /// <param name="name">Invalid index name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments("bad\0name")]
    public async Task IndexNamesAreValidatedBeforeConnection(string? name)
    {
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] calls =
        [
            () => PostgreSqlLive.IndexColumnsAsync(database, Table, name!, Schema, CancellationToken.None),
            () => MySqlLive.IndexColumnsAsync(database, Table, name!, Schema, CancellationToken.None),
            () => SqlServerLive.IndexColumnsAsync(database, Table, name!, Schema, CancellationToken.None),
        ];
        foreach (var call in calls)
        {
            await RejectAsync(call, name);
        }

        await Assert.That(opened).IsFalse();
    }

    /// <summary>Checks the appropriate synchronous exception for a missing or malformed name.</summary>
    /// <param name="call">Metadata API invocation.</param>
    /// <param name="name">Invalid name.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> call, string? name)
    {
        if (name is null)
        {
            await Assert.That(call).Throws<ArgumentNullException>();
        }
        else
        {
            await Assert.That(call).Throws<ArgumentException>();
        }
    }
}
