// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies argument validation and projection lifetime for ORC reads.</summary>
public sealed class OrcProjectionArgumentTests
{
    /// <summary>Maximum supported decoded stripe size.</summary>
    private const int MaximumBudget = 64 * 1024 * 1024;

    /// <summary>ORC integer type kind.</summary>
    private const int Integer = 3;

    /// <summary>Decoded value in the single-integer fixture.</summary>
    private const int FixtureValue = 42;

    /// <summary>Rejects null arguments when the reader is created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullArgumentsImmediately()
    {
        await using var source = new MemoryStream();
        await Assert.That(static () => OrcFile.ReadAsync(null!, new OrcReadOptions(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => OrcFile.ReadAsync(source, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects negative row bounds when the reader is created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNegativeRowBoundsImmediately()
    {
        await using var source = new MemoryStream();
        await Assert.That(() => OrcFile.ReadAsync(source, new OrcReadOptions { Offset = -1 }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => OrcFile.ReadAsync(source, new OrcReadOptions { Limit = -1 }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects decoded stripe budgets outside the supported range immediately.</summary>
    /// <param name="budget">Invalid decoded stripe budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(MaximumBudget + 1)]
    public async Task RejectsInvalidBudgetImmediately(int budget)
    {
        await using var source = new MemoryStream();
        await Assert.That(() => OrcFile.ReadAsync(source, new OrcReadOptions { MaximumDecodedStripeBytes = budget }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Accepts both endpoints of the decoded stripe budget and zero row bounds.</summary>
    /// <param name="budget">Valid decoded stripe budget.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(MaximumBudget)]
    public async Task AcceptsBudgetAndRowBoundaries(int budget)
    {
        await using var source = new MemoryStream();
        var reader = OrcFile.ReadAsync(source, new OrcReadOptions { Offset = 0, Limit = 0, MaximumDecodedStripeBytes = budget }, CancellationToken.None);
        await Assert.That(reader).IsNotNull();
    }

    /// <summary>Rejects duplicate column names and null entries before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidColumnsImmediately()
    {
        await using var source = new MemoryStream();
        await Assert.That(() => OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["v", "v"] }, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["v", null!] }, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Column duplicate checks use ordinal case-sensitive comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinguishesColumnNameCase()
    {
        await using var source = new MemoryStream();
        var reader = OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["v", "V"] }, CancellationToken.None);
        await Assert.That(reader).IsNotNull();
    }

    /// <summary>Unknown field names are rejected during enumeration even with a zero limit.</summary>
    /// <param name="limit">Maximum rows requested.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task RejectsUnknownFieldDuringEnumeration(int limit)
    {
        await using var source = OrcFixture.Single(Integer, 1, [0xff, 0x54]);
        var reader = OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["missing"], Limit = limit }, CancellationToken.None);
        await Assert.That(async () => await reader.ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Changing a caller-owned column list after creating the reader does not change the projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotsColumnsBeforeEnumeration()
    {
        await using var source = OrcFixture.Single(Integer, 1, [0xff, 0x54]);
        var columns = new List<string> { "v" };
        var reader = OrcFile.ReadAsync(source, new OrcReadOptions { Columns = columns }, CancellationToken.None);
        columns[0] = "missing";

        var rows = await reader.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(FixtureValue);
    }
}
