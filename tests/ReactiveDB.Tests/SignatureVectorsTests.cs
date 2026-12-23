// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks registered vector aliases against real SQL execution.</summary>
public sealed class SignatureVectorsTests
{
    /// <summary>Checks each metric alias advertises its implemented scalar result.</summary>
    /// <param name="name">Registered SQL function.</param>
    /// <param name="expected">Expected metric for matching unit vectors.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_distance", 0D)]
    [Arguments("array_distance", 0D)]
    [Arguments("list_cosine_similarity", 1D)]
    [Arguments("array_cosine_similarity", 1D)]
    [Arguments("list_cosine_distance", 0D)]
    [Arguments("array_cosine_distance", 0D)]
    [Arguments("list_inner_product", 1D)]
    [Arguments("array_inner_product", 1D)]
    [Arguments("list_dot_product", 1D)]
    [Arguments("array_dot_product", 1D)]
    [Arguments("list_negative_inner_product", -1D)]
    [Arguments("array_negative_inner_product", -1D)]
    [Arguments("list_negative_dot_product", -1D)]
    [Arguments("array_negative_dot_product", -1D)]
    public async Task MetricAliases(string name, double expected)
    {
        var database = new Database();
        var metadata = await database.Current.QuerySql(
            $"SELECT return_type,function_type FROM reactivedb_functions() WHERE function_name = '{name}'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["return_type"]).IsEqualTo("DOUBLE");
        await Assert.That(metadata["function_type"]).IsEqualTo("scalar");
        var row = await database.Current.QuerySql($"SELECT {name}([1,0,0],[1,0,0]) AS metric", CancellationToken.None).SingleAsync();
        await Assert.That(row["metric"]).IsEqualTo(expected);
    }

    /// <summary>Cross products expose list metadata and return the oriented three-component result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossProduct()
    {
        var database = new Database();
        var metadata = await database.Current.QuerySql(
            "SELECT return_type FROM reactivedb_functions() WHERE function_name = 'array_cross_product'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["return_type"]).IsEqualTo("DOUBLE[]");
        await GroupingAssertions.CheckAsync(
            "SELECT array_cross_product([1,0,0],[0,1,0])[1],array_cross_product([1,0,0],[0,1,0])[2],array_cross_product([1,0,0],[0,1,0])[3]",
            [[0D, 0D, 1D]]);
    }
}
