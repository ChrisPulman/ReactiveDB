// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks encoding and digest signatures against SQL execution.</summary>
public sealed class SignatureEncodingTests
{
    /// <summary>SQL catalog column containing parameter types.</summary>
    private const string ParameterTypes = "parameter_types";

    /// <summary>Checks advertised overloads, including aliases and two-argument decoding.</summary>
    /// <param name="function">SQL function name.</param>
    /// <param name="inputType">First parameter type.</param>
    /// <param name="resultType">Result type.</param>
    /// <param name="arity">Parameter count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sha256", "VARCHAR", "VARCHAR", 1)]
    [Arguments("sha256", "BLOB", "VARCHAR", 1)]
    [Arguments("md5_number", "VARCHAR", "UHUGEINT", 1)]
    [Arguments("md5_number_lower", "BLOB", "UBIGINT", 1)]
    [Arguments("to_hex", "ANY", "VARCHAR", 1)]
    [Arguments("from_hex", "VARCHAR", "BLOB", 1)]
    [Arguments("to_binary", "ANY", "VARCHAR", 1)]
    [Arguments("from_binary", "VARCHAR", "BLOB", 1)]
    [Arguments("encode", "VARCHAR", "BLOB", 1)]
    [Arguments("decode", "BLOB", "VARCHAR", 1)]
    [Arguments("decode", "BLOB", "VARCHAR", 2)]
    [Arguments("to_base64", "BLOB", "VARCHAR", 1)]
    [Arguments("from_base64", "VARCHAR", "BLOB", 1)]
    [Arguments("octet_length", "BLOB", "BIGINT", 1)]
    public async Task CatalogOverloads(string function, string inputType, string resultType, int arity)
    {
        var sql = $"SELECT return_type, function_type, internal, parameters, parameter_types FROM reactivedb_functions() WHERE function_name = '{function}'";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var matches = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var row in rows)
        {
            var types = (IReadOnlyList<string>)row[ParameterTypes]!;
            if (types.Count == arity && types[0] == inputType)
            {
                matches.Add(row);
            }
        }

        await Assert.That(matches.Count).IsEqualTo(1);
        var selected = matches[0];
        await Assert.That(selected["return_type"]).IsEqualTo(resultType);
        await Assert.That(selected["function_type"]).IsEqualTo("scalar");
        await Assert.That((bool)selected["internal"]!).IsTrue();
        var names = (IReadOnlyList<string>)selected["parameters"]!;
        await Assert.That(names[0]).IsEqualTo("value");
        if (arity <= 1)
        {
            return;
        }

        var selectedTypes = (IReadOnlyList<string>)selected[ParameterTypes]!;
        await Assert.That(names[1]).IsEqualTo("errors");
        await Assert.That(selectedTypes[1]).IsEqualTo("VARCHAR");
    }

    /// <summary>Executes representative advertised digest and encoding functions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepresentativeExecution()
    {
        const string sql = "SELECT sha256('abc') AS digest, decode(encode('hi')) AS plain, "
            + "to_hex(encode('hi')) AS hex_value, to_base64(encode('hi')) AS encoded, "
            + "decode(from_base64('aGk='), 'strict') AS decoded, to_binary(5) AS bits, hex(from_binary('1000001')) AS byte_value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["digest"]).IsEqualTo("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        await Assert.That(row["plain"]).IsEqualTo("hi");
        await Assert.That(row["hex_value"]).IsEqualTo("6869");
        await Assert.That(row["encoded"]).IsEqualTo("aGk=");
        await Assert.That(row["decoded"]).IsEqualTo("hi");
        await Assert.That(row["bits"]).IsEqualTo("101");
        await Assert.That(row["byte_value"]).IsEqualTo("41");
    }
}
