// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Caller supplied binary input queries.</summary>
public sealed class BlobReadQueryTests
{
    /// <summary>Malformed UTF8 payload.</summary>
    private static readonly byte[] InvalidUtf8 = [byte.MaxValue];

    /// <summary>Projects text and supplied metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TextMetadata()
    {
        const int Limit = 32;
        const long ExpectedSize = 5;
        await using var stream = new MemoryStream("hello"u8.ToArray());
        var rows = await stream.QueryBlobReadAsync("SELECT content, size, filename, last_modified FROM read_text('input')", "example", null, Limit, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["content"]).IsEqualTo("hello");
        await Assert.That(rows[0]["size"]).IsEqualTo(ExpectedSize);
        await Assert.That(rows[0]["filename"]).IsEqualTo("example");
        await Assert.That(rows[0]["last_modified"]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Preserves binary data, quoted tokens and empty input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Binary()
    {
        await using var stream = new MemoryStream();
        const string Query = "SELECT content, 'read_text(''input'')' AS label FROM READ_BLOB('input')";
        var rows = await stream.QueryBlobReadAsync(Query, string.Empty, DateTimeOffset.UnixEpoch, 0, CancellationToken.None).ToArrayAsync();
        await Assert.That(((Blob)rows[0]["content"]!).Bytes.Length).IsEqualTo(0);
        await Assert.That(rows[0]["label"]).IsEqualTo("read_text('input')");
    }

    /// <summary>Rejects invalid inputs and decoding and enforces limits and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        const string Query = "SELECT * FROM read_text('input')";
        await using var stream = new MemoryStream(InvalidUtf8);
        await Assert.That(static () => ((Stream)null!).QueryBlobReadAsync(Query, string.Empty, null, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryBlobReadAsync(null!, string.Empty, null, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryBlobReadAsync(Query, null!, null, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryBlobReadAsync(Query, string.Empty, null, -1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.QueryBlobReadAsync("SELECT * FROM input", string.Empty, null, 1, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => stream.QueryBlobReadAsync("SELECT * FROM read_blob('input'), read_text('input')", string.Empty, null, 1, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await stream.QueryBlobReadAsync(Query, string.Empty, null, 1, CancellationToken.None).ToArrayAsync()).Throws<System.Text.DecoderFallbackException>();
        stream.Position = 0;
        await Assert.That(async () => await stream.QueryBlobReadAsync(Query, string.Empty, null, 0, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(async () => await stream.QueryBlobReadAsync(Query, string.Empty, null, 1, new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(() => closed.QueryBlobReadAsync(Query, string.Empty, null, 1, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Combines caller and enumeration cancellation tokens.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumerationToken()
    {
        using var queryCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        await using var stream = new MemoryStream();
        var query = stream.QueryBlobReadAsync("SELECT size FROM read_blob('input')", string.Empty, null, 0, queryCancellation.Token);
        await foreach (var row in query.WithCancellation(enumerationCancellation.Token))
        {
            await Assert.That(row["size"]).IsEqualTo(0L);
        }
    }
}
