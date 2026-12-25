// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of data files.</summary>
public sealed class FileTableCatalogTests
{
    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>File that stores its row count.</summary>
    private const string Parquet = "sales.parquet";

    /// <summary>File that is not what its name says.</summary>
    private const string Damaged = "damaged.parquet";

    /// <summary>Files are described with SQL types, sizes and stored row counts, and a damaged file does not hide the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesFiles()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory);
        await Assert.That(CatalogText.Items(await CatalogText.ChildrenAsync(session.Catalog, null))).IsEqualTo("""
            Table damaged.parquet | Parquet
            Table events.jsonl | JSON Lines
            Table sales | Avro · sales.avro
            Table sales.csv | CSV
            Table sales.parquet | Parquet
            Table *.parquet | Parquet · 2 files as one table
            """);
        var tables = await session.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(tables)).IsEqualTo("""
            Table *.parquet
            Table damaged.parquet
            Table events.jsonl
              id: BIGINT
              at: VARCHAR
            Table sales
              id: INTEGER
              name: VARCHAR
              price: DOUBLE
            Table sales.csv
              id: BIGINT
              name: VARCHAR
              price: DOUBLE
            Table sales.parquet rows 2!
              id: INTEGER
              name: VARCHAR
              price: DOUBLE
            """);
        var parquet = await session.DescribeAsync(new(CatalogKind.Table, Parquet), CancellationToken.None);
        await Assert.That(parquet.Bytes).IsEqualTo(new FileInfo(directory.File(Parquet)).Length);
        await Assert.That(parquet.ReadOnlyReason).StartsWith("Files are read only.");
        await Assert.That(parquet.Definition).IsNull();
        await Assert.That(async () => await session.DescribeAsync(new(CatalogKind.Table, Damaged), CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await session.DescribeAsync(new(CatalogKind.Table, "missing.csv"), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>A search finds files at once, and columns after a file was opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Searches()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory);
        var catalog = session.Catalog;
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("sales.p", SearchLimit, CancellationToken.None))).IsEqualTo("Table sales.parquet | Parquet");
        await Assert.That(await catalog.SearchAsync("price", SearchLimit, CancellationToken.None)).IsEmpty();
        _ = await CatalogText.ChildrenAsync(catalog, new(CatalogKind.Table, Parquet));
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("price", SearchLimit, CancellationToken.None))).IsEqualTo("Column sales.parquet.price | DOUBLE");
        await Assert.That(await catalog.DependentsAsync(new(CatalogKind.Table, Parquet), CancellationToken.None)).IsEmpty();
    }

    /// <summary>Opens a directory with several formats.</summary>
    /// <param name="directory">Destination.</param>
    /// <returns>The session.</returns>
    private static async Task<FileSession> OpenAsync(TemporaryDirectory directory)
    {
        foreach (var name in (string[])["sales.csv", Parquet, "sales.avro"])
        {
            var path = directory.File(name);
            await ExportFormat.ForPath(path)!.SaveAsync(SessionReader.Rows("id,name,price", "1|one|1.5;2|NULL|2.5"), path, CancellationToken.None);
        }

        await File.WriteAllTextAsync(directory.File("events.jsonl"), "{\"id\":1,\"at\":\"noon\"}\n");
        await File.WriteAllTextAsync(directory.File(Damaged), "damaged");
        return await FileSession.OpenAsync(directory.Path, CancellationToken.None);
    }
}
