// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies conservative planning before ordinary SQL binding diagnoses unsupported paths.</summary>
public sealed partial class ParquetNestedProjectionTests
{
    /// <summary>Qualified paths, constants and unsupported dependencies retain safe physical plans.</summary>
    /// <param name="sql">Bound query text.</param>
    /// <param name="expected">Retained paths, or null for complete fallback.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT (input.g.inner.x), outside FROM input", "g.inner.x,outside")]
    [Arguments("SELECT p.g, outside FROM input p", null)]
    [Arguments("SELECT g.inner.missing, outside FROM input", null)]
    [Arguments("SELECT g.missing.x, outside FROM input", null)]
    [Arguments("SELECT tags.list.element, outside FROM input", null)]
    [Arguments("SELECT 1 FROM input", null)]
    [Arguments("SELECT 'list_transform(tags, lambda item: struct_extract(item, 'n'))' FROM input", null)]
    [Arguments("SELECT list_transform(tags, lambda item: struct_extract(g, 'inner')) FROM input", "g.inner.x,g.inner.y,g.sibling,tags.list.element")]
    [Arguments("SELECT list_transform(missing, lambda item: struct_extract(item, 'n')) FROM input", null)]
    [Arguments("SELECT list_transform(g, lambda item: struct_extract(item, 'inner')) FROM input", "g.inner.x,g.inner.y,g.sibling")]
    [Arguments("SELECT 'before', list_transform(tags, lambda item: struct_extract(item, 'n')) FROM input", "tags.list.element")]
    public async Task PlansConservativeExpressionDependencies(string sql, string? expected)
    {
        await using var stream = await FixtureAsync();
        var schema = new List<ParquetSchemaRow>(await Parquet.ReadSchemaAsync(stream, default));
        var plan = ParquetNestedPlan.Create(schema, default);
        var projection = Parquet.PlanNestedProjection(schema, plan, sql);
        await Assert.That(ProjectionPaths(projection))
            .IsEqualTo(expected);
    }

    /// <summary>Missing child fields in canonical list transforms retain their whole collection.</summary>
    /// <param name="field">Field requested by the transform.</param>
    /// <param name="expected">Retained physical leaf.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("n", "items.list.element.n")]
    [Arguments("missing", "items.list.element.n,items.list.element.sibling")]
    public async Task RetainsUnsupportedTransformFields(string field, string expected)
    {
        ParquetField[] fields =
        [
            ParquetField.List("items", ParquetField.Struct("element", [ParquetField.Scalar("n", typeof(int)), ParquetField.Scalar(Sibling, typeof(string))])),
        ];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable(), fields, stream, default);
        var schema = new List<ParquetSchemaRow>(await Parquet.ReadSchemaAsync(stream, default));
        var plan = ParquetNestedPlan.Create(schema, default);
        var sql = $"SELECT 'prefix', list_transform(items, lambda item: struct_extract(item, '{field}')) FROM input";
        var projection = Parquet.PlanNestedProjection(schema, plan, sql);
        await Assert.That(ProjectionPaths(projection))
            .IsEqualTo(expected);
    }

    /// <summary>Map collections retain both sides when a transform expects struct list elements.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RetainsMapTransformDependency()
    {
        const int mapLeaves = 2;
        ParquetField[] fields = [ParquetField.Map("pairs", ParquetField.Scalar("key", typeof(string)), ParquetField.Scalar("value", typeof(int)))];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable(), fields, stream, default);
        var schema = new List<ParquetSchemaRow>(await Parquet.ReadSchemaAsync(stream, default));
        var plan = ParquetNestedPlan.Create(schema, default);
        const string sql = "SELECT list_transform(pairs, lambda item: struct_extract(item, 'n')) FROM input";
        var projection = Parquet.PlanNestedProjection(schema, plan, sql);
        await Assert.That(projection?.Leaves.Count).IsEqualTo(mapLeaves);
    }

    /// <summary>Formats retained physical paths without deferred enumeration.</summary>
    /// <param name="projection">Optional reduced plan.</param>
    /// <returns>Comma-separated paths, or null for complete fallback.</returns>
    private static string? ProjectionPaths(Parquet.NestedProjection? projection)
    {
        if (projection is null)
        {
            return null;
        }

        var paths = new List<string>();
        foreach (var leaf in projection.Leaves)
        {
            paths.Add(string.Join('.', leaf.Path));
        }

        return string.Join(',', paths);
    }
}
