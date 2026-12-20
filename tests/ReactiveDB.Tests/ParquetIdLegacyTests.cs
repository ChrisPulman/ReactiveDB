// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reflection;

namespace ReactiveDB.Tests;

/// <summary>Unannotated repeated fields preserve their shape during identifier projection.</summary>
public sealed class ParquetIdLegacyTests
{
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
        ParquetSchemaRow repeated = new("items", ["items"], 1, group ? null : 1, null, Repeated, group ? 1 : 0, null, null, null, null, group ? null : LeafId);
        ParquetSchemaRow leaf = new("value", ["items", "value"], Repeated, 1, null, 0, 0, null, null, null, null, LeafId);
        ParquetSchemaRow[] schema = group ? [root, repeated, leaf] : [root, repeated];
        var rows = ParquetNestedRows.Create(schema, [new([0, 1, 0], [1, 1, 0], [1, Repeated])], Repeated, default);
        var method = typeof(Parquet).GetMethod("ProjectIdentifierRow", BindingFlags.NonPublic | BindingFlags.Static)!;
        var bindings = new Dictionary<string, IReadOnlyList<string>> { ["Alias"] = group ? ["items", "value"] : ["items"] };
        var first = (IReadOnlyDictionary<string, object?>)method.Invoke(null, [rows[0], bindings])!;
        var values = (ImmutableArray<object?>)first["Alias"]!;
        await Assert.That(values.Length).IsEqualTo(Repeated);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(Repeated);
        var second = (IReadOnlyDictionary<string, object?>)method.Invoke(null, [rows[1], bindings])!;
        await Assert.That(((ImmutableArray<object?>)second["Alias"]!).Length).IsEqualTo(0);
    }
}
