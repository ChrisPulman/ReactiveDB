// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks typed nested telemetry JSON COPY in the Native AOT package consumer.</summary>
internal static class NestedJsonCopyChecks
{
    /// <summary>Round trips typed records, nested arrays and nulls through a granted temporary file root.</summary>
    /// <returns>Completion of JSON COPY verification.</returns>
    /// <exception cref="InvalidOperationException">The transferred row count or nested values are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const long expectedRows = 2L;
        const string declaration = "(id INTEGER, payload STRUCT(sensor VARCHAR, samples DOUBLE[], active BOOLEAN), events STRUCT(code INTEGER)[])";
        var root = Directory.CreateTempSubdirectory("reactivedb-nested-json-copy-");
        var token = CancellationToken.None;
        try
        {
            var database = new Database { FileTransferRoot = root.FullName };
            _ = await database.ExecuteSqlAsync($"CREATE TABLE telemetry {declaration}", token).ConfigureAwait(false);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO telemetry VALUES (1, struct_pack(sensor := 'alpha', samples := [NULL,2.5], active := TRUE), "
                + "[struct_pack(code := 7),NULL]), (2, NULL, [])",
                token).ConfigureAwait(false);
            var written = await database.ExecuteSqlAsync("COPY telemetry TO 'telemetry.json' (FORMAT JSON, ARRAY true)", token).ConfigureAwait(false);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE recovered_telemetry {declaration}", token).ConfigureAwait(false);
            var read = await database.ExecuteSqlAsync("COPY recovered_telemetry FROM 'telemetry.json' (FORMAT JSON)", token).ConfigureAwait(false);
            if (written != expectedRows || read != expectedRows)
            {
                throw new InvalidOperationException("Nested JSON COPY row count smoke failed.");
            }

            var rows = await database.Current.QuerySql(
                "SELECT id, payload.sensor AS sensor, payload.samples[2] AS sample, payload.active AS active, length(events) AS events FROM recovered_telemetry ORDER BY id",
                token).ToArrayAsync(token).ConfigureAwait(false);
            RequireRows(rows);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Checks typed nested values and the null record after import.</summary>
    /// <param name="rows">Recovered rows ordered by identifier.</param>
    /// <exception cref="InvalidOperationException">Nested values or nulls were not preserved.</exception>
    private static void RequireRows(IReadOnlyDictionary<string, object?>[] rows)
    {
        const int expectedRows = 2;
        const double expectedSample = 2.5D;
        const long expectedEvents = 2L;
        if (rows.Length != expectedRows || rows[0]["id"] is not 1 || rows[0]["sensor"] is not "alpha"
            || rows[0]["sample"] is not expectedSample || rows[0]["active"] is not true || rows[0]["events"] is not expectedEvents)
        {
            throw new InvalidOperationException("Nested JSON COPY values smoke failed.");
        }

        if (!NullRecord(rows[1]))
        {
            throw new InvalidOperationException("Nested JSON COPY nulls smoke failed.");
        }
    }

    /// <summary>Checks a missing nested payload and an empty events array.</summary>
    /// <param name="row">Recovered null-payload record.</param>
    /// <returns>Whether nested nulls and the empty array are preserved.</returns>
    private static bool NullRecord(IReadOnlyDictionary<string, object?> row) =>
        row["sensor"] is null && row["sample"] is null && row["active"] is null && row["events"] is 0L;
}
