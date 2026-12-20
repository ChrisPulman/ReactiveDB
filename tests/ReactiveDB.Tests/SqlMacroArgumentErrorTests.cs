// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies invalid SQL macro argument binding.</summary>
public sealed class SqlMacroArgumentErrorTests
{
    /// <summary>Macro with one required and two optional arguments.</summary>
    private const string Setup = "CREATE MACRO combine(a, b := 2, c := 3) AS a + b + c";

    /// <summary>Rejects invalid combinations of positional and named arguments.</summary>
    /// <param name="sql">Call to reject.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT combine(a := 1, 2)")]
    [Arguments("SELECT combine(a => 1, 2)")]
    [Arguments("SELECT combine(a := 1, A => 2)")]
    [Arguments("SELECT combine(1, a := 2)")]
    [Arguments("SELECT combine(1, unknown := 2)")]
    [Arguments("SELECT combine(b := 2)")]
    [Arguments("SELECT combine(b := 2, c := 3)")]
    [Arguments("SELECT combine()")]
    [Arguments("SELECT combine(1, 2, 3, 4)")]
    [Arguments("SELECT combine(, 1)")]
    [Arguments("SELECT combine(1,)")]
    [Arguments("SELECT combine(1, , 3)")]
    [Arguments("SELECT combine(a :=)")]
    [Arguments("SELECT combine(:= 1)")]
    [Arguments("SELECT combine(1a := 1)")]
    [Arguments("SELECT combine(a b => 1)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidArguments(string sql) => RejectsAsync(Setup, sql, typeof(FormatException));

    /// <summary>Rejects argument counts that fall between disjoint overloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsUnmatchedOverloadArity() => RejectsAsync(
        "CREATE MACRO choose (a) AS a, (a, b, c) AS a + b + c",
        "SELECT choose(1, 2)",
        typeof(FormatException));
}
