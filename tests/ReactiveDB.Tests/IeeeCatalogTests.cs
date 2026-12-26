// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks catalog signatures for IEEE scalar functions.</summary>
public sealed class IeeeCatalogTests
{
    /// <summary>Expected number of unary overloads.</summary>
    private const int Overloads = 4;

    /// <summary>Expected number of binary floating-point combinations.</summary>
    private const int BinaryOverloads = 4;

    /// <summary>Third overload index.</summary>
    private const int Third = 2;

    /// <summary>Fourth overload index.</summary>
    private const int Fourth = 3;

    /// <summary>Double-precision type label.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Single-precision type label.</summary>
    private const string FloatType = "FLOAT";

    /// <summary>Return type field alias.</summary>
    private const string Result = "result";

    /// <summary>Lists FLOAT and DOUBLE combinations with the correct result type.</summary>
    /// <param name="name">Built-in function name.</param>
    /// <param name="binary">Whether the function takes two arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("isfinite", false)]
    [Arguments("isinf", false)]
    [Arguments("isnan", false)]
    [Arguments("signbit", false)]
    [Arguments("nextafter", true)]
    public async Task FloatAndDoubleSignatures(string name, bool binary)
    {
        var sql = "SELECT parameter_types[1] AS first, parameter_types[2] AS second, return_type AS result, function_type AS kind, internal "
            + $"FROM reactivedb_functions() WHERE function_name = '{name}' ORDER BY first, second";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(binary ? BinaryOverloads : Overloads);
        if (binary)
        {
            await CheckAsync(rows[0], DoubleType, DoubleType, DoubleType);
            await CheckAsync(rows[1], DoubleType, FloatType, DoubleType);
            await CheckAsync(rows[Third], FloatType, DoubleType, DoubleType);
            await CheckAsync(rows[Fourth], FloatType, FloatType, FloatType);
            return;
        }

        const string boolean = "BOOLEAN";
        await CheckAsync(rows[0], "BIGNUM", null, boolean);
        await CheckAsync(rows[1], DoubleType, null, boolean);
        await CheckAsync(rows[Third], FloatType, null, boolean);
        await CheckAsync(rows[Fourth], "UHUGEINT", null, boolean);
    }

    /// <summary>Checks an overload's argument and return declarations.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="first">Expected first parameter type.</param>
    /// <param name="second">Expected second parameter type, or null.</param>
    /// <param name="result">Expected return type.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?> row, string first, string? second, string result)
    {
        await Assert.That(row["first"]).IsEqualTo(first);
        await Assert.That(row["second"]).IsEqualTo(second);
        await Assert.That(row[Result]).IsEqualTo(result);
        await Assert.That(row["kind"]).IsEqualTo("scalar");
        await Assert.That((bool)row["internal"]!).IsTrue();
    }
}
