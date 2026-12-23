// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks ORC integer decoding in the Native AOT smoke application.</summary>
internal static class OrcChecks
{
    /// <summary>Reads a manually encoded ORC file containing one integer column.</summary>
    /// <returns>Whether the single row contains the expected integer.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        if (!await OrcBatchChecks.VerifyAsync().ConfigureAwait(false))
        {
            return false;
        }

        // ORC header; signed integer RLEv1 literal 42; stripe footer with one DATA
        // stream for column 1 and DIRECT encodings for the root and integer column.
        // The file footer describes struct<v:int>, one stripe and one row. The
        // postscript specifies no compression, version 0.12 and the ORC magic.
        const string fileHex =
            "4F5243"
            + "FF54"
            + "0A060801100118021202080012020800"
            + "080310121A0A080310001802201028012208080C1201011A0176220208033001"
            + "082010002202000C280082F403034F5243"
            + "11";

        await using var stream = new MemoryStream(Convert.FromHexString(fileHex), writable: false);
        if (!OrcLzoChecks.Verify() || !await VerifyRowsAsync(OrcFile.ReadAsync(stream, CancellationToken.None)).ConfigureAwait(false))
        {
            return false;
        }

        stream.Position = 0;
        var options = new OrcReadOptions { Columns = ["v"], Offset = 0, Limit = 1 };
        return await VerifyRowsAsync(OrcFile.ReadAsync(stream, options, CancellationToken.None)).ConfigureAwait(false)
            && await OrcExportChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Checks the decoded row and ensures there is exactly one.</summary>
    /// <param name="rows">Rows to verify.</param>
    /// <returns>Whether the rows contain the expected value.</returns>
    private static async Task<bool> VerifyRowsAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        const int expectedValue = 42;
        var found = false;
        await foreach (var row in rows.ConfigureAwait(false))
        {
            if (found || row.Count != 1 || !row.TryGetValue("v", out var value) || value is not int integer || integer != expectedValue)
            {
                return false;
            }

            found = true;
        }

        return found;
    }
}
#endif
