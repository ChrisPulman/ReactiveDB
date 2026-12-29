// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates SQL catalog dimensions, counter state and key ordinals.</summary>
public sealed class SqlCatalogDetailsTests
{
    /// <summary>Checks normalized types without reading any stored records.</summary>
    /// <param name="declaration">Source type.</param>
    /// <param name="canonical">Expected type.</param>
    /// <param name="precision">Numeric precision.</param>
    /// <param name="scale">Decimal places.</param>
    /// <param name="time">Fractional seconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "TINYINT", 8, 0, null)]
    [Arguments("UINT8", "UTINYINT", 8, 0, null)]
    [Arguments("INT2", "SMALLINT", 16, 0, null)]
    [Arguments("UINT16", "USMALLINT", 16, 0, null)]
    [Arguments("UINT32", "UINTEGER", 32, 0, null)]
    [Arguments("LONG", "BIGINT", 64, 0, null)]
    [Arguments("UINT64", "UBIGINT", 64, 0, null)]
    [Arguments("FLOAT", "REAL", 24, null, null)]
    [Arguments("FLOAT8", "DOUBLE", 53, null, null)]
    [Arguments("TIME", "TIME", null, null, 6)]
    [Arguments("DATETIME", "TIMESTAMP", null, null, 6)]
    [Arguments("DATE", "DATE", null, null, 0)]
    [Arguments("DECIMAL", "DECIMAL(18,3)", 18, 3, null)]
    [Arguments("NUMERIC(11)", "DECIMAL(11,0)", 11, 0, null)]
    [Arguments("decimal(12, 2)", "DECIMAL(12,2)", 12, 2, null)]
    public async Task Dimensions(string declaration, string canonical, int? precision, int? scale, int? time)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE sample (n {declaration})", token);
        var rows = await db.Current.QuerySql("SELECT * FROM information_schema.columns", token).ToArrayAsync(token);
        await Assert.That(rows[0]["data_type"]).IsEqualTo(canonical);
        await Assert.That(rows[0]["numeric_precision"]).IsEqualTo(precision);
        await Assert.That(rows[0]["numeric_scale"]).IsEqualTo(scale);
        await Assert.That(rows[0]["datetime_precision"]).IsEqualTo(time);
    }

    /// <summary>Generated columns are reported with their expression as it was written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedColumns()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE prices (\"net price\" INTEGER, gross INTEGER GENERATED ALWAYS AS (\"net price\" * 2))", token);
        var rows = await db.Current.QuerySql("SELECT is_generated, generation_expression FROM information_schema.columns ORDER BY ordinal_position", token).ToArrayAsync(token);
        await Assert.That(rows[0]["is_generated"]).IsEqualTo("NEVER");
        await Assert.That(rows[0]["generation_expression"]).IsNull();
        await Assert.That(rows[1]["is_generated"]).IsEqualTo("ALWAYS");
        await Assert.That(rows[1]["generation_expression"]).IsEqualTo("\"net price\" * 2");
    }

    /// <summary>Reports reverse component order, implicit key names and null checks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReorderedReferences()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE p (a INT NOT NULL, b INT, UNIQUE(a, b), CHECK (a > 0 AND a < 10))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE c (x INT, y INT, FOREIGN KEY (x,y) REFERENCES p(b,a))", token);
        const string query = "SELECT position_in_unique_constraint AS pos FROM information_schema.key_column_usage WHERE table_name = 'c' ORDER BY ordinal_position";
        var rows = await db.Current.QuerySql(query, token).ToArrayAsync(token);
        const int second = 2;
        await Assert.That(rows[0]["pos"]).IsEqualTo(second);
        await Assert.That(rows[1]["pos"]).IsEqualTo(1);
        var checks = await db.Current.QuerySql("SELECT * FROM information_schema.check_constraints", token).ToArrayAsync(token);
        await Assert.That(checks.Length).IsEqualTo(second);
    }

    /// <summary>Lists schemas and reads sequence state without allocating a new value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemasAndSequences()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE a CYCLE", token);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE b", token);
        _ = await db.ExecuteReturningAsync("SELECT nextval('a')", token);
        var rows = await db.Current.QuerySql("SELECT * FROM information_schema.sequences ORDER BY sequence_name", token).ToArrayAsync(token);
        await Assert.That(rows[0]["last_value"]).IsEqualTo(1L);
        await Assert.That(rows[0]["cycle_option"]).IsEqualTo("YES");
        await Assert.That(rows[1]["last_value"]).IsNull();
        await Assert.That(rows[1]["cycle_option"]).IsEqualTo("NO");
        var schemas = await db.Current.QuerySql("SELECT * FROM information_schema.schemata ORDER BY schema_name", token).ToArrayAsync(token);
        await Assert.That(schemas[0]["schema_name"]).IsEqualTo("information_schema");
        await Assert.That(schemas[1]["schema_name"]).IsEqualTo("main");
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM information_schema.unknown", token).ToArrayAsync(token)).Throws<KeyNotFoundException>();
    }

    /// <summary>A metadata view expands against the reader's catalog and includes typed mappings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedColumnsAndMetadataViews()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE VIEW fields AS SELECT column_name FROM information_schema.columns WHERE table_name = 'numbers'", token);
        _ = await db.WriteAsync(
            static (tx, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                _ = tx.Create(new TableDefinition<int, int>("numbers", static number => number).WithColumn("value", static number => number));
                return ValueTask.CompletedTask;
            },
            token);
        var rows = await db.Current.QuerySql("SELECT * FROM fields", token).ToArrayAsync(token);
        await Assert.That(rows[0]["column_name"]).IsEqualTo("value");
        var tables = await db.Current.QuerySql("SELECT * FROM information_schema.tables WHERE table_name = 'numbers'", token).ToArrayAsync(token);
        await Assert.That(tables[0]["is_insertable_into"]).IsEqualTo("NO");
    }
}
