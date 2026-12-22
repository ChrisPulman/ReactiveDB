// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks stable vector arithmetic through the Native AOT SQL package consumer.</summary>
internal static class VectorMetricChecks
{
    /// <summary>Verifies scaled distances, wide numeric components and cancellation of overflowing products.</summary>
    /// <returns>Completion of vector metric verification.</returns>
    /// <exception cref="InvalidOperationException">A metric overflows, loses its scale or rejects a wide component.</exception>
    internal static async Task VerifyAsync()
    {
        const double largeDistance = 5e200;
        const double smallDistance = 5e-200;
        const double tolerance = 1e-14;
        const int wideExponent = 100;
        const string sql = "SELECT list_distance([3e200,4e200],[0,0]) AS large, "
            + "array_distance([3e-200,4e-200],[0,0]) AS small, "
            + "list_distance(['1267650600228229401496703205376'::UHUGEINT],[0]) AS wide, "
            + "list_inner_product([1e308,1e308],[1e308,-1e308]) AS canceled";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["large"] is not double large || !double.IsFinite(large) || Math.Abs((large / largeDistance) - 1) > tolerance
            || row["small"] is not double small || !double.IsFinite(small) || Math.Abs((small / smallDistance) - 1) > tolerance)
        {
            throw new InvalidOperationException("Scaled vector distance smoke failed.");
        }

        if (row["wide"] is not double wide || Math.Abs(Math.ScaleB(wide, -wideExponent) - 1) is not <= tolerance
            || row["canceled"] is not 0D)
        {
            throw new InvalidOperationException("Wide vector component or inner product smoke failed.");
        }
    }
}
