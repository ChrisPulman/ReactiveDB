// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks catalog signatures and execution of bit functions.</summary>
public sealed class SignatureBitsTests
{
    /// <summary>Expected XOR result.</summary>
    private const int XorResult = 5;

    /// <summary>Bit scalar signatures expose the implemented return types.</summary>
    /// <param name="name">SQL function name.</param>
    /// <param name="result">Declared return type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("xor", "ANY")]
    [Arguments("bitstring", "BIT")]
    [Arguments("bit_position", "INTEGER")]
    [Arguments("get_bit", "INTEGER")]
    [Arguments("set_bit", "BIT")]
    public async Task ScalarMetadata(string name, string result)
    {
        var sql = $"SELECT function_type, return_type FROM reactivedb_functions() WHERE function_name = '{name}'";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["function_type"]).IsEqualTo("scalar");
        await Assert.That(row["return_type"]).IsEqualTo(result);
    }

    /// <summary>One and three argument bitstring aggregate signatures are visible.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AggregateMetadata()
    {
        const string sql = "SELECT function_type, return_type FROM reactivedb_functions() WHERE function_name = 'bitstring_agg'";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row["function_type"]).IsEqualTo("aggregate");
            await Assert.That(row["return_type"]).IsEqualTo("BIT");
        }
    }

    /// <summary>Registered scalar and aggregate functions execute with their documented results.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepresentativeExecution()
    {
        const string sql = "SELECT xor(6,3) AS mixed, get_bit('101',0) AS bit, bit_position('01','101') AS position";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["mixed"]).IsEqualTo(XorResult);
        await Assert.That(row["bit"]).IsEqualTo(1);
        const int expectedPosition = 2;
        await Assert.That(row["position"]).IsEqualTo(expectedPosition);
        var aggregate = await database.Current.QuerySql("SELECT bitstring_agg(i,0,3) AS bits FROM (VALUES (0),(2)) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(aggregate["bits"]).IsEqualTo(BitString.Parse("1010"));
    }
}
