// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schema validation occurs synchronously for new live catalog operations.</summary>
public sealed class LiveMetadataSchemaValidationTests
{
    /// <summary>Catalog test selector.</summary>
    private const string Indexes = "indexes";

    /// <summary>Catalog test selector.</summary>
    private const string IndexColumns = "index_columns";

    /// <summary>Catalog test selector.</summary>
    private const string ForeignKeys = "foreign_keys";

    /// <summary>Catalog test selector.</summary>
    private const string Index = "i";

    /// <summary>Catalog test selector.</summary>
    private const string Table = "t";

    /// <summary>Catalog test selector.</summary>
    private const string Postgres = "postgres";

    /// <summary>SQLite provider selector.</summary>
    private const string Sqlite = "sqlite";

    /// <summary>MySQL provider selector.</summary>
    private const string MySql = "mysql";

    /// <summary>Views operation selector.</summary>
    private const string Views = "views";

    /// <summary>Triggers operation selector.</summary>
    private const string Triggers = "triggers";

    /// <summary>Rejects empty, whitespace and NUL schemas for every operation before acquiring a connection.</summary>
    /// <param name="provider">Provider selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Sqlite)]
    [Arguments(Postgres)]
    [Arguments(MySql)]
    [Arguments("sqlserver")]
    public async Task InvalidSchemasAreRejectedBeforeEnumeration(string provider)
    {
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        string?[] schemas = [null, string.Empty, " \t", "unsafe\0schema"];
        string[] operations = provider == Sqlite
            ? [Views, Triggers, "options", "check"]
            : [Views, Triggers, Indexes, IndexColumns, ForeignKeys];
        foreach (var operation in operations)
        {
            foreach (var schema in schemas)
            {
                if (schema is null && provider == MySql)
                {
                    await Assert.That(Call(database, provider, operation, schema)).IsNotNull();
                }
                else if (schema is null)
                {
                    await Assert.That(() => Call(database, provider, operation, schema)).Throws<ArgumentNullException>();
                }
                else
                {
                    await Assert.That(() => Call(database, provider, operation, schema)).Throws<ArgumentException>();
                }
            }
        }

        await Assert.That(opened).IsFalse();
    }

    /// <summary>Invokes the selected new metadata API without enumerating its result.</summary>
    /// <param name="database">Unopened provider source.</param>
    /// <param name="provider">Provider selector.</param>
    /// <param name="operation">Catalog operation.</param>
    /// <param name="schema">Candidate schema.</param>
    /// <returns>Deferred catalog rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Call(RelationalDatabase database, string provider, string operation, string? schema) =>
        (provider, operation) switch
        {
            (Sqlite, Views) => SqliteLive.ViewsAsync(database, schema!, CancellationToken.None),
            (Sqlite, Triggers) => SqliteLive.TriggersAsync(database, Table, schema!, CancellationToken.None),
            (Sqlite, "options") => SqliteLive.TableOptionsAsync(database, schema!, CancellationToken.None),
            (Sqlite, _) => SqliteLive.CheckForeignKeysAsync(database, Table, schema!, CancellationToken.None),
            (Postgres, Views) => PostgreSqlLive.ViewsAsync(database, schema!, CancellationToken.None),
            (Postgres, Triggers) => PostgreSqlLive.TriggersAsync(database, Table, schema!, CancellationToken.None),
            (Postgres, Indexes) => PostgreSqlLive.IndexesAsync(database, Table, schema!, CancellationToken.None),
            (Postgres, IndexColumns) => PostgreSqlLive.IndexColumnsAsync(database, Table, Index, schema!, CancellationToken.None),
            (Postgres, _) => PostgreSqlLive.ForeignKeysAsync(database, Table, schema!, CancellationToken.None),
            (MySql, Views) => MySqlLive.ViewsAsync(database, schema, CancellationToken.None),
            (MySql, Triggers) => MySqlLive.TriggersAsync(database, Table, schema, CancellationToken.None),
            (MySql, Indexes) => MySqlLive.IndexesAsync(database, Table, schema, CancellationToken.None),
            (MySql, IndexColumns) => MySqlLive.IndexColumnsAsync(database, Table, Index, schema, CancellationToken.None),
            (MySql, _) => MySqlLive.ForeignKeysAsync(database, Table, schema, CancellationToken.None),
            (_, Views) => SqlServerLive.ViewsAsync(database, schema!, CancellationToken.None),
            (_, Triggers) => SqlServerLive.TriggersAsync(database, Table, schema!, CancellationToken.None),
            (_, Indexes) => SqlServerLive.IndexesAsync(database, Table, schema!, CancellationToken.None),
            (_, IndexColumns) => SqlServerLive.IndexColumnsAsync(database, Table, Index, schema!, CancellationToken.None),
            _ => SqlServerLive.ForeignKeysAsync(database, Table, schema!, CancellationToken.None),
        };
}
