// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks asynchronous ORC metadata and column batches using only the standalone adapter.</summary>
internal static class OrcBatchChecks
{
    /// <summary>Checks one projected batch, absolute offsets and a range past the final row.</summary>
    /// <returns>Whether metadata and batch values match the independently encoded fixture.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int expectedTypes = 2;
        const string fileHex =
            "4F5243"
            + "FF54"
            + "0A060801100118021202080012020800"
            + "080310121A0A080310001802201028012208080C1201011A0176220208033001"
            + "082010002202000C280082F403034F5243"
            + "11";
        await using var stream = new MemoryStream(Convert.FromHexString(fileHex), writable: false);
        var metadata = await OrcFile.ReadMetadataAsync(stream, CancellationToken.None).ConfigureAwait(false);
        if (metadata.RowCount != 1 || metadata.Stripes.Count != 1 || metadata.Types.Count != expectedTypes || !stream.CanRead)
        {
            return false;
        }

        var options = new OrcReadOptions { FieldPaths = [["v"]], Offset = 0, Limit = 1 };
        var columns = new OrcReadOptions { Columns = ["v"], Offset = 0, Limit = 1 };
        return await VerifyProjectionAsync(stream, columns).ConfigureAwait(false)
            && await VerifyProjectionAsync(stream, options).ConfigureAwait(false)
            && await VerifyRemainingAsync(stream, options).ConfigureAwait(false);
    }

    /// <summary>Checks a projected first-row batch using either selection API.</summary>
    /// <param name="stream">Reusable independently encoded ORC input.</param>
    /// <param name="options">Selected field and first-row window.</param>
    /// <returns>Whether exactly one correctly typed batch is exposed.</returns>
    private static async Task<bool> VerifyProjectionAsync(Stream stream, OrcReadOptions options)
    {
        stream.Position = 0;
        var found = false;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ConfigureAwait(false))
        {
            if (found || !ValidBatch(batch))
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    /// <summary>Checks an exhausted row window and an empty field projection.</summary>
    /// <param name="stream">Reusable independently encoded ORC input.</param>
    /// <param name="options">Selected field and first-row window.</param>
    /// <returns>Whether both additional scans preserve the expected row boundaries.</returns>
    private static async Task<bool> VerifyRemainingAsync(Stream stream, OrcReadOptions options)
    {
        stream.Position = 0;
        var empty = OrcFile.ReadBatchesAsync(stream, options with { Offset = 1 }, CancellationToken.None);
        await using var cursor = empty.GetAsyncEnumerator();
        return !await cursor.MoveNextAsync().ConfigureAwait(false) && stream.CanRead
            && await VerifyEmptyProjectionAsync(stream).ConfigureAwait(false);
    }

    /// <summary>Checks that an empty path list preserves rows while projecting no fields.</summary>
    /// <param name="stream">Reusable independently encoded ORC input.</param>
    /// <returns>Whether exactly one zero-column row is exposed.</returns>
    private static async Task<bool> VerifyEmptyProjectionAsync(Stream stream)
    {
        stream.Position = 0;
        var options = new OrcReadOptions { FieldPaths = [], Limit = 1 };
        var found = false;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ConfigureAwait(false))
        {
            if (found || batch.RowCount != 1 || batch.Offset != 0 || batch.FieldNames.Count != 0)
            {
                return false;
            }

            found = true;
        }

        return found && stream.CanRead;
    }

    /// <summary>Checks typed column values and the absolute file row offset.</summary>
    /// <param name="batch">Projected single-row batch.</param>
    /// <returns>Whether the column and batch metadata agree.</returns>
    private static bool ValidBatch(OrcBatch batch)
    {
        const int expectedValue = 42;
        if (batch.RowCount != 1 || batch.Offset != 0 || batch.FieldNames.Count != 1 || batch.FieldNames[0] != "v")
        {
            return false;
        }

        var column = batch.GetColumn(0);
        return column.Length == 1 && column.Span[0] is expectedValue;
    }
}
#endif
