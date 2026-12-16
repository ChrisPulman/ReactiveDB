// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vector metrics and invalid inputs.</summary>
public sealed class VectorTests
{
    /// <summary>Checks all aliases over nonempty and empty inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Metrics()
    {
        foreach (var prefix in new[] { "list", "array" })
        {
            foreach (var metric in new[] { "distance", "cosine_similarity", "cosine_distance", "inner_product", "dot_product", "negative_inner_product" })
            {
                var sql = $"SELECT {prefix}_{metric}([1,0],[1,0]) AS v";
                var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
                var expected = metric switch
                {
                    "distance" or "cosine_distance" => 0D,
                    "negative_inner_product" => -1D,
                    _ => 1D,
                };
                await Assert.That(row["v"]).IsEqualTo(expected);
            }
        }

        await GroupingAssertions.CheckAsync("SELECT list_distance([],[]), list_distance(NULL,[]), list_distance([],NULL), list_distance([1,2,3],[1,2,3])", [[0D, null, null, 0D]]);
    }

    /// <summary>Checks distinct directions, magnitudes, signs and extreme inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Directions()
    {
        const double five = 5;
        const double eleven = 11;
        const string sql = "SELECT list_distance([0,0],[3,4]), list_dot_product([1,2],[3,4]), "
            + "array_cosine_distance([0,1],[1,0]), list_cosine_similarity([-1,0],[1,0]), "
            + "list_cosine_similarity([0],[1]), list_cosine_similarity([1e200],[1e200])";
        await GroupingAssertions.CheckAsync(sql, [[five, eleven, 1D, -1D, double.NaN, 1D]]);
    }

    /// <summary>Reads signed exponents from VALUES and rescales underflowing norms.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TinyComponents()
    {
        const string sql = "SELECT list_cosine_similarity(a,b), list_dot_product(a,c) FROM (VALUES ([1.0E-200],[-1e-200],[1e+200])) t(a,b,c)";
        await GroupingAssertions.CheckAsync(sql, [[-1D, 1D]]);
    }

    /// <summary>Rejects inconsistent dimensions and null elements.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var args in new[] { "[1],[]", "[NULL],[1]", "[1],[NULL]", "1,[1]" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT list_distance({args})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
