// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks geometry primary keys across durable recovery.</summary>
public sealed class GeometryStorageKeysTests
{
    /// <summary>Projected label column.</summary>
    private const string Label = "label";

    /// <summary>Initial number of distinct geometry keys.</summary>
    private const int InitialCount = 2;

    /// <summary>Statement inserting a different textual representation of the same point.</summary>
    private const string DuplicatePoint = "INSERT INTO places VALUES (CAST('POINT (1.0 2.0)' AS GEOMETRY), 'duplicate')";

    /// <summary>Statement inserting a different textual representation of the same line.</summary>
    private const string DuplicateLine = "INSERT INTO places VALUES (CAST('LINESTRING (0.0 0.0, 3.0 4.0)' AS GEOMETRY), 'duplicate')";

    /// <summary>Enforces structural uniqueness and looks up geometry keys before and after checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeometryKeysSurviveCheckpoint()
    {
        using var root = new TransferRoot();
        var path = root.Combine("geometry-keys.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE places (shape GEOMETRY PRIMARY KEY, label VARCHAR)", token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO places VALUES (CAST('POINT (1 2)' AS GEOMETRY), 'point'), "
                + "(CAST('LINESTRING (0 0, 3 4)' AS GEOMETRY), 'line')", token);
            await CheckAsync(database);
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(reopened);
        _ = await reopened.ExecuteSqlAsync("INSERT INTO places VALUES (CAST('POINT (5 6)' AS GEOMETRY), 'other')", token);
        var other = await reopened.Current.QuerySql("SELECT label FROM places WHERE shape = CAST('POINT (5.0 6.0)' AS GEOMETRY)", token).SingleAsync();
        await Assert.That(other[Label]).IsEqualTo("other");
    }

    /// <summary>Checks equivalent keys conflict and equality finds only their stored rows.</summary>
    /// <param name="database">The open durable database.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(DuplicatePoint, token)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await database.ExecuteSqlAsync(DuplicateLine, token)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var point = await database.Current.QuerySql("SELECT label FROM places WHERE shape = CAST('POINT (1.0 2.0)' AS GEOMETRY)", token).SingleAsync();
        await Assert.That(point[Label]).IsEqualTo("point");
        var line = await database.Current.QuerySql("SELECT label FROM places WHERE CAST('LINESTRING (0.0 0.0, 3.0 4.0)' AS GEOMETRY) = shape", token).SingleAsync();
        await Assert.That(line[Label]).IsEqualTo("line");
        var missing = await database.Current.QuerySql("SELECT label FROM places WHERE shape = CAST('POINT (9 9)' AS GEOMETRY)", token).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
        var count = await database.Current.QuerySql("SELECT label FROM places", token).CountAsync();
        await Assert.That(count).IsEqualTo(InitialCount);
    }
}
