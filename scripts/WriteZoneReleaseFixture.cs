#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj

using ReactiveDB;

// Writes a checkpoint and journal segments with the time zone release that the referenced library embeds:
// dotnet run --file scripts/WriteZoneReleaseFixture.cs -- <empty folder>
// See docs/ZoneMetadata.md for the steps that produce the fixtures of another release.
if (args.Length != 1)
{
    throw new ArgumentException("Supply an empty destination folder.");
}

// America/Asuncion had UTC-4 on these dates until release 2024b, and has UTC-3 from release 2025a.
string[] checkpoint =
[
    "CREATE TABLE events (id INTEGER PRIMARY KEY, happened TIMESTAMPTZ, local TIMESTAMP GENERATED ALWAYS AS (happened AT TIME ZONE 'America/Asuncion'))",
    "CREATE INDEX events_local ON events (local)",
    "INSERT INTO events (id, happened) VALUES (1, '2025-07-01 12:00:00+00'), (2, '2025-07-01 03:30:00+00')",
    "CREATE TABLE days (happened TIMESTAMPTZ, note VARCHAR, day DATE GENERATED ALWAYS AS (CAST(happened AT TIME ZONE 'America/Asuncion' AS DATE)), PRIMARY KEY (day))",
    "INSERT INTO days (happened, note) VALUES ('2025-06-30 12:00:00+00', 'moved'), ('2025-07-05 12:00:00+00', 'kept'), ('2025-07-09 12:00:00+00', 'removed')",
    "CREATE TABLE early (id INTEGER PRIMARY KEY, happened TIMESTAMPTZ, CHECK (EXTRACT(hour FROM happened AT TIME ZONE 'America/Asuncion') < 9))",
    "INSERT INTO early VALUES (1, '2025-07-01 12:00:00+00')",
];

string[] journal =
[
    "INSERT INTO events (id, happened) VALUES (3, '2025-01-01 12:00:00+00')",
    "UPDATE days SET happened = '2025-07-01 03:30:00+00' WHERE note = 'moved'",
    "DELETE FROM days WHERE note = 'removed'",
];

var token = CancellationToken.None;

await using var database = await DatabaseFile.OpenAsync(Path.Combine(args[0], "zones.dbrx"), new(), token);

foreach (var statement in checkpoint)
{
    _ = await database.ExecuteSqlAsync(statement, token);
}

await database.CheckpointAsync(token);

foreach (var statement in journal)
{
    _ = await database.ExecuteSqlAsync(statement, token);
}

await foreach (var row in database.Current.QuerySql("SELECT timezone_version() AS release, day, note FROM days ORDER BY day", token))
{
    await Console.Out.WriteLineAsync(string.Join(", ", row.Values));
}
