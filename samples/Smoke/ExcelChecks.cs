// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks XLSX writing and reading in the Native AOT smoke application.</summary>
internal static class ExcelChecks
{
    /// <summary>Round-trips text, Boolean, numeric and missing worksheet cells.</summary>
    /// <returns>Whether the worksheet contains the expected values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        if (!await ExcelDefinedNameChecks.VerifyAsync().ConfigureAwait(false))
        {
            return false;
        }

        await ExcelSheetChecks.VerifyAsync().ConfigureAwait(false);

        const string sheetName = "Smoke & data";
        const string text = "東京😀 <value>";
        const decimal number = 42.5M;
        object?[][] rows = [[text, true, number, null, "tail"]];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, rows.ToAsyncEnumerable(), sheetName, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream, sheetName, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return actual is [[text, true, number, null, "tail"]]
            && await ExcelTableExportChecks.VerifyAsync().ConfigureAwait(false)
            && await ExcelTableChecks.VerifyAsync().ConfigureAwait(false)
            && await ExcelRangeChecks.VerifyAsync().ConfigureAwait(false);
    }
}
#endif
