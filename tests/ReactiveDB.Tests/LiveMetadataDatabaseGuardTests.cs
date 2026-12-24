// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null database guards for the new live metadata operations.</summary>
public sealed class LiveMetadataDatabaseGuardTests
{
    /// <summary>Valid schema name used by the guards.</summary>
    private const string Schema = "main";

    /// <summary>Valid table name used by the guards.</summary>
    private const string Table = "items";

    /// <summary>Valid index name used by the guards.</summary>
    private const string Index = "item_index";

    /// <summary>SQLite operations reject a null database synchronously.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Sqlite()
    {
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] operations =
        [
            static () => SqliteLive.SchemasAsync(null!, CancellationToken.None),
            static () => SqliteLive.ViewsAsync(null!, Schema, CancellationToken.None),
            static () => SqliteLive.TriggersAsync(null!, Table, Schema, CancellationToken.None),
            static () => SqliteLive.TableOptionsAsync(null!, Schema, CancellationToken.None),
            static () => SqliteLive.CheckForeignKeysAsync(null!, Table, Schema, CancellationToken.None),
        ];
        await CheckAsync(operations);
    }

    /// <summary>PostgreSQL operations reject a null database synchronously.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PostgreSql()
    {
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] operations =
        [
            static () => PostgreSqlLive.SchemasAsync(null!, CancellationToken.None),
            static () => PostgreSqlLive.ViewsAsync(null!, Schema, CancellationToken.None),
            static () => PostgreSqlLive.TriggersAsync(null!, Table, Schema, CancellationToken.None),
            static () => PostgreSqlLive.IndexesAsync(null!, Table, Schema, CancellationToken.None),
            static () => PostgreSqlLive.IndexColumnsAsync(null!, Table, Index, Schema, CancellationToken.None),
            static () => PostgreSqlLive.ForeignKeysAsync(null!, Table, Schema, CancellationToken.None),
        ];
        await CheckAsync(operations);
    }

    /// <summary>MySQL operations reject a null database synchronously.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MySql()
    {
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] operations =
        [
            static () => MySqlLive.SchemasAsync(null!, CancellationToken.None),
            static () => MySqlLive.ViewsAsync(null!, Schema, CancellationToken.None),
            static () => MySqlLive.TriggersAsync(null!, Table, Schema, CancellationToken.None),
            static () => MySqlLive.IndexesAsync(null!, Table, Schema, CancellationToken.None),
            static () => MySqlLive.IndexColumnsAsync(null!, Table, Index, Schema, CancellationToken.None),
            static () => MySqlLive.ForeignKeysAsync(null!, Table, Schema, CancellationToken.None),
        ];
        await CheckAsync(operations);
    }

    /// <summary>SQL Server operations reject a null database synchronously.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlServer()
    {
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] operations =
        [
            static () => SqlServerLive.SchemasAsync(null!, CancellationToken.None),
            static () => SqlServerLive.ViewsAsync(null!, Schema, CancellationToken.None),
            static () => SqlServerLive.TriggersAsync(null!, Table, Schema, CancellationToken.None),
            static () => SqlServerLive.IndexesAsync(null!, Table, Schema, CancellationToken.None),
            static () => SqlServerLive.IndexColumnsAsync(null!, Table, Index, Schema, CancellationToken.None),
            static () => SqlServerLive.ForeignKeysAsync(null!, Table, Schema, CancellationToken.None),
        ];
        await CheckAsync(operations);
    }

    /// <summary>Verifies each call throws for the database argument before enumeration.</summary>
    /// <param name="operations">Live metadata calls.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>[] operations)
    {
        foreach (var operation in operations)
        {
            var error = await Assert.That(() => operation()).Throws<ArgumentNullException>();
            await Assert.That(error!.ParamName).IsEqualTo("database");
        }
    }
}
