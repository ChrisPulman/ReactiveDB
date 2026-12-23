// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks gzip boundaries independently of the SQL reader.</summary>
public sealed class TextCompressionGzipTests
{
    /// <summary>Verifies the wrapper capabilities, empty reads and a single end marker.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FrameSourceContract()
    {
        await using var input = new MemoryStream("ab"u8.ToArray());
        await using var stream = new GzipFrameSource(input);
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Flush()).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
        var buffer = new byte[1];
        await Assert.That(() => stream.Write(buffer, 0, buffer.Length)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).IsEqualTo(1);
        Func<byte[], int, int, CancellationToken, Task<int>> arrayRead = stream.ReadAsync;
        await Assert.That(await arrayRead(buffer, 0, buffer.Length, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(await stream.ReadAsync(Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(stream.Ended).IsFalse();
        await Assert.That(() => stream.ReadByte()).IsEqualTo(0);
        await Assert.That(stream.Ended).IsTrue();
        await Assert.That(() => stream.ReadByte()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects incomplete trailers and nonmember trailing bytes even on synchronous reads.</summary>
    /// <param name="trailing">Whether to append garbage instead of truncating.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DamagedFinalMember(bool trailing)
    {
        var member = ParquetGzip.Compress("abc"u8.ToArray());
        await using var input = new MemoryStream(trailing ? [.. member, 0, 1] : member[..^1]);
        await using var stream = new BoundedDecodedStream(new GZipStream(new GzipFrameSource(input), CompressionMode.Decompress), member.Length);
        await Assert.That(() => stream.Read([], 0, 0)).IsEqualTo(0);
        await Assert.That(await stream.ReadAsync(Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(() => stream.CopyTo(Stream.Null)).Throws<InvalidDataException>();
    }
}
