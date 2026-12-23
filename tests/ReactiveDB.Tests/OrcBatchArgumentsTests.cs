// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks argument validation for projected ORC batch reads.</summary>
public sealed class OrcBatchArgumentsTests
{
    /// <summary>Maximum supported decoded stripe budget.</summary>
    private const int MaximumBudget = 64 * 1024 * 1024;

    /// <summary>ORC integer kind in the independent fixture.</summary>
    private const int IntegerKind = 3;

    /// <summary>Root field in the independent fixture.</summary>
    private const string Field = "v";

    /// <summary>Null inputs and invalid ranges are rejected when the reader is created.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsNullsAndNegativeRangesImmediately()
    {
        await using var source = new MemoryStream();
        await Assert.That(static () => OrcFile.ReadBatchesAsync(null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Offset = -1 }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Limit = -1 }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects budgets outside the reader's supported range before enumeration.</summary>
    /// <param name="budget">Invalid decoded stripe limit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(MaximumBudget + 1)]
    public async Task RejectsInvalidBudgetImmediately(int budget)
    {
        await using var source = new MemoryStream();
        var options = new OrcReadOptions { MaximumDecodedStripeBytes = budget };
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, options, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Valid range and budget endpoints can be bound without inspecting the stream.</summary>
    /// <param name="budget">Supported decoded stripe limit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(MaximumBudget)]
    public async Task AcceptsBoundaryOptions(int budget)
    {
        await using var source = new MemoryStream();
        var options = new OrcReadOptions { Offset = 0, Limit = 0, MaximumDecodedStripeBytes = budget };
        await Assert.That(OrcFile.ReadBatchesAsync(source, options, CancellationToken.None)).IsNotNull();
    }

    /// <summary>Rejects null or duplicate projected names while allowing case-distinct names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidatesProjectedNamesImmediately()
    {
        await using var source = new MemoryStream();
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Columns = [Field, Field] }, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Columns = [Field, null!] }, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Columns = [Field, "V"] }, CancellationToken.None)).IsNotNull();
    }

    /// <summary>Rejects a nonseekable stream during enumeration while leaving it open.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsNonseekableSourceDuringEnumeration()
    {
        await using var backing = new MemoryStream();
        await using var source = new GZipStream(backing, CompressionMode.Decompress, leaveOpen: true);
        var batches = OrcFile.ReadBatchesAsync(source, new(), CancellationToken.None);
        await Assert.That(async () => await batches.ToArrayAsync()).Throws<NotSupportedException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Missing columns are detected even when the requested row limit is zero.</summary>
    /// <param name="limit">Requested maximum row count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task RejectsMissingFieldDuringEnumeration(int limit)
    {
        await using var source = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54]);
        var batches = OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Columns = ["missing"], Limit = limit }, CancellationToken.None);
        await Assert.That(async () => await batches.ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Copies projected names before the caller mutates its list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SnapshotsProjectionNames()
    {
        await using var source = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54]);
        var names = new List<string> { Field };
        var batches = OrcFile.ReadBatchesAsync(source, new OrcReadOptions { Columns = names }, CancellationToken.None);
        names[0] = "missing";
        var result = await batches.ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
    }
}
