// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact timestamp column decoding.</summary>
public sealed class OrcTimestampTests
{
    /// <summary>Preserves encoded seconds and expands the fractional zero count.</summary>
    /// <param name="kind">Timestamp type identifier.</param>
    /// <param name="instant">Expected instant flag.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(9, false)]
    [Arguments(18, true)]
    public async Task ReadsExactTimestamp(int kind, bool instant)
    {
        const int structKind = 12;
        const int dataStream = 1;
        const int secondaryStream = 5;
        const int expectedNanos = 100;
        await using var stream = OrcFixture.Create(
            1,
            [(structKind, [1], ["v"]), (kind, [], [])],
            [(1, dataStream, [byte.MaxValue, 0x02]), (1, secondaryStream, [byte.MaxValue, 0x09])],
            [(0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        var actual = (OrcTimestamp)rows[0]["v"]!;
        await Assert.That(actual.SecondsSince2015).IsEqualTo(1L);
        await Assert.That(actual.Nanoseconds).IsEqualTo(expectedNanos);
        await Assert.That(actual.IsInstant).IsEqualTo(instant);
        await Assert.That(actual.WriterTimeZone).IsNull();
    }
}
