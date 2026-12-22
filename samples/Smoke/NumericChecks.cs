// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks exact integral and floating-point SQL math in the Native AOT consumer.</summary>
internal static class NumericChecks
{
    /// <summary>Verifies large integral values and double results retain their numeric semantics.</summary>
    /// <returns>Completion of numeric verification.</returns>
    /// <exception cref="InvalidOperationException">A numeric result loses precision or has an unexpected type.</exception>
    internal static async Task VerifyAsync()
    {
        const long exactInteger = 9_007_199_254_740_993L;
        const double tolerance = 1e-12;
        const double squareRoot = 1.5D;
        const double power = 3.375D;
        const string sql = "SELECT ABS(-9007199254740993::BIGINT) AS exact_integer, "
            + "SQRT(2.25::DOUBLE) AS square_root, POWER(1.5::DOUBLE, 3::BIGNUM) AS power";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["exact_integer"] is not long integer || integer != exactInteger
            || row["square_root"] is not double root || !(Math.Abs(root - squareRoot) <= tolerance)
            || row["power"] is not double product || !(Math.Abs(product - power) <= tolerance))
        {
            throw new InvalidOperationException("Native numeric SQL smoke failed.");
        }
    }
}
