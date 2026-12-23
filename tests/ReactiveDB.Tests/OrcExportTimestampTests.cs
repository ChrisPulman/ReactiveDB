// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact timestamp fractions and date boundaries in ORC exports.</summary>
public sealed class OrcExportTimestampTests
{
    /// <summary>Output field name.</summary>
    private const string Field = "v";

    /// <summary>Fractions spanning every compact trailing-zero count and the nanosecond boundary.</summary>
    private static readonly int[] Fractions = [0, 1, 10, 100, 1_000, 10_000, 100_000, 1_000_000, 10_000_000, 100_000_000, 999_999_999];

    /// <summary>Preserves timestamp modes, seconds and all compact fraction encodings.</summary>
    /// <param name="instant">Whether the timestamp is an instant.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TimestampFractionsRoundTrip(bool instant)
    {
        var kind = instant ? OrcColumnKind.TimestampInstant : OrcColumnKind.Timestamp;
        foreach (var fraction in Fractions)
        {
            var value = new OrcTimestamp(-1, fraction, instant, instant ? null : "UTC");
            await using var stream = new MemoryStream();
            await OrcFile.WriteAsync(stream, [new(Field, kind)], Rows(value));
            stream.Position = 0;
            var row = await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
            await Assert.That(row[Field]).IsEqualTo(value);
        }
    }

    /// <summary>Rejects invalid nanos, mismatched modes and unsupported local zones.</summary>
    /// <param name="kind">Declared timestamp kind.</param>
    /// <param name="nanos">Fractional nanoseconds.</param>
    /// <param name="instant">Value mode.</param>
    /// <param name="zone">Value writer zone.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcColumnKind.Timestamp, -1, false, "UTC")]
    [Arguments(OrcColumnKind.TimestampInstant, 1_000_000_000, true, null)]
    [Arguments(OrcColumnKind.Timestamp, 0, true, null)]
    [Arguments(OrcColumnKind.TimestampInstant, 0, false, "UTC")]
    [Arguments(OrcColumnKind.Timestamp, 0, false, null)]
    [Arguments(OrcColumnKind.Timestamp, 0, false, "Europe/London")]
    [Arguments(OrcColumnKind.TimestampInstant, 0, true, "UTC")]
    public async Task InvalidTimestampValues(OrcColumnKind kind, int nanos, bool instant, string? zone)
    {
        await using var stream = new MemoryStream();
        var value = new OrcTimestamp(0, nanos, instant, zone);
        await Assert.That(async () => await OrcFile.WriteAsync(stream, [new(Field, kind)], Rows(value))).Throws<InvalidDataException>();
    }

    /// <summary>Preserves dates on both sides of the Unix epoch through the full DateOnly domain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateBoundariesRoundTrip()
    {
        DateOnly[] dates = [DateOnly.MinValue, DateOnly.FromDateTime(DateTime.UnixEpoch), DateOnly.MaxValue];
        foreach (var date in dates)
        {
            await using var stream = new MemoryStream();
            await OrcFile.WriteAsync(stream, [new(Field, OrcColumnKind.Date)], Rows(date));
            stream.Position = 0;
            var row = await OrcFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
            await Assert.That(row[Field]).IsEqualTo(date);
        }
    }

    /// <summary>Supplies one independently constructed scalar row.</summary>
    /// <param name="value">Timestamp or date value.</param>
    /// <returns>Row stream.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object value)
    {
        await Task.CompletedTask;
        yield return [value];
    }
}
