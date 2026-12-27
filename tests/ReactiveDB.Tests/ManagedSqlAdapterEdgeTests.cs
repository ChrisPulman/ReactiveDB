// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises managed SQL adapter error and layout edges.</summary>
public sealed class ManagedSqlAdapterEdgeTests
{
    /// <summary>Declared integer type.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Value in the first workbook column.</summary>
    private const int Id = 7;

    /// <summary>Value outside the narrow reader's layout.</summary>
    private const int Extra = 8;

    /// <summary>Malformed input is reported by the managed Avro and ORC decoders.</summary>
    /// <param name="format">Managed file format.</param>
    /// <param name="errorType">Exception produced by that format's decoder.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("avro", typeof(InvalidDataException))]
    [Arguments("orc", typeof(FormatException))]
    public async Task MalformedManagedInputPropagatesDecoderFailure(string format, Type errorType)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine($"data.{format}"), [0x01, 0x02, 0x03, 0x04]);
        var reader = format == "avro"
            ? AvroFile.CreateSqlReader(new Dictionary<string, string> { ["id"] = Integer })
            : OrcFile.CreateSqlReader(new Dictionary<string, string> { ["id"] = Integer });
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { [$"read_{format}"] = reader } };

        var failure = await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_{format}('data.{format}')", options, CancellationToken.None).ToArrayAsync())
            .Throws<Exception>();
        await Assert.That(failure!.GetType()).IsEqualTo(errorType);
    }

    /// <summary>Workbook SQL rows pad short rows and reject rows wider than their declared layout.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkbookSqlReaderPadsShortRowsAndRejectsWideRows()
    {
        using var root = new TransferRoot();
        await using (var stream = File.Create(root.Combine("short.xlsx")))
        {
            object?[][] rows = [[Id]];
            await ExcelWorkbook.WriteTypedAsync(stream, rows.ToAsyncEnumerable(), CancellationToken.None);
        }

        var paddedReader = ExcelWorkbook.CreateSqlReader(new Dictionary<string, string> { ["id"] = Integer, ["missing"] = Integer });
        var paddedOptions = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["read_xlsx"] = paddedReader } };
        var padded = await root.Database.QueryFilesSqlAsync("SELECT * FROM read_xlsx('short.xlsx')", paddedOptions, CancellationToken.None).ToArrayAsync();
        await Assert.That(padded.Length).IsEqualTo(1);
        await Assert.That(padded[0]["id"]).IsEqualTo(Id);
        await Assert.That(padded[0]["missing"]).IsNull();

        await using (var stream = File.Create(root.Combine("wide.xlsx")))
        {
            object?[][] rows = [[Id, Extra]];
            await ExcelWorkbook.WriteTypedAsync(stream, rows.ToAsyncEnumerable(), CancellationToken.None);
        }

        var narrowReader = ExcelWorkbook.CreateSqlReader(new Dictionary<string, string> { ["id"] = Integer });
        var narrowOptions = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["read_xlsx"] = narrowReader } };
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM read_xlsx('wide.xlsx')", narrowOptions, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
