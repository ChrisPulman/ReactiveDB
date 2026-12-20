// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies table macro defaults, overloads and relational expansion.</summary>
public sealed class SqlTableMacroOverloadTests
{
    /// <summary>Overloads for one or two window bounds.</summary>
    private const string Windows = "CREATE MACRO windows(lo := COALESCE(1, 2)) AS TABLE (SELECT i, COALESCE(i, 0) AS value FROM range(5) AS r(i) WHERE i > lo), "
        + "(lo, hi, shift := 0) AS TABLE (SELECT i + shift AS i, COALESCE(i, 0) AS value FROM range(5) AS r(i) WHERE i > lo AND i < hi)";

    /// <summary>Table macro overloads bind omitted, positional and named arguments.</summary>
    /// <param name="query">Query using the table macro.</param>
    /// <param name="expected">Expected first-column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT w.i FROM windows() AS w ORDER BY w.i", "2,3,4")]
    [Arguments("SELECT w.i FROM windows(3) AS w", "4")]
    [Arguments("SELECT w.i FROM windows(LO := 2) AS w ORDER BY w.i", "3,4")]
    [Arguments("SELECT w.i FROM windows(1, 4) AS w ORDER BY w.i", "2,3")]
    [Arguments("SELECT w.i FROM windows(1, 4, 10) AS w ORDER BY w.i", "12,13")]
    [Arguments("SELECT w.i FROM windows(hi => 4, lo => 1, shift => 10) AS w ORDER BY w.i", "12,13")]
    [Arguments("SELECT w.value FROM windows(1, hi := 4) AS w ORDER BY w.value", "2,3")]
    [Arguments("SELECT q.i FROM (SELECT w.i FROM windows(1, 5) AS w WHERE w.value > 2) AS q ORDER BY q.i", "3,4")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TableMacroCalls(string query, string expected) => ReadsAsync(Windows, query, expected);

    /// <summary>A table macro can be used within another table macro.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedTableMacro() => ReadsAsync(
        $"{Windows}; CREATE MACRO outer_rows(threshold := 2) AS TABLE (SELECT w.i FROM windows(threshold, 5) AS w WHERE w.value > 2)",
        "SELECT q.i FROM outer_rows() AS q ORDER BY q.i",
        "3,4");
}
