// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks counts, durations and sizes in the status line.</summary>
public sealed class StatusTextTests
{
    /// <summary>Durations in milliseconds and their text.</summary>
    private static readonly (double Milliseconds, string Text)[] Durations =
    [
        (0, "0 ms"),
        (41.7, "41 ms"),
        (999.9, "999 ms"),
        (1500, "1.5 s"),
        (125_000, "2 min 5 s"),
        (3_720_000, "1 h 2 min"),
    ];

    /// <summary>Sizes and their text.</summary>
    private static readonly (long Bytes, string Text)[] Sizes =
    [
        (1, "1 byte"),
        (1023, "1,023 bytes"),
        (1536, "1.5 KiB"),
        (16L << 20, "16 MiB"),
        (3L << 40, "3 TiB"),
    ];

    /// <summary>Row counts with memory and disk use, and their text.</summary>
    private static readonly (long Rows, long Memory, long Disk, string Text)[] Places =
    [
        (1, 1 << 10, 0, "1 row, 1 KiB in memory"),
        (2000, 1 << 20, 2 << 20, "2,000 rows, 1 MiB in memory, 2 MiB on disk"),
    ];

    /// <summary>One row is singular, and units keep numbers short.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesWork()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        await Assert.That(StatusText.Rows(1, TimeSpan.FromMilliseconds(1))).IsEqualTo("1 row in 1 ms");
        await Assert.That(StatusText.Rows(0)).IsEqualTo("0 rows");
        await Assert.That(StatusText.Count(1, "query")).IsEqualTo("1 query");
        await Assert.That(StatusText.Count(0, "query")).IsEqualTo("0 queries");
        await Assert.That(StatusText.Count(0, "day")).IsEqualTo("0 days");
        foreach (var (milliseconds, text) in Durations)
        {
            await Assert.That(StatusText.Duration(TimeSpan.FromMilliseconds(milliseconds))).IsEqualTo(text);
        }

        foreach (var (bytes, text) in Sizes)
        {
            await Assert.That(StatusText.Size(bytes)).IsEqualTo(text);
        }

        foreach (var (rows, memory, disk, text) in Places)
        {
            await Assert.That(StatusText.Storage(rows, memory, disk)).IsEqualTo(text);
        }
    }
}
