// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks temporal parameter values through a real in-memory SQLite provider.</summary>
public sealed class LiveRealTemporalTests
{
    /// <summary>Temporal source table.</summary>
    private const string Table = "temporal_values";

    /// <summary>SQLite main schema.</summary>
    private const string Schema = "main";

    /// <summary>Parameterized insertion shared by both fixture rows.</summary>
    private const string Insert = "INSERT INTO temporal_values(id, day, clock, stamp, offset_value, elapsed) "
        + "VALUES(@id, @day, @clock, @stamp, @offset, @elapsed)";

    /// <summary>Fractional ticks preserved in time and timestamp parameters.</summary>
    private const long FractionalTicks = 1_234_567;

    /// <summary>Identifier of the null-valued row.</summary>
    private const int NullRowId = 2;

    /// <summary>Timestamp column name.</summary>
    private const string StampColumn = "stamp";

    /// <summary>Timestamp-with-offset column name.</summary>
    private const string OffsetColumn = "offset_value";

    /// <summary>Timestamp column position in the projected result.</summary>
    private const int StampIndex = 2;

    /// <summary>Offset timestamp column position in the projected result.</summary>
    private const int OffsetIndex = 3;

    /// <summary>Elapsed column position in the projected result.</summary>
    private const int ElapsedIndex = 4;

    /// <summary>Round-trips typed temporal parameters through a transaction and a later live scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalValuesAndNullsSurviveProviderRoundTrip()
    {
        const int year = 2024;
        const int month = 2;
        const int dayOfMonth = 29;
        const int hour = 23;
        const int minute = 59;
        const int second = 58;
        const int offsetMinutes = 330;
        const int days = 2;
        const int durationHour = 3;
        const int durationMinute = 4;
        const int durationSecond = 5;
        var date = new DateOnly(year, month, dayOfMonth);
        var time = new TimeOnly(hour, minute, second).Add(TimeSpan.FromTicks(FractionalTicks));
        var timestamp = new DateTime(year, month, dayOfMonth, hour, minute, second, DateTimeKind.Unspecified).AddTicks(FractionalTicks);
        var offset = new DateTimeOffset(timestamp, TimeSpan.FromMinutes(offsetMinutes));
        var duration = new TimeSpan(days, durationHour, durationMinute, durationSecond).Add(TimeSpan.FromTicks(FractionalTicks));

        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE temporal_values(id INTEGER PRIMARY KEY, day TEXT, clock TEXT, stamp TEXT, offset_value TEXT, elapsed TEXT)");
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var values = Parameters(1, date, time, timestamp, offset, duration);
                _ = await session.ExecuteAsync(static command => command.CommandText = Insert, values, token);
                var nulls = Parameters(NullRowId, null, null, null, null, null);
                _ = await session.ExecuteAsync(static command => command.CommandText = Insert, nulls, token);
            }, CancellationToken.None);

        var options = new RelationalScan
        {
            Columns = ["day", "clock", StampColumn, OffsetColumn, "elapsed"],
            Filters =
            [
                new("day", RelationalComparison.Equal, date),
                new(StampColumn, RelationalComparison.Equal, timestamp),
                new(OffsetColumn, RelationalComparison.Equal, offset),
            ],
        };
        var result = await SqliteLive.ScanAsync(database, Table, Schema, options, Project, CancellationToken.None).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(result[0]).IsEqualTo((date, time, timestamp, offset, duration));
        await Assert.That(result[0].Offset.Offset).IsEqualTo(offset.Offset);
        await CheckNullsAsync(database);
    }

    /// <summary>Reads a row selected by an SQL null filter and checks every temporal column.</summary>
    /// <param name="database">Database containing the fixture.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckNullsAsync(RelationalDatabase database)
    {
        var options = new RelationalScan { Filters = [new("day", RelationalComparison.Equal, null)] };
        var rows = await SqliteLive.ScanAsync(database, Table, Schema, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo((long)NullRowId);
        await Assert.That(rows[0]["day"]).IsNull();
        await Assert.That(rows[0]["clock"]).IsNull();
        await Assert.That(rows[0][StampColumn]).IsNull();
        await Assert.That(rows[0][OffsetColumn]).IsNull();
        await Assert.That(rows[0]["elapsed"]).IsNull();
    }

    /// <summary>Builds typed insertion parameters, including nullable values.</summary>
    /// <param name="id">Row identifier.</param>
    /// <param name="date">Date value.</param>
    /// <param name="time">Clock value.</param>
    /// <param name="timestamp">Unspecified timestamp.</param>
    /// <param name="offset">Timestamp with offset.</param>
    /// <param name="duration">Elapsed time.</param>
    /// <returns>Provider parameter values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Parameters(int id, DateOnly? date, TimeOnly? time, DateTime? timestamp, DateTimeOffset? offset, TimeSpan? duration) =>
        new() { ["@id"] = id, ["@day"] = date, ["@clock"] = time, ["@stamp"] = timestamp, ["@offset"] = offset, ["@elapsed"] = duration };

    /// <summary>Decodes SQLite text representations using invariant temporal parsing.</summary>
    /// <param name="row">Provider record.</param>
    /// <returns>Typed date, time, timestamps and duration.</returns>
    private static (DateOnly Date, TimeOnly Time, DateTime Stamp, DateTimeOffset Offset, TimeSpan Elapsed) Project(System.Data.IDataRecord row) =>
        (DateOnly.Parse(row.GetString(0), CultureInfo.InvariantCulture),
         TimeOnly.Parse(row.GetString(1), CultureInfo.InvariantCulture),
         DateTime.Parse(row.GetString(StampIndex), CultureInfo.InvariantCulture, DateTimeStyles.None),
         DateTimeOffset.Parse(row.GetString(OffsetIndex), CultureInfo.InvariantCulture, DateTimeStyles.None),
         TimeSpan.Parse(row.GetString(ElapsedIndex), CultureInfo.InvariantCulture));
}
