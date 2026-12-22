// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Hive partition and filename virtual columns through public file SQL.</summary>
public sealed class FilePartitionTests
{
    /// <summary>Input CSV with one physical column.</summary>
    private const string Csv = "id\n1\n";

    /// <summary>Root-relative portable filename.</summary>
    private const string Relative = "plain/region=North%20West/day=__HIVE_DEFAULT_PARTITION__/input.csv";

    /// <summary>Discovers decoded Hive text, SQL null and a portable root-relative filename.</summary>
    /// <param name="filename">Filename option value.</param>
    /// <param name="column">Virtual filename column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("true", "filename")]
    [Arguments("'custom'", "custom")]
    public async Task VirtualMetadata(string filename, string column)
    {
        var root = Directory.CreateTempSubdirectory("reactivedb-partitions-");
        try
        {
            await WriteAsync(root.FullName, Relative, Csv);
            var db = new Database { FileTransferRoot = root.FullName };
            var sql = $"SELECT REGION, day, {column} FROM read_csv('**/*.csv',header=true,hive_partitioning=true,filename={filename})";
            var row = await db.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
            await Assert.That(row["REGION"]).IsEqualTo("North West");
            await Assert.That(row["day"]).IsNull();
            await Assert.That(row[column]).IsEqualTo(Relative);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Rejects physical and virtual column name collisions and duplicate partition keys.</summary>
    /// <param name="relative">CSV path below the transfer root.</param>
    /// <param name="csv">CSV content carrying potential conflicting columns.</param>
    /// <param name="options">Virtual column options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("region=x/input.csv", "REGION\nx\n", "hive_partitioning=true")]
    [Arguments("input.csv", "filename\nx\n", "filename=true")]
    [Arguments("input.csv", "custom\nx\n", "filename='custom'")]
    [Arguments("region=x/REGION=y/input.csv", Csv, "hive_partitioning=true")]
    public async Task InvalidMetadataThrows(string relative, string csv, string options)
    {
        var root = Directory.CreateTempSubdirectory("reactivedb-partitions-");
        try
        {
            await WriteAsync(root.FullName, relative, csv);
            var db = new Database { FileTransferRoot = root.FullName };
            var sql = $"SELECT * FROM read_csv('**/*.csv',header=true,{options})";
            await Assert.That(async () => await db.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Writes a CSV fixture underneath the dedicated temporary root.</summary>
    /// <param name="root">Owned temporary directory.</param>
    /// <param name="relative">Root-relative filename.</param>
    /// <param name="content">CSV text.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, CancellationToken.None);
    }
}
