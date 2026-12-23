// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies compressed ORC column streams respect decoded stripe budgets.</summary>
public sealed class OrcCompressedBudgetTests
{
    /// <summary>Integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Data size.</summary>
    private const int DataSize = 2;

    /// <summary>Combined size.</summary>
    private const int CombinedSize = 4;

    /// <summary>Expected value fixture constant.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Accepts a stream at the byte limit and rejects it one byte below the limit.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task SingleStream_EnforcesDecodedBudget(int codec)
    {
        await using var accepted = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54], codec: codec);
        var rows = await OrcFile.ReadAsync(accepted, DataSize, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(ExpectedValue);

        await using var rejected = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54], codec: codec);
        await Assert.That(async () => await OrcFile.ReadAsync(rejected, 1, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Counts presence and data streams together against the same stripe budget.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task MultipleStreams_EnforceCombinedDecodedBudget(int codec)
    {
        await using var accepted = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54], present: [0xff, 0x80], codec: codec);
        var rows = await OrcFile.ReadAsync(accepted, CombinedSize, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(ExpectedValue);

        await using var rejected = OrcFixture.Single(IntegerKind, 1, [0xff, 0x54], present: [0xff, 0x80], codec: codec);
        await Assert.That(async () => await OrcFile.ReadAsync(rejected, CombinedSize - 1, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
