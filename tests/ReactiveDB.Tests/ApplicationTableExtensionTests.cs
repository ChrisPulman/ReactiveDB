// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application table bundle registration and activation.</summary>
public sealed class ApplicationTableExtensionTests
{
    /// <summary>Version shared by the test bundles.</summary>
    private const string Version = "1.0.0";

    /// <summary>Table bundle identifier.</summary>
    private const string BundleName = "sensors";

    /// <summary>Second fixture identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Table function used to probe activation.</summary>
    private const string Probe = "SELECT id FROM app_readings(1)";

    /// <summary>Function name used by registration validation.</summary>
    private const string FunctionName = "app_readings";

    /// <summary>Installed bundles remain unavailable until loaded and isolated per database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InstallLoadAndIsolation()
    {
        var extension = new ApplicationTableExtension(BundleName, Version, [CreateFunction()]);
        var database = new Database([], [extension]);
        var isolated = new Database([], [extension]);
        await Assert.That(async () => await database.Current.QuerySql(Probe, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync("INSTALL sensors", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(Probe, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync("LOAD sensors", CancellationToken.None);
        var rows = await database.Current.QuerySql(Probe, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(expectedCount);
        await Assert.That(async () => await isolated.Current.QuerySql(Probe, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(Probe, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("LOAD missing", CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Scalar and table bundles remain available together after both are loaded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarAndTableBundlesCoexist()
    {
        var scalar = new ApplicationScalarExtension("business", Version, [ApplicationScalarFunction.Create<int, int>("app_twice", static value => value + value)]);
        var table = new ApplicationTableExtension(BundleName, Version, [CreateFunction()]);
        var database = new Database([scalar], [table]);
        _ = await database.ExecuteSqlAsync("LOAD sensors", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        const string sql = "SELECT app_twice(id) AS doubled FROM app_readings(1) WHERE id = 2";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int expected = 4;
        await Assert.That(row["doubled"]).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed registration and duplicate or missing bundles.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegistrationValidation()
    {
        ApplicationTableColumn[] columns = [new("id", typeof(int))];
        foreach (var name in new[] { string.Empty, "invalid", "app_", "app_bad-name", "app_é" })
        {
            await Assert.That(() => new ApplicationTableFunction(name, [], columns, Read)).Throws<ArgumentException>();
        }

        await Assert.That(() => new ApplicationTableFunction(FunctionName, [typeof(object)], columns, Read)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [], Read)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationTableFunction(FunctionName, [], [new("id", typeof(int)), new("ID", typeof(int))], Read)).Throws<ArgumentException>();
        await Assert.That(() => new ApplicationTableFunction(FunctionName, [], columns, null!)).Throws<ArgumentNullException>();
        var function = CreateFunction();
        await Assert.That(() => new ApplicationTableExtension(BundleName, Version, [function, function])).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationTableExtension(BundleName, Version, null!)).Throws<ArgumentNullException>();
        var extension = new ApplicationTableExtension(BundleName, Version, [function]);
        await Assert.That(() => new Database([], [extension, extension])).Throws<InvalidOperationException>();
        await Assert.That(static () => new Database([], [null!])).Throws<ArgumentNullException>();
    }

    /// <summary>Creates the registered test function.</summary>
    /// <returns>Function with one integer argument and output column.</returns>
    private static ApplicationTableFunction CreateFunction() => new(FunctionName, [typeof(int)], [new("id", typeof(int))], Read);

    /// <summary>Supplies a batch containing two article identifiers.</summary>
    /// <param name="scan">Bound scan information.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>A sequence containing one batch.</returns>
    private static IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, CancellationToken token)
    {
        IReadOnlyList<object?[]>[] batches = [new object?[][] { [1], [SecondId] }];
        return batches.ToAsyncEnumerable();
    }
}
