// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks multidimensional list metadata in the Native AOT package consumer.</summary>
internal static class ListDimensionsChecks
{
    /// <summary>Verifies second-dimension lengths, bounds, rank and relation ordinality.</summary>
    /// <returns>Completion of list dimension verification.</returns>
    /// <exception cref="InvalidOperationException">Dimensions, bounds or generated positions are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const long dimensionLength = 2L;
        const int expectedRows = 2;
        const string sql = "SELECT array_length([[1,2],[3,4]], 2) AS width, array_ndims([[1,2],[3,4]]) AS dimensions, "
            + "array_lower([[1,2],[3,4]], 2) AS lower_bound, array_upper([[1,2],[3,4]], 2) AS upper_bound";
        var database = new Database();
        var token = CancellationToken.None;
        var metadata = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        if (Convert.ToInt64(metadata["width"], CultureInfo.InvariantCulture) != dimensionLength
            || Convert.ToInt64(metadata["dimensions"], CultureInfo.InvariantCulture) != dimensionLength
            || Convert.ToInt64(metadata["lower_bound"], CultureInfo.InvariantCulture) != 1L
            || Convert.ToInt64(metadata["upper_bound"], CultureInfo.InvariantCulture) != dimensionLength)
        {
            throw new InvalidOperationException("List dimension metadata smoke failed.");
        }

        var rows = await database.Current.QuerySql(
            "SELECT generate_subscripts, ordinality FROM generate_subscripts([[1,2],[3,4]], 2) WITH ORDINALITY ORDER BY ordinality",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != expectedRows)
        {
            throw new InvalidOperationException("List subscript cardinality smoke failed.");
        }

        for (var index = 0; index < rows.Length; index++)
        {
            var expected = (long)index + 1;
            if (!Equals(rows[index]["generate_subscripts"], expected) || !Equals(rows[index]["ordinality"], expected))
            {
                throw new InvalidOperationException("List subscript ordinality smoke failed.");
            }
        }
    }
}
