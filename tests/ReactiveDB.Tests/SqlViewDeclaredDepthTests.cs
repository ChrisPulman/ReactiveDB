// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks depth and cycle boundaries in view declaration metadata walks.</summary>
public sealed class SqlViewDeclaredDepthTests
{
    /// <summary>Expected declaration at the depth boundary.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Shared value token.</summary>
    private const string ColumnName = "value";

    /// <summary>Maximum number of views allowed in one metadata walk.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Resolves the maximum-length chain, then rejects a longer chain without poisoning later walks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChainDepthBoundary()
    {
        var sources = new Dictionary<string, ISqlSource>(StringComparer.OrdinalIgnoreCase) { ["source_0"] = new SqlTable("value INTEGER") };
        for (var index = 1; index <= MaximumDepth + 1; index++)
        {
            sources[$"source_{index}"] = new SqlView($"SELECT * FROM source_{index - 1}", [ColumnName]);
        }

        var atLimit = (SqlView)sources[$"source_{MaximumDepth}"];
        var beyondLimit = (SqlView)sources[$"source_{MaximumDepth + 1}"];
        var types = atLimit.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(types).IsNotNull();
        await Assert.That(types![0]).IsEqualTo(IntegerType);
        await Assert.That(beyondLimit.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        var repeated = atLimit.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(repeated![0]).IsEqualTo(IntegerType);

        sources["source_1"] = new SqlView("SELECT 1 AS value", [ColumnName]);
        await Assert.That(beyondLimit.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        var standalone = atLimit.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(standalone![0]).IsEqualTo(IntegerType);
        await Assert.That(beyondLimit.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
    }

    /// <summary>Rejects a self-cycle and a cycle reached through a distinct prefix, then resolves unrelated metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CyclesDoNotAffectIndependentWalks()
    {
        var self = new SqlView("SELECT * FROM self_view", [ColumnName]);
        var first = new SqlView("SELECT * FROM second_view", [ColumnName]);
        var second = new SqlView("SELECT * FROM first_view", [ColumnName]);
        var prefix = new SqlView("SELECT * FROM first_view", [ColumnName]);
        var valid = new SqlView("SELECT * FROM base_rows", [ColumnName]);
        var sources = new Dictionary<string, ISqlSource>(StringComparer.OrdinalIgnoreCase)
        {
            ["self_view"] = self,
            ["first_view"] = first,
            ["second_view"] = second,
            ["base_rows"] = new SqlTable("value VARCHAR"),
        };
        await Assert.That(self.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        await Assert.That(prefix.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        await Assert.That(prefix.DeclaredTypes(name => sources.GetValueOrDefault(name))).IsNull();
        var resolved = valid.DeclaredTypes(name => sources.GetValueOrDefault(name));
        await Assert.That(resolved![0]).IsEqualTo("VARCHAR");
    }

    /// <summary>Unsupported source shapes return no declared types without attempting source lookup.</summary>
    /// <param name="definition">View definition with an unsupported source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM range(1)")]
    [Arguments("SELECT * FROM base_rows a JOIN base_rows b ON a.value = b.value")]
    public async Task UnsupportedSourcesSkipResolution(string definition)
    {
        var view = new SqlView(definition, [ColumnName]);
        var resolutions = 0;
        var result = view.DeclaredTypes(_ =>
        {
            resolutions++;
            return null;
        });
        await Assert.That(result).IsNull();
        await Assert.That(resolutions).IsEqualTo(0);
    }
}
