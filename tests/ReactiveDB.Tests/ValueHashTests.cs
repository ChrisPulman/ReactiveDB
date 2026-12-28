// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the versioned value hash.</summary>
public sealed class ValueHashTests
{
    /// <summary>The first version of the algorithm never changes a result. Values that are one group have one hash.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("hash(NULL) AS a, hash(42) AS b, hash(0.5) AS c, hash('NaN'::DOUBLE) AS d", "10451216379200822465,2800008022647653271,1086829597625497098,17295448145408785718")]
    [Arguments("hash('text') AS a, hash('ab'::BLOB) AS b, hash(true) AS c, hash(DATE '2024-02-29') AS d", "13874027891569470869,5384448899490322740,11702646778052922669,6900489297542082245")]
    [Arguments("hash([1, 2]) AS a, hash(row(1, 'a')) AS b, hash({'a': 1}) AS c, hash(MAP {'a': 1}) AS d", "15385169840351420430,846914691891189193,983213850504129345,7402021114739517181")]
    [Arguments(
        "hash(union_value(n := 1)) AS a, hash(INTERVAL 1 DAY) AS b, hash(TIME '01:02:03') AS c, hash(1, 'a') AS d",
        "6093270535569776651,5456683761275648388,9229512304995506504,4535475616775813532")]
    [Arguments("hash('infinity'::DATE) AS a, hash('99999999999999999999'::HUGEINT) AS b, typeof(hash(1)) AS c", "4990841924019512273,12588454574474792152,UBIGINT")]
    [Arguments(
        "hash(1) = hash(1.0) AS a, hash(1) = hash(1::DOUBLE) AS b, hash(1) = hash('1'::HUGEINT) AS c, hash(0.5) = hash(0.50::DECIMAL(9,4)) AS d, hash(0.5) = hash(0.5::FLOAT) AS e",
        "True,True,True,True,True")]
    [Arguments("hash(0.0::DOUBLE) = hash(-0.0::DOUBLE) AS a, hash('NaN'::DOUBLE) = hash('NaN'::FLOAT) AS b, hash('Infinity'::DOUBLE) = hash('-Infinity'::DOUBLE) AS c", "True,True,False")]
    [Arguments("hash(DATE '2024-02-29') = hash(TIMESTAMP '2024-02-29 00:00:00') AS a, hash(INTERVAL 1 MONTH) = hash(INTERVAL 30 DAY) AS b", "True,True")]
    [Arguments("hash('a' COLLATE NOCASE) = hash('A' COLLATE NOCASE) AS a, hash('a') = hash('A') AS b, hash('a'::VARIANT) = hash('a') AS c", "True,False,True")]
    [Arguments("hash({'a': 1, 'b': 2}) = hash({'B': 2, 'A': 1}) AS a, hash(1, 2) = hash(2, 1) AS b, hash(NULL, 1) = hash(1) AS c", "True,False,False")]
    [Arguments("hash(0.3) = hash(0.1::DOUBLE + 0.2::DOUBLE) AS a, hash(0.3) = hash(0.3::DOUBLE) AS b", "False,True")]
    [Arguments("hash('-99999999999999999999'::HUGEINT) = hash('-99999999999999999999'::BIGNUM)", "True")]
    public async Task HashesAreStable(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>A call without values is an error.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("hash()", "HASH requires at least one value.")]
    public async Task ValuesAreRequired(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}
