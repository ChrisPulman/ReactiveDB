// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Replays the retained files on which the Avro, XLSX and SQL file readers failed.</summary>
public sealed class ReaderMutationRegressionTests
{
    /// <summary>Text that is not Unicode raises the documented error of the Avro readers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RetainedAvroFilesAreInvalidData()
    {
        foreach (var bytes in await FilesAsync("avro"))
        {
            await Assert.That(async () => await MalformedInputHarness.DrainAsync(AvroFile.ReadAsync(new MemoryStream(bytes), CancellationToken.None))).Throws<InvalidDataException>();
            await Assert.That(async () =>
            {
                await using var stream = new MemoryStream(bytes);
                var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
                _ = await MalformedInputHarness.DrainAsync(AvroFile.ReadColumnsAsync(stream, index, ["i"], CancellationToken.None));
            }).Throws<InvalidDataException>();
        }
    }

    /// <summary>Wrong numbers and coordinates raise the documented error, and a declared range cannot have billions of cells.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RetainedWorkbooksAreInvalidData()
    {
        foreach (var bytes in await FilesAsync("xlsx"))
        {
            await Assert.That(async () =>
            {
                _ = await MalformedInputHarness.DrainAsync(ExcelWorkbook.ReadAllAsync(new MemoryStream(bytes), CancellationToken.None));
                foreach (var name in await ExcelWorkbook.ReadDefinedNamesAsync(new MemoryStream(bytes), CancellationToken.None))
                {
                    _ = await MalformedInputHarness.DrainAsync(name.ReadRangeAsync(new MemoryStream(bytes), CancellationToken.None));
                }
            }).Throws<InvalidDataException>();
        }
    }

    /// <summary>A table cannot declare more cells than a defined name, and sixteen complete columns are still allowed.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclaredRangesAreBounded()
    {
        const int columns = 17;
        var names = new System.Text.StringBuilder();
        for (var index = 0; index < columns; index++)
        {
            _ = names.Append(System.Globalization.CultureInfo.InvariantCulture, $"<tableColumn name='c{index}'/>");
        }

        await using var large = ExcelTableFixture.Create($"<table displayName='Large' ref='A1:Q1048576' headerRowCount='0'><tableColumns>{names}</tableColumns></table>");
        await Assert.That(async () => await ExcelWorkbook.ReadTableAsync(large, "Large", CancellationToken.None).FirstAsync()).Throws<InvalidDataException>();
        var row = await new ExcelDefinedName("Allowed", "Data!$A$1:$P$1048576", null, false).ReadRangeAsync(ExcelTableFixture.Create(), CancellationToken.None).FirstAsync();
        await Assert.That(row.Length).IsEqualTo(columns - 1);
    }

    /// <summary>The coordinates right behind the last column are refused in rows and ranges.</summary>
    /// <param name="cells">Cells of the first row.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("<c r='XFE1'><v>1</v></c>")]
    [Arguments("<c r='AAAAAAAAAAAAAAAA1'><v>1</v></c>")]
    [Arguments("<c r='1'><v>1</v></c>")]
    [Arguments("<c r='XFD1'/><c><v>1</v></c>")]
    [Arguments("<c><v>one</v></c>")]
    public async Task InvalidCellsAreInvalidData(string cells)
    {
        await using var workbook = ExcelTemporalFixture.Open(cells);
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(workbook, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>The text of a SQL file that is not Unicode raises the format error of its reader.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RetainedSqlFilesAreFormatErrors()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE target (id INTEGER, name VARCHAR)");
        foreach (var bytes in await FilesAsync("csv"))
        {
            await File.WriteAllBytesAsync(root.Combine("input"), bytes);
            await Assert.That(async () => await QueryAsync(root, "SELECT * FROM read_csv('input')")).Throws<FormatException>();
            await Assert.That(async () => await root.ExecuteAsync("COPY target FROM 'input' (FORMAT csv, HEADER)")).Throws<FormatException>();
        }

        foreach (var bytes in await FilesAsync("json"))
        {
            await File.WriteAllBytesAsync(root.Combine("input"), bytes);
            await Assert.That(async () => await QueryAsync(root, "SELECT * FROM read_json('input')")).Throws<JsonException>();
            await Assert.That(async () => await root.ExecuteAsync("COPY target FROM 'input' (FORMAT json)")).Throws<JsonException>();
        }
    }

    /// <summary>Runs a query with a file reader.</summary>
    /// <param name="root">Folder of the file.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<int> QueryAsync(TransferRoot root, string sql) =>
        MalformedInputHarness.DrainAsync(root.Database.Current.QueryFilesSqlAsync(sql, root.Path, CancellationToken.None));

    /// <summary>Reads the retained files of a reader.</summary>
    /// <param name="surface">Folder.</param>
    /// <returns>Contents of at least one file.</returns>
    private static async Task<List<byte[]>> FilesAsync(string surface)
    {
        var contents = new List<byte[]>();
        foreach (var file in MalformedInputHarness.SortedFiles(MalformedInputHarness.Corpus(surface), "*"))
        {
            contents.Add(await File.ReadAllBytesAsync(file));
        }

        await Assert.That(contents.Count).IsGreaterThan(0);
        return contents;
    }
}
