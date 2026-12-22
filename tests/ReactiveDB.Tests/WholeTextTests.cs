// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks strict whole-file UTF-8 text reads.</summary>
public sealed class WholeTextTests
{
    /// <summary>File used by the text fixtures.</summary>
    private const string FileName = "payload.txt";

    /// <summary>Read query including content and file metadata.</summary>
    private const string Sql = "SELECT filename, content, size, last_modified FROM read_text('payload.txt')";

    /// <summary>Text output column.</summary>
    private const string Content = "content";

    /// <summary>File size output column.</summary>
    private const string Size = "size";

    /// <summary>Bytes needed by one accented character and one supplementary scalar.</summary>
    private const int UnicodeBytes = 6;

    /// <summary>Preserves Unicode, a leading BOM as text and embedded NUL, with byte-based metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadText_PreservesBomUnicodeAndNul()
    {
        using var root = new TransferRoot();
        const string content = "\uFEFFé🌍\0終\n";
        var bytes = "\uFEFFé🌍\0終\n"u8.ToArray();
        await File.WriteAllBytesAsync(root.Combine(FileName), bytes, CancellationToken.None);

        var row = await root.Database.QueryFilesSqlAsync(Sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["filename"]).IsEqualTo(FileName);
        await Assert.That(row[Content]).IsEqualTo(content);
        await Assert.That(row[Size]).IsEqualTo((long)bytes.Length);
        var modified = await Assert.That(row["last_modified"]).IsTypeOf<DateTimeOffset>();
        await Assert.That(modified.Offset).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>An empty file yields one empty string at a zero-byte limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadText_EmptyFile_AllowsZeroLimit()
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine(FileName), [], CancellationToken.None);
        var row = await root.Database.QueryFilesSqlAsync(Sql, new(0), CancellationToken.None).SingleAsync();
        await Assert.That(row[Content]).IsEqualTo(string.Empty);
        await Assert.That(row[Size]).IsEqualTo(0L);
    }

    /// <summary>Applies the whole-file limit to UTF-8 bytes rather than characters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadText_MultibyteContent_UsesByteLimit()
    {
        using var root = new TransferRoot();
        const string content = "é🌍";
        await File.WriteAllBytesAsync(root.Combine(FileName), "é🌍"u8.ToArray(), CancellationToken.None);
        var row = await root.Database.QueryFilesSqlAsync(Sql, new(UnicodeBytes), CancellationToken.None).SingleAsync();
        await Assert.That(row[Content]).IsEqualTo(content);
        await Assert.That(row[Size]).IsEqualTo((long)UnicodeBytes);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(Sql, new(UnicodeBytes - 1), CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid UTF-8 instead of replacing malformed or incomplete sequences.</summary>
    /// <param name="hex">Encoded malformed input bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FF")]
    [Arguments("80")]
    [Arguments("C0AF")]
    [Arguments("EDA080")]
    [Arguments("F4908080")]
    [Arguments("E282")]
    [Arguments("F09F8C")]
    public async Task ReadText_InvalidUtf8_Throws(string hex)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine(FileName), Convert.FromHexString(hex), CancellationToken.None);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(Sql, CancellationToken.None).ToArrayAsync())
            .Throws<DecoderFallbackException>();
    }
}
