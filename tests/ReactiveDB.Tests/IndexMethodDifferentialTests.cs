// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Compares an indexed table with an identical table without indexes after long write sequences.</summary>
public sealed class IndexMethodDifferentialTests
{
    /// <summary>Write rounds of one sequence.</summary>
    private const int Rounds = 45;

    /// <summary>Largest row identity.</summary>
    private const int Identities = 700;

    /// <summary>Rows present when the indexes are created.</summary>
    private const int InitialRows = 350;

    /// <summary>Rounds between two reopened files.</summary>
    private const int ReopenInterval = 15;

    /// <summary>Text values that are equal under the indexed collation only in part.</summary>
    private static readonly string[] Texts = ["NULL", "'ol'", "'OL'", "'öl'", "'Öl'", "'ø'", "'oel'", "''"];

    /// <summary>Queries answered by one index each.</summary>
    private static readonly (string Scan, string Sql)[] Queries =
    [
        (SpatialScan, "SELECT id FROM {0} WHERE ST_Intersects(shape, ST_GeomFromText('POLYGON ((10 10, 60 20, 50 70, 10 10))')) ORDER BY id"),
        (CollatedScan, "SELECT id FROM {0} WHERE name COLLATE de.primary = 'OL' ORDER BY id"),
        (VectorScan, "SELECT id FROM {0} ORDER BY e <-> [0.5, 0.625, 0.125], id LIMIT 7 APPROXIMATE"),
    ];

    /// <summary>Applies the same writes to both tables and compares every query, also in older snapshots and reopened files.</summary>
    /// <param name="seed">Write sequence.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WritesMatchThePlainTable(int seed) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        var database = await OpenAsync(path);
        try
        {
            await BothAsync(database, "CREATE TABLE {0} (id INTEGER PRIMARY KEY, shape GEOMETRY, e DOUBLE[3], name VARCHAR)");
            await BothAsync(database, $"INSERT INTO {{0}} VALUES {Rows(seed, 1, InitialRows)}");
            _ = await database.ExecuteBatchAsync(
                "CREATE INDEX s ON a USING RTREE (shape); CREATE INDEX c ON a (name COLLATE de.primary); CREATE INDEX v ON a USING HNSW (e) WITH (ef_search = 2000)",
                token);
            for (var round = 0; round < Rounds; round++)
            {
                var before = database.Current;
                var expected = await ReadAllAsync(before, "b");
                await WriteAsync(database, (seed * Rounds) + round);
                await MatchAsync(database.Current);
                await Assert.That(await ReadAllAsync(before, "a")).IsEqualTo(expected);
                if ((round + 1) % ReopenInterval != 0)
                {
                    continue;
                }

                if (int.IsEvenInteger(round / ReopenInterval))
                {
                    await database.CheckpointAsync(token);
                }

                await database.DisposeAsync();
                database = await OpenAsync(path);
                await MatchAsync(database.Current);
            }
        }
        finally
        {
            await database.DisposeAsync();
        }
    });

    /// <summary>Opens the file with the spatial functions.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Open database.</returns>
    private static async Task<DatabaseFile> OpenAsync(string path)
    {
        var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        return database;
    }

    /// <summary>Runs one statement batch for each table.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="sql">Statements with a table placeholder.</param>
    /// <returns>Completion.</returns>
    private static async Task BothAsync(DatabaseFile database, string sql)
    {
        foreach (var table in new[] { "a", "b" })
        {
            _ = await database.ExecuteBatchAsync(sql.Replace("{0}", table, StringComparison.Ordinal), CancellationToken.None);
        }
    }

    /// <summary>Applies one write chosen by its position.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="round">Position in all sequences.</param>
    /// <returns>Completion.</returns>
    private static Task WriteAsync(DatabaseFile database, int round)
    {
        const int span = 60;
        var first = Integer(round, Identities);
        var last = first + Integer(-round, span);
        var (shape, vector, text) = Values(round * Identities);
        var assignment = $"shape = {shape}, e = {vector}, name = {text}";
        var filter = string.Create(CultureInfo.InvariantCulture, $"WHERE id BETWEEN {first} AND {last}");
        string[] writes =
        [
            $"INSERT INTO {{0}} VALUES {Rows(round, first, last)} ON CONFLICT (id) DO UPDATE SET shape = excluded.shape, e = excluded.e, name = excluded.name",
            $"INSERT INTO {{0}} VALUES {Rows(round, first, last)} ON CONFLICT DO NOTHING",
            $"UPDATE {{0}} SET {assignment} {filter}",
            $"UPDATE {{0}} SET name = upper(name) {filter}",
            $"DELETE FROM {{0}} WHERE id < 0; UPDATE {{0}} SET id = -id {filter}",
            $"DELETE FROM {{0}} {filter}",
            $"BEGIN; DELETE FROM {{0}} {filter}; SAVEPOINT p; UPDATE {{0}} SET e = NULL, shape = NULL; ROLLBACK TO p; COMMIT",
            $"BEGIN; UPDATE {{0}} SET {assignment}; ROLLBACK",
            $"MERGE INTO {{0}} USING (SELECT id + 3 AS id, shape, e, name FROM {{0}} {filter}) s ON {{0}}.id = s.id WHEN MATCHED AND s.id % 3 = 0 THEN DELETE "
                + "WHEN MATCHED THEN UPDATE SET shape = s.shape, e = s.e, name = s.name WHEN NOT MATCHED THEN INSERT (id, shape, e, name) VALUES (s.id, s.shape, s.e, s.name)",
            "ALTER TABLE {0} ADD COLUMN extra INTEGER; ALTER TABLE {0} DROP COLUMN extra",
        ];
        return BothAsync(database, writes[Integer(round + Rounds, writes.Length)]);
    }

    /// <summary>Compares both tables and checks that the index is used.</summary>
    /// <param name="snapshot">Committed catalog.</param>
    /// <returns>Completion.</returns>
    private static async Task MatchAsync(DatabaseSnapshot snapshot)
    {
        foreach (var (scan, sql) in Queries)
        {
            var indexed = sql.Replace("{0}", "a", StringComparison.Ordinal);
            await Assert.That(await PlanAsync(snapshot, indexed)).IsEqualTo(scan);
        }

        await Assert.That(await ReadAllAsync(snapshot, "a")).IsEqualTo(await ReadAllAsync(snapshot, "b"));
    }

    /// <summary>Runs every query for one table.</summary>
    /// <param name="snapshot">Committed catalog.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Combined results.</returns>
    private static async Task<string> ReadAllAsync(DatabaseSnapshot snapshot, string table)
    {
        var results = new List<string>();
        foreach (var (_, sql) in Queries)
        {
            results.Add(await ReadAsync(snapshot, sql.Replace("{0}", table, StringComparison.Ordinal)));
        }

        return string.Join('|', results);
    }

    /// <summary>Creates consecutive rows.</summary>
    /// <param name="seed">Value sequence.</param>
    /// <param name="first">First identity.</param>
    /// <param name="last">Last identity.</param>
    /// <returns>Row list.</returns>
    private static string Rows(int seed, int first, int last)
    {
        var rows = new List<string>();
        for (var id = first; id <= last; id++)
        {
            var (shape, vector, text) = Values((seed * Identities) + id);
            rows.Add(string.Create(CultureInfo.InvariantCulture, $"({id}, {shape}, {vector}, {text})"));
        }

        return string.Join(", ", rows);
    }

    /// <summary>Creates the indexed values of one row, with nulls, empty points and repeated vectors. Binary fractions keep equal distances equal.</summary>
    /// <param name="seed">Value position.</param>
    /// <returns>Geometry, vector and text.</returns>
    private static (string Shape, string Vector, string Text) Values(int seed)
    {
        const int kinds = 12;
        const int steps = 8;
        const double unit = 0.125;
        const int side = 100;
        const int second = 100_000;
        const int third = 200_000;
        const int fourth = 300_000;
        var shape = Integer(seed, kinds) switch
        {
            0 => "NULL",
            1 => "'POINT EMPTY'",
            _ => string.Create(CultureInfo.InvariantCulture, $"'POINT ({Integer(seed + second, side)} {Integer(seed + third, side)})'"),
        };
        var vector = Integer(seed + fourth, kinds) == 0
            ? "NULL"
            : string.Create(CultureInfo.InvariantCulture, $"[{Integer(seed + third, steps) * unit}, {Integer(seed + fourth, steps) * unit}, {Integer(seed - second, steps) * unit}]");
        return (shape, vector, Texts[Integer(seed - third, Texts.Length)]);
    }

    /// <summary>Creates a repeatable integer.</summary>
    /// <param name="seed">Sequence position.</param>
    /// <param name="count">Exclusive upper bound.</param>
    /// <returns>Integer from zero.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Integer(int seed, int count) => (int)(Next(seed) * count);
}
