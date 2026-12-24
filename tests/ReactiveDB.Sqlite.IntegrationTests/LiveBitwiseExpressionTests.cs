// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks virtual sensor flags and expression seeks against SQLite itself.</summary>
public sealed class LiveBitwiseExpressionTests
{
    /// <summary>Column whose grouped decimal default is applied after migration.</summary>
    private const string PeriodColumn = "period";

    /// <summary>Checks signed shifts, null propagation, hexadecimal masks and SQLite operator precedence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VirtualFlagsAndComputedIndexSeeksMatchSqlite()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "flags.sqlite");
            const int maskFromEnd = 2;
            var expected = await CreateFixtureAsync(path);
            await using var source = await SqliteSnapshot.OpenAsync(path, CancellationToken.None);
            var actual = await source.ReadNamedRowsAsync("sensors", CancellationToken.None).ToArrayAsync();
            await Assert.That(actual.Length).IsEqualTo(expected.Count);
            string[] columns = ["inverted", "masked", "enabled", "shifted_left", "shifted_right", "mixed", "sign_mask"];
            string[] indexes = ["by_inverted", "by_masked", "by_enabled", "by_shifted_left", "by_shifted_right", "by_mixed", "by_sign_mask"];
            byte[] packet = [0, byte.MaxValue];
            for (var index = 0; index < expected.Count; index++)
            {
                var row = expected[index];
                var named = actual[index];
                var located = await source.SeekNamedIndexAsync("by_packet", [packet, row[0]], CancellationToken.None).SingleAsync();
                await Assert.That(located["id"]).IsEqualTo(row[0]);
                await Assert.That(named["id"]).IsEqualTo(row[0]);
                await Assert.That(named["mask"]).IsEqualTo(row[^maskFromEnd]);
                await Assert.That(named[PeriodColumn]).IsEqualTo(row[^1]);
                for (var column = 0; column < columns.Length; column++)
                {
                    await Assert.That(named[columns[column]]).IsEqualTo(row[column + 1]);
                    var sought = await source.SeekNamedIndexAsync(indexes[column], [row[column + 1], row[0]], CancellationToken.None).SingleAsync();
                    await Assert.That(sought["id"]).IsEqualTo(row[0]);
                    await Assert.That(sought[columns[column]]).IsEqualTo(row[column + 1]);
                }
            }

            await VerifyMigratedDefaultsAsync(source);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks that grouped literals survive migration and only supply omitted fields.</summary>
    /// <param name="source">SQLite snapshot with rows before and after the schema change.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyMigratedDefaultsAsync(SqliteSnapshot source)
    {
        const long mask = 171;
        const long period = 1000;
        var destination = new Database();
        var token = CancellationToken.None;
        _ = await SqliteMigration.ImportTablesAsync(destination, source, ["sensors"], 1, token);
        _ = await destination.ExecuteSqlAsync("INSERT INTO sensors(id) VALUES (19)", token);
        _ = await destination.ExecuteSqlAsync("INSERT INTO sensors(id, mask, period) VALUES (20, NULL, NULL)", token);
        var rows = await destination.Current.QuerySql("SELECT mask, period FROM sensors ORDER BY id", token).ToArrayAsync();
        const int total = 20;
        await Assert.That(rows.Length).IsEqualTo(total);
        for (var i = 0; i < rows.Length - 1; i++)
        {
            var row = rows[i];
            await Assert.That(row["mask"]).IsEqualTo(mask);
            await Assert.That(row[PeriodColumn]).IsEqualTo(period);
        }

        await Assert.That(rows[^1]["mask"]).IsNull();
        await Assert.That(rows[^1][PeriodColumn]).IsNull();
        _ = await destination.ExecuteSqlAsync("UPDATE sensors SET mask = 255 WHERE id = 19", token);
        _ = await destination.ExecuteSqlAsync("UPDATE sensors SET gate = -2 WHERE id = 19", token);
        _ = await destination.ExecuteSqlAsync("UPDATE sensors SET enabled_flag = -1 WHERE id = 19", token);
        _ = await destination.ExecuteSqlAsync("UPDATE sensors SET enabled_flag = NULL WHERE id = 19", token);
        var before = destination.Current;
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE sensors SET enabled_flag = 0 WHERE id = 19", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE sensors SET gate = 0 WHERE id = 19", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE sensors SET gate = NULL WHERE id = 19", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE sensors SET mask = 256 WHERE id = 19", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE sensors SET period = 1001 WHERE id = 19", token)).Throws<InvalidOperationException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
    }

    /// <summary>Builds the SQLite file and reads reference values before opening the snapshot.</summary>
    /// <param name="path">Temporary database location.</param>
    /// <returns>Reference values in row identifier order.</returns>
    private static async Task<List<object?[]>> CreateFixtureAsync(string path)
    {
        var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        var expected = new List<object?[]>();
        await using var connection = new SqliteConnection(options.ToString());
        await connection.OpenAsync(CancellationToken.None);
        await LiveRealFixture.ExecuteAsync(connection, static command => command.CommandText =
            "CREATE TABLE sensors(id INTEGER PRIMARY KEY, flags INTEGER, shift INTEGER,"
            + " inverted AS (~flags) VIRTUAL, masked AS (flags & 0xFF) VIRTUAL,"
            + " enabled AS (flags | 0x100) VIRTUAL, shifted_left AS (flags << shift) VIRTUAL,"
            + " shifted_right AS (flags >> shift) VIRTUAL,"
            + " mixed AS (~flags & 0xFF | 1 << 2 + 1) VIRTUAL,"
            + " sign_mask AS (flags & 0x8000000000000000) VIRTUAL);"
            + "CREATE INDEX by_inverted ON sensors(~flags,id);"
            + "CREATE INDEX by_masked ON sensors(flags & 0xFF,id);"
            + "CREATE INDEX by_enabled ON sensors(flags | 0x100,id);"
            + "CREATE INDEX by_shifted_left ON sensors(flags << shift,id);"
            + "CREATE INDEX by_shifted_right ON sensors(flags >> shift,id);"
            + "CREATE INDEX by_mixed ON sensors(~flags & 0xFF | 1 << 2 + 1,id);"
            + "CREATE INDEX by_sign_mask ON sensors(flags & 0x8000000000000000,id);"
            + "CREATE INDEX by_packet ON sensors(X'00FF',id);"
            + "INSERT INTO sensors(id,flags,shift) VALUES"
            + " (1,NULL,1),(2,-9,-1),(3,-9,1),(4,-1,63),(5,-1,64),"
            + " (6,1,64),(7,1,65),(8,1,-64),(9,-9,-65),(10,0,0),"
            + " (11,0x7FFFFFFFFFFFFFFF,1),(12,0x8000000000000000,1),"
            + " (13,0x8000000000000000,-1),(14,257,NULL),"
            + " (15,-9,0x8000000000000000),(16,-9,65),(17,1,63);"
            + "ALTER TABLE sensors ADD COLUMN mask INTEGER DEFAULT ((0xA_B)) CHECK(mask BETWEEN 0x00 AND 0xF_F);"
            + "ALTER TABLE sensors ADD COLUMN period INTEGER DEFAULT (1_000) CHECK(period BETWEEN 1e0 AND 1e3);"
            + "ALTER TABLE sensors ADD COLUMN gate INTEGER DEFAULT -1 CHECK(gate IS TRUE);"
            + "ALTER TABLE sensors ADD COLUMN enabled_flag INTEGER CHECK(enabled_flag);"
            + "INSERT INTO sensors(id,flags,shift) VALUES(18,42,1);");
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,inverted,masked,enabled,shifted_left,shifted_right,mixed,sign_mask,mask,period FROM sensors ORDER BY id;";
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        while (await reader.ReadAsync(CancellationToken.None))
        {
            var values = new object?[reader.FieldCount];
            for (var column = 0; column < values.Length; column++)
            {
                values[column] = await reader.IsDBNullAsync(column, CancellationToken.None) ? null : reader.GetInt64(column);
            }

            expected.Add(values);
        }

        return expected;
    }
}
