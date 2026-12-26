// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises MATH-14 vectors in the installed Native AOT consumer.</summary>
internal static class MathConformanceChecks
{
    /// <summary>Checks scalar vectors and values through journal replay and checkpoint recovery.</summary>
    /// <returns>Completion of the packaged consumer checks.</returns>
    internal static async Task VerifyAsync()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory("reactivedb-math-");
        var path = Path.Combine(directory.FullName, "math.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await file.CheckpointAsync(token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync("CREATE TABLE math_vectors (amount DECIMAL(38,18), id UUID, zero DOUBLE, nan DOUBLE)", token).ConfigureAwait(false);
                const string insert = "INSERT INTO math_vectors VALUES ('12345678901234567890.123456789012345678'::DECIMAL(38,18), "
                    + "'00112233-4455-6677-8899-aabbccddeeff'::UUID, -CAST(0 AS DOUBLE), 'NaN'::DOUBLE)";
                _ = await file.ExecuteSqlAsync(insert, token).ConfigureAwait(false);
                await CheckAsync(file.Current).ConfigureAwait(false);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                await CheckAsync(replayed.Current).ConfigureAwait(false);
                await replayed.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            await CheckAsync(recovered.Current).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks exact values, overflow, digest and UUID wire order at each recovery stage.</summary>
    /// <param name="snapshot">Current or recovered snapshot.</param>
    /// <returns>Completion of value checks.</returns>
    /// <exception cref="InvalidOperationException">A vector differs from its expected value.</exception>
    private static async Task CheckAsync(DatabaseSnapshot snapshot)
    {
        const string sql = "SELECT amount::VARCHAR AS amount, id, id::BLOB AS bytes, zero, nan, "
            + "(amount % 3)::VARCHAR AS remainder, "
            + "TRY(99999999999999999999999999999999999999::DECIMAL(38,0) + 1) AS overflow, "
            + "md5('abc') AS digest, sha256('') AS sha FROM math_vectors";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["amount"] is not "12345678901234567890.123456789012345678"
            || row["id"] is not Guid id || id != Guid.Parse("00112233-4455-6677-8899-aabbccddeeff")
            || row["bytes"] is not Blob bytes || !bytes.Bytes.SequenceEqual(Convert.FromHexString("00112233445566778899AABBCCDDEEFF")))
        {
            throw new InvalidOperationException("MATH-14 persisted decimal or UUID vector failed.");
        }

        CheckArithmetic(row);
    }

    /// <summary>Validates arithmetic and digest vectors.</summary>
    /// <param name="row">Projected values.</param>
    /// <exception cref="InvalidOperationException">A scalar vector failed.</exception>
    private static void CheckArithmetic(IReadOnlyDictionary<string, object?> row)
    {
        if (row["zero"] is not double zero || BitConverter.DoubleToInt64Bits(zero) != long.MinValue
            || row["nan"] is not double nan || !double.IsNaN(nan)
            || row["remainder"] is not "0.123456789012345678" || row["overflow"] is not null
            || row["digest"] is not "900150983cd24fb0d6963f7d28e17f72"
            || row["sha"] is not "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")
        {
            throw new InvalidOperationException("MATH-14 native arithmetic or persistence vector failed.");
        }
    }
}
