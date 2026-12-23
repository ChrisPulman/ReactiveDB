// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON function signatures against public execution.</summary>
public sealed class SignatureJsonTests
{
    /// <summary>Column containing the return type.</summary>
    private const string ReturnType = "return_type";

    /// <summary>JSON type name.</summary>
    private const string JsonType = "JSON";

    /// <summary>Text type name.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Checks both supported JSON_TYPE arities in the function catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypeInspectionOverloads()
    {
        const int twoArguments = 2;
        var db = new Database();
        const string sql = "SELECT function_type, return_type, parameters, parameter_types, internal FROM reactivedb_functions() "
            + "WHERE function_name = 'json_type' ORDER BY array_length(parameter_types)";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(twoArguments);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["function_type"]).IsEqualTo("scalar");
            await Assert.That(rows[index][ReturnType]).IsEqualTo(TextType);
            await Assert.That((bool)rows[index]["internal"]!).IsTrue();
            var names = (IList)rows[index]["parameters"]!;
            var types = (IList)rows[index]["parameter_types"]!;
            await Assert.That(names.Count).IsEqualTo(index + 1);
            await Assert.That(types.Count).IsEqualTo(index + 1);
            await Assert.That(names[0]).IsEqualTo("document");
            await Assert.That(types[0]).IsEqualTo(JsonType);
            if (index != 1)
            {
                continue;
            }

            await Assert.That(names[1]).IsEqualTo("path");
            await Assert.That(types[1]).IsEqualTo(TextType);
        }
    }

    /// <summary>Extraction aliases retain the same two-argument signature.</summary>
    /// <param name="name">Native function name.</param>
    /// <param name="result">Declared return type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_extract", JsonType)]
    [Arguments("json_extract_path", JsonType)]
    [Arguments("json_extract_string", TextType)]
    [Arguments("json_extract_path_text", TextType)]
    [Arguments("json_exists", "BOOLEAN")]
    public async Task ExtractionMetadata(string name, string result)
    {
        const int arity = 2;
        var sql = $"SELECT return_type, parameter_types FROM reactivedb_functions() WHERE function_name = '{name}'";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ReturnType]).IsEqualTo(result);
        var types = (IList)row["parameter_types"]!;
        await Assert.That(types.Count).IsEqualTo(arity);
        await Assert.That(types[0]).IsEqualTo(JsonType);
        await Assert.That(types[1]).IsEqualTo(TextType);
    }

    /// <summary>Registered inspection and extraction functions execute with their documented result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepresentativeExecution()
    {
        const ulong two = 2;
        const string sql = "SELECT json_valid('not json') AS valid, json_type('{\"a\":[1,2]}', '$.a') AS kind, "
            + "json_array_length('[1,2]') AS size, json_extract_path_text('{\"a\":\"hi\"}', '$.a') AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["valid"]!).IsFalse();
        await Assert.That(row["kind"]).IsEqualTo("ARRAY");
        await Assert.That(row["size"]).IsEqualTo(two);
        await Assert.That(row["value"]).IsEqualTo("hi");
    }
}
