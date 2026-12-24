// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks synchronous and streamed nullable integer windows in Native AOT applications.</summary>
internal static class IntegerWindowChecks
{
    /// <summary>The smallest selected value.</summary>
    private const int Ten = 10;

    /// <summary>The second stored value, masked as null.</summary>
    private const int Twenty = 20;

    /// <summary>The final selected value.</summary>
    private const int Thirty = 30;

    /// <summary>The first selected value.</summary>
    private const int Forty = 40;

    /// <summary>The total around the first null-centered frame.</summary>
    private const long Fifty = 50;

    /// <summary>Physical fixture values.</summary>
    private static readonly int[] Values = [Ten, Twenty, Thirty, Forty];

    /// <summary>Validity excludes the second physical lane.</summary>
    private static readonly ulong[] Validity = [0b1101];

    /// <summary>Nontrivial logical ordering including a null.</summary>
    private static readonly int[] Selection = [3, 1, 0, 2];

    /// <summary>Independent trimmed-frame expectations in logical order.</summary>
    private static readonly IntegerWindow[] Expected =
    [
        new(2, 1, Forty, Forty, Forty),
        new(3, 2, Fifty, Ten, Forty),
        new(3, 2, Forty, Ten, Thirty),
        new(2, 2, Forty, Ten, Thirty),
    ];

    /// <summary>Checks selected physical validity and cross-batch frame boundaries through both public paths.</summary>
    /// <returns>Whether all nullable window fields and averages match.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var batch = new IntegerBatch(Values, Validity, Selection);
        var written = new IntegerWindow[Expected.Length];
        batch.WriteWindows(1, 1, written);
        var streamed = await Batches().WindowsAsync(1, 1, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (streamed.Length != Expected.Length)
        {
            return false;
        }

        for (var index = 0; index < Expected.Length; index++)
        {
            if (written[index] != Expected[index] || streamed[index] != Expected[index]
                || !Nullable.Equals(written[index].Average, Expected[index].Average) || !Nullable.Equals(streamed[index].Average, Expected[index].Average))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Splits the logical sequence across two independently selected batches.</summary>
    /// <returns>The borrowed source batches.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        const int half = 2;
        yield return new(Values, Validity, Selection.AsMemory(0, half));
        yield return new(Values, Validity, Selection.AsMemory(half));
    }
}
