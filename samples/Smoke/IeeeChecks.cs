// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks represented floating-point signs and boundary math under Native AOT.</summary>
internal static class IeeeChecks
{
    /// <summary>Checks typed unary minus, FLOAT subnormals, SIGNBIT and extreme truncation scales.</summary>
    /// <returns>Completion of IEEE boundary verification.</returns>
    /// <exception cref="InvalidOperationException">A floating-point result loses its type, sign or scale.</exception>
    internal static async Task VerifyAsync()
    {
        const string query = "SELECT -f AS f, -d AS d, nextafter(f, 1::FLOAT) AS step, "
            + "signbit(-f) AS fs, signbit(-d) AS ds FROM ieee_input";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE ieee_input (f FLOAT, d DOUBLE)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO ieee_input VALUES (0, 0)", token).ConfigureAwait(false);
        var row = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        RequireSigns(row);
        if (row["step"] is not float step || BitConverter.SingleToInt32Bits(step) != 1)
        {
            throw new InvalidOperationException("FLOAT nextafter subnormal smoke failed.");
        }

        const double huge = 1e308;
        var truncated = await database.Current.QuerySql(
            "SELECT trunc(1e308, 2147483647) AS retained, trunc(-1e308, -2147483648) AS zero",
            token).SingleAsync(token).ConfigureAwait(false);
        if (truncated["retained"] is not huge || truncated["zero"] is not double zero
            || BitConverter.DoubleToInt64Bits(zero) != long.MinValue)
        {
            throw new InvalidOperationException("Extreme truncation smoke failed.");
        }
    }

    /// <summary>Checks boxed FLOAT and DOUBLE negative-zero bit patterns and SQL sign inspection.</summary>
    /// <param name="row">Typed unary projection.</param>
    /// <exception cref="InvalidOperationException">A negative zero or its sign flag is incorrect.</exception>
    private static void RequireSigns(IReadOnlyDictionary<string, object?> row)
    {
        if (row["f"] is not float single || BitConverter.SingleToInt32Bits(single) != int.MinValue
            || row["d"] is not double wide || BitConverter.DoubleToInt64Bits(wide) != long.MinValue
            || row["fs"] is not true || row["ds"] is not true)
        {
            throw new InvalidOperationException("Unary IEEE sign smoke failed.");
        }
    }
}
