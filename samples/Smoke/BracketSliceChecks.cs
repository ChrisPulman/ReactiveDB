// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks list and Unicode bracket slicing in the Native AOT package consumer.</summary>
internal static class BracketSliceChecks
{
    /// <summary>Verifies inclusive slice endpoints and omitted-bound reverse syntax.</summary>
    /// <returns>Completion of bracket slice verification.</returns>
    /// <exception cref="InvalidOperationException">A list or Unicode text slice has unexpected values.</exception>
    internal static async Task VerifyAsync()
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const string sql = "SELECT items[2:3] AS part, items[:-:-1] AS backwards, "
            + "text[2:3] AS unicode_part, text[:-:-1] AS unicode_backwards FROM slice_input";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE slice_input (items INTEGER[], text VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO slice_input VALUES ([1,2,3,4], 'a😀éz')", token).ConfigureAwait(false);
        var row = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        if (!Matches(row["part"], [second, third]) || !Matches(row["backwards"], [fourth, third, second, 1])
            || row["unicode_part"] is not "😀é" || row["unicode_backwards"] is not "zé😀a")
        {
            throw new InvalidOperationException("Native bracket slice smoke failed.");
        }
    }

    /// <summary>Checks typed list values without depending on an internal collection implementation.</summary>
    /// <param name="value">SQL collection result.</param>
    /// <param name="expected">Expected integer elements in order.</param>
    /// <returns>Whether every element and the list width match.</returns>
    private static bool Matches(object? value, int[] expected)
    {
        if (value is not IList list || list.Count != expected.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            if (!Equals(list[index], expected[index]))
            {
                return false;
            }
        }

        return true;
    }
}
