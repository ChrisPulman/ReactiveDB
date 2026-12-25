// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.State.Admin;

/// <summary>What the engine did in one minute.</summary>
/// <param name="Minute">Minutes since the start of the calendar.</param>
/// <param name="Queries">Finished queries.</param>
/// <param name="QuerySeconds">Total duration of the queries.</param>
/// <param name="LongestQuery">Duration of the slowest query.</param>
/// <param name="Rows">Returned rows.</param>
/// <param name="Saves">Finished commits and merges.</param>
/// <param name="SaveSeconds">Total duration of the commits and merges.</param>
/// <param name="LongestSave">Duration of the slowest commit or merge.</param>
/// <param name="Failures">Failed operations.</param>
internal readonly record struct ActivityMinute(
    long Minute,
    long Queries = 0,
    double QuerySeconds = 0,
    double LongestQuery = 0,
    long Rows = 0,
    long Saves = 0,
    double SaveSeconds = 0,
    double LongestSave = 0,
    long Failures = 0)
{
    /// <summary>Gets the columns of <see cref="Values"/>.</summary>
    internal static AdminColumn[] Columns { get; } =
    [
        new("Minute", AdminFormat.Time),
        new("Queries"),
        new("Average query", AdminFormat.Seconds),
        new("Slowest query", AdminFormat.Seconds),
        new("Rows returned"),
        new("Writes to files"),
        new("Average write", AdminFormat.Seconds),
        new("Slowest write", AdminFormat.Seconds),
        new("Failures"),
    ];

    /// <summary>Counts a finished query.</summary>
    /// <param name="seconds">Duration.</param>
    /// <param name="failed">Whether it failed.</param>
    /// <returns>The new counters.</returns>
    internal ActivityMinute WithQuery(double seconds, bool failed) => this with
    {
        Queries = Queries + 1,
        QuerySeconds = QuerySeconds + seconds,
        LongestQuery = Math.Max(LongestQuery, seconds),
        Failures = Failures + (failed ? 1 : 0),
    };

    /// <summary>Counts a finished commit or merge.</summary>
    /// <param name="seconds">Duration.</param>
    /// <param name="failed">Whether it failed.</param>
    /// <returns>The new counters.</returns>
    internal ActivityMinute WithSave(double seconds, bool failed) => this with
    {
        Saves = Saves + 1,
        SaveSeconds = SaveSeconds + seconds,
        LongestSave = Math.Max(LongestSave, seconds),
        Failures = Failures + (failed ? 1 : 0),
    };

    /// <summary>Creates a row for a list.</summary>
    /// <returns>Values in the order of <see cref="Columns"/>.</returns>
    internal object?[] Values() =>
    [
        new DateTime(Minute * TimeSpan.TicksPerMinute, DateTimeKind.Utc),
        Queries,
        Queries == 0 ? null : QuerySeconds / Queries,
        Queries == 0 ? null : LongestQuery,
        Rows,
        Saves,
        Saves == 0 ? null : SaveSeconds / Saves,
        Saves == 0 ? null : LongestSave,
        Failures,
    ];
}
