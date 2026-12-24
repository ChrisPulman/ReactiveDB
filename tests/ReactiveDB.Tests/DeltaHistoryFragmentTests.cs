// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Delta history parsing across single-byte UTF8 and line-boundary fragments.</summary>
public sealed class DeltaHistoryFragmentTests
{
    /// <summary>Portable multibyte data path.</summary>
    private const string DataPath = "café/😀.parquet";

    /// <summary>Multibyte metadata value.</summary>
    private const string Metadata = "雪😀";

    /// <summary>Physical action count after ignoring blank lines.</summary>
    private const long ActionCount = 3;

    /// <summary>Literal UTF8 fixture split only for readable source lines.</summary>
    private static readonly byte[] Payload =
    [
        .. "\uFEFF \t\r\n\r\n"u8,
        .. " {\"commitInfo\":{\"operation\":\"WRITE\",\"userMetadata\":\"雪😀\"}} \r\n"u8,
        .. "\t\r\n{\"add\":{\"path\":\"café/😀.parquet\",\"dataChange\":true}}\r\n"u8,
        .. "  \n{\"custom\":{\"label\":\"雪😀\"}}"u8,
    ];

    /// <summary>Reads BOM, whitespace, CRLF, blank lines and an unterminated final action without seeking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FragmentedUtf8PreservesActionsAndSummary()
    {
        var streams = new List<SingleByteStream>();
        var keys = new List<string>();
        var commit = await DeltaLakeHistory.ReadAsync(0, 0, Resolve, CancellationToken.None).SingleAsync();
        await Assert.That(commit.ActionCount).IsEqualTo(ActionCount);
        await Assert.That(commit.AddedFiles).IsEqualTo(1L);
        await Assert.That(commit.UserMetadata).IsEqualTo(Metadata);
        await Assert.That(commit.Operation).IsEqualTo("WRITE");
        await Assert.That(streams[0].CanRead).IsFalse();
        var actions = await DeltaLakeHistory.ReadActionsAsync(0, 0, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That((long)actions.Length).IsEqualTo(ActionCount);
        for (var index = 0; index < actions.Length; index++)
        {
            await Assert.That(actions[index].Ordinal).IsEqualTo((long)index);
            await Assert.That(actions[index].Version).IsEqualTo(0L);
        }

        await Assert.That(actions[1].Path).IsEqualTo(DataPath);
        await Assert.That(actions[1].DataChange).IsTrue();
        await Assert.That(actions[^1].Name).IsEqualTo("custom");
        await Assert.That(actions[^1].Value.GetProperty("label").GetString()).IsEqualTo(Metadata);
        foreach (var stream in streams)
        {
            await Assert.That(stream.CanRead).IsFalse();
        }

        foreach (var key in keys)
        {
            await Assert.That(key).IsEqualTo("_delta_log/00000000000000000000.json");
        }

        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            keys.Add(key);
            var stream = new SingleByteStream(Payload);
            streams.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    /// <summary>Exposes one byte per asynchronous read without seeking or synchronous fallback.</summary>
    /// <param name="bytes">UTF8 fixture bytes.</param>
    private sealed class SingleByteStream(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <summary>One-byte transfer buffer.</summary>
        private readonly byte[] _single = new byte[1];

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.IsEmpty)
            {
                return ValueTask.FromResult(0);
            }

            var count = base.Read(_single, 0, 1);
            if (count != 0)
            {
                buffer.Span[0] = _single[0];
            }

            return ValueTask.FromResult(count);
        }
    }
}
