// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Unannotated repeated fields preserve their shape during identifier projection.</summary>
public sealed class ParquetIdLegacyTests
{
    /// <summary>Fixture name for pairs.</summary>
    private const string PairsName = "pairs";

    /// <summary>Fixture name for tags.</summary>
    private const string TagsName = "tags";

    /// <summary>Fixture name for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Fixture name for value.</summary>
    private const string ValueName = "value";

    /// <summary>Fixture name for Alias.</summary>
    private const string AliasName = "Alias";

    /// <summary>Repeated schema code and child depth.</summary>
    private const int Repeated = 2;

    /// <summary>Stable leaf identifier.</summary>
    private const int LeafId = 31;

    /// <summary>Projects primitive and group repetitions without a collection annotation.</summary>
    /// <param name="group">Whether the repeated node is a group.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProjectsUnannotatedRepetitions(bool group)
    {
        ParquetSchemaRow root = new("root", [], 0, null, null, 0, 1, null, null, null, null, null);
        ParquetSchemaRow repeated = new(ItemsName, [ItemsName], 1, group ? null : 1, null, Repeated, group ? 1 : 0, null, null, null, null, group ? null : LeafId);
        ParquetSchemaRow leaf = new(ValueName, [ItemsName, ValueName], Repeated, 1, null, 0, 0, null, null, null, null, LeafId);
        ParquetSchemaRow[] schema = group ? [root, repeated, leaf] : [root, repeated];
        var rows = ParquetNestedRows.Create(schema, [new([0, 1, 0], [1, 1, 0], [1, Repeated, null])], Repeated, default);
        var bindings = new Dictionary<string, IReadOnlyList<string>> { [AliasName] = group ? [ItemsName, ValueName] : [ItemsName] };
        var first = Parquet.ProjectIdentifierRow(rows[0], bindings, default);
        var values = (ImmutableArray<object?>)first[AliasName]!;
        await Assert.That(values.Length).IsEqualTo(Repeated);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(Repeated);
        var second = Parquet.ProjectIdentifierRow(rows[1], bindings, default);
        await Assert.That(((ImmutableArray<object?>)second[AliasName]!).Length).IsEqualTo(0);
    }

    /// <summary>Preserves the ordered key sequence for a historical MAP without a value child.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyOnlyMap()
    {
        const int mapType = 1;
        const int entryType = 2;
        const int keyIndex = 3;
        List<ParquetSchemaRow> schema =
        [
            new("root", [], 0, null, null, 0, 1, null, null, null, null, null),
            new(TagsName, [TagsName], 1, null, null, 0, 1, null, null, mapType, null, null),
            new(PairsName, [TagsName, PairsName], Repeated, null, null, Repeated, 1, null, null, entryType, null, null),
            new("id", [TagsName, PairsName, "id"], keyIndex, 1, null, 0, 0, null, null, null, null, LeafId),
        ];
        var plan = ParquetNestedPlan.Create(schema, default);
        var selection = Parquet.CreateIdentifierProjection(schema, plan, [false, false, false, true], out var paths);
        var rows = ParquetNestedRows.Create(selection.Schema, [new([0, 1], [1, 1], [Repeated, 1])], 1, default);
        var bindings = new Dictionary<string, IReadOnlyList<string>> { ["keys"] = paths.Path(keyIndex) };
        var projected = Parquet.ProjectIdentifierRow(rows[0], bindings, default);
        var keys = (ImmutableArray<object?>)projected["keys"]!;
        await Assert.That(keys.Length).IsEqualTo(Repeated);
        await Assert.That(keys[0]).IsEqualTo(Repeated);
        await Assert.That(keys[1]).IsEqualTo(1);
    }
}
