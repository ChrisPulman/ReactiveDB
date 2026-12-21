// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata-only dependency walks through view chains.</summary>
public sealed class SqlViewDeclaredTypesTests
{
    /// <summary>Preserves declared types through explicit labels, reordering and aliases on empty data.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RelabeledChain()
    {
        var table = new SqlTable("id INTEGER, amount DECIMAL(38,2)");
        var first = new SqlView("SELECT amount, id FROM base_rows", ["money", "key"]);
        var second = new SqlView("SELECT v.key AS identifier, v.money AS total, v.key + 1 AS computed FROM first_view v", ["identifier", "total", "computed"]);
        var sources = new Dictionary<string, ISqlSource>(StringComparer.OrdinalIgnoreCase) { ["base_rows"] = table, ["first_view"] = first };
        var types = second.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(types).IsNotNull();
        await Assert.That(types![0]).IsEqualTo("INTEGER");
        await Assert.That(types[1]).IsEqualTo("DECIMAL(38,2)");
        await Assert.That(types[2]).IsNull();
        var wildcard = new SqlView("SELECT * FROM first_view", ["renamed_money", "renamed_key"]);
        var all = wildcard.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(all![0]).IsEqualTo("DECIMAL(38,2)");
        await Assert.That(all[1]).IsEqualTo("INTEGER");
    }

    /// <summary>Terminates cyclic and missing-source walks without querying either source.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CyclicAndMissingSources()
    {
        var first = new SqlView("SELECT * FROM second_view", ["value"]);
        var second = new SqlView("SELECT * FROM first_view", ["value"]);
        var sources = new Dictionary<string, ISqlSource> { ["first_view"] = first, ["second_view"] = second };
        await Assert.That(first.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        await Assert.That(first.DeclaredTypes(static _ => null)).IsNull();
    }
}
