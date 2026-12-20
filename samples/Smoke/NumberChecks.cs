// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks wide integers and the numeric table mutation sequence.</summary>
internal static class NumberChecks
{
    /// <summary>Verifies the wide integer boundary before publishing the numeric fixture.</summary>
    /// <param name="database">Smoke database.</param>
    /// <param name="numbers">Table mapping shared with recovery checks.</param>
    /// <param name="table">Source rows.</param>
    /// <returns>Whether both wide values had the expected representation.</returns>
    /// <exception cref="InvalidOperationException">The delete returned an unexpected value.</exception>
    internal static async Task<bool> VerifyAsync(Database database, TableDefinition<int, int> numbers, Table<int, int> table)
    {
        const string wideSql = "SELECT '340282366920938463463374607431768211455'::UINT128 AS u, '340282366920938463463374607431768211455'::BIGNUM + 1 AS b";

        var wideRow = await database.Current.QuerySql(wideSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        if (wideRow["u"] is not UInt128 unsignedValue || unsignedValue != UInt128.MaxValue
            || wideRow["b"] is not System.Numerics.BigInteger bigValue || bigValue != (System.Numerics.BigInteger)UInt128.MaxValue + System.Numerics.BigInteger.One)
        {
            return false;
        }

        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(numbers).InsertFromAsync(table.ReadAsync(token), token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO numbers VALUES (2)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("UPDATE numbers SET id = id + 1 WHERE id = 2", token).ConfigureAwait(false);
                const string merge = "INSERT INTO numbers VALUES (3) ON CONFLICT (id) DO UPDATE SET id = excluded.id + 1 WHERE numbers.id = 3";
                _ = await transaction.ExecuteSqlAsync(merge, token).ConfigureAwait(false);
                var deleted = await transaction.ExecuteReturningAsync("DELETE FROM numbers WHERE id = 4 RETURNING id - 3 AS original", token).ConfigureAwait(false);
                if (deleted[0]["original"] is not 1)
                {
                    throw new InvalidOperationException("Unexpected deleted row.");
                }
            },
            CancellationToken.None).ConfigureAwait(false);

        return true;
    }
}
