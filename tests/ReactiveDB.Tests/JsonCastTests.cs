// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies validating JSON casts and tolerant conversion.</summary>
public sealed class JsonCastTests
{
    /// <summary>Single-item array document.</summary>
    private const string ArrayDocument = "[1]";

    /// <summary>Converts SQL values and preserves the JSON declaration.</summary>
    /// <param name="expression">Conversion expression.</param>
    /// <param name="expected">Expected JSON text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(' {\"a\":1,\"a\":2} ' AS JSON)", " {\"a\":1,\"a\":2} ")]
    [Arguments("'[1]'::JSON", ArrayDocument)]
    [Arguments("CAST('[1]' AS json)", ArrayDocument)]
    [Arguments("CAST(42 AS JSON)", "42")]
    [Arguments("CAST(true AS JSON)", "true")]
    [Arguments("CAST([1,2] AS JSON)", "[1,2]")]
    [Arguments("CAST(struct_pack(a := 1) AS JSON)", "{\"a\":1}")]
    [Arguments("CAST(NULL AS JSON)", null)]
    [Arguments("TRY_CAST(NULL AS JSON)", null)]
    [Arguments("TRY_CAST('broken' AS JSON)", null)]
    [Arguments("TRY_CAST('1 2' AS JSON)", null)]
    [Arguments("TRY_CAST('' AS JSON)", null)]
    [Arguments("TRY_CAST('[1]' AS JSON)", ArrayDocument)]
    public async Task Convert(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
        await Assert.That(row["kind"]).IsEqualTo("JSON");
    }

    /// <summary>Rejects malformed strict casts before returning a result.</summary>
    /// <param name="expression">Invalid cast.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST('broken' AS JSON)")]
    [Arguments("'broken'::JSON")]
    [Arguments("CAST('{\"x\":}' AS JSON)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Returns conversion failure for malformed documents and application objects, and text for numbers that JSON cannot represent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Unsupported()
    {
        await Assert.That(SqlJsonCast.Convert("{")).IsNull();
        await Assert.That(SqlJsonCast.Convert(new())).IsNull();
        await Assert.That(SqlJsonCast.Convert(double.NaN)).IsEqualTo("\"NaN\"");
        await Assert.That(SqlJsonCast.Convert(null)).IsNull();
    }
}
