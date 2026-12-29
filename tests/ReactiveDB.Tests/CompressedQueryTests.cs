// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks explicit compressed readers and expansion ceilings.</summary>
public sealed class CompressedQueryTests
{
    /// <summary>Checks compressed query validation and cancellation preserve source ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidationAndCancellation()
    {
        const int ceiling = 1024;
        const string sql = "SELECT * FROM read_csv_auto('input')";
        await using var input = new MemoryStream();
        await Assert.That(async () => await input.QueryCsvAutoAsync((QueryCompression)(-1), ceiling, sql, CancellationToken.None)
            .ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await input.QueryCsvAutoAsync(QueryCompression.GZip, 0, sql, CancellationToken.None)
            .ToArrayAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await input.QueryCsvAutoAsync(QueryCompression.GZip, ceiling, null!, CancellationToken.None)
            .ToArrayAsync()).Throws<ArgumentNullException>();
        Stream missing = null!;
        await Assert.That(async () => await missing.QueryCsvAutoAsync(QueryCompression.GZip, ceiling, sql, CancellationToken.None)
            .ToArrayAsync()).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await input.QueryCsvAutoAsync(QueryCompression.GZip, ceiling, sql, cancellation.Token)
            .ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects invalid GZip input without closing the underlying stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CorruptHeader()
    {
        const int ceiling = 1024;
        await using var input = new MemoryStream("invalid gzip header"u8.ToArray());
        await Assert.That(async () => await input.QueryCsvAutoAsync(QueryCompression.GZip, ceiling, "SELECT * FROM read_csv_auto('input')", CancellationToken.None)
            .ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects a corrupted GZip checksum during CSV sampling.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CorruptFooter()
    {
        const int checksumOffset = 8;
        const int ceiling = 1024;
        await using var input = await Compress("id,name\n1,Ada\n"u8.ToArray(), QueryCompression.GZip);
        input.GetBuffer()[input.Length - checksumOffset] ^= 1;
        await Assert.That(async () => await input.QueryCsvAutoAsync(QueryCompression.GZip, ceiling, "SELECT id FROM read_csv_auto('input')", CancellationToken.None)
            .ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>A gzip member that is cut at any place is reported as truncated, and only bytes of the original are read before that.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CutMemberHasNoFalseData()
    {
        const int blocks = 50;
        var text = new System.Text.StringBuilder();
        for (var block = 0; block < blocks; block++)
        {
            _ = text.Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(BitConverter.GetBytes(block))));
        }

        var original = System.Text.Encoding.ASCII.GetBytes(text.ToString());
        await using var compressed = await Compress(original, QueryCompression.GZip);
        var member = compressed.ToArray();
        var wrong = new List<string>();
        for (var length = 1; length < member.Length; length++)
        {
            await using var stream = new BoundedDecodedStream(
                new GZipStream(new GzipFrameSource(new MemoryStream(member, 0, length)), CompressionMode.Decompress),
                long.MaxValue);
            await using var decoded = new MemoryStream();
            var message = string.Empty;
            try
            {
                await stream.CopyToAsync(decoded);
            }
            catch (InvalidDataException error)
            {
                message = error.Message;
            }

            if (message != "Truncated gzip member." || !original.AsSpan().StartsWith(decoded.ToArray()))
            {
                wrong.Add($"{length}: {decoded.Length} {message}");
            }
        }

        await Assert.That(string.Join('\n', wrong)).IsEmpty();
    }

    /// <summary>Covers forward-only stream entry points and cumulative limits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundedStreamContract()
    {
        const int budget = 3;
        await using var stream = new BoundedDecodedStream(new MemoryStream("abcd"u8.ToArray()), budget);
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
        await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).IsEqualTo(buffer.Length);
        Func<byte[], int, int, CancellationToken, Task<int>> arrayRead = stream.ReadAsync;
        await Assert.That(await arrayRead(buffer, 0, buffer.Length, CancellationToken.None)).IsEqualTo(buffer.Length);
        await Assert.That(await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(buffer.Length);
        await Assert.That(() => stream.ReadByte()).Throws<InvalidDataException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await stream.ReadAsync(buffer.AsMemory(), cancellation.Token)).Throws<OperationCanceledException>();
        await using var exact = new BoundedDecodedStream(new MemoryStream(buffer), buffer.Length);
        await Assert.That(await exact.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(buffer.Length);
        await Assert.That(await exact.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(0);
    }

    /// <summary>Preserves JSON and CSV results while leaving caller streams open.</summary>
    /// <param name="compression">Compression framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(QueryCompression.GZip)]
    [Arguments(QueryCompression.Brotli)]
    [Arguments(QueryCompression.ZLib)]
    public async Task QueriesAndBounds(QueryCompression compression)
    {
        const int sample = 1;
        const int ceiling = 1024;
        const string jsonSql = "SELECT name FROM read_json_auto('input')";
        const string column = "name";
        await using var json = await Compress("[{\"name\":\"Ada\"}]"u8.ToArray(), compression);
        var row = await json.QueryJsonAutoAsync(compression, ceiling, sample, ceiling, jsonSql, CancellationToken.None).SingleAsync();
        await Assert.That(row[column]).IsEqualTo("Ada");
        await Assert.That(json.CanRead).IsTrue();
        await using var csv = await Compress("name,id\nAda,1\n"u8.ToArray(), compression);
        row = await csv.QueryCsvAutoAsync(compression, ceiling, "SELECT name FROM read_csv_auto('input')", CancellationToken.None).SingleAsync();
        await Assert.That(row[column]).IsEqualTo("Ada");
        await Assert.That(csv.CanRead).IsTrue();
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        json.Position = 0;
        csv.Position = 0;
        _ = await json.QueryJsonAutoAsync(compression, ceiling, -1, ceiling, jsonSql, query.Token).FirstAsync(enumeration.Token);
        _ = await csv.QueryCsvAutoAsync(compression, ceiling, "SELECT name FROM read_csv_auto('input')", query.Token).FirstAsync(enumeration.Token);
        await Assert.That(csv.CanRead).IsTrue();
        json.Position = 0;
        await Assert.That(async () => await json.QueryJsonAutoAsync(compression, sample, sample, ceiling, jsonSql, CancellationToken.None)
            .ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(json.CanRead).IsTrue();
    }

    /// <summary>Creates a compressed fixture with an owned memory stream.</summary>
    /// <param name="bytes">Plaintext bytes.</param>
    /// <param name="compression">Compression framing.</param>
    /// <returns>Compressed stream positioned at zero.</returns>
    private static async Task<MemoryStream> Compress(byte[] bytes, QueryCompression compression)
    {
        var output = new MemoryStream();
        await using (Stream encoder = compression switch
        {
            QueryCompression.GZip => new GZipStream(output, CompressionMode.Compress, leaveOpen: true),
            QueryCompression.Brotli => new BrotliStream(output, CompressionMode.Compress, leaveOpen: true),
            _ => new ZLibStream(output, CompressionMode.Compress, leaveOpen: true),
        })
        {
            await encoder.WriteAsync(bytes);
        }

        output.Position = 0;
        return output;
    }
}
