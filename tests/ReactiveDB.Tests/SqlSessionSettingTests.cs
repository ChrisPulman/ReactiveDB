// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks setting scope, reset, validation and the time at which a change takes effect.</summary>
public sealed class SqlSessionSettingTests
{
    /// <summary>Zone west of UTC.</summary>
    private const string NewYork = "America/New_York";

    /// <summary>Selects the zone of the tests.</summary>
    private const string SetZone = "SET TimeZone = 'America/New_York'";

    /// <summary>Capacity setting.</summary>
    private const string MemoryName = "memory_limit";

    /// <summary>Zone setting.</summary>
    private const string ZoneName = "timezone";

    /// <summary>Reads the view that formats the instant.</summary>
    private const string Shown = "SELECT v FROM shown";

    /// <summary>Restores the default zone.</summary>
    private const string ResetZone = "RESET TimeZone";

    /// <summary>Instant that falls on different days in UTC and New York.</summary>
    private const string Instant = "TIMESTAMPTZ '2024-01-01 02:00:00+00'";

    /// <summary>Text of the instant in New York.</summary>
    private const string Local = "2023-12-31 21:00:00-05:00";

    /// <summary>Text of the instant in UTC.</summary>
    private const string Universal = "2024-01-01 02:00:00+00:00";

    /// <summary>Normalizes a capacity, keeps it after invalid input and restores the default.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MemoryLimit()
    {
        const long capacity = 128_000_000;
        const long binary = 1L << 27;
        var database = new Database();
        await ExecuteAsync(database, "SET memory_limit = '128MB'");
        await Assert.That(await SettingAsync(database, MemoryName)).IsEqualTo(capacity);
        await Assert.That(await SettingAsync(database, "query_memory_bytes")).IsEqualTo(capacity);
        foreach (var value in new[] { "-1", "'-1MB'", "0", "'0MB'", "''", "NULL", "'12 parsecs'", "'9223372036854775808'", "'9999999999TB'", "1.5", "abc" })
        {
            await Assert.That(async () => await ExecuteAsync(database, $"SET memory_limit = {value}")).Throws<FormatException>();
            await Assert.That(await SettingAsync(database, MemoryName)).IsEqualTo(capacity);
        }

        await ExecuteAsync(database, "SET SESSION query_memory_bytes TO '128MiB'");
        await Assert.That(await SettingAsync(database, MemoryName)).IsEqualTo(binary);
        await ExecuteAsync(database, "RESET SESSION memory_limit");
        await Assert.That(await SettingAsync(database, MemoryName)).IsEqualTo(long.MaxValue);
    }

    /// <summary>Applies the capacity to a sort that cannot use temporary files.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MemoryLimitTakesEffect()
    {
        const string sql = "SELECT i FROM range(5000) t(i) ORDER BY i DESC";
        const int rows = 5000;
        var database = new Database();
        await ExecuteAsync(database, "SET memory_limit = '1KB'");
        await ExecuteAsync(database, "SET query_spill_bytes = '1B'");
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await ExecuteAsync(database, "RESET memory_limit");
        await Assert.That((await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(rows);
    }

    /// <summary>Accepts constant expressions and an explicit session scope for each setting.</summary>
    /// <param name="name">Setting name.</param>
    /// <param name="value">Expression to assign.</param>
    /// <param name="expected">Effective value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("bignum_max_digits", "10 * 4 + 2", 42)]
    [Arguments("buffer_max_rows", "3 + 4", 7)]
    [Arguments("recursive_max_bytes", "9", 9)]
    [Arguments("recursive_max_iterations", "9", 9)]
    [Arguments("recursive_max_rows", "9", 9)]
    [Arguments("query_spill_bytes", "'2KB'", 2000L)]
    [Arguments("TIMEZONE", "'america/new_york'", NewYork)]
    [Arguments("timezone", "concat('Asia', '/', 'Kolkata')", "Asia/Kolkata")]
    [Arguments("timezone", "Europe_Paris_is_unknown", null)]
    [Arguments("timezone", "utc", "UTC")]
    [Arguments("schema", "main", "main")]
    [Arguments("search_path", "'main'", "main")]
    public async Task SessionScope(string name, string value, object? expected)
    {
        var database = new Database();
        var initial = await SettingAsync(database, name);
        if (expected is null)
        {
            await Assert.That(async () => await ExecuteAsync(database, $"SET SESSION {name} = {value}")).Throws<FormatException>();
        }
        else
        {
            await ExecuteAsync(database, $"SET SESSION {name} = {value};");
        }

        await Assert.That(await SettingAsync(database, name)).IsEqualTo(expected ?? initial);
        await ExecuteAsync(database, $"RESET SESSION {name};");
        await Assert.That(await SettingAsync(database, name)).IsEqualTo(initial);
    }

    /// <summary>Rejects unknown zones, scopes and settings without a change.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SET TimeZone = 'Mars/Olympus'")]
    [Arguments("SET TimeZone = '+05:00'")]
    [Arguments("SET TimeZone = ''")]
    [Arguments("SET TimeZone = NULL")]
    [Arguments("SET TimeZone = 5")]
    [Arguments("SET GLOBAL TimeZone = 'UTC'")]
    [Arguments("RESET GLOBAL TimeZone")]
    [Arguments("SET GLOBAL schema = 'main'")]
    [Arguments("RESET GLOBAL search_path")]
    [Arguments("SET SESSION unknown_setting = 1")]
    [Arguments("SET threads = 4")]
    [Arguments("SET query_spill_directory = 'relative'")]
    [Arguments("SET bignum_max_digits = 100001")]
    [Arguments("SET bignum_max_digits = '42'")]
    [Arguments("SET buffer_max_rows = '42'")]
    public async Task InvalidKeepsOldValue(string sql)
    {
        var database = new Database();
        await ExecuteAsync(database, SetZone);
        var before = await SettingsAsync(database);
        await Assert.That(async () => await ExecuteAsync(database, sql)).Throws<FormatException>();
        await Assert.That((await SettingsAsync(database)).SequenceEqual(before)).IsTrue();
        await using var connection = new DatabaseConnection(database);
        await Assert.That(async () => await connection.ExecuteScriptAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That((await SettingsAsync(database)).SequenceEqual(before)).IsTrue();
    }

    /// <summary>Rejects near matches of each setting name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnknownNames()
    {
        var database = new Database();
        foreach (var name in new[]
        {
            "AGGREGATE_WORKERS", "BIGNUM_MAX_DIGITS", "BUFFER_MAX_ROWS", "MEMORY_LIMIT", "QUERY_MEMORY_BYTES", "QUERY_SPILL_BYTES", "QUERY_SPILL_DIRECTORY",
            "RECURSIVE_MAX_BYTES", "RECURSIVE_MAX_ITERATIONS", "RECURSIVE_MAX_ROWS", "SCHEMA", "SEARCH_PATH", "TIMEZONE",
        })
        {
            for (var index = 0; index < name.Length; index++)
            {
                var unknown = $"{name[..index]}?{name[(index + 1)..]}";
                await Assert.That(async () => await SettingAsync(database, unknown)).Throws<KeyNotFoundException>();
            }

            await Assert.That(async () => await SettingAsync(database, $"{name}?")).Throws<KeyNotFoundException>();
        }
    }

    /// <summary>Keeps settings separate between handles and shares them with older snapshots of a handle.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task HandleScope()
    {
        var database = new Database();
        var snapshot = database.Current;
        await ExecuteAsync(database, SetZone);
        await Assert.That(await TextAsync(snapshot)).IsEqualTo(Local);
        await Assert.That(await TextAsync(new Database().Current)).IsEqualTo(Universal);
    }

    /// <summary>Keeps the zone of a bound query and uses the current zone for a prepared statement and a view.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ChangeAfterBinding()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await ExecuteAsync(database, $"CREATE VIEW shown AS SELECT CAST({Instant} AS VARCHAR) AS v");
        await ExecuteAsync(database, "PREPARE show_instant AS SELECT CAST($1 AS VARCHAR) AS v");
        await ExecuteAsync(database, "PREPARE read_text AS SELECT epoch(CAST('2024-01-01 00:00:00' AS TIMESTAMPTZ)) AS v");
        var bound = database.Current.QuerySql($"SELECT CAST({Instant} AS VARCHAR) AS v FROM range(1)", token);
        await ExecuteAsync(database, SetZone);
        await Assert.That((await bound.SingleAsync())["v"]).IsEqualTo(Universal);
        await Assert.That(await ReadAsync(database, Shown)).IsEqualTo(Local);
        await Assert.That(await ReadAsync(database, $"EXECUTE show_instant({Instant})")).IsEqualTo(Local);
        const double midnight = 1_704_085_200D;
        const double offset = 18_000D;
        await Assert.That(await ReadAsync(database, "EXECUTE read_text")).IsEqualTo(midnight);
        await ExecuteAsync(database, ResetZone);
        await Assert.That(await ReadAsync(database, Shown)).IsEqualTo(Universal);
        await Assert.That(await ReadAsync(database, $"EXECUTE show_instant({Instant})")).IsEqualTo(Universal);
        await Assert.That(await ReadAsync(database, "EXECUTE read_text")).IsEqualTo(midnight - offset);
        await Assert.That(async () => await ExecuteAsync(database, "SET TimeZone = 'Nowhere'")).Throws<FormatException>();
        await Assert.That(await ReadAsync(database, Shown)).IsEqualTo(Universal);
    }

    /// <summary>Applies a change to later statements of an open transaction and keeps it after rollback.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OpenTransaction()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await ExecuteAsync(database, "CREATE TABLE moments (id INTEGER, z TIMESTAMPTZ)");
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync("BEGIN; INSERT INTO moments VALUES (1, '2024-01-01 00:00:00')", token);
        _ = await connection.ExecuteScriptAsync(SetZone, token);
        _ = await connection.ExecuteScriptAsync("INSERT INTO moments VALUES (2, '2024-01-01 00:00:00')", token);
        _ = await connection.ExecuteScriptAsync("CREATE TABLE copied AS SELECT * FROM moments; COMMIT", token);
        await Assert.That(await ReadAsync(database, "SELECT string_agg(CAST(z AS VARCHAR), ', ' ORDER BY id) AS v FROM copied"))
            .IsEqualTo("2023-12-31 19:00:00-05:00, 2024-01-01 00:00:00-05:00");
        _ = await connection.ExecuteScriptAsync("BEGIN; RESET TimeZone; ROLLBACK", token);
        await Assert.That(await SettingAsync(database, ZoneName)).IsEqualTo("UTC");
    }

    /// <summary>Accepts every setting in a script.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Script()
    {
        const long capacity = 2_000_000;
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        var path = Path.GetFullPath(Path.GetTempPath());
        _ = await connection.ExecuteScriptAsync(
            $"SET memory_limit = '2MB'; SET query_spill_directory = '{path}'; SET SESSION TimeZone TO 'Asia/Kolkata'; RESET query_spill_directory",
            CancellationToken.None);
        await Assert.That(await SettingAsync(database, MemoryName)).IsEqualTo(capacity);
        await Assert.That(await SettingAsync(database, ZoneName)).IsEqualTo("Asia/Kolkata");
        await Assert.That(async () => await connection.ExecuteScriptAsync("RESET memory_limit; SET TimeZone = 'Nowhere'", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await SettingAsync(database, ZoneName)).IsEqualTo("Asia/Kolkata");
    }

    /// <summary>Recovers the same instants, defaults and checks from the journal and a checkpoint in another zone.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Recovery()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory("reactivedb-zone-");
        var path = Path.Combine(directory.FullName, "zone.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await file.CheckpointAsync(token);
                _ = await file.ExecuteSqlAsync(SetZone, token);
                _ = await file.ExecuteSqlAsync(
                    "CREATE TABLE moments (id INTEGER, z TIMESTAMPTZ DEFAULT '2024-07-01 00:00:00', CHECK (z >= '2024-01-01 00:00:00'::TIMESTAMPTZ))",
                    token);
                _ = await file.ExecuteSqlAsync("INSERT INTO moments (id) VALUES (1)", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO moments VALUES (2, '2024-07-01 12:00:00'), (3, '2023-12-31 20:00:00')", token);
                await Assert.That(async () => await file.ExecuteSqlAsync("INSERT INTO moments VALUES (4, '2023-12-31 18:00:00')", token)).Throws<InvalidOperationException>();
                _ = await file.ExecuteSqlAsync("ALTER TABLE moments ADD COLUMN added TIMESTAMPTZ DEFAULT '2024-07-02 00:00:00'", token);
                await CheckRecoveredAsync(file);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Assert.That((await replayed.Current.QuerySql("SELECT current_setting('TimeZone') AS v", token).SingleAsync())["v"]).IsEqualTo("UTC");
                await CheckRecoveredAsync(replayed);
                _ = await replayed.ExecuteSqlAsync(SetZone, token);
                await replayed.CheckpointAsync(token);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckRecoveredAsync(recovered);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks the stored instants independently of the session zone.</summary>
    /// <param name="file">Open file.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckRecoveredAsync(DatabaseFile file)
    {
        const string sql = "SELECT string_agg(CAST(CAST(epoch(z) AS BIGINT) AS VARCHAR), ',' ORDER BY id) AS z, min(CAST(epoch(added) AS BIGINT)) AS added FROM moments";
        const long added = 1_719_878_400;
        var row = await file.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["z"]).IsEqualTo("1719792000,1719849600,1704070800");
        await Assert.That(row["added"]).IsEqualTo(added);
    }

    /// <summary>Executes one statement.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Completion.</returns>
    private static async Task ExecuteAsync(Database database, string sql) => _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);

    /// <summary>Reads one value.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query with a column named v.</param>
    /// <returns>Value.</returns>
    private static async Task<object?> ReadAsync(Database database, string sql) =>
        (await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync())["v"];

    /// <summary>Reads one effective setting.</summary>
    /// <param name="database">Database.</param>
    /// <param name="name">Setting name.</param>
    /// <returns>Value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<object?> SettingAsync(Database database, string name) => ReadAsync(database, $"SELECT current_setting('{name}') AS v");

    /// <summary>Reads all effective settings.</summary>
    /// <param name="database">Database.</param>
    /// <returns>Values in name order.</returns>
    private static async Task<object?[]> SettingsAsync(Database database) =>
        Array.ConvertAll(
            await database.Current.QuerySql("SELECT value AS v FROM reactivedb_settings() ORDER BY name", CancellationToken.None).ToArrayAsync(),
            static row => row["v"]);

    /// <summary>Formats the test instant.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <returns>Text.</returns>
    private static async Task<object?> TextAsync(DatabaseSnapshot snapshot) =>
        (await snapshot.QuerySql($"SELECT CAST({Instant} AS VARCHAR) AS v", CancellationToken.None).SingleAsync())["v"];
}
