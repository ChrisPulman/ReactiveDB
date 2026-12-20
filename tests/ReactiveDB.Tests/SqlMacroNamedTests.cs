// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies named arguments in public SQL macro calls.</summary>
public sealed class SqlMacroNamedTests
{
    /// <summary>Named arguments bind independently of order and can follow positional arguments.</summary>
    /// <param name="setup">Macro definitions.</param>
    /// <param name="query">Query invoking the macro.</param>
    /// <param name="expected">First column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO subtract(left_value, right_value) AS left_value - right_value", "SELECT subtract(right_value := 2, left_value := 9) AS v", "7")]
    [Arguments("CREATE MACRO subtract(left_value, right_value) AS left_value - right_value", "SELECT subtract(9, right_value => 2) AS v", "7")]
    [Arguments("CREATE FUNCTION subtract(left_value, right_value) AS left_value - right_value", "SELECT subtract(RIGHT_VALUE => 2, Left_Value := 9) AS v", "7")]
    [Arguments("CREATE MACRO combine(a, b := 10, c := 100) AS a + b + c", "SELECT combine(c := 3, a := 1) AS v", "14")]
    [Arguments("CREATE MACRO combine(a, b := 10, c := 100) AS a + b + c", "SELECT combine(1, c => 3) AS v", "14")]
    [Arguments("CREATE MACRO subtract(a, b) AS a - b; CREATE MACRO twice(x) AS x + x", "SELECT subtract(b := twice(x => 2), a => 9) AS v", "5")]
    [Arguments("CREATE MACRO identity(x) AS x", "SELECT identity(x := 'a:=b=>c') AS v", "a:=b=>c")]
    [Arguments("CREATE MACRO inner_f(x) AS x + 3; CREATE MACRO outer_f(x) AS inner_f(x := x)", "SELECT outer_f(4)", "7")]
    [Arguments("CREATE MACRO inner_f(x) AS x + 3; CREATE MACRO outer_f(x) AS inner_f(x => x)", "SELECT outer_f(4)", "7")]
    [Arguments("CREATE MACRO projection(x) AS TABLE SELECT x AS x", "SELECT x FROM projection(12)", "12")]
    [Arguments("CREATE MACRO qualified(r) AS TABLE SELECT r.i + r AS v FROM range(1) AS r(i)", "SELECT v FROM qualified(7)", "7")]
    [Arguments("CREATE MACRO call_name(abs) AS abs(abs)", "SELECT call_name(-2)", "2")]
    [Arguments("CREATE MACRO fields(x) AS TABLE SELECT x AS a, x + 1 AS b", "SELECT b FROM fields(3)", "4")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamedArguments(string setup, string query, string expected) => ReadsAsync(setup, query, expected);
}
