// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid array dimensions and dimension-function arities.</summary>
public sealed class ListDimensionsInvalidTests
{
    /// <summary>Rejects unsupported dimension values and non-list inputs in projection and relation forms.</summary>
    /// <param name="arguments">Invalid generator arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1], 0")]
    [Arguments("[1], -1")]
    [Arguments("[1], 1.5")]
    [Arguments("[1], TRUE")]
    [Arguments("[1], '1'")]
    [Arguments("[1], NULL")]
    [Arguments("[1], 257")]
    [Arguments("[1], 2")]
    [Arguments("42, 1")]
    public async Task InvalidSubscriptDimensions(string arguments)
    {
        var database = new Database();
        var projection = $"SELECT generate_subscripts({arguments})";
        var relation = $"SELECT * FROM generate_subscripts({arguments})";
        await Assert.That(async () => await database.Current.QuerySql(projection, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql(relation, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects malformed calls and scalar inputs for dimension functions.</summary>
    /// <param name="expression">Invalid dimension function call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_subscripts()")]
    [Arguments("generate_subscripts([1])")]
    [Arguments("generate_subscripts([1], 1, 1)")]
    [Arguments("array_ndims()")]
    [Arguments("array_ndims([1], 1)")]
    [Arguments("array_ndims(42)")]
    [Arguments("array_lower()")]
    [Arguments("array_lower([1])")]
    [Arguments("array_lower([1], 1, 1)")]
    [Arguments("array_lower(42, 1)")]
    [Arguments("array_upper()")]
    [Arguments("array_upper([1])")]
    [Arguments("array_upper([1], 1, 1)")]
    [Arguments("array_upper(42, 1)")]
    public async Task InvalidArityAndSources(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
