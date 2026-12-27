// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks granted directories and referenced files whose names contain pattern characters.</summary>
public sealed class ManagedSqlLiteralPathTests
{
    /// <summary>Reads a table below a granted directory with a literal pattern character.</summary>
    /// <param name="name">Directory name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("data[1]")]
    [Arguments("data{x}")]
    public async Task GrantedDirectoryIsLiteral(string name)
    {
        using var root = new TransferRoot();
        var directory = root.Combine(name);
        var table = await DeltaLogFixture.NumbersAsync(1, DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata, """{"add":{"path":"part[0].parquet"}}""");
        _ = table.Files.Remove(DeltaLogFixture.DataPath, out var content);
        table.Files["part[0].parquet"] = content!;
        await table.ExtractAsync(Path.Combine(directory, "table"));
        var database = new Database { FileTransferRoot = directory };
        var reader = DeltaLakeSnapshot.CreateSqlReader(new Dictionary<string, string> { ["n"] = "INTEGER" }, 0);
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["delta_scan"] = reader } };

        var rows = await LakehouseFixture.DescribeAsync(database.QueryFilesSqlAsync("SELECT n FROM delta_scan('table')", options, CancellationToken.None));

        await Assert.That(string.Concat(rows)).IsEqualTo("{n:0}");
        await Assert.That(async () => await database.QueryFilesSqlAsync("SELECT n FROM delta_scan('tab*')", options, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
    }
}
