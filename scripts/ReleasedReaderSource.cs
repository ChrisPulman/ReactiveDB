// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Source for the Native AOT process built against the exact NuGet package.</summary>
internal static class ReleasedReaderSource
{
    /// <summary>Writes the standalone capture and recovery program.</summary>
    /// <param name="consumer">Isolated project directory.</param>
    /// <returns>Completion of the source write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task WriteAsync(string consumer) =>
        File.WriteAllTextAsync(Path.Combine(consumer, "Program.cs"), """"
            using ReactiveDB;

            if (args is [var path, "--write"])
            {
                await using var writer = await DatabaseFile.OpenAsync(path, new DatabaseSchema(), CancellationToken.None);
                await writer.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)", CancellationToken.None);
                await writer.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'checkpoint')", CancellationToken.None);
                await writer.CheckpointPagedAsync(CancellationToken.None);
                await writer.ExecuteSqlAsync("INSERT INTO items VALUES (2, 'journal')", CancellationToken.None);
            }

            else if (args is [var catalog, "--catalog"])
            {
                var token = CancellationToken.None;
                await using var writer = await DatabaseFile.OpenAsync(catalog, new DatabaseSchema(), token);
                foreach (var sql in new[]
                {
                    "CREATE SCHEMA s",
                    "CREATE MACRO twice(x) AS x * 2",
                    "CREATE SEQUENCE q START 10",
                    "CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)",
                    "CREATE UNIQUE INDEX items_name ON items(name)",
                    "INSERT INTO items VALUES (1, 'checkpoint')",
                    "CREATE TABLE child (id INTEGER PRIMARY KEY, item INTEGER REFERENCES items(id), CHECK (id > 0))",
                    "CREATE VIEW v AS SELECT id, name FROM items WHERE id > 0",
                    """
                    CREATE TABLE types (i BIGINT PRIMARY KEY, h HUGEINT, u UBIGINT, d DECIMAL(38,18), f DOUBLE,
                        t TIMESTAMP, da DATE, b BLOB, l INTEGER[], g UUID, iv INTERVAL, tz TIMESTAMPTZ, j JSON, bo BOOLEAN)
                    """,
                    """
                    INSERT INTO types VALUES (9223372036854775807, '170141183460469231731687303715884105727',
                        '18446744073709551615', '1234567890.123456789012345678', 0.1, '2024-02-29 23:59:59.123456',
                        '0001-01-01', BLOB '\x00\xFF', [1, NULL, 3], '00112233-4455-6677-8899-aabbccddeeff',
                        INTERVAL '1 month 2 days', '2024-03-31 01:30:00+00:00', '{"a":9007199254740993}', TRUE)
                    """,
                    "INSERT INTO types (i) VALUES (1)",
                })
                {
                    await writer.ExecuteSqlAsync(sql, token);
                }

                await writer.CheckpointFormat3Async(token);
                await writer.ExecuteSqlAsync("INSERT INTO items SELECT nextval('q'), 'journal'", token);
            }

            await using var database = await DatabaseFile.OpenAsync(args[0], new DatabaseSchema(), CancellationToken.None);
            var rows = new List<string>();
            await foreach (var row in database.Current.QuerySql("SELECT id, name FROM items ORDER BY id", CancellationToken.None))
            {
                rows.Add($"{row["id"]}:{row["name"]}");
            }

            Console.WriteLine($"version={database.Current.Version};rows={string.Join(',', rows)}");
            """");
}
