// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dimension queries on nonrectangular nested lists.</summary>
public sealed class ListDimensionsRaggedTests
{
    /// <summary>Number of elements in each outer list.</summary>
    private const int OuterCount = 2;

    /// <summary>Second subscript in a generated relation.</summary>
    private const long Second = 2L;

    /// <summary>Returns the known outer size and null for an ambiguous inner dimension and rank.</summary>
    /// <param name="expression">Ragged SQL list expression.</param>
    /// <param name="dimension">Dimension whose length is ambiguous.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[[1,2],[3]]", 2)]
    [Arguments("[[[1,2]],[[3,4],[5,6]]]", 2)]
    [Arguments("[[[1,2]],[[3,4],[5,6]]]", 3)]
    [Arguments("[[[1],[2,3]],[[4],[5,6]]]", 3)]
    public async Task AmbiguousInnerDimension(string expression, int dimension)
    {
        var sql = "SELECT array_length(v) AS outer_size, array_length(v, 1) AS first_size, "
            + $"array_length(v, {dimension}) AS size, array_lower(v, {dimension}) AS lower_bound, "
            + $"array_upper(v, {dimension}) AS upper_bound, array_ndims(v) AS rank FROM (SELECT {expression} AS v) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["outer_size"]).IsEqualTo(OuterCount);
        await Assert.That(row["first_size"]).IsEqualTo(OuterCount);
        await Assert.That(row["size"]).IsNull();
        await Assert.That(row["lower_bound"]).IsNull();
        await Assert.That(row["upper_bound"]).IsNull();
        await Assert.That(row["rank"]).IsNull();
    }

    /// <summary>Earlier rectangular dimensions remain available when a deeper dimension is ragged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlierRectangularDimension()
    {
        const string sql = "SELECT array_length(v, 2) AS size FROM (SELECT [[[1],[2,3]],[[4],[5,6]]] AS v) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["size"]).IsEqualTo(OuterCount);
    }

    /// <summary>Outer subscripts are still available, but ambiguous inner subscripts are rejected.</summary>
    /// <param name="expression">Ragged SQL list expression.</param>
    /// <param name="dimension">Ambiguous dimension.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[[1,2],[3]]", 2)]
    [Arguments("[[[1,2]],[[3,4],[5,6]]]", 3)]
    [Arguments("[[[1],[2,3]],[[4],[5,6]]]", 3)]
    public async Task SubscriptsRejectAmbiguousDimension(string expression, int dimension)
    {
        await GroupingAssertions.CheckAsync($"SELECT * FROM generate_subscripts({expression}, 1)", [[1L], [Second]]);
        var projection = $"SELECT generate_subscripts({expression}, {dimension})";
        var relation = $"SELECT * FROM generate_subscripts({expression}, {dimension})";
        await Assert.That(async () => await new Database().Current.QuerySql(projection, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await new Database().Current.QuerySql(relation, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
