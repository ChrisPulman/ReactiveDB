// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks defined-name parsing and workbook discovery under Native AOT.</summary>
internal static class ExcelDefinedNameChecks
{
    /// <summary>Verifies absolute references and discovery in a workbook without names.</summary>
    /// <returns>Whether the defined-name operations return the expected results.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var name = new ExcelDefinedName("Region", "'O''Brien 2'!$A$1:$B$2", null, false);
        if (!name.TryGetRange(out var sheet, out var range)
            || sheet != "O'Brien 2"
            || range != "$A$1:$B$2")
        {
            return false;
        }

        var formula = new ExcelDefinedName("Formula", "=SUM(A1:A2)", null, false);
        if (formula.TryGetRange(out var invalidSheet, out var invalidRange)
            || invalidSheet.Length != 0
            || invalidRange.Length != 0)
        {
            return false;
        }

        object?[][] rows = [[1]];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, rows.ToAsyncEnumerable(), "Data", CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None).ConfigureAwait(false);
        if (names.Count != 0 || !stream.CanRead)
        {
            return false;
        }

        stream.Position = 0;
        var namesWithoutToken = await ExcelWorkbook.ReadDefinedNamesAsync(stream).ConfigureAwait(false);
        return namesWithoutToken.Count == 0 && stream.CanRead;
    }
}
#endif
