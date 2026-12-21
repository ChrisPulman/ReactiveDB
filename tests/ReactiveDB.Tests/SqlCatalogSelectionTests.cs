// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection-local USE selection parsing and resolution.</summary>
public sealed class SqlCatalogSelectionTests
{
    /// <summary>Canonical primary catalog name.</summary>
    private const string PrimaryCatalog = "reactivedb";

    /// <summary>Canonical attachment alias, also a primary schema name.</summary>
    private const string Warehouse = "Warehouse";

    /// <summary>Canonical attached schema name.</summary>
    private const string Reports = "Reports";

    /// <summary>Canonical primary-only schema name.</summary>
    private const string LocalOnly = "LocalOnly";

    /// <summary>Default schema name.</summary>
    private const string Main = "main";

    /// <summary>Quoted alias with an embedded quote.</summary>
    private const string QuotedAlias = "a\"b";

    /// <summary>Catalog and schema spelling is canonicalized and aliases take precedence over schema names.</summary>
    /// <param name="sql">USE statement.</param>
    /// <param name="catalog">Expected catalog.</param>
    /// <param name="schema">Expected schema.</param>
    /// <param name="attached">Whether the selected handle is attached.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("USE main", PrimaryCatalog, Main, false)]
    [Arguments("use LOCALONLY;", PrimaryCatalog, LocalOnly, false)]
    [Arguments("USE warehouse", Warehouse, Main, true)]
    [Arguments(" USE /* catalog */ warehouse . REPORTS ; -- trailing", Warehouse, Reports, true)]
    [Arguments("USE REACTIVEDB.localonly", PrimaryCatalog, LocalOnly, false)]
    [Arguments("USE \"a\"\"b\".\"reports\"", QuotedAlias, Reports, true)]
    public async Task ParsesAndCanonicalizes(string sql, string catalog, string schema, bool attached)
    {
        var (primary, other, bindings) = await FixtureAsync();
        var result = SqlCatalogSelection.Parse(sql, primary, bindings, null);
        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Catalog).IsEqualTo(catalog);
        await Assert.That(result.Schema).IsEqualTo(schema);
        await Assert.That(result.Database).IsSameReferenceAs(attached ? other : primary);
        await Assert.That(result.Path.Length).IsEqualTo(1);
        await Assert.That(result.Path[0]).IsEqualTo(schema);
    }

    /// <summary>Unqualified schemas use the current database, while a catalog selection resets its schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CurrentCatalogAndReset()
    {
        var (primary, other, bindings) = await FixtureAsync();
        var current = new SqlCatalogSelection(Warehouse, Reports, other);
        var sameSchema = SqlCatalogSelection.Parse("USE reports", primary, bindings, current);
        var main = SqlCatalogSelection.Parse("USE main", primary, bindings, current);
        var catalog = SqlCatalogSelection.Parse("USE warehouse", primary, bindings, current);
        var root = SqlCatalogSelection.Parse("USE reactivedb", primary, bindings, current);
        await Assert.That(sameSchema!.Catalog).IsEqualTo(Warehouse);
        await Assert.That(sameSchema.Schema).IsEqualTo(Reports);
        await Assert.That(sameSchema.Database).IsSameReferenceAs(other);
        await Assert.That(main!.Catalog).IsEqualTo(Warehouse);
        await Assert.That(main.Schema).IsEqualTo(Main);
        await Assert.That(catalog!.Schema).IsEqualTo(Main);
        await Assert.That(catalog.Database).IsSameReferenceAs(other);
        await Assert.That(root!.Catalog).IsEqualTo(PrimaryCatalog);
        await Assert.That(root.Schema).IsEqualTo(Main);
        await Assert.That(root.Database).IsSameReferenceAs(primary);
        await Assert.That(current.Catalog).IsEqualTo(Warehouse);
        await Assert.That(current.Schema).IsEqualTo(Reports);
        await Assert.That(() => SqlCatalogSelection.Parse("USE localonly", primary, bindings, current)).Throws<KeyNotFoundException>();
    }

    /// <summary>Unknown catalog and schema targets are rejected without falling back to another catalog.</summary>
    /// <param name="sql">USE statement with an unknown target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("USE missing")]
    [Arguments("USE missing.main")]
    [Arguments("USE warehouse.missing")]
    [Arguments("USE reactivedb.reports")]
    public async Task UnknownTargetsAreRejected(string sql)
    {
        var (primary, _, bindings) = await FixtureAsync();
        await Assert.That(() => SqlCatalogSelection.Parse(sql, primary, bindings, null)).Throws<KeyNotFoundException>();
    }

    /// <summary>Malformed USE statements fail as syntax errors.</summary>
    /// <param name="sql">Malformed selection statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("USE")]
    [Arguments("USE ;")]
    [Arguments("USE .main")]
    [Arguments("USE warehouse.")]
    [Arguments("USE warehouse..reports")]
    [Arguments("USE warehouse.reports.extra")]
    [Arguments("USE warehouse extra")]
    [Arguments("USE warehouse; SELECT 1")]
    [Arguments("USE ''")]
    [Arguments("USE \"\"")]
    [Arguments("USE \"unfinished")]
    public async Task MalformedStatementsAreRejected(string sql)
    {
        var (primary, _, bindings) = await FixtureAsync();
        await Assert.That(() => SqlCatalogSelection.Parse(sql, primary, bindings, null)).Throws<FormatException>();
    }

    /// <summary>Unrelated SQL, quoted words and USE-like identifier prefixes are not selection statements.</summary>
    /// <param name="sql">An unrelated statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'USE warehouse'")]
    [Arguments("/* USE warehouse */ SELECT 1")]
    [Arguments("USER")]
    [Arguments("USE_other")]
    [Arguments("USE1")]
    [Arguments("")]
    public async Task UnrelatedStatementsReturnNull(string sql)
    {
        var (primary, _, bindings) = await FixtureAsync();
        await Assert.That(SqlCatalogSelection.Parse(sql, primary, bindings, null)).IsNull();
    }

    /// <summary>Creates independent primary and attached schema catalogs.</summary>
    /// <returns>Handles and aliases for the parser.</returns>
    private static async Task<(SqlAttachedDatabase Primary, SqlAttachedDatabase Other, Dictionary<string, SqlAttachedDatabase> Bindings)> FixtureAsync()
    {
        var primary = new Database();
        var other = new Database();
        _ = await primary.ExecuteBatchAsync("CREATE SCHEMA Warehouse; CREATE SCHEMA LocalOnly", CancellationToken.None);
        _ = await other.ExecuteSqlAsync("CREATE SCHEMA Reports", CancellationToken.None);
        var root = new SqlAttachedDatabase(primary, false);
        var attached = new SqlAttachedDatabase(other, false);
        var bindings = new Dictionary<string, SqlAttachedDatabase>(StringComparer.Ordinal) { [Warehouse] = attached, [QuotedAlias] = attached };
        return (root, attached, bindings);
    }
}
