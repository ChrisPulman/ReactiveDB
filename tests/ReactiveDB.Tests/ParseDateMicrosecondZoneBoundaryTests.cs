// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks finite microsecond instant limits after timezone adjustment.</summary>
public sealed class ParseDateMicrosecondZoneBoundaryTests
{
    /// <summary>Microseconds per second.</summary>
    private const long MicrosPerSecond = 1_000_000;

    /// <summary>Microseconds per minute.</summary>
    private const long MicrosPerMinute = 60 * MicrosPerSecond;

    /// <summary>Microseconds per hour.</summary>
    private const long MicrosPerHour = 60 * MicrosPerMinute;

    /// <summary>Microseconds per day.</summary>
    private const long MicrosPerDay = 24 * MicrosPerHour;

    /// <summary>Calendar and numeric timezone format at microsecond precision.</summary>
    private const string Format = "%c.%f %z";

    /// <summary>Both offset directions normalize to the nearest finite instant, even when the local clock is outside the range.</summary>
    /// <param name="instant">Finite UTC microsecond count.</param>
    /// <param name="offsetHours">Numeric timezone offset in hours.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(long.MinValue + 1, 0)]
    [Arguments(long.MinValue + 1, -1)]
    [Arguments(long.MinValue + 1, 1)]
    [Arguments(long.MaxValue - 1, 0)]
    [Arguments(long.MaxValue - 1, -1)]
    [Arguments(long.MaxValue - 1, 1)]
    public async Task FiniteExtremesNormalizeAfterOffset(long instant, int offsetHours)
    {
        var local = (Int128)instant + ((Int128)offsetHours * MicrosPerHour);
        var text = Input(local, offsetHours);
        var query = $"SELECT strptime('{text}','{Format}') AS strict_value, try_strptime('{text}','{Format}') AS tolerant_value";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        var expected = new SqlExtendedTemporal(instant, SqlTemporalUnit.Instant);
        await Assert.That(row["strict_value"]).IsEqualTo(expected);
        await Assert.That(row["tolerant_value"]).IsEqualTo(expected);
    }

    /// <summary>Reserved and out-of-range UTC counts fail strictly and return null in tolerant mode.</summary>
    /// <param name="boundary">Reference microsecond count.</param>
    /// <param name="delta">Adjustment to the local clock count.</param>
    /// <param name="offsetHours">Numeric timezone offset in hours.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(long.MinValue, 0, 0)]
    [Arguments(long.MaxValue, 0, 0)]
    [Arguments(long.MinValue, -1, 0)]
    [Arguments(long.MaxValue, 1, 0)]
    [Arguments(long.MinValue + 1, 0, 1)]
    [Arguments(long.MaxValue - 1, 0, -1)]
    public async Task InvalidUtcCountIsRejected(long boundary, int delta, int offsetHours)
    {
        var text = Input((Int128)boundary + delta, offsetHours);
        var database = new Database();
        var tolerant = await database.Current.QuerySql($"SELECT try_strptime('{text}','{Format}') AS v", CancellationToken.None).SingleAsync();
        await Assert.That(tolerant["v"]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql($"SELECT strptime('{text}','{Format}')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Formats a potentially out-of-range local count using astronomical Gregorian fields.</summary>
    /// <param name="micros">Local epoch microseconds.</param>
    /// <param name="offsetHours">Numeric timezone offset in hours.</param>
    /// <returns>Text matching the tested layout.</returns>
    private static string Input(Int128 micros, int offsetHours)
    {
        var days = SqlExtendedTemporal.FloorDivide(micros, MicrosPerDay);
        var clock = (long)(micros - (days * MicrosPerDay));
        var (year, month, day) = SqlGregorian.Fields((long)days);
        var hour = clock / MicrosPerHour;
        var minute = (clock % MicrosPerHour) / MicrosPerMinute;
        var second = (clock % MicrosPerMinute) / MicrosPerSecond;
        var fraction = clock % MicrosPerSecond;
        var zone = offsetHours switch { -1 => "-01", 1 => "+01", _ => "+00" };
        return string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2} {hour:D2}:{minute:D2}:{second:D2}.{fraction:D6} {zone}");
    }
}
