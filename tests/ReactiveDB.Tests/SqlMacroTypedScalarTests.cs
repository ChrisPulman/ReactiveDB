// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar macro arguments with declared SQL types.</summary>
public sealed class SqlMacroTypedScalarTests
{
    /// <summary>Macro with an integer argument.</summary>
    private const string IntegerIdentity = "CREATE MACRO typed_value(x INTEGER) AS x";

    /// <summary>Macro with a big integer argument.</summary>
    private const string BigintIdentity = "CREATE MACRO typed_value(x BIGINT) AS x";

    /// <summary>Macro with a string argument.</summary>
    private const string StringIdentity = "CREATE MACRO typed_value(x VARCHAR) AS x";

    /// <summary>Macro with a double argument.</summary>
    private const string DoubleIdentity = "CREATE MACRO typed_value(x DOUBLE) AS x";

    /// <summary>Typed arguments produce the same values and types as explicit casts.</summary>
    /// <param name="setup">Macro definition.</param>
    /// <param name="argument">Input expression.</param>
    /// <param name="target">Declared argument type.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerIdentity, "'42'", "INTEGER", "42")]
    [Arguments(IntegerIdentity, "1 + 2 * 3", "INTEGER", "7")]
    [Arguments(BigintIdentity, "'2147483648'", "BIGINT", "2147483648")]
    [Arguments(StringIdentity, "42", "VARCHAR", "42")]
    [Arguments(DoubleIdentity, "'2.5'", "DOUBLE", "2.5")]
    [Arguments(BigintIdentity, "NULL", "BIGINT", "NULL")]
    public async Task TypedArgumentsMatchCast(string setup, string argument, string target, string expected)
    {
        var database = new Database();
        await SetupAsync(database, setup);
        var macroValue = await ReadAsync(database.Current, $"SELECT typed_value({argument}) AS v");
        var castValue = await ReadAsync(database.Current, $"SELECT CAST({argument} AS {target}) AS v");
        await Assert.That(macroValue).IsEqualTo(expected);
        await Assert.That(macroValue).IsEqualTo(castValue);
        var macroType = await ReadAsync(database.Current, $"SELECT typeof(typed_value({argument})) AS v");
        var castType = await ReadAsync(database.Current, $"SELECT typeof(CAST({argument} AS {target})) AS v");
        await Assert.That(macroType).IsEqualTo(castType);
    }

    /// <summary>Column values are cast individually, including null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnArgumentsMatchCast()
    {
        const string setup = $"{IntegerIdentity}; CREATE TABLE input_values (id INTEGER, value VARCHAR); INSERT INTO input_values VALUES (1, '12'), (2, NULL), (3, '34')";
        const string macroQuery = "SELECT typed_value(value) AS v FROM input_values ORDER BY id";
        const string castQuery = "SELECT CAST(value AS INTEGER) AS v FROM input_values ORDER BY id";
        var database = new Database();
        await SetupAsync(database, setup);
        var actual = await ReadAsync(database.Current, macroQuery);
        await Assert.That(actual).IsEqualTo("12,NULL,34");
        await Assert.That(actual).IsEqualTo(await ReadAsync(database.Current, castQuery));
    }

    /// <summary>Each argument is converted before evaluating the macro body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MultipleTypedArguments() => ReadsAsync(
        "CREATE MACRO typed_sum(x INTEGER, y BIGINT) AS x + y",
        "SELECT typed_sum('2', '2147483648') AS v",
        "2147483650");
}
