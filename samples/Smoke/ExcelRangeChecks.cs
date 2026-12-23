// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks physical Excel range projection in the Native AOT smoke application.</summary>
internal static class ExcelRangeChecks
{
    /// <summary>Worksheet selected explicitly by the range reader.</summary>
    private const string SheetName = "Range & data";

    /// <summary>Selected text in the first range row.</summary>
    private const string SelectedText = "東京😀 <selected>";

    /// <summary>Final physical text cell.</summary>
    private const string FinalText = "last";

    /// <summary>Exports one worksheet and projects an inclusive rectangle with missing cells and rows.</summary>
    /// <returns>Whether named and default-sheet ranges preserve physical coordinates and stream ownership.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        object?[][] input =
        [
            ["outside", true, "header"],
            ["ignored", null, SelectedText],
            ["ignored", false, FinalText],
        ];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, input.ToAsyncEnumerable(), SheetName, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var rectangle = await ExcelWorkbook.ReadRangeAsync(stream, "$b$2:C4", SheetName, CancellationToken.None)
            .ToArrayAsync().ConfigureAwait(false);
        if (rectangle is not [[null, SelectedText], [false, FinalText], [null, null]])
        {
            return false;
        }

        stream.Position = 0;
        var single = await ExcelWorkbook.ReadRangeAsync(stream, "C2", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (single is not [[SelectedText]])
        {
            return false;
        }

        stream.Position = 0;
        var absent = await ExcelWorkbook.ReadRangeAsync(stream, "D4:E5", SheetName, CancellationToken.None)
            .ToArrayAsync().ConfigureAwait(false);
        return absent is [[null, null], [null, null]] && stream.CanRead;
    }
}
#endif
