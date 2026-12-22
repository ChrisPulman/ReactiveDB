// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks strict nested conversion failure ordering and diagnostics.</summary>
public sealed class NestedPolicyOrderTests
{
    /// <summary>Reports the first invalid field in target declaration order without exposing values.</summary>
    /// <param name="target">Target struct declaration.</param>
    /// <param name="expectedMessage">Expected safe diagnostic.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("STRUCT(alpha INTEGER, beta INTEGER)", "Cannot convert nested value at $.alpha.")]
    [Arguments("STRUCT(beta INTEGER, alpha INTEGER)", "Cannot convert nested value at $.beta.")]
    public async Task StrictCast_MultipleInvalidFields_ReportsFirstTargetField(string target, string expectedMessage)
    {
        const string input = "STRUCT_PACK(alpha := 'alpha-secret', beta := 'beta-secret')";
        var sql = $"SELECT CAST({input} AS {target}) AS value";

        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage(expectedMessage);
    }
}
