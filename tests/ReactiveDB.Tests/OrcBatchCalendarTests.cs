// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact calendar carriers in ORC column batches.</summary>
public sealed class OrcBatchCalendarTests
{
    /// <summary>ORC struct type identifier.</summary>
    private const int StructKind = 12;

    /// <summary>ORC date type identifier.</summary>
    private const int DateKind = 15;

    /// <summary>ORC local timestamp type identifier.</summary>
    private const int TimestampKind = 9;

    /// <summary>ORC instant timestamp type identifier.</summary>
    private const int InstantKind = 18;

    /// <summary>Second projected column ordinal.</summary>
    private const int TimestampOrdinal = 1;

    /// <summary>ORC timestamp column type identifier.</summary>
    private const int TimestampColumn = 2;

    /// <summary>ORC secondary fraction stream identifier.</summary>
    private const int SecondaryStream = 5;

    /// <summary>Number of calendar rows.</summary>
    private const int RecordCount = 3;

    /// <summary>Expected encoded fraction in nanoseconds.</summary>
    private const int Fraction = 100;

    /// <summary>Date epoch year.</summary>
    private const int EpochYear = 1970;

    /// <summary>Signed RLEv1 literal run containing minus one, zero and one.</summary>
    private static readonly byte[] SignedValues = [0xfd, 0x01, 0x00, 0x02];

    /// <summary>Unsigned RLEv1 fractions containing zero, one hundred nanoseconds and zero.</summary>
    private static readonly byte[] Fractions = [0xfd, 0x00, 0x09, 0x00];

    /// <summary>Dates before the epoch and timestamp fractions retain exact column values and metadata.</summary>
    /// <param name="kind">Timestamp kind.</param>
    /// <param name="instant">Whether timestamps represent instants.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(TimestampKind, false)]
    [Arguments(InstantKind, true)]
    public async Task CalendarColumnsPreserveEpochOffsetsAndFractions(int kind, bool instant)
    {
        await using var input = OrcFixture.Create(
            RecordCount,
            [(StructKind, [1, TimestampColumn], ["day", "stamp"]), (DateKind, [], []), (kind, [], [])],
            [(1, 1, SignedValues), (TimestampColumn, 1, SignedValues), (TimestampColumn, SecondaryStream, Fractions)],
            [(0, 0), (0, 0), (0, 0)],
            zone: "UTC");
        var seen = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(input))
        {
            await Assert.That(batch.Offset).IsEqualTo((ulong)seen);
            var dates = batch.GetColumn(0).ToArray();
            var timestamps = batch.GetColumn(TimestampOrdinal).ToArray();
            await Assert.That(dates.Length).IsEqualTo(batch.RowCount);
            await Assert.That(timestamps.Length).IsEqualTo(batch.RowCount);
            for (var index = 0; index < batch.RowCount; index++)
            {
                var position = seen + index;
                var offset = position - 1;
                var expectedDate = new DateOnly(EpochYear, 1, 1).AddDays(offset);
                await Assert.That(dates[index]).IsEqualTo((object)expectedDate);
                var timestamp = (OrcTimestamp)timestamps[index]!;
                await Assert.That(timestamp.SecondsSince2015).IsEqualTo((long)offset);
                await Assert.That(timestamp.Nanoseconds).IsEqualTo(position == 1 ? Fraction : 0);
                await Assert.That(timestamp.IsInstant).IsEqualTo(instant);
                await Assert.That(timestamp.WriterTimeZone).IsEqualTo(instant ? null : "UTC");
            }

            seen += batch.RowCount;
        }

        await Assert.That(seen).IsEqualTo(RecordCount);
        await Assert.That(input.CanRead).IsTrue();
    }
}
