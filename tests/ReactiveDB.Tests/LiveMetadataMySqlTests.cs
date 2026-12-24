// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks MySQL catalog helpers using a recording provider.</summary>
public sealed class LiveMetadataMySqlTests
{
    /// <summary>Schema value that must remain a parameter.</summary>
    private const string Schema = "db' OR 1=1 --";

    /// <summary>Table value that must remain a parameter.</summary>
    private const string Table = "table' OR 1=1 --";

    /// <summary>Index value that must remain a parameter.</summary>
    private const string Index = "index' OR 1=1 --";

    /// <summary>Fixture field name.</summary>
    private const string Name = "name";

    /// <summary>Fixture field value.</summary>
    private const string Sample = "example";

    /// <summary>Checks every schema-scoped helper with explicit and current-database selection.</summary>
    /// <param name="operation">Catalog operation.</param>
    /// <param name="catalog">Expected source catalog.</param>
    /// <param name="alias">Representative output alias.</param>
    /// <param name="explicitSchema">Whether to bind an explicit schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("views", "INFORMATION_SCHEMA.VIEWS", "VIEW_DEFINITION", false)]
    [Arguments("views", "INFORMATION_SCHEMA.VIEWS", "VIEW_DEFINITION", true)]
    [Arguments("triggers", "INFORMATION_SCHEMA.TRIGGERS", "ACTION_TIMING", false)]
    [Arguments("triggers", "INFORMATION_SCHEMA.TRIGGERS", "ACTION_TIMING", true)]
    [Arguments("indexes", "INFORMATION_SCHEMA.STATISTICS", "INDEX_TYPE", false)]
    [Arguments("indexes", "INFORMATION_SCHEMA.STATISTICS", "INDEX_TYPE", true)]
    [Arguments("index_columns", "INFORMATION_SCHEMA.STATISTICS", "ORDINAL_POSITION", false)]
    [Arguments("index_columns", "INFORMATION_SCHEMA.STATISTICS", "ORDINAL_POSITION", true)]
    [Arguments("foreign_keys", "INFORMATION_SCHEMA.KEY_COLUMN_USAGE", "REFERENCED_COLUMN_NAME", false)]
    [Arguments("foreign_keys", "INFORMATION_SCHEMA.KEY_COLUMN_USAGE", "REFERENCED_COLUMN_NAME", true)]
    public async Task SchemaScopedOperations(string operation, string catalog, string alias, bool explicitSchema)
    {
        var connection = CreateConnection();
        var database = new RelationalDatabase(() => connection);
        var schema = explicitSchema ? Schema : null;
        var token = CancellationToken.None;
        var stream = operation switch
        {
            "views" => MySqlLive.ViewsAsync(database, schema, token),
            "triggers" => MySqlLive.TriggersAsync(database, Table, schema, token),
            "indexes" => MySqlLive.IndexesAsync(database, Table, schema, token),
            "index_columns" => MySqlLive.IndexColumnsAsync(database, Table, Index, schema, token),
            _ => MySqlLive.ForeignKeysAsync(database, Table, schema, token),
        };
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        var rows = await stream.ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["NAME"]).IsEqualTo(Sample);
        await Assert.That(rows[0]["optional"]).IsNull();
        var command = connection.Commands[0];
        var sql = command.CommandText.ToUpperInvariant();
        await Assert.That(sql).Contains(catalog).And.Contains(alias).And.Contains("ORDER BY").And.Contains("COALESCE(@SCHEMA, DATABASE())");
        await Assert.That(command.CommandText).DoesNotContain(Schema).And.DoesNotContain(Table).And.DoesNotContain(Index);
        await CheckBindingsAsync(command, operation, explicitSchema, sql);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Schema listing needs no schema parameter or connection before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Schemas()
    {
        var connection = CreateConnection();
        var database = new RelationalDatabase(() => connection);
        var stream = MySqlLive.SchemasAsync(database, CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        var rows = await stream.ToArrayAsync();
        await Assert.That(rows[0][Name]).IsEqualTo(Sample);
        var command = connection.Commands[0];
        var sql = command.CommandText.ToUpperInvariant();
        await Assert.That(sql).Contains("INFORMATION_SCHEMA.SCHEMATA").And.Contains("SCHEMA_NAME").And.Contains("ORDER BY");
        await Assert.That(command.Parameters.Count).IsEqualTo(0);
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Checks schema, table and index bindings independently of query output.</summary>
    /// <param name="command">Recorded command.</param>
    /// <param name="operation">Catalog operation.</param>
    /// <param name="explicitSchema">Whether a schema was supplied.</param>
    /// <param name="sql">Normalized statement.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckBindingsAsync(RecordingCommand command, string operation, bool explicitSchema, string sql)
    {
        const int tableParameters = 2;
        const int indexParameters = 3;
        var parameterCount = operation switch
        {
            "views" => 1,
            "index_columns" => indexParameters,
            _ => tableParameters,
        };
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        if (explicitSchema)
        {
            await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(Schema);
        }
        else
        {
            await Assert.That(command.Parameters["@schema"].Value).IsSameReferenceAs(DBNull.Value);
        }

        if (operation != "views")
        {
            await Assert.That(sql).Contains("@TABLE");
            await Assert.That(command.Parameters["@table"].Value).IsEqualTo(Table);
        }

        if (operation != "index_columns")
        {
            return;
        }

        await Assert.That(sql).Contains("@INDEX");
        await Assert.That(command.Parameters["@index"].Value).IsEqualTo(Index);
    }

    /// <summary>Creates one provider row, including a database null.</summary>
    /// <returns>Recording connection.</returns>
    private static RecordingConnection CreateConnection()
    {
        var table = new DataTable();
        _ = table.Columns.Add(Name, typeof(string));
        _ = table.Columns.Add("optional", typeof(string));
        _ = table.Rows.Add(Sample, DBNull.Value);
        return new RecordingConnection { Results = table };
    }
}
