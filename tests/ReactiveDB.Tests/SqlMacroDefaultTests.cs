// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies positional scalar macro calls with default arguments.</summary>
public sealed class SqlMacroDefaultTests
{
    /// <summary>Omitted arguments use defaults while positional arguments override them.</summary>
    /// <param name="setup">Macro definitions.</param>
    /// <param name="query">Query invoking the macro.</param>
    /// <param name="expected">Expected first column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO add_offset(x, y := 2) AS x + y", "SELECT add_offset(3) AS v", "5")]
    [Arguments("CREATE MACRO add_offset(x, y := 2) AS x + y", "SELECT add_offset(3, 7) AS v", "10")]
    [Arguments("CREATE FUNCTION scale(x, y := 2, z := 3) AS x * y * z", "SELECT scale(4) AS v", "24")]
    [Arguments("CREATE FUNCTION scale(x, y := 2, z := 3) AS x * y * z", "SELECT scale(4, 5) AS v", "60")]
    [Arguments("CREATE FUNCTION scale(x, y := 2, z := 3) AS x * y * z", "SELECT scale(4, 5, 6) AS v", "120")]
    [Arguments("CREATE MACRO fallback(x := NULL) AS coalesce(x, 9)", "SELECT fallback() AS v", "9")]
    [Arguments("CREATE MACRO fallback(x := 4) AS coalesce(x, 9)", "SELECT fallback(NULL) AS v", "9")]
    [Arguments("CREATE MACRO fallback(x := NULL) AS coalesce(x, 9)", "SELECT fallback(3) AS v", "3")]
    [Arguments("CREATE MACRO label(x := 'a,b''c') AS x", "SELECT label() AS v", "a,b'c")]
    [Arguments("CREATE MACRO label(x := 'a,b''c') AS x", "SELECT label('other,value') AS v", "other,value")]
    [Arguments("CREATE MACRO increment(x, y := 2) AS x + y; CREATE MACRO nested(x := increment(3)) AS x * 2", "SELECT nested() AS v", "10")]
    [Arguments("CREATE MACRO increment(x, y := 2) AS x + y", "SELECT increment(increment(1)) AS v", "5")]
    [Arguments("CREATE MACRO constant() AS 42", "SELECT constant() AS v", "42")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string setup, string query, string expected) => ReadsAsync(setup, query, expected);
}
