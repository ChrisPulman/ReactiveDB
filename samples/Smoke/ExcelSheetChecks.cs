// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks multi-sheet workbooks using only the Excel package and framework APIs.</summary>
internal static class ExcelSheetChecks
{
    /// <summary>Verifies worksheet export, ordered discovery and whole-workbook row enumeration.</summary>
    /// <returns>Completion of multi-sheet verification.</returns>
    /// <exception cref="InvalidOperationException">Sheet names, row ordering or cell values are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const string firstName = "First & data";
        const string emptyName = "Empty";
        const string lastName = "東京😀";
        const int lastPosition = 2;
        const decimal lastNumber = 2M;
        object?[][] expected = [["first", 1M], [null, true], [lastName, lastNumber]];
        string[] rowSheets = [firstName, firstName, lastName];
        ExcelWorksheet[] sheets =
        [
            new(firstName, Rows([expected[0], expected[1]])),
            new(emptyName, Rows([])),
            new(lastName, Rows([expected[lastPosition]])),
        ];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None).ConfigureAwait(false);
        if (!SameNames(names, [firstName, emptyName, lastName]))
        {
            throw new InvalidOperationException("Excel sheet discovery smoke failed.");
        }

        stream.Position = 0;
        var position = 0;
        await foreach (var row in ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (position >= expected.Length || row.SheetName != rowSheets[position] || !SameCells(row.Values, expected[position]))
            {
                throw new InvalidOperationException("Excel whole-workbook row smoke failed.");
            }

            position++;
        }

        if (position != expected.Length || !stream.CanRead || !stream.CanWrite)
        {
            throw new InvalidOperationException("Excel row count or stream ownership smoke failed.");
        }
    }

    /// <summary>Compares worksheet discovery order with the requested names.</summary>
    /// <param name="actual">Discovered worksheet names.</param>
    /// <param name="expected">Exported worksheet names.</param>
    /// <returns>Whether every sheet, including empty sheets, is discovered in order.</returns>
    private static bool SameNames(IReadOnlyList<string> actual, string[] expected)
    {
        if (actual.Count != expected.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            if (actual[index] != expected[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares cell values independently of array identity.</summary>
    /// <param name="actual">Decoded worksheet cells.</param>
    /// <param name="expected">Original cell values.</param>
    /// <returns>Whether the physical cells match.</returns>
    private static bool SameCells(object?[] actual, object?[] expected)
    {
        if (actual.Length != expected.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            if (!Equals(actual[index], expected[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Streams cells without requiring an engine or asynchronous LINQ helper.</summary>
    /// <param name="rows">Worksheet rows.</param>
    /// <returns>The asynchronous source.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object?[][] rows)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
#endif
