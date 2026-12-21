// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises native schema catalog projections.</summary>
public sealed class SqlNativeSchemasTests
{
    /// <summary>Schema name field.</summary>
    private const string SchemaName = "schema_name";

    /// <summary>Schema identifier field.</summary>
    private const string SchemaOid = "schema_oid";

    /// <summary>Internal schema flag field.</summary>
    private const string Internal = "internal";

    /// <summary>Expected number of built-in schemas.</summary>
    private const int BuiltInCount = 3;

    /// <summary>Expected identifier for the information schema.</summary>
    private const int InformationSchemaId = 2;

    /// <summary>Expected identifier for the second user schema.</summary>
    private const int SecondUserSchemaId = 4;

    /// <summary>Number of user schemas created by the test.</summary>
    private const int UserSchemaCount = 2;

    /// <summary>Checks built-in schema fields in an empty catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BuiltInSchemasAreVisible()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var rows = await db.Current.QuerySql(
            "SELECT database_name, database_oid, schema_name, schema_oid, internal, sql FROM reactivedb_schemas() ORDER BY schema_name",
            token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(BuiltInCount);
        await Assert.That(rows[0][SchemaName]).IsEqualTo("information_schema");
        await Assert.That(rows[0][SchemaOid]).IsEqualTo(InformationSchemaId);
        await Assert.That(rows[1][SchemaName]).IsEqualTo("main");
        await Assert.That(rows[1][SchemaOid]).IsEqualTo(0);
        await Assert.That(rows[2][SchemaName]).IsEqualTo("temp");
        await Assert.That(rows[2][SchemaOid]).IsEqualTo(1);
        await Assert.That((bool)rows[0][Internal]!).IsTrue();
        await Assert.That((bool)rows[1][Internal]!).IsFalse();
        await Assert.That((bool)rows[2][Internal]!).IsFalse();
        foreach (var row in rows)
        {
            await Assert.That(row["database_name"]).IsEqualTo("reactivedb");
            await Assert.That(row["database_oid"]).IsEqualTo(0);
            await Assert.That(row["sql"]).IsNull();
        }
    }

    /// <summary>Checks empty and populated user schemas and snapshot isolation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UserSchemasFollowCapturedCatalog()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var before = db.Current;
        _ = await db.ExecuteBatchAsync("CREATE SCHEMA zeta; CREATE SCHEMA alpha; CREATE TABLE zeta.items (id INT)", token);
        const string query = "SELECT schema_name, schema_oid, internal, sql FROM reactivedb_schemas() WHERE schema_name = 'alpha' OR schema_name = 'zeta' ORDER BY schema_name";
        var rows = await db.Current.QuerySql(query, token).ToArrayAsync(token);
        var oldRows = await before.QuerySql(query, token).ToArrayAsync(token);
        await Assert.That(oldRows).IsEmpty();
        await Assert.That(rows.Length).IsEqualTo(UserSchemaCount);
        await Assert.That(rows[0][SchemaName]).IsEqualTo("alpha");
        await Assert.That(rows[0][SchemaOid]).IsEqualTo(BuiltInCount);
        await Assert.That((bool)rows[0][Internal]!).IsFalse();
        await Assert.That(rows[0]["sql"]).IsNull();
        await Assert.That(rows[1][SchemaName]).IsEqualTo("zeta");
        await Assert.That(rows[1][SchemaOid]).IsEqualTo(SecondUserSchemaId);
        _ = await db.ExecuteSqlAsync("DROP SCHEMA alpha", token);
        var after = await db.Current.QuerySql(query, token).ToArrayAsync(token);
        await Assert.That(after.Length).IsEqualTo(1);
        await Assert.That(after[0][SchemaName]).IsEqualTo("zeta");
    }

    /// <summary>Checks cancellation while reading schema metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaQueryHonorsCancellation()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_schemas()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }
}
