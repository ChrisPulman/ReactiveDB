// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks ordered distinct selection in the Native AOT consumer.</summary>
internal static class OrderedDistinctChecks
{
    /// <summary>Verifies the latest reading per device, both in full and as a bounded page.</summary>
    /// <returns>Completion of ordered distinct verification.</returns>
    /// <exception cref="InvalidOperationException">The selected readings differ from the expected winners.</exception>
    internal static async Task VerifyAsync()
    {
        const int fullCount = 4;
        const int pageCount = 2;
        const int firstDevice = 1;
        const int secondDevice = 4;
        const int thirdDevice = 3;
        const int fourthDevice = 2;
        const int firstReading = 12;
        const int secondReading = 40;
        const int thirdReading = 31;
        const int fourthReading = 20;
        const string query = "SELECT DISTINCT ON (device) device, reading FROM ordered_distinct "
            + "ORDER BY observed DESC";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE ordered_distinct (device INTEGER, observed INTEGER, reading INTEGER)",
            token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO ordered_distinct VALUES (1, 10, 10), (2, 20, 20), (3, 30, 30), "
            + "(1, 50, 12), (4, 40, 40), (3, 31, 31)",
            token).ConfigureAwait(false);

        var full = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        if (full.Length != fullCount
            || !Matches(full[0], firstDevice, firstReading)
            || !Matches(full[1], secondDevice, secondReading)
            || !Matches(full[2], thirdDevice, thirdReading)
            || !Matches(full[3], fourthDevice, fourthReading))
        {
            throw new InvalidOperationException("Ordered distinct full result smoke failed.");
        }

        var page = await database.Current.QuerySql($"{query} LIMIT 2 OFFSET 1", token).ToArrayAsync(token).ConfigureAwait(false);
        if (page.Length != pageCount
            || !Matches(page[0], secondDevice, secondReading)
            || !Matches(page[1], thirdDevice, thirdReading))
        {
            throw new InvalidOperationException("Ordered distinct page smoke failed.");
        }
    }

    /// <summary>Matches a device with its winning reading.</summary>
    /// <param name="row">Query result.</param>
    /// <param name="device">Expected device.</param>
    /// <param name="reading">Expected reading.</param>
    /// <returns>Whether both values match.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row, int device, int reading) =>
        row["device"] is int id && id == device && row["reading"] is int value && value == reading;
}
