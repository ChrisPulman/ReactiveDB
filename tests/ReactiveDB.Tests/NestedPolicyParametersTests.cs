// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested conversion policy across repeated parameter bindings.</summary>
public sealed class NestedPolicyParametersTests
{
    /// <summary>Expected converted value.</summary>
    private const int SecondReading = 17;

    /// <summary>Expected converted value.</summary>
    private const int FirstReading = 42;

    /// <summary>Output column.</summary>
    private const string Result = "value";

    /// <summary>A failed strict conversion does not affect later bindings of the same template.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StrictConversionRecoversForLaterBindings()
    {
        var template = SqlParameters.Prepare("SELECT item.field AS value FROM (SELECT CAST(STRUCT_PACK(field := ?) AS STRUCT(field INTEGER)) AS item) t");
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await template.Bind("bad").Query(snapshot, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.field.");

        var first = await template.Bind("42").Query(snapshot, CancellationToken.None).SingleAsync();
        var second = await template.Bind("17").Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(first[Result]).IsEqualTo(FirstReading);
        await Assert.That(second[Result]).IsEqualTo(SecondReading);
    }

    /// <summary>A tolerant failure nulls the composite without affecting later valid bindings.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TolerantConversionRecoversForLaterBindings()
    {
        var template = SqlParameters.Prepare("SELECT item.field AS value FROM (SELECT TRY_CAST(STRUCT_PACK(field := ?) AS STRUCT(field INTEGER)) AS item) t");
        var snapshot = new Database().Current;
        var invalid = await template.Bind("bad").Query(snapshot, CancellationToken.None).SingleAsync();
        var valid = await template.Bind("42").Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(invalid[Result]).IsNull();
        await Assert.That(valid[Result]).IsEqualTo(FirstReading);
    }
}
