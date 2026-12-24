// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL Server metadata queries through a recording provider.</summary>
public sealed class LiveMetadataSqlServerTests
{
    /// <summary>Schema name requiring parameter binding.</summary>
    private const string Schema = "odd]schema' --";

    /// <summary>Table name requiring parameter binding.</summary>
    private const string Table = "odd]table' --";

    /// <summary>Index name requiring parameter binding.</summary>
    private const string Index = "odd]index' --";

    /// <summary>Fixture output column.</summary>
    private const string Value = "result";

    /// <summary>Checks provider catalog selection, output aliases, ordering, bindings and resource disposal.</summary>
    /// <param name="operation">Metadata operation.</param>
    /// <param name="catalog">Expected catalog reference.</param>
    /// <param name="alias">Expected descriptive output alias.</param>
    /// <param name="parameterCount">Expected number of bound values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("schemas", "sys.schemas", "schema_name", 0)]
    [Arguments("views", "sys.views", "view_name", 1)]
    [Arguments("triggers", "sys.triggers", "is_instead_of_trigger", 2)]
    [Arguments("indexes", "sys.indexes", "is_unique_constraint", 2)]
    [Arguments("index_columns", "sys.index_columns", "is_included", 3)]
    [Arguments("foreign_keys", "sys.foreign_keys", "referenced_column", 2)]
    public async Task Metadata_QueriesExpectedCatalogAndBindsNames(string operation, string catalog, string alias, int parameterCount)
    {
        var table = new DataTable();
        _ = table.Columns.Add(Value, typeof(string));
        _ = table.Columns.Add("optional", typeof(string));
        _ = table.Rows.Add("recorded", DBNull.Value);
        var connection = new RecordingConnection { Results = table };
        var acquired = false;
        var database = SqlServerLive.Connect(() =>
        {
            acquired = true;
            return connection;
        });
        var query = Query(database, operation);
        await Assert.That(acquired).IsFalse();
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Value]).IsEqualTo("recorded");
        await Assert.That(rows[0]["optional"]).IsNull();
        await Assert.That(rows[0].ContainsKey("RESULT")).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).Contains(catalog).And.Contains(alias).And.Contains("ORDER BY");
        await Assert.That(command.CommandText).DoesNotContain(Schema).And.DoesNotContain(Table).And.DoesNotContain(Index);
        await Assert.That(command.Parameters.Count).IsEqualTo(parameterCount);
        if (parameterCount > 0)
        {
            await Assert.That(command.Parameters["@schema"].Value).IsEqualTo(Schema);
            await Assert.That(command.CommandText).Contains("@schema");
        }

        if (parameterCount > 1)
        {
            await Assert.That(command.Parameters["@table"].Value).IsEqualTo(Table);
            await Assert.That(command.CommandText).Contains("@table");
        }

        const int indexParameterCount = 3;
        if (parameterCount == indexParameterCount)
        {
            await Assert.That(command.Parameters["@index"].Value).IsEqualTo(Index);
            await Assert.That(command.CommandText).Contains("@index");
        }

        await Assert.That(command.Reader!.IsClosed).IsTrue();
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Dispatches one metadata operation against the supplied facade.</summary>
    /// <param name="database">Recording-backed database.</param>
    /// <param name="operation">Operation identifier.</param>
    /// <returns>Deferred metadata rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(RelationalDatabase database, string operation) => operation switch
    {
        "schemas" => SqlServerLive.SchemasAsync(database, CancellationToken.None),
        "views" => SqlServerLive.ViewsAsync(database, Schema, CancellationToken.None),
        "triggers" => SqlServerLive.TriggersAsync(database, Table, Schema, CancellationToken.None),
        "indexes" => SqlServerLive.IndexesAsync(database, Table, Schema, CancellationToken.None),
        "index_columns" => SqlServerLive.IndexColumnsAsync(database, Table, Index, Schema, CancellationToken.None),
        _ => SqlServerLive.ForeignKeysAsync(database, Table, Schema, CancellationToken.None),
    };
}
