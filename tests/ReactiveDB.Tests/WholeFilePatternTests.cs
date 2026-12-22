// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file SQL readers with lists and local path patterns.</summary>
public sealed class WholeFilePatternTests
{
    /// <summary>Whole-file byte limit for these small fixtures.</summary>
    private const int Limit = 64;

    /// <summary>Whole-file text reader.</summary>
    private const string TextReader = "read_text";

    /// <summary>Whole-file binary reader.</summary>
    private const string BlobReader = "read_blob";

    /// <summary>First nested filename.</summary>
    private const string First = "parts/a/one.txt";

    /// <summary>Second nested filename.</summary>
    private const string Second = "parts/z/two.txt";

    /// <summary>Each input occurrence produces a row in the order supplied, including duplicates.</summary>
    /// <param name="reader">Whole-file table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TextReader)]
    [Arguments(BlobReader)]
    public async Task ListPreservesOrderAndDuplicates(string reader)
    {
        using var root = new TransferRoot();
        await CreateFilesAsync(root);
        var sql = $"SELECT filename, content, size FROM {reader}(['{Second}', '{First}', '{Second}'])";
        var rows = await root.Database.QueryFilesSqlAsync(sql, new(Limit), CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(rows, [(Second, "B"), (First, "A"), (Second, "B")], reader == TextReader);
    }

    /// <summary>Recursive patterns yield portable relative filenames sorted by path.</summary>
    /// <param name="reader">Whole-file table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TextReader)]
    [Arguments(BlobReader)]
    public async Task RecursiveGlobSortsRelativeNames(string reader)
    {
        using var root = new TransferRoot();
        await CreateFilesAsync(root);
        var sql = $"SELECT filename, content, size FROM {reader}('parts/**/*.txt')";
        var rows = await root.Database.QueryFilesSqlAsync(sql, new(Limit), CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(rows, [("parts/a/deep/third.txt", "C"), (First, "A"), ("parts/top.txt", "T"), (Second, "B")], reader == TextReader);
    }

    /// <summary>SQL doubled quotes identify a real filename and preserve the portable relative spelling.</summary>
    /// <param name="reader">Whole-file table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TextReader)]
    [Arguments(BlobReader)]
    public async Task DoubledQuotesDecodeInPath(string reader)
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("quoted"));
        await File.WriteAllTextAsync(root.Combine("quoted/it's.txt"), "Q");
        var sql = $"SELECT filename, content, size FROM {reader}('quoted/it''s.txt')";
        var rows = await root.Database.QueryFilesSqlAsync(sql, new(Limit), CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(rows, [("quoted/it's.txt", "Q")], reader == TextReader);
    }

    /// <summary>Missing inputs and forbidden paths retain the existing file-query errors.</summary>
    /// <param name="reader">Whole-file table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TextReader)]
    [Arguments(BlobReader)]
    public async Task RejectsMissingAndForbiddenPaths(string reader)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('missing.txt')", CancellationToken.None).ToArrayAsync()).Throws<FileNotFoundException>();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('*.missing')", CancellationToken.None).ToArrayAsync()).Throws<FileNotFoundException>();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('../outside.txt')", CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('https://example.com/data.txt')", CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Verifies order, content and size independently for every row.</summary>
    /// <param name="rows">Returned rows.</param>
    /// <param name="expected">Expected portable names and text.</param>
    /// <param name="text">Whether the content is text instead of a blob.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows, (string Name, string Content)[] expected, bool text)
    {
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["filename"]).IsEqualTo(expected[index].Name);
            object content = text ? expected[index].Content : new Blob(Encoding.UTF8.GetBytes(expected[index].Content));
            await Assert.That(rows[index]["content"]).IsEqualTo(content);
            await Assert.That(rows[index]["size"]).IsEqualTo(1L);
        }
    }

    /// <summary>Creates four one-byte files at distinct levels and in non-sorted order.</summary>
    /// <param name="root">Granted root.</param>
    /// <returns>Test completion.</returns>
    private static async Task CreateFilesAsync(TransferRoot root)
    {
        _ = Directory.CreateDirectory(root.Combine("parts/a/deep"));
        _ = Directory.CreateDirectory(root.Combine("parts/z"));
        await File.WriteAllTextAsync(root.Combine(Second), "B");
        await File.WriteAllTextAsync(root.Combine("parts/top.txt"), "T");
        await File.WriteAllTextAsync(root.Combine("parts/a/deep/third.txt"), "C");
        await File.WriteAllTextAsync(root.Combine(First), "A");
    }
}
