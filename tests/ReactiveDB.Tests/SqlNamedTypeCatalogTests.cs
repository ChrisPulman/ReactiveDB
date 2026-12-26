// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests named types exposed by captured catalog functions.</summary>
public sealed class SqlNamedTypeCatalogTests
{
    /// <summary>Identity column.</summary>
    private const string TypeId = "type_oid";

    /// <summary>Named types retain definitions and identities across snapshots and columns.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NamedTypesAppearInCatalogAndColumns()
    {
        var database = new Database();
        var token = CancellationToken.None;
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TYPE mood AS ENUM ('low', 'high'); CREATE TYPE quantity AS INTEGER; CREATE TABLE items (state mood, count quantity)");
        var old = database.Current;
        var rows = await old.QuerySql("SELECT type_name, type_oid, type_category, definition FROM reactivedb_types() WHERE type_name = 'mood'", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][TypeId]).IsTypeOf<Guid>();
        await Assert.That(rows[0]["type_category"]).IsEqualTo("enum");
        await Assert.That(rows[0]["definition"]).IsEqualTo("ENUM ('low', 'high')");
        var id = rows[0][TypeId];
        var column = await old.QuerySql("SELECT data_type, data_type_id FROM reactivedb_columns() WHERE column_name = 'state'", token).SingleAsync();
        await Assert.That(column["data_type"]).IsEqualTo("mood");
        await Assert.That(column["data_type_id"]).IsEqualTo(id);
        var alias = await old.QuerySql("SELECT type_category, definition FROM reactivedb_types() WHERE type_name = 'quantity'", token).SingleAsync();
        await Assert.That(alias["type_category"]).IsEqualTo("alias");
        await Assert.That(alias["definition"]).IsEqualTo("INTEGER");
        var aliasType = await old.QuerySql("SELECT type_oid FROM reactivedb_types() WHERE type_name = 'quantity'", token).SingleAsync();
        var aliasColumn = await old.QuerySql("SELECT data_type_id FROM reactivedb_columns() WHERE column_name = 'count'", token).SingleAsync();
        await Assert.That(aliasColumn["data_type_id"]).IsEqualTo(aliasType[TypeId]);
        var information = await old.QuerySql("SELECT data_type FROM information_schema.columns WHERE column_name = 'state'", token).SingleAsync();
        await Assert.That(information["data_type"]).IsEqualTo("mood");
        var expanded = await old.QuerySql("SELECT column_types FROM pragma_show_tables_expanded() WHERE name = 'items'", token).SingleAsync();
        var columnTypes = (IReadOnlyList<string?>)expanded["column_types"]!;
        await Assert.That(columnTypes[0]).IsEqualTo("mood");
        await Assert.That(columnTypes[1]).IsEqualTo("quantity");

        await Assert.That(async () => await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TYPE mood AS INTEGER")).Throws<InvalidOperationException>();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TYPE extra AS INTEGER");
        var unchanged = await database.Current.QuerySql("SELECT type_oid FROM reactivedb_types() WHERE type_name = 'mood'", token).SingleAsync();
        await Assert.That(unchanged[TypeId]).IsEqualTo(id);
        var absent = await old.QuerySql("SELECT type_name FROM reactivedb_types() WHERE type_name = 'extra'", token).ToArrayAsync(token);
        await Assert.That(absent.Length).IsEqualTo(0);
    }

    /// <summary>Dropping and recreating a type assigns a fresh identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RecreatedTypeReceivesFreshIdentity()
    {
        var database = new Database();
        var token = CancellationToken.None;
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TYPE code AS INTEGER");
        var before = await database.Current.QuerySql("SELECT type_oid FROM reactivedb_types() WHERE type_name = 'code'", token).SingleAsync();
        await SqlCatalogTestHelpers.SetupAsync(database, "DROP TYPE code; CREATE TYPE code AS INTEGER");
        var after = await database.Current.QuerySql("SELECT type_oid FROM reactivedb_types() WHERE type_name = 'code'", token).SingleAsync();
        await Assert.That(after[TypeId]).IsNotEqualTo(before[TypeId]);
        await Assert.That(async () => await SqlCatalogTestHelpers.SetupAsync(database, "DROP TYPE missing")).Throws<KeyNotFoundException>();
    }
}
