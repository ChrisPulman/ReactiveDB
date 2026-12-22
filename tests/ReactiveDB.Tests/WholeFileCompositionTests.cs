// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file readers within ordinary SQL compositions.</summary>
public sealed class WholeFileCompositionTests
{
    /// <summary>Number of files selected by the content predicate.</summary>
    private const int SelectedFiles = 2;

    /// <summary>Size of the ASCII fixture.</summary>
    private const long FirstSize = 5;

    /// <summary>Size of the UTF-8 fixture in bytes.</summary>
    private const long SecondSize = 8;

    /// <summary>ASCII text fixture.</summary>
    private const string FirstText = "hello";

    /// <summary>UTF-8 text fixture.</summary>
    private const string SecondText = "hello é";

    /// <summary>Joins aliased text, blob and CSV scans and filters on decoded text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinsWholeFilesWithCsv()
    {
        using var root = new TransferRoot();
        await PopulateAsync(root);
        const string sql = "SELECT c.label AS label, t.content AS body, b.content AS payload, t.size AS text_size, b.size AS blob_size "
            + "FROM read_text('*.txt') t JOIN read_blob('*.txt') b ON t.filename = b.filename "
            + "JOIN read_csv('index.csv', header=true, all_varchar=true) c ON c.file = t.filename "
            + "WHERE t.content LIKE 'hello%' ORDER BY c.label";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SelectedFiles);
        await Assert.That(rows[0]["label"]).IsEqualTo("first");
        await Assert.That(rows[0]["body"]).IsEqualTo(FirstText);
        await Assert.That(rows[0]["text_size"]).IsEqualTo(FirstSize);
        await Assert.That(rows[0]["blob_size"]).IsEqualTo(FirstSize);
        await Assert.That(((Blob)rows[0]["payload"]!).Bytes.SequenceEqual("hello"u8)).IsTrue();
        await Assert.That(rows[1]["label"]).IsEqualTo("second");
        await Assert.That(rows[1]["body"]).IsEqualTo(SecondText);
        await Assert.That(rows[1]["text_size"]).IsEqualTo(SecondSize);
        await Assert.That(rows[1]["blob_size"]).IsEqualTo(SecondSize);
        await Assert.That(((Blob)rows[1]["payload"]!).Bytes.SequenceEqual("hello é"u8)).IsTrue();
    }

    /// <summary>Reuses a file-reader CTE in a self-join and aggregates selected byte sizes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReusedCteAndSizeAggregate()
    {
        using var root = new TransferRoot();
        await PopulateAsync(root);
        const string sql = "WITH files AS (SELECT filename, content, size FROM read_text('*.txt')) "
            + "SELECT COUNT(*) AS n, CAST(SUM(a.size) AS BIGINT) AS total "
            + "FROM files a JOIN files b ON a.filename = b.filename WHERE a.content LIKE 'hello%' AND b.size = a.size";
        var row = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo((long)SelectedFiles);
        await Assert.That(row["total"]).IsEqualTo(FirstSize + SecondSize);
    }

    /// <summary>Creates text files and a CSV mapping their relative names to labels.</summary>
    /// <param name="root">Temporary file root.</param>
    /// <returns>Fixture completion.</returns>
    private static async Task PopulateAsync(TransferRoot root)
    {
        await File.WriteAllTextAsync(root.Combine("a.txt"), FirstText);
        await File.WriteAllTextAsync(root.Combine("b.txt"), SecondText);
        await File.WriteAllTextAsync(root.Combine("c.txt"), "skip");
        await File.WriteAllTextAsync(root.Combine("index.csv"), "file,label\na.txt,first\nb.txt,second\nc.txt,third\n");
    }
}
