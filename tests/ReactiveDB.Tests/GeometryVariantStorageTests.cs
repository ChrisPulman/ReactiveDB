// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar and nested geometry in durable variant values.</summary>
public sealed class GeometryVariantStorageTests
{
    /// <summary>Recovers typed geometry without activating spatial functions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VariantGeometrySurvivesReplayAndCheckpoint()
    {
        using var root = new TransferRoot();
        var path = root.Combine("variant-geometry.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE shapes (g VARIANT, nested VARIANT)", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO shapes VALUES (CAST('POINT ZM (-1 2 3 4)' AS GEOMETRY), "
                + "STRUCT_PACK(items := [CAST('MULTIPOINT ((1 2), (3 4))' AS GEOMETRY), CAST('POINT EMPTY' AS GEOMETRY), NULL]))", token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current);
    }

    /// <summary>Checks extracted values, domain tags and casts at each recovery stage.</summary>
    /// <param name="snapshot">State to inspect.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        const string sql = "SELECT variant_type(g) AS kind, CAST(CAST(g AS GEOMETRY) AS VARCHAR) AS point_text, "
            + "variant_type(nested, '$.items[0]') AS child_kind, "
            + "CAST(variant_extract(variant_extract(nested, 'items'), 1) AS GEOMETRY) AS child, "
            + "variant_extract_string(nested, '$.items[1]') AS empty_text, "
            + "variant_extract_string(nested, '$.items[2]') AS absent FROM shapes";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["kind"]).IsEqualTo("GEOMETRY");
        await Assert.That(row["point_text"]).IsEqualTo("POINT ZM (-1 2 3 4)");
        await Assert.That(row["child_kind"]).IsEqualTo("GEOMETRY");
        await Assert.That(row["child"]).IsEqualTo(WktGeometry.Parse("MULTIPOINT ((1 2), (3 4))", CancellationToken.None));
        await Assert.That(row["empty_text"]).IsEqualTo("POINT EMPTY");
        await Assert.That(row["absent"]).IsNull();
    }
}
