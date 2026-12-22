// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dot-product aliases under cancellation.</summary>
public sealed class VectorMetricDotTests
{
    /// <summary>Dot products retain finite small terms across cancellation and alias signs.</summary>
    /// <param name="left">SQL expression for the left vector.</param>
    /// <param name="right">SQL expression for the right vector.</param>
    /// <param name="expected">Expected ordinary dot product.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("[1e20,1,-1e20]", "[1,1,1]", 1D)]
    [Arguments("[-1e20,-1,1e20]", "[1,1,1]", -1D)]
    [Arguments("[1e20,-1,-1e20]", "[1,1,1]", -1D)]
    [Arguments("[1,-1e20,1e20]", "[1,1,1]", 1D)]
    [Arguments("[1e20,-1e20,1]", "[1,1,1]", 1D)]
    [Arguments("[1,1,1]", "[1e20,1,-1e20]", 1D)]
    [Arguments("[1e20,1,1e20]", "[1,1,-1]", 1D)]
    [Arguments("[1,2,3]", "[4,-5,6]", 12D)]
    public async Task DotAliasesPreserveCancellation(string left, string right, double expected)
    {
        var database = new Database();
        (string Name, bool Negative)[] aliases =
        [
            ("list_dot_product", false),
            ("array_dot_product", false),
            ("list_inner_product", false),
            ("array_inner_product", false),
            ("list_negative_dot_product", true),
            ("array_negative_dot_product", true),
            ("list_negative_inner_product", true),
            ("array_negative_inner_product", true),
        ];
        foreach (var (name, negative) in aliases)
        {
            var row = await database.Current.QuerySql($"SELECT {name}({left},{right}) AS v", CancellationToken.None).SingleAsync();
            await Assert.That((name, row["v"])).IsEqualTo((name, (object)(negative ? -expected : expected)));
        }
    }
}
