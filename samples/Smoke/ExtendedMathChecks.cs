// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks exact extended integer math in published applications.</summary>
internal static class ExtendedMathChecks
{
    /// <summary>Verifies signed BIGNUM operations and UHUGEINT function results.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the values and their CLR types match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string magnitude = "100000000000000000000000000000000000025";
        const string rounded = "-100000000000000000000000000000000000020";
        const string divisor = "25000000000000000000000000000000000000";
        const string factorial = "815915283247897734345611269596115894272000000000";
        const string maximum = "340282366920938463463374607431768211455";
        const short bitCount = 128;
        const string query = $"""
            SELECT ABS('-{magnitude}'::BIGNUM) AS absolute,
                   ROUND_EVEN('-{magnitude}'::BIGNUM, -1) AS rounded,
                   GCD('-100000000000000000000000000000000000000'::BIGNUM, '{divisor}'::BIGNUM) AS divisor,
                   BIT_COUNT('{maximum}'::UHUGEINT) AS bits,
                   FACTORIAL(40::UHUGEINT) AS factorial
            """;
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return row["absolute"] is BigInteger absolute && absolute == BigInteger.Parse(magnitude, CultureInfo.InvariantCulture)
            && row["rounded"] is BigInteger result && result == BigInteger.Parse(rounded, CultureInfo.InvariantCulture)
            && row["divisor"] is BigInteger gcd && gcd == BigInteger.Parse(divisor, CultureInfo.InvariantCulture)
            && row["bits"] is short bits && bits == bitCount
            && row["factorial"] is BigInteger product && product == BigInteger.Parse(factorial, CultureInfo.InvariantCulture);
    }
}
