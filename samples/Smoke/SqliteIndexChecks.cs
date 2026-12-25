// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB;

namespace Smoke;

/// <summary>Native AOT checks for SQLite index and generated-column snapshots.</summary>
internal static class SqliteIndexChecks
{
    /// <summary>Computed doubled value in the fixture tables.</summary>
    private const string DoubledColumn = "doubled";

    /// <summary>Generated total column in the fixture tables.</summary>
    private const string TotalColumn = "total";

    /// <summary>Reads physical records from a composite primary key table.</summary>
    /// <returns>Whether all records match in index order.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const string table = "events";

        // SQLite snapshot with a composite primary key (sensor, tick DESC) and 512-byte pages.
        const string image =
            "G/8DAI7DOBY8CwfVLShkzvsCuaqmrhJoIAwrQDU5OUXkKpycXDdkwuaz3AG1FaC1+1/BB62tgMLmgWSQ4C8OlMq8telRREVnv9Mz"
            + "5tLYbebHe/5Alz4GEoMkAQwz7AKssjh0g9oApC/1Ff3QmnKjOFZ7oIYZ4ZkMIYdJsk3GJaUPb7hHV0Lq6fr3AHHEIhKkfe2z6T6N"
            + "ljIImTy3LNOzNW9XO30SAKZ+6K/bp1wm15IfGs9ud75sz/FYeXYB";
        await using var source = new MemoryStream(Convert.FromBase64String(image));
        await using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        await using var stream = new MemoryStream();
        await compressed.CopyToAsync(stream, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in snapshot.ReadWithoutRowIdAsync(table, CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        const long second = 2;
        const int expectedCount = 3;
        var point = await snapshot.SeekWithoutRowIdAsync(table, [1L, second], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        var range = await snapshot.ReadWithoutRowIdRangeAsync(table, [1L, 1L], [second], CancellationToken.None)
            .ToArrayAsync(CancellationToken.None).ConfigureAwait(false);
        return point is [1L, second, "v2"]
            && range is [[1L, 1L, "v1"], [second, 1L, "v1"]]
            && rows.Count == expectedCount
            && rows[0] is [1L, second, "v2"]
            && rows[1] is [1L, 1L, "v1"]
            && rows[2] is [second, 1L, "v1"]
            && await VerifyTextKeysAsync().ConfigureAwait(false)
            && await VerifyGeneratedColumnsAsync().ConfigureAwait(false);
    }

    /// <summary>Verifies prefix and inclusive descending range seeks on the same implicit constraint.</summary>
    /// <returns>Whether both streams preserve key order and physical row identifiers.</returns>
    internal static async Task<bool> VerifyConstraintAsync()
    {
        const long sensor = 10;
        const long high = 7;
        const long low = 3;
        const long lastTick = 9;
        const string index = ReactiveDB.Tests.SqliteConstraintFixture.IndexName;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteConstraintFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var prefix = snapshot.SeekIndexAsync(index, [sensor], CancellationToken.None);
        var range = snapshot.ReadIndexRangeAsync(index, [sensor, high], [sensor, low], CancellationToken.None);
        return await MatchesAsync(prefix, lastTick, 0).ConfigureAwait(false)
            && await MatchesAsync(range, high, low).ConfigureAwait(false)
            && await VerifySecondaryRowsAsync().ConfigureAwait(false)
            && await VerifyExpressionAsync().ConfigureAwait(false)
            && await VerifyCustomOrderAsync().ConfigureAwait(false)
            && await VerifyCustomFunctionAsync().ConfigureAwait(false)
            && await VerifyBitwiseAsync().ConfigureAwait(false)
            && await VerifyNullGuardsAsync().ConfigureAwait(false)
            && await VerifyGroupedKeyAsync().ConfigureAwait(false);
    }

    /// <summary>Verifies a computed mask seek and a signed virtual complement.</summary>
    /// <returns>Whether the computed channel and inverted word agree with SQLite.</returns>
    private static async Task<bool> VerifyBitwiseAsync()
    {
        const long channel = 5;
        const long inverted = -43;
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteBitwiseFixture.Data(), false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token).ConfigureAwait(false);
        var row = await source.SeekNamedIndexAsync("by_channel", [channel, 1L], token).SingleAsync(token).ConfigureAwait(false);
        return row["channel"] is channel && row["inverted"] is inverted;
    }

    /// <summary>Verifies strict import of guarded indexes with nullable telemetry keys.</summary>
    /// <returns>Whether both index definitions built and all rows survived.</returns>
    private static async Task<bool> VerifyNullGuardsAsync()
    {
        const long expected = 5;
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteNullGuardFixture.Data(), false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token).ConfigureAwait(false);
        var indexes = await SqliteMigration.InspectIndexesAsync(source, [], token).ConfigureAwait(false);
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [], 1, SqliteIndexImportMode.RequireAll, token).ConfigureAwait(false);
        return indexes is [{ CanRebuild: true }, { CanRebuild: true }] && result.Rows == expected
            && await VerifyPartialIndexesAsync().ConfigureAwait(false);
    }

    /// <summary>Checks that archived rows retain duplicate device keys during strict import.</summary>
    /// <returns>Whether the partial indexes isolate the expected records.</returns>
    private static async Task<bool> VerifyPartialIndexesAsync()
    {
        var token = CancellationToken.None;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqlitePartialGuardFixture.Data(), false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token).ConfigureAwait(false);
        var database = new Database();
        _ = await SqliteMigration.ImportTablesAsync(database, source, [], 1, SqliteIndexImportMode.RequireAll, token).ConfigureAwait(false);
        const string active = "SELECT id FROM readings WHERE device = 'a' AND archived IS NULL";
        const string history = "SELECT id FROM readings WHERE tick = 42 AND archived IS NOT NULL";
        const int archived = 2;
        return await database.Current.QuerySql(active, token).CountAsync(token).ConfigureAwait(false) == 1
            && await database.Current.QuerySql(history, token).CountAsync(token).ConfigureAwait(false) == archived;
    }

    /// <summary>Checks grouped keys with explicit collations and constant components.</summary>
    /// <returns>Whether the primary locator identifies the expected tick.</returns>
    private static async Task<bool> VerifyGroupedKeyAsync()
    {
        const double fraction = 0.25;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteGroupedFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var result = await snapshot.SeekNamedIndexAsync("by_device", ["Zone", null, fraction], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        return result["tick"] is 1L;
    }

    /// <summary>Exercises a deterministic callback in a virtual field and a computed index.</summary>
    /// <returns>Whether the callback reproduces the indexed value.</returns>
    private static async Task<bool> VerifyCustomFunctionAsync()
    {
        const int arity = 2;
        const long adjusted = 14;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteFunctionFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var indexes = await SqliteMigration.InspectIndexesAsync(snapshot, [], CancellationToken.None).ConfigureAwait(false);
        if (indexes is not [{ CanRebuild: false, Index.Name: "ix_adjusted" }])
        {
            return false;
        }

        snapshot.RegisterFunction("calibrate", arity, static (args, _) => (long?)args[0] * (long?)args[1]);
        var row = await snapshot.SeekNamedIndexAsync("ix_adjusted", [adjusted], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        return row["adjusted"] is adjusted;
    }

    /// <summary>Exercises custom ordering for a computed key and primary locator.</summary>
    /// <returns>Whether both source keys match the stored order.</returns>
    private static async Task<bool> VerifyCustomOrderAsync()
    {
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteCollationFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        snapshot.RegisterCollation("reverse", static (left, right) => string.Compare(right, left, StringComparison.OrdinalIgnoreCase));
        var rows = await snapshot.SeekNamedIndexAsync("by_label", ["ROOM"], CancellationToken.None)
            .ToArrayAsync(CancellationToken.None).ConfigureAwait(false);
        const int expected = 2;
        const string key = "device";
        return rows.Length == expected && rows[0][key] is "a" && rows[1][key] is "B";
    }

    /// <summary>Checks computed secondary keys through a Native AOT snapshot.</summary>
    /// <returns>Whether the expression maps back to the expected table row.</returns>
    private static async Task<bool> VerifyExpressionAsync()
    {
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteExpressionFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        const string field = "value";
        const string expected = "two";
        var row = await snapshot.SeekNamedIndexAsync("idx_expression", [expected], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        var database = new Database();
        var token = CancellationToken.None;
        _ = await SqliteMigration.ImportTablesAsync(database, snapshot, ["partials", "expressions"], 1, SqliteIndexImportMode.RequireAll, token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO partials VALUES ('device', 0), ('device', 1)", token).ConfigureAwait(false);
        const string active = "SELECT value FROM partials WHERE value = 'device' AND flag = 1";
        _ = await database.ExecuteSqlAsync("CREATE INDEX spaced ON expressions(SQLITE_TRIM(value))", token).ConfigureAwait(false);
        const string trimmed = "SELECT value FROM expressions WHERE SQLITE_TRIM(value) = 'two'";
        var original = await database.Current.QuerySql(trimmed, token).SingleAsync(token).ConfigureAwait(false);
        const string folded = "SELECT value FROM expressions WHERE SQLITE_LOWER(value) = 'two'";
        const string insert = "INSERT INTO expressions VALUES ('TWO') ON CONFLICT DO NOTHING";
        _ = await database.ExecuteSqlAsync(insert, token).ConfigureAwait(false);
        var match = await database.Current.QuerySql(folded, token).SingleAsync(token).ConfigureAwait(false);
        return original[field] is expected && row[field] is expected && match[field] is expected
            && await database.Current.QuerySql(active, token).CountAsync(token).ConfigureAwait(false) == 1;
    }

    /// <summary>Follows signed and composite locators to logical rows from a trimmed executable.</summary>
    /// <returns>Whether the requested rows and generated fields match.</returns>
    private static async Task<bool> VerifySecondaryRowsAsync()
    {
        const long generated = 62;
        const long signed = -8;
        await using var stream = new MemoryStream(ReactiveDB.Tests.SqliteLocatorFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var row = await snapshot.SeekNamedIndexAsync("ix_partial", ["tag01"], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        var last = await snapshot.ReadNamedIndexRangeAsync("sqlite_autoindex_ids_1", ["signed"], [], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        return row[DoubledColumn] is generated && last["id"] is signed && last["payload"] is "old";
    }

    /// <summary>Checks every tick, including the inclusive lower endpoint, and rejects extra rows.</summary>
    /// <param name="rows">Physical records.</param>
    /// <param name="tick">First expected tick.</param>
    /// <param name="low">Last expected tick.</param>
    /// <returns>Whether the records exactly match the fixture.</returns>
    private static async Task<bool> MatchesAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows, long tick, long low)
    {
        const long sensor = 10;
        const long firstRowId = 101;
        await foreach (var row in rows.ConfigureAwait(false))
        {
            if (tick < low || row is not [sensor, long value, long locator] || value != tick || locator != firstRowId + tick)
            {
                return false;
            }

            tick--;
        }

        return tick == low - 1;
    }

    /// <summary>Reads stored and virtual generated columns by name from a physical snapshot.</summary>
    /// <returns>Whether both generated rows retain their expected values.</returns>
    private static async Task<bool> VerifyGeneratedColumnsAsync()
    {
        const int expectedCount = 2;
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in snapshot.ReadNamedRowsAsync("readings", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        return rows.Count == expectedCount
            && IsFirstGeneratedRow(rows[0]) && IsSecondGeneratedRow(rows[1])
            && await VerifyNamedPrimaryAsync(snapshot).ConfigureAwait(false)
            && await SqliteImportTablesChecks.VerifyAsync(snapshot, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Verifies named primary projection under trimming, including computed fields.</summary>
    /// <param name="snapshot">Generated column fixture.</param>
    /// <returns>Whether both lookup forms produce the logical record.</returns>
    private static async Task<bool> VerifyNamedPrimaryAsync(SqliteSnapshot snapshot)
    {
        const string relation = "events";
        const long computed = 6;
        const long stored = 10;
        var first = await snapshot.SeekNamedWithoutRowIdAsync(relation, ["a"], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        var last = await snapshot.ReadNamedWithoutRowIdRangeAsync(relation, ["b"], [], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        return first["twice"] is computed && last[TotalColumn] is stored;
    }

    /// <summary>Checks the generated values for the first reading.</summary>
    /// <param name="row">Named snapshot row.</param>
    /// <returns>Whether the row contains the expected values.</returns>
    private static bool IsFirstGeneratedRow(IReadOnlyDictionary<string, object?> row)
    {
        const long rawValue = 10L;
        const long doubledValue = 20L;
        const long totalValue = 21L;
        return row["id"] is 1L && row["raw"] is rawValue && row[DoubledColumn] is doubledValue
            && row["tag"] is "ab" && row["stamp"] is "AB:1" && row[TotalColumn] is totalValue;
    }

    /// <summary>Checks null propagation and the stored value for the second reading.</summary>
    /// <param name="row">Named snapshot row.</param>
    /// <returns>Whether the row contains the expected values.</returns>
    private static bool IsSecondGeneratedRow(IReadOnlyDictionary<string, object?> row)
    {
        const long secondId = 2L;
        return row["id"] is secondId && row["raw"] is null && row[DoubledColumn] is null
            && row["tag"] is "xy" && row["stamp"] is "XY:2" && row[TotalColumn] is null;
    }

    /// <summary>Reads a SQLite expression index and virtual text and binary keys under Native AOT.</summary>
    /// <returns>Whether lookup, scalar offsets and byte slicing agree with SQLite.</returns>
    /// <remarks>Microsoft.Data.Sqlite 11.0.1, 512-byte pages. The row contains label '-A😀猫-' and packet X'00ABFF'.
    /// The index on substr(trim(replace(label,'-',' ')),2,2),id mirrors the tag column.
    /// Other virtual columns use instr(label,'猫') and hex(substr(packet,-2)).</remarks>
    private static async Task<bool> VerifyTextKeysAsync()
    {
        const string encoded =
            "G/8FQB4Hbkw9m3jR0OgXPF9r+v4GiDbqbgNUYVgBqmpA0rHVHV8j40RUy3mA+Z+rVcxTN4ECCkx+LWovmtoFElEkcR5LaAlAz1NjcPGFrHV4bIlxeXFm+0x7oJsRFCKMag04nMULKsAJAAAI+Qdz0Ho9BCgGiM0At19VMqmSPFdZgySGcsQ7dZhDGJtME+EGPT+n8QdbyVNl3wOUPokm5nDVsJqWX2nLmEYvgnK9vWaeE5lSSV7u2chmYdUoWtjEmpyGv732O0CZus3p9NTKKS70HFtIxKL1Mz0ymR9vrPIcPbasFyfMIPvo8NTZPgi0WzLsi2iXh/DF1vrVtIRk3Wj2TNuEAJEP0scJT2LipBpvjn2/9TTsa/K+HxD5Bz5OAWAwBZwFn08KAA==";
        const long position = 4;
        const string tag = "😀猫";
        await using var image = new MemoryStream(Convert.FromBase64String(encoded));
        await using var decoder = new BrotliStream(image, CompressionMode.Decompress);
        await using var stream = new MemoryStream();
        await decoder.CopyToAsync(stream, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var row = await source.SeekNamedIndexAsync("tags", [tag, 1L], CancellationToken.None)
            .SingleAsync(CancellationToken.None).ConfigureAwait(false);
        return row["tag"] is tag && row["pos"] is position && row["code"] is "ABFF";
    }
}
