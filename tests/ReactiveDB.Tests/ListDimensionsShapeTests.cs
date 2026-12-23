// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dimensions of nested SQL arrays and lists.</summary>
public sealed class ListDimensionsShapeTests
{
    /// <summary>Checks dimension extents and bounds, including null sublists and missing levels.</summary>
    /// <param name="expression">SQL dimension expression.</param>
    /// <param name="expected">Expected integer or SQL null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ARRAY_NDIMS([[[1,2],[3,4]],[[5,6],[7,8]]])", 3)]
    [Arguments("ARRAY_LENGTH([[[1,2],[3,4]],[[5,6],[7,8]]])", 2)]
    [Arguments("ARRAY_LENGTH([[[1,2],[3,4]],[[5,6],[7,8]]], 2)", 2)]
    [Arguments("ARRAY_LENGTH([[[1,2],[3,4]],[[5,6],[7,8]]], 3)", 2)]
    [Arguments("ARRAY_LOWER([[[1,2],[3,4]],[[5,6],[7,8]]], 3)", 1)]
    [Arguments("ARRAY_UPPER([[[1,2],[3,4]],[[5,6],[7,8]]], 3)", 2)]
    [Arguments("ARRAY_LENGTH([[1,2],[3,4]], 3)", null)]
    [Arguments("ARRAY_LOWER([[1,2],[3,4]], 3)", null)]
    [Arguments("ARRAY_UPPER([[1,2],[3,4]], 3)", null)]
    [Arguments("ARRAY_NDIMS([NULL,[1,2],NULL,[3,4]])", 2)]
    [Arguments("ARRAY_LENGTH([NULL,[1,2],NULL,[3,4]], 1)", 4)]
    [Arguments("ARRAY_LENGTH([NULL,[1,2],NULL,[3,4]], 2)", 2)]
    [Arguments("ARRAY_LOWER([NULL,[1,2],NULL,[3,4]], 2)", 1)]
    [Arguments("ARRAY_UPPER([NULL,[1,2],NULL,[3,4]], 2)", 2)]
    [Arguments("ARRAY_NDIMS([NULL,NULL])", 1)]
    [Arguments("ARRAY_LENGTH([NULL,NULL], 2)", null)]
    [Arguments("ARRAY_LOWER([NULL,NULL], 2)", null)]
    [Arguments("ARRAY_UPPER([NULL,NULL], 2)", null)]
    [Arguments("ARRAY_LENGTH([], 1)", 0)]
    [Arguments("ARRAY_LOWER([], 1)", null)]
    [Arguments("ARRAY_UPPER([], 1)", null)]
    [Arguments("ARRAY_LENGTH([[],[]], 2)", 0)]
    [Arguments("ARRAY_LOWER([[],[]], 2)", null)]
    [Arguments("ARRAY_UPPER([[],[]], 2)", null)]
    [Arguments("ARRAY_NDIMS(NULL)", null)]
    [Arguments("ARRAY_LENGTH(NULL, 1)", null)]
    [Arguments("ARRAY_LOWER(NULL, 1)", null)]
    [Arguments("ARRAY_UPPER(NULL, 1)", null)]
    [Arguments("ARRAY_LENGTH([1], NULL)", null)]
    [Arguments("ARRAY_LOWER([1], NULL)", null)]
    [Arguments("ARRAY_UPPER([1], NULL)", null)]
    public async Task Dimensions_UseObservedShape(string expression, int? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }
}
