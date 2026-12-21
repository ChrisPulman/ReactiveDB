// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the committed SQLite WAL page index.</summary>
public sealed class SqliteWalIndexTests
{
    /// <summary>Second page number and corresponding database size.</summary>
    private const uint SecondPage = 2;

    /// <summary>Third page number and corresponding database size.</summary>
    private const uint ThirdPage = 3;

    /// <summary>Frame offset before the first indexed frame.</summary>
    private const long EarlierOffset = 50;

    /// <summary>First indexed frame offset.</summary>
    private const long FirstOffset = 100;

    /// <summary>Second indexed frame offset.</summary>
    private const long SecondOffset = 200;

    /// <summary>Third indexed frame offset.</summary>
    private const long ThirdOffset = 300;

    /// <summary>Fourth indexed frame offset.</summary>
    private const long FourthOffset = 400;

    /// <summary>Locking page for a 512-byte SQLite database.</summary>
    private const uint LockPage = 2_097_153;

    /// <summary>First usable page after the locking page.</summary>
    private const uint PageAfterLock = LockPage + 1;

    /// <summary>Second usable page after the locking page.</summary>
    private const uint SecondPageAfterLock = PageAfterLock + 1;

    /// <summary>Checks the unused locking page when a database crosses one GiB.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossLockPage()
    {
        var index = new SqliteWalIndex(LockPage - 1, LockPage);
        index.Add(PageAfterLock, PageAfterLock, 1);
        index.Add(SecondPageAfterLock, SecondPageAfterLock, 1);
        await Assert.That(index.PageCount).IsEqualTo(SecondPageAfterLock);
        await Assert.That(() => index.Add(LockPage, 0, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a commit publishes the latest frame for each page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommitPublishesLatestFrame()
    {
        var index = new SqliteWalIndex(SecondPage, LockPage);
        index.Add(ThirdPage, SecondPage, EarlierOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
        index.Add(1, 0, FirstOffset);
        index.Add(1, 0, SecondOffset);
        await Assert.That(index.TryGetOffset(1, out _)).IsFalse();
        index.Add(SecondPage, SecondPage, ThirdOffset);

        await Assert.That(index.PageCount).IsEqualTo(SecondPage);
        await Assert.That(index.TryGetOffset(1, out var first)).IsTrue();
        await Assert.That(first).IsEqualTo(SecondOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out var second)).IsTrue();
        await Assert.That(second).IsEqualTo(ThirdOffset);

        index.Add(1, SecondPage, FourthOffset);
        await Assert.That(index.TryGetOffset(1, out first)).IsTrue();
        await Assert.That(first).IsEqualTo(FourthOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out second)).IsTrue();
        await Assert.That(second).IsEqualTo(ThirdOffset);
    }

    /// <summary>Checks that unfinished frames do not replace committed pages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FinishDiscardsPendingFrames()
    {
        var index = new SqliteWalIndex(SecondPage, LockPage);
        index.Add(1, SecondPage, FirstOffset);
        index.Add(1, 0, SecondOffset);
        index.Add(SecondPage, 0, ThirdOffset);
        index.Finish();

        await Assert.That(index.PageCount).IsEqualTo(SecondPage);
        await Assert.That(index.TryGetOffset(1, out var offset)).IsTrue();
        await Assert.That(offset).IsEqualTo(FirstOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out _)).IsFalse();
    }

    /// <summary>Checks that shrinking removes stale frames even if the database grows again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShrinkAndRegrowUsesOnlyNewFrames()
    {
        var index = new SqliteWalIndex(ThirdPage, LockPage);
        index.Add(ThirdPage, ThirdPage, FirstOffset);
        index.Add(1, 1, SecondOffset);
        await Assert.That(index.PageCount).IsEqualTo(1U);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();

        index.Add(SecondPage, 0, ThirdOffset);
        index.Add(ThirdPage, ThirdPage, FourthOffset);
        await Assert.That(index.PageCount).IsEqualTo(ThirdPage);
        await Assert.That(index.TryGetOffset(SecondPage, out var second)).IsTrue();
        await Assert.That(second).IsEqualTo(ThirdOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out var third)).IsTrue();
        await Assert.That(third).IsEqualTo(FourthOffset);
    }

    /// <summary>Checks that truncation retains committed pages within the new size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShrinkRetainsLowerCommittedFrame()
    {
        var index = new SqliteWalIndex(ThirdPage, LockPage);
        index.Add(1, 0, FirstOffset);
        index.Add(ThirdPage, ThirdPage, SecondOffset);
        index.Add(SecondPage, SecondPage, ThirdOffset);

        await Assert.That(index.PageCount).IsEqualTo(SecondPage);
        await Assert.That(index.TryGetOffset(1, out var offset)).IsTrue();
        await Assert.That(offset).IsEqualTo(FirstOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
    }

    /// <summary>Checks growth with frames for an existing page and a page beyond the committed size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrowthIgnoresFramesOutsideNewRange()
    {
        var index = new SqliteWalIndex(1, LockPage);
        index.Add(1, 0, FirstOffset);
        index.Add(ThirdPage, 0, SecondOffset);
        index.Add(SecondPage, SecondPage, ThirdOffset);

        await Assert.That(index.PageCount).IsEqualTo(SecondPage);
        await Assert.That(index.TryGetOffset(1, out var existing)).IsTrue();
        await Assert.That(existing).IsEqualTo(FirstOffset);
        await Assert.That(index.TryGetOffset(SecondPage, out var added)).IsTrue();
        await Assert.That(added).IsEqualTo(ThirdOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
    }

    /// <summary>Rejects growth when a newly required page has no frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrowthRequiresEveryNewPage()
    {
        var index = new SqliteWalIndex(1, LockPage);
        index.Add(ThirdPage, 0, EarlierOffset);
        await Assert.That(() => index.Add(ThirdPage, ThirdPage, FirstOffset)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that frames beyond a commit's truncation are discarded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommitDiscardsFramesBeyondDatabaseSize()
    {
        var index = new SqliteWalIndex(ThirdPage, LockPage);
        index.Add(ThirdPage, 0, FirstOffset);
        index.Add(1, 1, SecondOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out _)).IsFalse();
        index.Add(SecondPage, 0, ThirdOffset);
        index.Add(ThirdPage, ThirdPage, FourthOffset);
        await Assert.That(index.TryGetOffset(ThirdPage, out var offset)).IsTrue();
        await Assert.That(offset).IsEqualTo(FourthOffset);
    }

    /// <summary>Rejects page numbers and database sizes beyond the SQLite limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMaximumUnsignedValues()
    {
        var index = new SqliteWalIndex(1, LockPage);
        await Assert.That(() => index.Add(0, 0, FirstOffset)).Throws<InvalidDataException>();
        await Assert.That(() => index.Add(uint.MaxValue, 0, FirstOffset)).Throws<InvalidDataException>();
        await Assert.That(() => index.Add(1, uint.MaxValue, FirstOffset)).Throws<InvalidDataException>();
    }
}
