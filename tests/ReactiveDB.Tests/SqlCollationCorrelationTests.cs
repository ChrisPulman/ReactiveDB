// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Distinguishes composed collation names from enclosing row references.</summary>
public sealed class SqlCollationCorrelationTests
{
    /// <summary>Ignores policy names while retaining actual qualified references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoverPoliciesAndOuterReferences()
    {
        var local = new SqlCorrelation(default);
        var columns = new Dictionary<string, Func<object, object?>> { ["value"] = static _ => "e" };
        local.Discover(SqlGrammar.Parse("SELECT value COLLATE nocase.noaccent FROM input"), columns);
        await Assert.That(local.Required).IsFalse();

        var correlated = new SqlCorrelation(default);
        correlated.Discover(SqlGrammar.Parse("SELECT value COLLATE nocase.noaccent FROM input WHERE value = outerrow.value"), columns);
        await Assert.That(correlated.Required).IsTrue();
        await Assert.That(columns.ContainsKey("outerrow.value")).IsTrue();
        await Assert.That(columns.ContainsKey("nocase.noaccent")).IsFalse();
    }
}
