// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks selected range cells resolve shared strings including rich text runs.</summary>
public sealed class ExcelRangeSharedStringsTests
{
    /// <summary>The shared string table with rich and plain entries.</summary>
    private const string Strings = "<sst><si><r><t>North </t></r><r><t>West</t></r></si><si><t>plain</t></si></sst>";

    /// <summary>Shared string keys resolve matching rich text and plain entries within a selected rectangle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResolvesRichTextAndPlainKeys()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='1'><c r='A1' t='s'><v>0</v></c><c r='B1' t='s'><v>1</v></c></row>");
        await AddStringsAsync(stream);
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, "A1:B2", CancellationToken.None).ToArrayAsync();
        const int two = 2;
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[0].Length).IsEqualTo(two);
        await Assert.That(rows[0][0]).IsEqualTo("North West");
        await Assert.That(rows[0][1]).IsEqualTo("plain");
        await Assert.That(rows[1][0]).IsNull();
        await Assert.That(rows[1][1]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A missing shared string key in a selected cell fails without closing caller storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingSelectedKeyFails()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='1'><c r='A1' t='s'><v>99</v></c></row>");
        await AddStringsAsync(stream);
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1", CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Out-of-range shared keys are skipped without decoding their cell payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingUnselectedKeyIsIgnored()
    {
        const string cells = "<row r='1'><c r='A1' t='s'><v>0</v></c><c r='B1' t='s'><v>99</v></c></row>";
        await using var stream = ExcelRangeFixture.Create(cells);
        await AddStringsAsync(stream);
        var row = await ExcelWorkbook.ReadRangeAsync(stream, "A1", CancellationToken.None).SingleAsync();
        await Assert.That(row.Length).IsEqualTo(1);
        await Assert.That(row[0]).IsEqualTo("North West");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Adds shared string metadata to an independent range fixture.</summary>
    /// <param name="stream">Owned writable ZIP storage.</param>
    /// <returns>Metadata update completion.</returns>
    private static async Task AddStringsAsync(MemoryStream stream)
    {
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = archive.CreateEntry("xl/sharedStrings.xml");
            await using var writer = new StreamWriter(await entry.OpenAsync(CancellationToken.None));
            await writer.WriteAsync(Strings.AsMemory(), CancellationToken.None);
        }

        stream.Position = 0;
    }
}
