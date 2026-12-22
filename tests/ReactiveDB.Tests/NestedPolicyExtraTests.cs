// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extra fields in nested struct casts.</summary>
public sealed class NestedPolicyExtraTests
{
    /// <summary>Source with an extra root field.</summary>
    private const string RootInput = "STRUCT_PACK(x := 1, secret := 9)";

    /// <summary>Target type for the root case.</summary>
    private const string RootTarget = "STRUCT(x INTEGER)";

    /// <summary>Source with an extra field inside a struct.</summary>
    private const string NestedInput = "STRUCT_PACK(outer := STRUCT_PACK(x := 1, secret := 9))";

    /// <summary>Target type with a canonical field name.</summary>
    private const string NestedTarget = "STRUCT(Outer STRUCT(x INTEGER))";

    /// <summary>Expected root diagnostic.</summary>
    private const string RootError = "Cannot convert nested value at $. Unexpected structure fields.";

    /// <summary>Expected nested diagnostic.</summary>
    private const string NestedError = "Cannot convert nested value at $.Outer. Unexpected structure fields.";

    /// <summary>Reports the target path without exposing unexpected field names or values.</summary>
    /// <param name="input">Source struct expression.</param>
    /// <param name="target">Target struct type.</param>
    /// <param name="expected">Expected diagnostic.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(RootInput, RootTarget, RootError)]
    [Arguments(NestedInput, NestedTarget, NestedError)]
    public async Task Cast_ExtraFields_ReportsCanonicalPath(string input, string target, string expected)
    {
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>();

        await Assert.That(error!.Message).IsEqualTo(expected);
    }

    /// <summary>Returns null for the entire value when a struct has unexpected fields.</summary>
    /// <param name="input">Source struct expression.</param>
    /// <param name="target">Target struct type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(RootInput, RootTarget)]
    [Arguments(NestedInput, NestedTarget)]
    public async Task TryCast_ExtraFields_ReturnsNull(string input, string target)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync();

        await Assert.That(row["value"]).IsNull();
    }
}
