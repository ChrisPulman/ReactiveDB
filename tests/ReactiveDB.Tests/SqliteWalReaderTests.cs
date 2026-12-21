// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies committed SQLite WAL frame indexing.</summary>
public sealed class SqliteWalReaderTests
{
    /// <summary>Salt corruption test case.</summary>
    private const int SaltDamage = 2;

    /// <summary>Checksum corruption test case.</summary>
    private const int ChecksumDamage = 3;

    /// <summary>Zero page number test case.</summary>
    private const int PageNumberDamage = 4;

    /// <summary>SQLite page size.</summary>
    private const int PageSize = 512;

    /// <summary>Second database page and committed size.</summary>
    private const uint SecondPage = 2;

    /// <summary>Third database page and committed size.</summary>
    private const uint ThirdPage = 3;

    /// <summary>Third frame payload position.</summary>
    private const long ThirdPayloadOffset = 1128;

    /// <summary>Second frame payload position.</summary>
    private const long SecondPayloadOffset = 592;

    /// <summary>First frame payload position.</summary>
    private const long FirstPayloadOffset = 56;

    /// <summary>Second frame position.</summary>
    private const int SecondFrameOffset = 568;

    /// <summary>Incomplete frame header length.</summary>
    private const int PartialHeaderLength = 10;

    /// <summary>Frame header length.</summary>
    private const int FrameHeaderSize = 24;

    /// <summary>Incomplete payload length.</summary>
    private const int PartialPayloadLength = 100;

    /// <summary>Salt field position.</summary>
    private const int SaltOffset = 8;

    /// <summary>Checksum field position.</summary>
    private const int ChecksumOffset = 16;

    /// <summary>Page number field length.</summary>
    private const int PageNumberSize = 4;

    /// <summary>Truncated WAL header length.</summary>
    private const int ShortHeaderLength = 31;

    /// <summary>Base size for an empty WAL.</summary>
    private const uint EmptyBasePages = 7;

    /// <summary>Base size for an uncommitted WAL.</summary>
    private const uint UncommittedBasePages = 4;

    /// <summary>Indexes the latest committed page in either checksum byte order.</summary>
    /// <param name="bigEndian">Whether checksum words use big endian order.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CommittedFrames(bool bigEndian)
    {
        var bytes = SqliteWalBuilder.Build(
            PageSize,
            bigEndian,
            (1U, 0U, new byte[PageSize]),
            (SecondPage, SecondPage, new byte[PageSize]),
            (1U, SecondPage, new byte[PageSize]),
            (ThirdPage, 0U, new byte[PageSize]));
        await using var stream = new MemoryStream(bytes);
        var index = await SqliteWalReader.ReadAsync(stream, PageSize, 1, CancellationToken.None);
        await Assert.That(index.PageCount).IsEqualTo(SecondPage);
        await Assert.That(index.TryGetOffset(1, out var first)).IsTrue();
        await Assert.That(first).IsEqualTo(ThirdPayloadOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out var second)).IsTrue();
        await Assert.That(second).IsEqualTo(SecondPayloadOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
    }

    /// <summary>Retains the previous commit when a trailing frame is incomplete or invalid.</summary>
    /// <param name="damage">The trailing frame damage.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SaltDamage)]
    [Arguments(ChecksumDamage)]
    [Arguments(PageNumberDamage)]
    public async Task InvalidTailPreservesCommit(int damage)
    {
        var bytes = SqliteWalBuilder.Build(PageSize, false, (1U, 1U, new byte[PageSize]), (SecondPage, SecondPage, new byte[PageSize]), (ThirdPage, ThirdPage, new byte[PageSize]));
        const int Frame = SecondFrameOffset;
        switch (damage)
        {
            case 0:
            {
                Array.Resize(ref bytes, Frame + PartialHeaderLength);
                break;
            }

            case 1:
            {
                Array.Resize(ref bytes, Frame + FrameHeaderSize + PartialPayloadLength);
                break;
            }

            case SaltDamage:
            {
                bytes[Frame + SaltOffset] ^= 1;
                break;
            }

            case ChecksumDamage:
            {
                bytes[Frame + ChecksumOffset] ^= 1;
                break;
            }

            default:
            {
                bytes.AsSpan(Frame, PageNumberSize).Clear();
                break;
            }
        }

        await using var stream = new MemoryStream(bytes);
        var index = await SqliteWalReader.ReadAsync(stream, PageSize, 1, CancellationToken.None);
        await Assert.That(index.PageCount).IsEqualTo(1U);
        await Assert.That(index.TryGetOffset(1, out var offset)).IsTrue();
        await Assert.That(offset).IsEqualTo(FirstPayloadOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out _)).IsFalse();
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
    }

    /// <summary>Discards every frame when no transaction has committed.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UncommittedLog()
    {
        await using var stream = new MemoryStream(SqliteWalBuilder.Build(PageSize, false, (1U, 0U, new byte[PageSize]), (SecondPage, 0U, new byte[PageSize])));
        var index = await SqliteWalReader.ReadAsync(stream, PageSize, UncommittedBasePages, CancellationToken.None);
        await Assert.That(index.PageCount).IsEqualTo(UncommittedBasePages);
        await Assert.That(index.TryGetOffset(1, out _)).IsFalse();
        await Assert.That(index.TryGetOffset(SecondPage, out _)).IsFalse();
    }

    /// <summary>Accepts an empty WAL without changing the database page count.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyLog()
    {
        await using var stream = new MemoryStream();
        var index = await SqliteWalReader.ReadAsync(stream, PageSize, EmptyBasePages, CancellationToken.None);
        await Assert.That(index.PageCount).IsEqualTo(EmptyBasePages);
        await Assert.That(index.TryGetOffset(1, out _)).IsFalse();
    }

    /// <summary>Rejects a nonempty truncated WAL header.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ShortHeader()
    {
        await using var stream = new MemoryStream(new byte[ShortHeaderLength]);
        await Assert.ThrowsAsync<InvalidDataException>(async () => await SqliteWalReader.ReadAsync(stream, PageSize, 1, CancellationToken.None));
    }
}
