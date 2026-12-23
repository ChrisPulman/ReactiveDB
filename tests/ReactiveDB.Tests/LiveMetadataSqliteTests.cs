// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite metadata operations against a recording provider.</summary>
public sealed class LiveMetadataSqliteTests
{
    /// <summary>Literal schema containing punctuation and an embedded quote.</summary>
    private const string Schema = "odd\".schema;--";

    /// <summary>Safely quoted schema identifier.</summary>
    private const string QuotedSchema = "\"odd\"\".schema;--\"";

    /// <summary>Literal table name kept out of SQL text.</summary>
    private const string Table = "odd'\".table;--";

    /// <summary>Schema discovery operation.</summary>
    private const string Schemas = "schemas";

    /// <summary>View discovery operation.</summary>
    private const string Views = "views";

    /// <summary>Trigger discovery operation.</summary>
    private const string Triggers = "triggers";

    /// <summary>Table options operation.</summary>
    private const string Options = "options";

    /// <summary>Foreign key check operation.</summary>
    private const string ForeignKeys = "foreign_keys";

    /// <summary>Nullable fixture column.</summary>
    private const string Optional = "optional";

    /// <summary>Deterministic binary name ordering.</summary>
    private const string NameOrder = "ORDER BY name COLLATE BINARY";

    /// <summary>Checks SQL text, parameters and detached rows for each metadata operation.</summary>
    /// <param name="operation">Metadata operation.</param>
    /// <param name="column">Representative result alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Schemas, "schema_name")]
    [Arguments(Views, "view_name")]
    [Arguments(Triggers, "trigger_name")]
    [Arguments(Options, "table_name")]
    [Arguments(ForeignKeys, "parent_table")]
    public async Task ExecutesMetadataQuery(string operation, string column)
    {
        const int rowCount = 2;
        var data = new DataTable();
        _ = data.Columns.Add(column, typeof(string));
        _ = data.Columns.Add(Optional, typeof(string));
        _ = data.Rows.Add("first", DBNull.Value);
        _ = data.Rows.Add("second", "retained");
        var connection = new RecordingConnection { Results = data };
        var database = SqliteLive.Connect(() => connection);
        var rows = await Query(database, operation).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][column.ToUpperInvariant()]).IsEqualTo("first");
        await Assert.That(rows[0][Optional]).IsNull();
        await Assert.That(rows[1][column]).IsEqualTo("second");
        await Assert.That(rows[1][Optional]).IsEqualTo("retained");
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(ExpectedSql(operation));
        await CheckParametersAsync(command, operation);
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Dispatches one metadata operation.</summary>
    /// <param name="database">Live database.</param>
    /// <param name="operation">Metadata operation.</param>
    /// <returns>Detached metadata rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(RelationalDatabase database, string operation) => operation switch
    {
        Schemas => SqliteLive.SchemasAsync(database, CancellationToken.None),
        Views => SqliteLive.ViewsAsync(database, Schema, CancellationToken.None),
        Triggers => SqliteLive.TriggersAsync(database, Table, Schema, CancellationToken.None),
        Options => SqliteLive.TableOptionsAsync(database, Schema, CancellationToken.None),
        _ => SqliteLive.CheckForeignKeysAsync(database, Table, Schema, CancellationToken.None),
    };

    /// <summary>Returns the expected query with quoted identifiers and named parameters.</summary>
    /// <param name="operation">Metadata operation.</param>
    /// <returns>Provider SQL text.</returns>
    private static string ExpectedSql(string operation) => operation switch
    {
        Schemas => "SELECT seq AS sequence, name AS schema_name, file AS file_path FROM temp.pragma_database_list() ORDER BY seq",
        Views => $"SELECT name AS view_name, sql AS definition FROM {QuotedSchema}.sqlite_schema WHERE type = 'view' ORDER BY name COLLATE BINARY",
        Triggers => $"SELECT name AS trigger_name, tbl_name AS table_name, sql AS definition FROM {QuotedSchema}.sqlite_schema WHERE type = 'trigger' AND tbl_name = @table COLLATE NOCASE {NameOrder}",
        Options => "SELECT \"schema\" AS schema_name, name AS table_name, type AS table_type, ncol AS column_count, wr AS without_rowid, strict AS is_strict "
            + "FROM temp.pragma_table_list() WHERE \"schema\" = @schema COLLATE NOCASE ORDER BY name COLLATE BINARY",
        _ => "SELECT \"table\" AS table_name, \"rowid\" AS row_id, parent AS parent_table, fkid AS foreign_key_id "
            + "FROM temp.pragma_foreign_key_check(@table, @schema) ORDER BY \"table\" COLLATE BINARY, \"rowid\", fkid",
    };

    /// <summary>Checks exact parameter names and literal values.</summary>
    /// <param name="command">Recorded command.</param>
    /// <param name="operation">Metadata operation.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckParametersAsync(RecordingCommand command, string operation)
    {
        const int twoParameters = 2;
        if (operation == Triggers)
        {
            await Assert.That(command.Parameters.Count).IsEqualTo(1);
            await Assert.That(command.Parameters["@table"].Value).IsEqualTo(Table);
        }
        else if (operation == Options)
        {
            await Assert.That(command.Parameters.Count).IsEqualTo(1);
            await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(Schema);
        }
        else if (operation == ForeignKeys)
        {
            await Assert.That(command.Parameters.Count).IsEqualTo(twoParameters);
            await Assert.That(command.Parameters["@table"].Value).IsEqualTo(Table);
            await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(Schema);
        }
        else
        {
            await Assert.That(command.Parameters.Count).IsEqualTo(0);
        }
    }
}
