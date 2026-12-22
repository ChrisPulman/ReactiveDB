// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks the session digit limit during variable assignments.</summary>
public sealed class BigLimitVariableTests
{
    /// <summary>First excluded.</summary>
    private const int FirstExcluded = 1000;

    /// <summary>Largest allowed.</summary>
    private const int LargestAllowed = 999;

    /// <summary>Both scalar and query assignments use the current limit and preserve the old value on failure.</summary>
    /// <param name="withinLimit">Assignment at the limit.</param>
    /// <param name="overLimit">Assignment producing one digit beyond the limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SET VARIABLE x = '999'::BIGNUM", "SET VARIABLE x = '999'::BIGNUM + 1")]
    [Arguments("SET VARIABLE x = (SELECT '999'::BIGNUM)", "SET VARIABLE x = (SELECT '999'::BIGNUM + 1)")]
    public async Task AssignmentsRespectLimitAndReset(string withinLimit, string overLimit)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(withinLimit, CancellationToken.None);
        await Assert.That(await Read(database)).IsEqualTo(new BigInteger(LargestAllowed));

        await Assert.That(async () => await database.ExecuteSqlAsync(overLimit, CancellationToken.None)).Throws<OverflowException>();
        await Assert.That(await Read(database)).IsEqualTo(new BigInteger(LargestAllowed));

        _ = await database.ExecuteSqlAsync("RESET bignum_max_digits", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(overLimit, CancellationToken.None);
        await Assert.That(await Read(database)).IsEqualTo(new BigInteger(FirstExcluded));
    }

    /// <summary>Reads the variable from the current session.</summary>
    /// <param name="database">Database handle.</param>
    /// <returns>The assigned value.</returns>
    private static async Task<object?> Read(Database database)
    {
        var row = await database.Current.QuerySql("SELECT getvariable('x') AS value", CancellationToken.None).SingleAsync();
        return row["value"];
    }
}
