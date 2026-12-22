// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structure shape failures across prepared parameter bindings.</summary>
public sealed class NestedPolicyShapeParameterTests
{
    /// <summary>Selects the converted nested field.</summary>
    private const string Projection = "SELECT item.Outer.field AS value FROM (SELECT ";

    /// <summary>The result column.</summary>
    private const string Result = "value";

    /// <summary>The valid nested reading.</summary>
    private const int Reading = 42;

    /// <summary>A scalar in a structure field reports the target field's casing and permits replay.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StrictShapeFailureAllowsLaterNullAndValidQueries()
    {
        var template = SqlParameters.Prepare($"{Projection}CAST(STRUCT_PACK(outer := ?) AS STRUCT(Outer STRUCT(field INTEGER))) AS item) t");
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await template.Bind("scalar").Query(snapshot, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.Outer. Expected a structure.");

        var missing = await template.Bind((object?)null).Query(snapshot, CancellationToken.None).SingleAsync();
        var valid = await ReadValidAsync(snapshot);
        await Assert.That(missing[Result]).IsNull();
        await Assert.That(valid[Result]).IsEqualTo(Reading);
    }

    /// <summary>Tolerant shape failures return null and do not poison subsequent parameter bindings.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TolerantShapeFailureAllowsLaterNullAndValidQueries()
    {
        var template = SqlParameters.Prepare($"{Projection}TRY_CAST(STRUCT_PACK(outer := ?) AS STRUCT(Outer STRUCT(field INTEGER))) AS item) t");
        var snapshot = new Database().Current;
        var invalid = await template.Bind("scalar").Query(snapshot, CancellationToken.None).SingleAsync();
        var missing = await template.Bind((object?)null).Query(snapshot, CancellationToken.None).SingleAsync();
        var valid = await ReadValidAsync(snapshot);
        await Assert.That(invalid[Result]).IsNull();
        await Assert.That(missing[Result]).IsNull();
        await Assert.That(valid[Result]).IsEqualTo(Reading);
    }

    /// <summary>Creates a structure from an immutable scalar in a subsequent prepared query.</summary>
    /// <param name="snapshot">Snapshot reused after the rejected conversion.</param>
    /// <returns>The converted row.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> ReadValidAsync(DatabaseSnapshot snapshot)
    {
        var template = SqlParameters.Prepare($"{Projection}CAST(STRUCT_PACK(outer := STRUCT_PACK(field := ?)) AS STRUCT(Outer STRUCT(field INTEGER))) AS item) t");
        return await template.Bind(Reading).Query(snapshot, CancellationToken.None).SingleAsync();
    }
}
