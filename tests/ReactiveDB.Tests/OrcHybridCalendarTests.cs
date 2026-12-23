// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads mixed-calendar dates and file statistics independently written by Apache ORC Java 2.3.1.</summary>
public sealed class OrcHybridCalendarTests
{
    /// <summary>Indexed zlib file with date, integer, text, Boolean and nullable list fields.</summary>
    private const string Mixed =
        "T1JDEQAACgYSBAgDUAAsAADjEudiZ4AAIR4OJiE2Dl4BBgneAEYAOgAA41Lg4mSAASFhDiYlXi4GIfaC0twC3XMbJfgCGAEmAADjEuXiYIACIU"
        + "4OJi1mLkbGAEYAMgAA45LiYmeAACF+DqYAxiROjgYOgQYOiQYOACwAAOMS52JngAAhHg4mITYOJgE2CY4ARgAsAADjEudiZ4AAIR4OJis2jt5f"
        + "IgIMAYwABQAA/8AHAABGAdAFAAD/wA8AAHB1bXAtzrEHAABGAXAFAAD/wAUAAP+ABQAA/8AHAABCAcAFAAD/oAcAAEYBJgUAAP/AEQAAbgEFPQ"
        + "0AAACmAABNzLEOwCAIBFBEIUaXpkNDE4f+/1eWnjd0IM/jDMO7HxJzfJa4ocYDa1ywxYLG3qHkf0tL6sjKrDFSTfe+cr+VvGfoG3tjb8zO7DFP"
        + "7ZKjnP9bX8QAAOPK5WLhYA5g4OLjYBJi4+AVYJDgDWCM4OYS5WBS4uViEGIvKM0t0D23UYIPKCzKxc3BpMXMxcgI5HBxCXIwgdQmcXI0cAg0cE"
        + "g0cECNYRJgk+AAGwPkW7Fx9P4SEWAA8gUAjgEA42AWuMgkxc3BLLCCUSJAIUyDWUmXg0eIlZGJmYVNiq04Na84v0iKpTizJFWKLTG5JLMsVYq9"
        + "ODG3ICe1WIo5JbFSiYmDBYjZgZhBiZWDS4iRFchkBmJ+A2YrFg7mAAYrPg4mITYOXgEGCd4AxghuK1EOJiVeLgYh9oLS3ALdcxsl+IDColbcHE"
        + "xazFyMjEAOl5UgBxNIbRInRwOHQAOHRAMH1BgmATYJDrAxQL4VG0fvLxEBBiBfwGGCnwdDBGMSq5GesZ4hAAjKARABGICAECICAAwoZTAJgvQD"
        + "A09SQxg=";

    /// <summary>Checks metadata without scanning data and compares the decoded civil date with Apache.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsHybridCalendarAndPhysicalStatistics()
    {
        const int year = 1500;
        const int text = 2;
        const int flag = 3;
        const int child = 5;
        const int day = 6;
        const int count = 7;
        const long sensor = -7;
        const long sum = 4;
        await using var stream = new MemoryStream(Convert.FromBase64String(Mixed));
        var metadata = await OrcFile.ReadMetadataAsync(stream);
        await Assert.That(metadata.Calendar).IsEqualTo(OrcCalendar.JulianGregorian);
        await Assert.That(metadata.Statistics.Count).IsEqualTo(count);
        await Assert.That(metadata.Statistics[1].Integer!.Minimum).IsEqualTo(sensor);
        await Assert.That(metadata.Statistics[text].Text!.Maximum).IsEqualTo("pump-α");
        await Assert.That(metadata.Statistics[flag].TrueCount).IsEqualTo(1UL);
        await Assert.That(metadata.Statistics[child].Integer!.Sum).IsEqualTo(sum);
        await Assert.That(metadata.Statistics[day].Date!.Maximum).IsEqualTo(0);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["day"]).IsEqualTo((object)new DateOnly(year, 1, 1));
        await Assert.That(rows[1]["day"]).IsEqualTo((object)DateOnly.FromDateTime(DateTime.UnixEpoch));
        await Assert.That(rows[text]["day"]).IsNull();
    }

    /// <summary>Checks the first representable day and both sides of the cutover.</summary>
    /// <param name="days">Signed epoch days.</param>
    /// <param name="year">Expected year.</param>
    /// <param name="month">Expected month.</param>
    /// <param name="day">Expected day.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-719_164, 1, 1, 1)]
    [Arguments(-719_162, 1, 1, 3)]
    [Arguments(-141_428, 1582, 10, 4)]
    [Arguments(-141_427, 1582, 10, 15)]
    public async Task ConvertsDays(int days, int year, int month, int day)
    {
        await using var stream = MixedDate(days);
        var row = await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo((object)new DateOnly(year, month, day));
    }

    /// <summary>Rejects dates before year one and Julian leap days absent from DateOnly.</summary>
    /// <param name="days">Encoded day.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-719_165)]
    [Arguments(-171_596)]
    public async Task RejectsUnrepresentableDays(int days)
    {
        await using var stream = MixedDate(days);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Appends an explicit hybrid calendar field to a small uncompressed fixture.</summary>
    /// <param name="days">Signed day encoded with a single literal run.</param>
    /// <returns>File with a one-byte footer length.</returns>
    private static MemoryStream MixedDate(int days)
    {
        const int date = 15;
        const int calendar = 11;
        var value = OrcMetadataFixture.Signed(1, days);
        using var source = OrcFixture.Single(date, 1, [byte.MaxValue, .. value.AsSpan(1)]);
        var file = source.ToArray();
        var post = file.Length - file[^1] - 1;
        var field = OrcMetadataFixture.Int(calendar, 1);
        file[post + 1] += (byte)field.Length;
        return new([.. file.AsSpan(0, post), .. field, .. file.AsSpan(post)]);
    }
}
