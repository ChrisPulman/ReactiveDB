// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text signatures against native SQL execution.</summary>
public sealed class SignatureTextTests
{
    /// <summary>Metadata reports the implemented arity and result while the function executes.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="arity">Argument count.</param>
    /// <param name="resultType">Declared return type.</param>
    /// <param name="expression">Executable SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("substr", 2, "VARCHAR", "substr('abcd',2)", "bcd")]
    [Arguments("substring", 3, "VARCHAR", "substring('abcd',2,2)", "bc")]
    [Arguments("rpad", 3, "VARCHAR", "rpad('a',3,'x')", "axx")]
    [Arguments("trim", 1, "VARCHAR", "trim(' a ')", "a")]
    [Arguments("instr", 2, "INTEGER", "instr('a😀b','b')", 3)]
    public async Task Signatures_MatchExecutableFunctions(string name, int arity, string resultType, string expression, object expected)
    {
        var database = new Database();
        var sql = $"SELECT function_type, return_type, parameter_types[1] AS first_type FROM reactivedb_functions() WHERE function_name = '{name}' AND array_length(parameters) = {arity}";
        var signature = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(signature["function_type"]).IsEqualTo("scalar");
        await Assert.That(signature["return_type"]).IsEqualTo(resultType);
        await Assert.That(signature["first_type"]).IsEqualTo("VARCHAR");
        var result = await database.Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(result["value"]).IsEqualTo(expected);
    }
}
