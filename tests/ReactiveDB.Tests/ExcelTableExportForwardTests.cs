// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks forward-only table exports through independent inspection of the generated package.</summary>
public sealed class ExcelTableExportForwardTests
{
    /// <summary>The table display name.</summary>
    private const string TableName = "Sensors";

    /// <summary>The first column name.</summary>
    private const string FirstColumn = "Id";

    /// <summary>The column name containing XML-sensitive text.</summary>
    private const string SecondColumn = "Value & reading";

    /// <summary>The table width and data row count.</summary>
    private const int Two = 2;

    /// <summary>The resulting header and data range.</summary>
    private const string Reference = "A1:B3";

    /// <summary>The XML attribute carrying table, column and style names.</summary>
    private const string NameAttribute = "name";

    /// <summary>The spreadsheet element namespace.</summary>
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Both exporters emit valid table metadata to a destination that rejects seeking and position queries.</summary>
    /// <param name="typed">Whether to use the typed worksheet exporter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ForwardOnlyTablePackage(bool typed)
    {
        object?[][] data = [[1, "first"], [Two, "second"]];
        object?[][] plain = [["plain"]];
        ExcelWorksheet[] sheets =
        [
            new("Notes", plain.ToAsyncEnumerable()),
            new("Data", data.ToAsyncEnumerable()) { Table = new(TableName, [FirstColumn, SecondColumn]) },
        ];
        await using var storage = new MemoryStream();
        await using (var output = new ForwardOutput(storage))
        {
            if (typed)
            {
                await ExcelWorkbook.WriteSheetsTypedAsync(output, sheets, CancellationToken.None);
            }
            else
            {
                await ExcelWorkbook.WriteSheetsAsync(output, sheets, CancellationToken.None);
            }

            await Assert.That(output.CanWrite).IsTrue();
            await Assert.That(output.CanSeek).IsFalse();
            await Assert.That(storage.Length > 0).IsTrue();
        }

        storage.Position = 0;
        await using var archive = new ZipArchive(storage, ZipArchiveMode.Read, leaveOpen: true);
        await Assert.That(archive.GetEntry("xl/tables/table1.xml")).IsNull();
        var table = (await ReadPartAsync(archive, "xl/tables/table2.xml")).Root!;
        await Assert.That(table.Name).IsEqualTo(Spreadsheet + "table");
        await Assert.That((string?)table.Attribute(NameAttribute)).IsEqualTo(TableName);
        await Assert.That((string?)table.Attribute("displayName")).IsEqualTo(TableName);
        await Assert.That((string?)table.Attribute("ref")).IsEqualTo(Reference);
        await Assert.That((string?)table.Element(Spreadsheet + "autoFilter")?.Attribute("ref")).IsEqualTo(Reference);
        var columns = table.Element(Spreadsheet + "tableColumns")!;
        await Assert.That((string?)columns.Attribute("count")).IsEqualTo("2");
        var declared = new List<XElement>(columns.Elements(Spreadsheet + "tableColumn"));
        await Assert.That(declared.Count).IsEqualTo(Two);
        await Assert.That((string?)declared[0].Attribute(NameAttribute)).IsEqualTo(FirstColumn);
        await Assert.That((string?)declared[1].Attribute(NameAttribute)).IsEqualTo(SecondColumn);
        var style = table.Element(Spreadsheet + "tableStyleInfo")!;
        await Assert.That((string?)style.Attribute(NameAttribute)).IsEqualTo("TableStyleMedium2");
        var worksheet = await ReadPartAsync(archive, "xl/worksheets/sheet2.xml");
        var rows = new List<XElement>(worksheet.Descendants(Spreadsheet + "row"));
        await Assert.That(rows.Count).IsEqualTo(Two + 1);
        var headers = new List<string>();
        foreach (var text in rows[0].Descendants(Spreadsheet + "t"))
        {
            headers.Add(text.Value);
        }

        await Assert.That(headers.Count).IsEqualTo(Two);
        await Assert.That(headers[0]).IsEqualTo(FirstColumn);
        await Assert.That(headers[1]).IsEqualTo(SecondColumn);
    }

    /// <summary>Loads one generated XML part without using the workbook reader.</summary>
    /// <param name="archive">Written workbook package.</param>
    /// <param name="path">Required XML part path.</param>
    /// <returns>The parsed XML document.</returns>
    /// <exception cref="InvalidDataException">The required part is absent.</exception>
    private static async Task<XDocument> ReadPartAsync(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidDataException($"Missing part: {path}");
        await using var stream = await entry.OpenAsync(CancellationToken.None);
        return await XDocument.LoadAsync(stream, LoadOptions.None, CancellationToken.None);
    }

    /// <summary>Exposes only forward writes to borrowed storage.</summary>
    /// <param name="storage">Caller-owned destination storage.</param>
    private sealed class ForwardOutput(Stream storage) : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => storage.CanWrite;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override void Flush() => storage.Flush();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => storage.Write(buffer, offset, count);

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => storage.WriteAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
