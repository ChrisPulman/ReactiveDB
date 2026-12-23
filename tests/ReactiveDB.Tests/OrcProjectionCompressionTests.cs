// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decoded stripe budgets for projected compressed columns.</summary>
public sealed class OrcProjectionCompressionTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Column identifier for the excluded field.</summary>
    private const int ExcludedColumn = 2;

    /// <summary>Decoded size of the selected presence and data streams.</summary>
    private const int SelectedBytes = 4;

    /// <summary>Expected selected value.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Charges selected streams across an excluded range and enforces their combined limit.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task SelectedStreams_EnforceCombinedDecodedBudget(int codec)
    {
        await using var accepted = CreateFixture(codec);
        var rows = await OrcFile.ReadAsync(
            accepted,
            new OrcReadOptions { Columns = ["v"], MaximumDecodedStripeBytes = SelectedBytes },
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(ExpectedValue);
        await Assert.That(rows[0].Count).IsEqualTo(1);

        await using var rejected = CreateFixture(codec);
        await Assert.That(async () => await OrcFile.ReadAsync(
            rejected,
            new OrcReadOptions { Columns = ["v"], MaximumDecodedStripeBytes = SelectedBytes - 1 },
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates separated selected streams around an excluded compressed stream.</summary>
    /// <param name="codec">ORC compression codec identifier.</param>
    /// <returns>Readable ORC fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateFixture(int codec) => OrcFixture.Create(
        1,
        [(StructKind, [1, ExcludedColumn], ["v", "other"]), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(1, 0, [0xff, 0x80]), (ExcludedColumn, 1, [0xff, 0x56]), (1, 1, [0xff, 0x54])],
        [(0, 0), (0, 0), (0, 0)],
        codec: codec);
}
