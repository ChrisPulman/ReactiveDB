// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Checks recursive policy initialization and positional inheritance.</summary>
public sealed class QueryRecursivePolicyTests
{
    /// <summary>Preserves rows and unknown types when normalizing an unannotated anchor.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Anchor_WithoutOrigin_PreservesRowsAndUnknownType()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var seed = new SqlResult(["value"], rows);
        var result = new SqlSetPlan(seed, seed, seed.Names, false, CancellationToken.None);
        await Assert.That(result.Origin.CastTypes![0]).IsNull();
        await Assert.That(result.Origin.Collations).IsNull();
        await Assert.That(result.First).IsSameReferenceAs(rows);
    }

    /// <summary>Adds a new positional policy without changing an existing policy or its original array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Merge_ExistingPolicyArray_AddsIndependentOrdinal()
    {
        var first = SqlCollation.Binary;
        var second = SqlCollation.Parse("nocase");
        SqlTextPolicy[] original = [new(first), default];
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var seed = new SqlResult(["a", "b"], rows, new SqlOrigin(null, Match.Empty) { Policies = original });
        var step = new SqlResult(["a", "b"], rows, new SqlOrigin(null, Match.Empty) { Policies = [default, new(second)] });

        seed = seed with { Origin = new SqlSetPlan(seed, step, seed.Names, false, CancellationToken.None).Origin };
        await Assert.That(seed.Origin!.Collations![0]).IsSameReferenceAs(first);
        await Assert.That(seed.Origin.Collations[1]).IsSameReferenceAs(second);
        await Assert.That(original[0].Fixed).IsSameReferenceAs(first);
        await Assert.That(original[1].Fixed).IsNull();
        var again = new SqlSetPlan(seed, step, seed.Names, false, CancellationToken.None);
        await Assert.That(SqlRecursiveResolution.Same(seed.Origin, again.Origin, seed.Names.Length)).IsTrue();
    }
}
