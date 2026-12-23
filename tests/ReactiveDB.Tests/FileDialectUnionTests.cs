// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV dialect options compose with file schema union and virtual metadata.</summary>
public sealed class FileDialectUnionTests
{
    /// <summary>The text field name.</summary>
    private const string NameColumn = "name";

    /// <summary>The numeric field name.</summary>
    private const string AmountColumn = "amount";

    /// <summary>The partition field name.</summary>
    private const string RegionColumn = "region";

    /// <summary>The decoded partition text.</summary>
    private const string DecodedRegion = "North West";

    /// <summary>Common reader options across reordered physical headers.</summary>
    private const string Options = "header=true,delim=';',quote='|',nullstr='NA',skip=1,sample_size=-1,union_by_name=true,hive_partitioning=true";

    /// <summary>The first root-relative input name.</summary>
    private const string First = "region=North%20West/a.csv";

    /// <summary>The second root-relative input name.</summary>
    private const string Second = "region=North%20West/b.csv";

    /// <summary>The expected physical row count.</summary>
    private const int RowCount = 3;

    /// <summary>Reordered headers retain typed values, custom quoted fields and partition/filename metadata.</summary>
    /// <param name="filename">Virtual filename option.</param>
    /// <param name="column">Virtual filename column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("true", "filename")]
    [Arguments("'source_path'", "source_path")]
    public async Task DialectUnionAndMetadata(string filename, string column)
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("region=North%20West"));
        await File.WriteAllTextAsync(root.Combine(First), "ignored preamble\nid;name;amount\n1;|alpha;beta|;10\n2;NA;20\n", CancellationToken.None);
        await File.WriteAllTextAsync(root.Combine(Second), "ignored preamble\namount;name;id\n30;|gamma||delta|;3\n", CancellationToken.None);
        var source = $"read_csv_auto('**/*.csv',{Options},filename={filename})";
        var sql = $"SELECT CAST(id AS VARCHAR) AS id, name, CAST(amount AS VARCHAR) AS amount, region, {column} FROM {source} ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["id"]).IsEqualTo("1");
        await Assert.That(rows[0][NameColumn]).IsEqualTo("alpha;beta");
        await Assert.That(rows[0][AmountColumn]).IsEqualTo("10");
        await Assert.That(rows[1][NameColumn]).IsNull();
        await Assert.That(rows[1][AmountColumn]).IsEqualTo("20");
        await Assert.That(rows[2]["id"]).IsEqualTo("3");
        await Assert.That(rows[2][NameColumn]).IsEqualTo("gamma|delta");
        await Assert.That(rows[2][AmountColumn]).IsEqualTo("30");
        foreach (var row in rows)
        {
            await Assert.That(row[RegionColumn]).IsEqualTo(DecodedRegion);
        }

        await Assert.That(rows[0][column]).IsEqualTo(First);
        await Assert.That(rows[1][column]).IsEqualTo(First);
        await Assert.That(rows[2][column]).IsEqualTo(Second);
        var grouped = await root.Database.QueryFilesSqlAsync(
            $"SELECT region, CAST(SUM(amount) AS VARCHAR) AS total, COUNT(name) AS named FROM {source} GROUP BY region",
            CancellationToken.None).SingleAsync();
        await Assert.That(grouped[RegionColumn]).IsEqualTo(DecodedRegion);
        await Assert.That(grouped["total"]).IsEqualTo("60");
        const long named = 2;
        await Assert.That(grouped["named"]).IsEqualTo(named);
    }
}
