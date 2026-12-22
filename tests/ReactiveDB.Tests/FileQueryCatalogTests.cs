// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file scans retain application bindings and private catalog isolation.</summary>
public sealed class FileQueryCatalogTests
{
    /// <summary>Doubled application result.</summary>
    private const int Doubled = 4;

    /// <summary>Application scalars remain active alongside private file scans and catalog joins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ApplicationBindingsAndCatalogSourceRemainAvailable()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("input.csv"), "id\n2\n");
        var function = ApplicationScalarFunction.Create<int, int>("app_double_it", static value => value + value);
        var database = new Database([new ApplicationScalarExtension("business", "1.0.0", [function])]) { FileTransferRoot = root.Path };
        _ = await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE catalog(id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO catalog VALUES (2)", CancellationToken.None);
        const string sql = "SELECT app_double_it(c.id) AS result FROM catalog c "
            + "JOIN read_csv('input.csv', columns={'id':'INTEGER'}) f ON c.id = f.id";
        var row = await database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(Doubled);
    }
}
