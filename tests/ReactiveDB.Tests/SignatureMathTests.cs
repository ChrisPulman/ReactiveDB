// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric signature metadata against representative SQL execution.</summary>
public sealed class SignatureMathTests
{
    /// <summary>Checks concrete DOUBLE signatures and their corresponding results.</summary>
    /// <param name="name">Catalog function name.</param>
    /// <param name="expression">Executable expression.</param>
    /// <param name="expected">Expected floating result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sqrt", "sqrt(9)", 3D)]
    [Arguments("cbrt", "cbrt(-8)", -2D)]
    [Arguments("exp", "exp(0)", 1D)]
    [Arguments("log2", "log2(8)", 3D)]
    [Arguments("asinh", "asinh(0)", 0D)]
    public async Task FloatingSignatures(string name, string expression, double expected)
    {
        var db = new Database();
        var metadata = await db.Current.QuerySql(
            $"SELECT return_type, function_type FROM reactivedb_functions() WHERE function_name = '{name}'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["return_type"]).IsEqualTo("DOUBLE");
        await Assert.That(metadata["function_type"]).IsEqualTo("scalar");
        var row = await db.Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>Checks optional precision arities and arithmetic aliases execute.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PrecisionAndAliases()
    {
        const long arities = 2;
        var metadata = await new Database().Current.QuerySql(
            "SELECT count(*) AS n FROM reactivedb_functions() WHERE function_name = 'round'",
            CancellationToken.None).SingleAsync();
        await Assert.That(metadata["n"]).IsEqualTo(arities);
        const int five = 5;
        const decimal rounded = 2M;
        await GroupingAssertions.CheckAsync("SELECT add(2,3), round(1.5), trunc(2.9)", [[five, rounded, rounded]]);
    }
}
