// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded failures for recursive SQL macro expansion.</summary>
public sealed class SqlMacroExpansionGuardTests
{
    /// <summary>Indirect cycles introduced by definitions, replacement or temporary shadowing terminate.</summary>
    /// <param name="setup">Definitions introducing a cycle.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO first(x) AS second(x); CREATE MACRO second(x) AS first(x)")]
    [Arguments("CREATE MACRO first(x) AS second(x); CREATE MACRO second(x) AS x; CREATE OR REPLACE MACRO second(x) AS first(x)")]
    [Arguments("CREATE MACRO first(x) AS second(x); CREATE MACRO second(x) AS x; CREATE TEMP MACRO second(x) AS first(x)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsIndirectCycles(string setup) =>
        RejectsAsync(setup, "SELECT first(1)", typeof(FormatException));

    /// <summary>A linear call chain exceeding the expansion budget fails without a large payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task RejectsExcessiveDepth()
    {
        const int depth = 34;
        var definitions = new string[depth];
        for (var index = 0; index < depth; index++)
        {
            var body = index == depth - 1 ? "x" : $"depth_{index + 1}(x)";
            definitions[index] = $"CREATE MACRO depth_{index}(x) AS {body}";
        }

        return RejectsAsync(string.Join("; ", definitions), "SELECT depth_0(1)", typeof(FormatException));
    }

    /// <summary>Typed replacements charge every reference before allocating expanded SQL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedSubstitutionChecksExactBudget()
    {
        var signature = SqlMacro.Parse("CREATE MACRO twice(x INTEGER) AS x + x").Signatures[0];
        const string expected = "(CAST((1) AS INTEGER) + CAST((1) AS INTEGER))";
        await Assert.That(signature.Substitute(["1"], expected.Length)).IsEqualTo(expected);
        await Assert.That(() => signature.Substitute(["1"], expected.Length - 1)).Throws<FormatException>();
        await Assert.That(static () => SqlMacro.Parse("CREATE TEMP MACRO local_only() AS 1")).Throws<FormatException>();
    }

    /// <summary>A short acyclic chain still expands successfully.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExpandsFiniteChain() =>
        ReadsAsync("CREATE MACRO first(x) AS second(x); CREATE MACRO second(x) AS x + 1", "SELECT first(1)", "2");

    /// <summary>Empty persistent and temporary catalogs leave SQL untouched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCatalogsBypassExpansion()
    {
        const string sql = "SELECT f(1)";
        var empty = SqlDefinitions.Empty;
        await Assert.That(SqlMacroExpander.Expand(sql, empty.Macros)).IsEqualTo(sql);
        await Assert.That(SqlMacroExpander.Expand(sql, empty.Macros, empty.TemporaryMacros)).IsEqualTo(sql);
    }
}
