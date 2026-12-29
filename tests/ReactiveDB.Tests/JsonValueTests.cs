// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the JSON form of every SQL type.</summary>
public sealed class JsonValueTests
{
    /// <summary>Numbers stay numbers and other scalars become their text.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("to_json(DATE '2024-01-02') AS a, to_json(TIME '01:02:03') AS b, to_json(TIMESTAMP '2024-01-02 03:04:05') AS c", "\"2024-01-02\",\"01:02:03\",\"2024-01-02 03:04:05\"")]
    [Arguments("""to_json(INTERVAL '2 days') = '"' || CAST(INTERVAL '2 days' AS VARCHAR) || '"'""", "True")]
    [Arguments("to_json('ab'::BLOB) AS a, to_json('101'::BIT) AS b, to_json('5b0a4d6e-2f5b-4d2e-9a55-0e6b6d1e0a11'::UUID) AS c", "\"ab\",\"101\",\"5b0a4d6e-2f5b-4d2e-9a55-0e6b6d1e0a11\"")]
    [Arguments("to_json(1::HUGEINT) AS a, to_json(12::BIGNUM) AS b, to_json(1.50::DECIMAL(38,2)) AS c, to_json(1.5::FLOAT) AS d, to_json(1e300) AS e", "1,12,1.50,1.5,1E+300")]
    [Arguments("to_json('NaN'::DOUBLE) AS a, to_json('-Infinity'::FLOAT) AS b", "\"NaN\",\"-Infinity\"")]
    [Arguments("to_json(row(1, 'a')) AS a, to_json(union_value(n := 1)) AS b, to_json({'d': DATE '2024-01-02'}) AS c", """[1,"a"],{"n":1},{"d":"2024-01-02"}""")]
    [Arguments("to_json(MAP {DATE '2024-01-02': 1}) AS a, to_json([TIME '01:02:03']) AS b, CAST(DATE '2024-01-02' AS JSON) AS c", "{\"2024-01-02\":1},[\"01:02:03\"],\"2024-01-02\"")]
    [Arguments("to_json(NULL) AS a, to_json([NULL]) AS b", "NULL,[null]")]
    public async Task ValuesBecomeJson(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>Colliding map keys and a missing value are errors.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("to_json(map([1, '1'], [1, 2]))", "duplicate JSON property names")]
    [Arguments("to_json()", "argument count")]
    public async Task InvalidValuesFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}
