// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks missing fields in nested struct casts.</summary>
public sealed class NestedPolicyMissingTests
{
    /// <summary>Reports the missing target field and makes tolerant casts null the whole value.</summary>
    /// <param name="input">Source struct expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("STRUCT_PACK(outer := STRUCT_PACK(other := 1))")]
    [Arguments("STRUCT_PACK(outer := STRUCT_PACK(other := 1, renamed := 2))")]
    public async Task MissingNestedField(string input)
    {
        const string target = "STRUCT(outer STRUCT(other INTEGER, field INTEGER))";
        var snapshot = new Database().Current;

        await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $.outer.field.");

        var row = await snapshot.QuerySql($"SELECT TRY_CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }
}
