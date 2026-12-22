// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file byte limits and failures.</summary>
public sealed class WholeFileLimitsTests
{
    /// <summary>Default maximum file size in bytes.</summary>
    private const int DefaultBytes = 16 * 1024 * 1024;

    /// <summary>Byte length of each small binary fixture.</summary>
    private const int SmallBytes = 3;

    /// <summary>Byte length of the Unicode text fixture.</summary>
    private const int Utf8Bytes = 6;

    /// <summary>Whole-file content column.</summary>
    private const string ContentColumn = "content";

    /// <summary>Filename used by the controlled stream.</summary>
    private const string ProbeName = "probe.bin";

    /// <summary>Checks accepted constructor boundaries and the default limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Options_ValidateBoundsAndDefault()
    {
        await Assert.That(new FileQueryOptions(0).MaxWholeFileBytes).IsEqualTo(0);
        await Assert.That(new FileQueryOptions(Array.MaxLength).MaxWholeFileBytes).IsEqualTo(Array.MaxLength);
        await Assert.That(FileQueryOptions.Default.MaxWholeFileBytes).IsEqualTo(DefaultBytes);
        await Assert.That(static () => new FileQueryOptions(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new FileQueryOptions(Array.MaxLength + 1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Allows an empty file at zero bytes and rejects any nonempty file at that limit.</summary>
    /// <param name="function">Whole-file table function.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task ZeroLimit_AllowsOnlyEmptyFiles(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("empty"), []);
        await File.WriteAllBytesAsync(root.Combine("one"), [1]);
        var options = new FileQueryOptions(0);
        var row = await root.Database.QueryFilesSqlAsync($"SELECT size FROM {function}('empty')", options, CancellationToken.None).SingleAsync();
        await Assert.That(row["size"]).IsEqualTo(0L);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT size FROM {function}('one')", options, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Measures UTF-8 bytes rather than characters at the limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TextLimit_UsesUtf8Bytes()
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("unicode.txt"), "é🐇"u8.ToArray());
        const string sql = "SELECT content, size FROM read_text('unicode.txt')";
        var row = await root.Database.QueryFilesSqlAsync(sql, new(Utf8Bytes), CancellationToken.None).SingleAsync();
        await Assert.That(row[ContentColumn]).IsEqualTo("é🐇");
        await Assert.That(row["size"]).IsEqualTo((long)Utf8Bytes);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, new(Utf8Bytes - 1), CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Applies the byte limit separately to every file in a path list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FileList_LimitAppliesPerFile()
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("a.bin"), "abc"u8.ToArray());
        await File.WriteAllBytesAsync(root.Combine("b.bin"), "xyz"u8.ToArray());
        const string sql = "SELECT filename, content, size FROM read_blob(['a.bin', 'b.bin']) ORDER BY filename";
        var rows = await root.Database.QueryFilesSqlAsync(sql, new(SmallBytes), CancellationToken.None).ToArrayAsync();
        const int pairCount = 2;
        await Assert.That(rows.Length).IsEqualTo(pairCount);
        await Assert.That(rows[0]["filename"]).IsEqualTo("a.bin");
        await Assert.That(rows[1]["filename"]).IsEqualTo("b.bin");
        await Assert.That(((Blob)rows[0][ContentColumn]!).Bytes.SequenceEqual("abc"u8)).IsTrue();
        await Assert.That(((Blob)rows[1][ContentColumn]!).Bytes.SequenceEqual("xyz"u8)).IsTrue();
        await Assert.That(rows[0]["size"]).IsEqualTo((long)SmallBytes);
        await Assert.That(rows[1]["size"]).IsEqualTo((long)SmallBytes);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, new(SmallBytes - 1), CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>The overload without explicit options rejects a file one byte above the default cap.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultLimit_RejectsOversizedFile()
    {
        using var root = new TransferRoot();
        await using (var file = File.Create(root.Combine("large.bin")))
        {
            file.SetLength((long)DefaultBytes + 1);
        }

        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT size FROM read_blob('large.bin')", CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Rejects a reported oversized length before allocating or reading its contents.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OversizedHandle_RejectsWithoutLargeAllocationOrReads()
    {
        const long reportedBytes = 256L * 1024 * 1024;
        const long maximumAllocation = 1024 * 1024;
        using var root = new TransferRoot();
        await using var input = new ProbeStream(root.Combine(ProbeName), reportedBytes, reportedBytes, false);
        await Assert.That(async () => await SqlWholeFile.ReadAsync(input, ProbeName, false, 1, CancellationToken.None)).Throws<InvalidDataException>();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var pending = SqlWholeFile.ReadAsync(input, ProbeName, false, 1, CancellationToken.None);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(allocated).IsLessThan(maximumAllocation);
        await Assert.That(input.ReadCalls).IsEqualTo(0);
    }

    /// <summary>Rejects a truncated read and a file whose length changes after reading.</summary>
    /// <param name="earlyEnd">Whether the stream ends before returning the requested byte.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ChangedFile_ThrowsInvalidData(bool earlyEnd)
    {
        using var root = new TransferRoot();
        const int laterLength = 2;
        await using var input = new ProbeStream(root.Combine(ProbeName), 1, laterLength, earlyEnd);
        await Assert.That(async () => await SqlWholeFile.ReadAsync(input, ProbeName, false, laterLength, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(input.ReadCalls).IsEqualTo(1);
    }

    /// <summary>A real handle with controlled lengths and read results.</summary>
    /// <param name="path">Temporary file path.</param>
    /// <param name="initialLength">First reported length.</param>
    /// <param name="laterLength">Length after the first inspection.</param>
    /// <param name="earlyEnd">Whether reads terminate immediately.</param>
    private sealed class ProbeStream(string path, long initialLength, long laterLength, bool earlyEnd) : FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.Read)
    {
        /// <inheritdoc/>
        public override long Length => ReadCalls == 0 ? initialLength : laterLength;

        /// <summary>Gets the number of read attempts.</summary>
        internal int ReadCalls { get; private set; }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadCalls++;
            if (earlyEnd)
            {
                return ValueTask.FromResult(0);
            }

            buffer.Span[0] = 1;
            return ValueTask.FromResult(1);
        }
    }
}
