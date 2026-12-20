// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies scalar macro overload selection and lifecycle.</summary>
public sealed class SqlMacroOverloadTests
{
    /// <summary>Disjoint signatures select by argument count, including optional arguments.</summary>
    /// <param name="setup">Macro declarations.</param>
    /// <param name="query">Query invoking the macro.</param>
    /// <param name="expected">Expected first column values.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CREATE MACRO calc() AS 7, (x, y := 2) AS x + y, (a, b, c) AS a * b * c", "SELECT calc() AS v", "7")]
    [Arguments("CREATE MACRO calc() AS 7, (x, y := 2) AS x + y, (a, b, c) AS a * b * c", "SELECT calc(4) AS v", "6")]
    [Arguments("CREATE MACRO calc() AS 7, (x, y := 2) AS x + y, (a, b, c) AS a * b * c", "SELECT calc(4, 5) AS v", "9")]
    [Arguments("CREATE MACRO calc() AS 7, (x, y := 2) AS x + y, (a, b, c) AS a * b * c", "SELECT calc(2, 3, 4) AS v", "24")]
    [Arguments("CREATE FUNCTION calc() AS 7, (x, y := 2) AS x + y", "SELECT calc(calc()) AS v", "9")]
    [Arguments("CREATE FUNCTION calc(x) AS x, (x, y) AS x + y; CREATE OR REPLACE FUNCTION calc() AS 10, (x, y := 3) AS x * y", "SELECT calc(4) AS v", "12")]
    [Arguments("CREATE MACRO calc() AS 10, (x, y := 3) AS x * y; CREATE MACRO IF NOT EXISTS calc(x) AS 0, (x, y) AS 0", "SELECT calc(4) AS v", "12")]
    [Arguments("CREATE FUNCTION calc() AS 10, (x, y := 3) AS x * y; DROP FUNCTION calc; CREATE MACRO calc() AS 4, (x) AS x + 1", "SELECT calc(4) AS v", "5")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectsOverload(string setup, string query, string expected) => ReadsAsync(setup, query, expected);
}
