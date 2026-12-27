// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks the vector graph, its calibration and the kind summary of the spatial index.</summary>
public sealed class SqlVectorGraphTests
{
    /// <summary>Cosine calibration skips midpoints without a direction, for every seed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OppositeVectorsAreCalibrated()
    {
        const int pairs = 40;
        const int seeds = 4;
        const double declared = 0.9;
        var vectors = new List<float[]>();
        for (var value = 1; value <= pairs; value++)
        {
            vectors.Add([value]);
            vectors.Add([-value]);
        }

        for (var seed = 0; seed < seeds; seed++)
        {
            var options = SqlVectorOptions.Default with { Metric = VectorSearchMetric.Cosine, SearchBreadth = 1, Recall = (decimal)declared, Seed = seed };
            var graph = new SqlVectorGraph([.. vectors], options, CancellationToken.None);
            await Assert.That(graph.Recall).IsGreaterThanOrEqualTo(declared);
            await Assert.That(graph.Search([1F], graph.Breadth, static _ => true, CancellationToken.None)[0].Rank).IsEqualTo(0);
        }
    }

    /// <summary>A sparse graph with unreachable vectors still returns every requested row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnreachableVectorsAreStillReturned()
    {
        const int total = 400;
        const int requested = total - 1;
        var rows = new string[total];
        for (var id = 0; id < rows.Length; id++)
        {
            rows[id] = string.Create(CultureInfo.InvariantCulture, $"({id}, [{IndexMethodTestHelpers.Next(id):F6}, {IndexMethodTestHelpers.Next(-id - 1):F6}])");
        }

        var database = new Database();
        _ = await database.ExecuteBatchAsync(
            $"CREATE TABLE v (id INTEGER PRIMARY KEY, e FLOAT[2]); INSERT INTO v VALUES {string.Join(", ", rows)}; "
            + "CREATE INDEX vi ON v USING HNSW (e) WITH (metric = 'inner_product', m = 2, ef_construction = 2, ef_search = 1, recall = 0.01)",
            CancellationToken.None);
        var ids = new HashSet<object?>();
        await foreach (var row in database.Current.QuerySql($"SELECT id FROM v ORDER BY array_negative_inner_product(e, [1, 1]) LIMIT {requested} APPROXIMATE", CancellationToken.None))
        {
            _ = ids.Add(row["id"]);
        }

        await Assert.That(ids.Count).IsEqualTo(requested);
    }

    /// <summary>A geometry without valid bounds marks the index as unusable instead of hiding a query error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidBoundsDisableTheSpatialIndex()
    {
        ImmutableArray<GeometryCoordinate> coordinates = [new(double.NaN, 0, 0, 0)];
        var kind = SqlSpatialHierarchy.Inspect(new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, coordinates, []), out var envelope);
        await Assert.That(kind).IsEqualTo(SqlSpatialHierarchy.Unsupported);
        await Assert.That(envelope).IsNull();
        await Assert.That(SqlSpatialHierarchy.Inspect(null, out _)).IsEqualTo(0);
    }
}
