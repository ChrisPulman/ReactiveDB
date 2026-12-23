// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks prepared collection dimension parameters across executions.</summary>
public sealed class ListDimensionsPreparedTests
{
    /// <summary>Inner dimension.</summary>
    private const int Inner = 2;

    /// <summary>Inner list width.</summary>
    private const int Width = 3;

    /// <summary>Evaluates a fresh dimension for each subscript and length execution.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DimensionsVaryBetweenBindings()
    {
        var template = SqlParameters.Prepare("SELECT generate_subscripts([[1,2,3],[4,5,6]], ?) AS position");
        var length = SqlParameters.Prepare("SELECT array_length([[1,2,3],[4,5,6]], ?) AS width");
        var snapshot = new Database().Current;
        var outer = await template.Bind(1).Query(snapshot, CancellationToken.None).ToArrayAsync();
        var inner = await template.Bind(Inner).Query(snapshot, CancellationToken.None).ToArrayAsync();
        var repeated = await template.Bind(1).Query(snapshot, CancellationToken.None).ToArrayAsync();
        await Assert.That(outer.Length).IsEqualTo(Inner);
        await Assert.That(inner.Length).IsEqualTo(Width);
        await Assert.That(repeated.Length).IsEqualTo(Inner);
        for (var index = 0; index < inner.Length; index++)
        {
            await Assert.That(inner[index]["position"]).IsEqualTo(index + 1L);
        }

        var outerLength = await length.Bind(1).Query(snapshot, CancellationToken.None).SingleAsync();
        var innerLength = await length.Bind(Inner).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(outerLength["width"]).IsEqualTo(Inner);
        await Assert.That(innerLength["width"]).IsEqualTo(Width);
    }

    /// <summary>Rejects invalid dimensions at execution and permits a later valid execution.</summary>
    /// <param name="dimension">Invalid dimension.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(3)]
    public async Task InvalidDimensionDoesNotPoisonPreparedQuery(int dimension)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE dimensions (INTEGER) AS SELECT generate_subscripts([[1,2,3],[4,5,6]], $1) AS position", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql($"EXECUTE dimensions({dimension})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var rows = await db.Current.QuerySql("EXECUTE dimensions(2)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Width);
    }
}
