// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Avro reader argument validation.</summary>
public sealed class AvroIndexArgumentTests
{
    /// <summary>Fixture record count.</summary>
    private const long RecordCount = 5;

    /// <summary>First invalid block index.</summary>
    private const int BlockCount = 3;

    /// <summary>Rejects missing source and index arguments at the API boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArguments()
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(static () => AvroFile.ReadIndexAsync(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => AvroFile.ReadIndexAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(null!, index, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(null!, index, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockLogicalAsync(null!, index, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(source, null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(source, null!, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadBlockLogicalAsync(source, null!, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(null!, index, 0, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(null!, index, 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeLogicalAsync(null!, index, 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(source, null!, 0, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(source, null!, 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadRangeLogicalAsync(source, null!, 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>All indexed entry points reject streams that are not both readable and seekable.</summary>
    /// <param name="readable">Reported read capability.</param>
    /// <param name="seekable">Reported seek capability.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(false, false)]
    public async Task InvalidStreamCapabilities(bool readable, bool seekable)
    {
        await using var valid = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(valid, CancellationToken.None);
        await using var source = new CapabilityStream(readable, seekable);
        await Assert.That(() => AvroFile.ReadIndexAsync(source)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadIndexAsync(source, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(source, index, 0)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(source, index, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadBlockLogicalAsync(source, index, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(source, index, 0, 0)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(source, index, 0, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => AvroFile.ReadRangeLogicalAsync(source, index, 0, 0, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Block ordinals must identify an existing indexed block.</summary>
    /// <param name="block">Invalid block ordinal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(BlockCount)]
    [Arguments(int.MaxValue)]
    public async Task InvalidBlock(int block)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(() => AvroFile.ReadBlockAsync(source, index, block)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => AvroFile.ReadBlockAsync(source, index, block, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => AvroFile.ReadBlockLogicalAsync(source, index, block, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Ranges must be nonnegative and fit the indexed record count without overflowing.</summary>
    /// <param name="first">First record.</param>
    /// <param name="count">Requested count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1L, 0L)]
    [Arguments(0L, -1L)]
    [Arguments(RecordCount + 1, 0L)]
    [Arguments(RecordCount, 1L)]
    [Arguments(RecordCount - 1, 2L)]
    [Arguments(long.MaxValue, long.MaxValue)]
    public async Task InvalidRange(long first, long count)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(() => AvroFile.ReadRangeAsync(source, index, first, count)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => AvroFile.ReadRangeAsync(source, index, first, count, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => AvroFile.ReadRangeLogicalAsync(source, index, first, count, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>An empty interval at the end of the file is valid for both readers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyRangeAtEnd()
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        var raw = await AvroFile.ReadRangeAsync(source, index, RecordCount, 0).ToArrayAsync();
        var logical = await AvroFile.ReadRangeLogicalAsync(source, index, RecordCount, 0, CancellationToken.None).ToArrayAsync();
        await Assert.That(raw.Length).IsEqualTo(0);
        await Assert.That(logical.Length).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Reports caller-selected capabilities without allowing any actual I/O.</summary>
    /// <param name="readable">Reported read capability.</param>
    /// <param name="seekable">Reported seek capability.</param>
    private sealed class CapabilityStream(bool readable, bool seekable) : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => readable;

        /// <inheritdoc/>
        public override bool CanSeek => seekable;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
