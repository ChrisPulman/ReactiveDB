// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the shared structure and list inference budget.</summary>
public sealed class InferenceDepthTests
{
    /// <summary>Accepts exactly the supported number of composite levels.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Boundary()
    {
        const int alternatingPeriod = 2;
        object value = 1;
        for (var i = 0; i < SqlListType.MaximumDepth; i++)
        {
            value = i % alternatingPeriod == 0 ? new SqlStructValue(new() { ["a"] = value }) : new System.Collections.ObjectModel.ReadOnlyCollection<object?>([value]);
        }

        SqlInferredType inferred = default;
        inferred.Observe(value, 0);
        await Assert.That(inferred.Declaration().Length).IsGreaterThan(0);
        SqlInferredType excessive = default;
        var nested = new SqlStructValue(new() { ["a"] = value });
        await Assert.That(() => excessive.Observe(nested, 0)).Throws<FormatException>();
        SqlInferredType lists = default;
        var list = new System.Collections.ObjectModel.ReadOnlyCollection<object?>([value]);
        await Assert.That(() => lists.Observe(list, 0)).Throws<FormatException>();
    }

    /// <summary>Rejects names that could alter the generated schema.</summary>
    /// <param name="name">Invalid field name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("a INTEGER, injected")]
    [Arguments("a b")]
    public async Task InvalidName(string name)
    {
        SqlInferredType inferred = default;
        var value = new SqlStructValue(new() { [name] = 1 });
        await Assert.That(() => inferred.Observe(value, 0)).Throws<FormatException>();
    }
}
