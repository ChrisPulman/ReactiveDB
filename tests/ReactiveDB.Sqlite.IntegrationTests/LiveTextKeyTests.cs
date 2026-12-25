// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Compares text and binary generated keys with values and indexes written by SQLite.</summary>
public sealed class LiveTextKeyTests
{
    /// <summary>Static provider fixture for generated and expression index keys.</summary>
    private const string Fixture =
            """
            CREATE TABLE records(id INTEGER PRIMARY KEY,value TEXT,packet BLOB,
                key_0 AS (substr(value,2,3)) VIRTUAL,
                key_1 AS (substring(value,-3)) VIRTUAL,
                key_2 AS (substr(value,0,3)) VIRTUAL,
                key_3 AS (substr(value,4,-2)) VIRTUAL,
                key_4 AS (trim(value)) VIRTUAL,
                key_5 AS (trim(value,' é😀')) VIRTUAL,
                key_6 AS (ltrim(value,' é😀')) VIRTUAL,
                key_7 AS (rtrim(value,' é😀')) VIRTUAL,
                key_8 AS (instr(value,'😀')) VIRTUAL,
                key_9 AS (replace(value,'é','ø')) VIRTUAL,
                key_10 AS (replace(value,'','ignored')) VIRTUAL,
                key_11 AS (substr(trim(replace(value,'é','E')),2,3)) VIRTUAL,
                key_12 AS (substr(packet,2,3)) VIRTUAL,
                key_13 AS (substring(packet,-3,2)) VIRTUAL,
                key_14 AS (substr(packet,4,-2)) VIRTUAL,
                key_15 AS (hex(packet)) VIRTUAL,
                key_16 AS (hex(substr(packet,2,3))) VIRTUAL,
                key_17 AS (instr(packet,substr(packet,2,1))) VIRTUAL,
                key_18 AS (replace(value,'',NULL)) VIRTUAL);
            CREATE INDEX by_key_0 ON records(substr(value,2,3),id);
            CREATE INDEX by_key_1 ON records(substring(value,-3),id);
            CREATE INDEX by_key_2 ON records(substr(value,0,3),id);
            CREATE INDEX by_key_3 ON records(substr(value,4,-2),id);
            CREATE INDEX by_key_4 ON records(trim(value),id);
            CREATE INDEX by_key_5 ON records(trim(value,' é😀'),id);
            CREATE INDEX by_key_6 ON records(ltrim(value,' é😀'),id);
            CREATE INDEX by_key_7 ON records(rtrim(value,' é😀'),id);
            CREATE INDEX by_key_8 ON records(instr(value,'😀'),id);
            CREATE INDEX by_key_9 ON records(replace(value,'é','ø'),id);
            CREATE INDEX by_key_10 ON records(replace(value,'','ignored'),id);
            CREATE INDEX by_key_11 ON records(substr(trim(replace(value,'é','E')),2,3),id);
            CREATE INDEX by_key_12 ON records(substr(packet,2,3),id);
            CREATE INDEX by_key_13 ON records(substring(packet,-3,2),id);
            CREATE INDEX by_key_14 ON records(substr(packet,4,-2),id);
            CREATE INDEX by_key_15 ON records(hex(packet),id);
            CREATE INDEX by_key_16 ON records(hex(substr(packet,2,3)),id);
            CREATE INDEX by_key_17 ON records(instr(packet,substr(packet,2,1)),id);
            CREATE INDEX by_key_18 ON records(replace(value,'',NULL),id);
            INSERT INTO records(id,value,packet) VALUES
                (1,'  é😀猫é  ',X'00FF41C3A900'),
                (2,'😀é😀',X'F09F988000FF'),
                (3,'é猫',X'00010203'),
                (4,'',X''),(5,NULL,NULL),(6,'     ',X'FF'),
                (7,'é😀plain😀é',X'0100000203'),
                (8,'  é😀猫é  ',X'00FF41C3A900');
            """;

    /// <summary>Checks Unicode positions, trim character sets, null propagation and byte-based slices.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedTextAndBlobKeysMatchSqliteAndPhysicalIndexSeeks()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "text-keys.sqlite");
            var expected = await CreateFixtureAsync(path);
            await using var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None);
            var actual = await snapshot.ReadNamedRowsAsync("records", CancellationToken.None).ToArrayAsync();
            await Assert.That(actual.Length).IsEqualTo(expected.Count);
            for (var rowIndex = 0; rowIndex < expected.Count; rowIndex++)
            {
                var reference = expected[rowIndex];
                await Assert.That(actual[rowIndex]["id"]).IsEqualTo(reference[0]);
                for (var expression = 0; expression < reference.Length - 1; expression++)
                {
                    var column = $"key_{expression}";
                    var index = $"by_key_{expression}";
                    var key = reference[expression + 1];
                    await AssertValueAsync(actual[rowIndex][column], key);
                    var raw = await snapshot.SeekIndexAsync(index, [key, reference[0]], CancellationToken.None).SingleAsync();
                    await AssertValueAsync(raw[0], key);
                    await Assert.That(raw[1]).IsEqualTo(reference[0]);
                    var named = await snapshot.SeekNamedIndexAsync(index, [key, reference[0]], CancellationToken.None).SingleAsync();
                    await Assert.That(named["id"]).IsEqualTo(reference[0]);
                    await AssertValueAsync(named[column], key);
                }
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Compares binary keys by content and other SQLite storage values directly.</summary>
    /// <param name="actual">Snapshot value.</param>
    /// <param name="expected">Provider value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertValueAsync(object? actual, object? expected)
    {
        if (expected is byte[] bytes)
        {
            await Assert.That(actual is byte[] actualBytes && actualBytes.AsSpan().SequenceEqual(bytes)).IsTrue();
        }
        else
        {
            await Assert.That(actual).IsEqualTo(expected);
        }
    }

    /// <summary>Creates real SQLite virtual columns and expression indexes and records the provider results.</summary>
    /// <param name="path">Temporary database path.</param>
    /// <returns>Reference values ordered by row identifier.</returns>
    private static async Task<List<object?[]>> CreateFixtureAsync(string path)
    {
        var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        await using var connection = new SqliteConnection(options.ToString());
        await connection.OpenAsync(CancellationToken.None);
        await LiveRealFixture.ExecuteAsync(connection, static command => command.CommandText = Fixture);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id,key_0,key_1,key_2,key_3,key_4,key_5,key_6,key_7,key_8,key_9,key_10,key_11,key_12,key_13,key_14,key_15,key_16,key_17,key_18
            FROM records ORDER BY id;
            """;
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        var expected = new List<object?[]>();
        while (await reader.ReadAsync(CancellationToken.None))
        {
            var values = new object?[reader.FieldCount];
            for (var column = 0; column < values.Length; column++)
            {
                values[column] = await reader.IsDBNullAsync(column, CancellationToken.None) ? null : reader.GetValue(column);
            }

            expected.Add(values);
        }

        return expected;
    }
}
