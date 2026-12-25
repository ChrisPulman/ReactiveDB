// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Writes C# for tables and queries of real databases.</summary>
public sealed class CSharpSampleTests
{
    /// <summary>Tables with difficult names and many types.</summary>
    private const string Tables = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, full_name VARCHAR(40) NOT NULL, joined DATE, credit DECIMAL(10,2), customer VARCHAR(10), is_new BOOLEAN NOT NULL);
        INSERT INTO customers VALUES (1, 'Ana', '2026-01-02', 12.5, NULL, true), (2, 'Ben', NULL, NULL, 'x', false);
        CREATE TABLE empty_ones (id BIGINT PRIMARY KEY, note VARCHAR(10));
        CREATE TABLE profiles (customer_id INTEGER PRIMARY KEY, bio VARCHAR(60), FOREIGN KEY (customer_id) REFERENCES customers(id));
        """;

    /// <summary>Types whose values providers return in different forms, with and without a row.</summary>
    private const string ProviderTables = """
        CREATE TABLE visits (id INTEGER PRIMARY KEY, day DATE, starts TIME, small SMALLINT, at TIMESTAMP NULL, ratio DOUBLE PRECISION, price DECIMAL(10,2) NOT NULL);
        INSERT INTO visits VALUES (1, '2026-01-02', '10:20:30', 7, '2026-01-02 03:04:05', 0.5, 12.5);
        CREATE TABLE plans (id INTEGER PRIMARY KEY, day DATE, starts TIME, small SMALLINT, at TIMESTAMP NULL, ratio DOUBLE PRECISION, price DECIMAL(10,2) NOT NULL);
        """;

    /// <summary>The code of a ReactiveDB table has the types, the prepared insert and the subscription.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NativeTableIsComplete() => ModelSources.RunAsync(ModelSources.Native, Tables, static async (session, _) =>
    {
        var code = await CSharpReader.TableAsync(session, await DescribeAsync(session, "customers"), CancellationToken.None);
        await Assert.That(code).Contains("internal sealed record Customer(int Id, string FullName, DateOnly? Joined, decimal? Credit, string? CustomerValue, bool IsNew);");
        await Assert.That(code).Contains("SqlParameters.Prepare(\"INSERT INTO main.customers (id, full_name, joined, credit, customer, is_new) VALUES (?, ?, ?, ?, ?, ?)\")");
        await Assert.That(code).Contains("new Customer(").And.Contains("(DateOnly?)row[\"joined\"]").And.Contains("database.ObserveQuery(");
        var empty = await CSharpReader.TableAsync(session, await DescribeAsync(session, "empty_ones"), CancellationToken.None);
        await Assert.That(empty).Contains("record EmptyOne(long Id, string? Note)");
        var query = await CSharpReader.QueryAsync(session, "Query 1", "SELECT city, count(*) AS \"number of\"\nFROM (SELECT 'a\"b' AS city) t GROUP BY city;", CancellationToken.None);
        await Assert.That(query).Contains("record Query1Row(string City, long NumberOf)").And.Contains("\"\"\"").And.DoesNotContain("Insert");
        await TestContext.Current!.OutputWriter.WriteLineAsync(code);
        await TestContext.Current!.OutputWriter.WriteLineAsync(query);
    });

    /// <summary>The code for other sources uses the types that their providers return.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ProviderTablesUseProviderTypes(string adapter) => ModelSources.RunAsync(adapter, Tables, static async (session, schema) =>
    {
        var code = await CSharpReader.TableAsync(session, await session.Catalog!.DescribeAsync(new(CatalogKind.Table, "customers", schema?.Name), CancellationToken.None), CancellationToken.None);
        await Assert.That(code).StartsWith("using System.Data.Common;\nusing ReactiveDB;\n\n").And.Contains("record Customer(");
        await Assert.That(code).Contains("string FullName").And.Contains("database.QuerySqlAsync(").And.Contains("[\"@FullName\"] = row.FullName");
        var profiles = await CSharpReader.TableAsync(session, await session.Catalog!.DescribeAsync(new(CatalogKind.Table, "profiles", schema?.Name), CancellationToken.None), CancellationToken.None);
        await Assert.That(profiles).Contains("[\"@CustomerId\"] = row.CustomerId");
        await TestContext.Current!.OutputWriter.WriteLineAsync(code);
    });

    /// <summary>Dates, times and numbers are read in the form that the provider returns, also for a table without rows.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ValuesAreReadAsTheProviderReturnsThem(string adapter) => ModelSources.RunAsync(adapter, ProviderTables, async (session, schema) =>
    {
        foreach (var name in (string[])["visits", "plans"])
        {
            var code = await CSharpReader.TableAsync(session, await session.Catalog!.DescribeAsync(new(CatalogKind.Table, name, schema?.Name), CancellationToken.None), CancellationToken.None);
            await TestContext.Current!.OutputWriter.WriteLineAsync(code);
            await Assert.That(code).Contains(adapter is Servers.Sqlite ? "string? Day, string? Starts" : "DateOnly? Day, TimeOnly? Starts");
            await Assert.That(code).Contains(adapter is Servers.MySql ? "row.IsDBNull(1) ? null : DateOnly.FromDateTime(row.GetDateTime(1))" : "row.IsDBNull(1) ? null : ");
            await Assert.That(code).Contains(adapter is Servers.Sqlite ? "row.GetDouble(6)" : "row.GetDecimal(6)");
        }
    });

    /// <summary>SQL Server writes the row version itself, so the record has it and the insert leaves it out.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertLeavesOutRowVersions()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync("CREATE TABLE parts (id INTEGER PRIMARY KEY, version ROWVERSION)", CancellationToken.None);
        var code = await CSharpReader.TableAsync(session, await session.Catalog!.DescribeAsync(new(CatalogKind.Table, "parts", scope.Schema), CancellationToken.None), CancellationToken.None);
        await Assert.That(code).Contains("record Part(int Id, byte[] Version)").And.Contains("[\"@Id\"] = row.Id").And.DoesNotContain("row.Version");
    }

    /// <summary>Reads the definition of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    private static async Task<ReactiveDB.UI.Data.Schema.TableModel> DescribeAsync(IDataSession session, string name) =>
        await session.Catalog!.DescribeAsync(new(CatalogKind.Table, name, "main"), CancellationToken.None);
}
