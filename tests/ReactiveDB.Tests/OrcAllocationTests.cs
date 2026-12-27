// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Rejects impossible ORC value counts before expanding integer streams.</summary>
public sealed class OrcAllocationTests
{
    /// <summary>A possible count still requires another run after the first literal.</summary>
    /// <param name="kind">Byte or integer column.</param>
    /// <param name="message">Expected decoder error.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1, "Truncated ORC byte stream.")]
    [Arguments(3, "Truncated ORC integer run.")]
    public async Task RejectsMissingSecondRun(int kind, string message)
    {
        const int count = 2;
        await using var stream = OrcFixture.Single(kind, count, [0xff, 1]);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage(message);
    }

    /// <summary>A byte run expands by at most 130 bytes for a header and one value.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsImpossibleByteCount()
    {
        const int count = 100_000;
        await using var stream = OrcFixture.Single(1, count, [0, 1]);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage("ORC byte count exceeds encoded stream capacity.");
    }

    /// <summary>Bounds allocation for a tiny length stream claiming many text values.</summary>
    /// <param name="kind">The ORC column kind.</param>
    /// <param name="encoding">The integer stream encoding.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(7, 0)]
    [Arguments(7, 2)]
    [Arguments(3, 0)]
    [Arguments(3, 2)]
    public async Task RejectsImpossibleLengthCountBeforeAllocation(int kind, int encoding)
    {
        const int count = 100_000;
        await using var stream = OrcFixture.Single(kind, count, [], encoding, lengths: [0xff, 1]);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage("ORC integer count exceeds encoded stream capacity.");
    }
}
