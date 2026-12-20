// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises packed BIT values through SQL in the packaged consumer.</summary>
internal static class BitStringChecks
{
    /// <summary>Checks SQL storage, operators, and aggregates of non-byte-aligned BIT values.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The SQL result does not preserve the BIT value.</exception>
    internal static async Task VerifyAsync()
    {
        const string expectedBits = "001011001";
        const long expectedCount = 4L;
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE bit_smoke (value BIT)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO bit_smoke VALUES (CAST('001011001' AS BIT))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE bit_operations_smoke (value BIT)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO bit_operations_smoke VALUES (CAST('101100101' AS BIT)), (CAST('110010011' AS BIT))", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);

        const string sql = "SELECT value, BIT_COUNT(value) AS ones, CAST(value AS VARCHAR) AS digits FROM bit_smoke";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["value"] is not BitString bits || bits.ToString() != expectedBits
            || row["ones"] is not expectedCount || row["digits"] is not expectedBits)
        {
            throw new InvalidOperationException("SQL BIT insertion, count, or round-trip returned an unexpected result.");
        }

        const string operatorsSql = "SELECT value & CAST('110010011' AS BIT) AS bit_and, value | CAST('110010011' AS BIT) AS bit_or, XOR(value, CAST('110010011' AS BIT)) AS bit_xor, ~value AS inverted, value << 1 AS shifted_left, value >> 1 AS shifted_right FROM bit_operations_smoke WHERE value = CAST('101100101' AS BIT)";
        var operators = await database.Current.QuerySql(operatorsSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (operators["bit_and"] is not BitString bitAnd || bitAnd.ToString() != "100000001"
            || operators["bit_or"] is not BitString bitOr || bitOr.ToString() != "111110111"
            || operators["bit_xor"] is not BitString xor || xor.ToString() != "011110110"
            || operators["inverted"] is not BitString inverted || inverted.ToString() != "010011010"
            || operators["shifted_left"] is not BitString left || left.ToString() != "011001010"
            || operators["shifted_right"] is not BitString right || right.ToString() != "010110010")
        {
            throw new InvalidOperationException("SQL BIT operators returned an unexpected result.");
        }

        const string aggregatesSql = "SELECT BIT_AND(value) AS bit_and, BIT_OR(value) AS bit_or, BIT_XOR(value) AS bit_xor FROM bit_operations_smoke";
        var aggregates = await database.Current.QuerySql(aggregatesSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (aggregates["bit_and"] is not BitString aggregateAnd || aggregateAnd.ToString() != "100000001"
            || aggregates["bit_or"] is not BitString aggregateOr || aggregateOr.ToString() != "111110111"
            || aggregates["bit_xor"] is not BitString aggregateXor || aggregateXor.ToString() != "011110110")
        {
            throw new InvalidOperationException("SQL BIT aggregates returned an unexpected result.");
        }
    }
}
