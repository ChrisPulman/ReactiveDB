// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks PostgreSQL metadata queries using a recording provider.</summary>
public sealed class LiveMetadataPostgreSqlTests
{
    /// <summary>Opaque schema identifier containing SQL syntax characters.</summary>
    private const string Schema = "schema' OR 1=1 --";

    /// <summary>Opaque table identifier.</summary>
    private const string Table = "table' /* value */";

    /// <summary>Opaque index identifier.</summary>
    private const string Index = "index' -- value";

    /// <summary>Provider row marker.</summary>
    private const string Marker = "marker";

    /// <summary>Catalog queries stream rows, bind identifiers and declare deterministic ordering.</summary>
    /// <param name="operation">Metadata operation.</param>
    /// <param name="catalog">Expected PostgreSQL catalog source.</param>
    /// <param name="alias">Expected output alias.</param>
    /// <param name="parameterCount">Expected number of bound identifiers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("schemas", "information_schema.schemata", "schema_name", 0)]
    [Arguments("views", "information_schema.views", "view_definition", 1)]
    [Arguments("triggers", "information_schema.triggers", "action_statement", 2)]
    [Arguments("indexes", "pg_catalog.pg_index", "index_definition", 2)]
    [Arguments("index_columns", "pg_index", "ordinal_position", 3)]
    [Arguments("foreign_keys", "pg_catalog.pg_constraint", "referenced_column", 2)]
    public async Task MetadataQueriesAreParameterizedAndOrdered(string operation, string catalog, string alias, int parameterCount)
    {
        var data = new DataTable();
        _ = data.Columns.Add(Marker, typeof(string));
        _ = data.Rows.Add("result");
        var connection = new RecordingConnection { Results = data };
        var database = PostgreSqlLive.Connect(() => connection);
        var query = Query(operation, database);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Marker]).IsEqualTo("result");
        var command = connection.Commands[0];
        await Assert.That(command.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(command.CommandText.Contains(catalog, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(command.CommandText.Contains(alias, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(command.CommandText.Contains(Schema, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.CommandText.Contains(Table, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.CommandText.Contains(Index, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        if (parameterCount > 0)
        {
            await Assert.That(command.CommandText.Contains("@schema", StringComparison.Ordinal)).IsTrue();
            await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(Schema);
        }

        if (parameterCount > 1)
        {
            await Assert.That(command.CommandText.Contains("@table", StringComparison.Ordinal)).IsTrue();
            await Assert.That(command.Parameters["@table"].Value).IsEqualTo(Table);
        }

        const int indexParameters = 3;
        if (parameterCount == indexParameters)
        {
            await Assert.That(command.CommandText.Contains("@index", StringComparison.Ordinal)).IsTrue();
            await Assert.That(command.Parameters["@index"].Value).IsEqualTo(Index);
        }

        if (operation is "index_columns" or "foreign_keys")
        {
            await Assert.That(command.CommandText.Contains("WITH ORDINALITY", StringComparison.OrdinalIgnoreCase)).IsTrue();
        }

        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Calls the corresponding PostgreSQL facade method.</summary>
    /// <param name="operation">Requested metadata operation.</param>
    /// <param name="database">Recording-backed database.</param>
    /// <returns>Deferred provider rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(string operation, RelationalDatabase database) => operation switch
    {
        "schemas" => PostgreSqlLive.SchemasAsync(database, CancellationToken.None),
        "views" => PostgreSqlLive.ViewsAsync(database, Schema, CancellationToken.None),
        "triggers" => PostgreSqlLive.TriggersAsync(database, Table, Schema, CancellationToken.None),
        "indexes" => PostgreSqlLive.IndexesAsync(database, Table, Schema, CancellationToken.None),
        "index_columns" => PostgreSqlLive.IndexColumnsAsync(database, Table, Index, Schema, CancellationToken.None),
        _ => PostgreSqlLive.ForeignKeysAsync(database, Table, Schema, CancellationToken.None),
    };
}
