// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested conversion policy for map keys.</summary>
public sealed class NestedPolicyMapKeysTests
{
    /// <summary>Reports the one-based position of an invalid or colliding converted key.</summary>
    /// <param name="keys">Source key list.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("['1', 'bad']")]
    [Arguments("['1', '01']")]
    public async Task StrictCastRejectsInvalidAndDuplicateKeys(string keys)
    {
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await snapshot.QuerySql(
            $"SELECT CAST(MAP({keys}, [10, 20]) AS MAP(INTEGER, INTEGER)) AS value",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();

        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $[2].key.");
    }

    /// <summary>Tolerant conversion returns null for an invalid or colliding converted key.</summary>
    /// <param name="keys">Source key list.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("['1', 'bad']")]
    [Arguments("['1', '01']")]
    public async Task TryCastRejectsInvalidAndDuplicateKeys(string keys)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT TRY_CAST(MAP({keys}, [10, 20]) AS MAP(INTEGER, INTEGER)) AS value",
            CancellationToken.None).SingleAsync();

        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Converts distinct keys and retains their associated values.</summary>
    /// <param name="cast">Cast function.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST")]
    [Arguments("TRY_CAST")]
    public async Task DistinctConvertedKeysRetainValues(string cast)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT MAP_EXTRACT_VALUE({cast}(MAP(['1', '02'], [10, 20]) AS MAP(INTEGER, INTEGER)), 2) AS value",
            CancellationToken.None).SingleAsync();

        const int expected = 20;
        await Assert.That(row["value"]).IsEqualTo(expected);
    }
}
