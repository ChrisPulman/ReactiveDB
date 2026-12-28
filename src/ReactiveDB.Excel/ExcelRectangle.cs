// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>A rectangular, inclusive worksheet range.</summary>
/// <param name="Start">Top-left cell.</param>
/// <param name="End">Bottom-right cell.</param>
[DebuggerDisplay("{Start.Column},{Start.Row} - {End.Column},{End.Row}")]
internal readonly record struct ExcelRectangle(ExcelAddress Start, ExcelAddress End)
{
    /// <summary>Largest number of cells that a workbook can select, which is sixteen complete columns.</summary>
    private const long MaximumStoredCells = 16 * 1_048_576;

    /// <summary>Parses one A1 reference or two ordered references separated by a colon.</summary>
    /// <param name="range">Worksheet range text.</param>
    /// <returns>The inclusive rectangle.</returns>
    /// <exception cref="ArgumentNullException">The range is null.</exception>
    /// <exception cref="ArgumentException">The range is malformed, out of bounds or reversed.</exception>
    internal static ExcelRectangle Parse(string range)
    {
        ArgumentNullException.ThrowIfNull(range);
        var text = range.AsSpan();
        var separator = text.IndexOf(':');
        var first = separator < 0 ? text : text[..separator];
        var last = separator < 0 ? text : text[(separator + 1)..];
        if (!ExcelAddress.TryParse(first, out var start) || !ExcelAddress.TryParse(last, out var end)
            || start.Column > end.Column || start.Row > end.Row)
        {
            throw new ArgumentException("Invalid worksheet range.", nameof(range));
        }

        return new(start, end);
    }

    /// <summary>Checks a rectangle that the workbook declares, because a few bytes can declare billions of blank cells.</summary>
    /// <returns>This rectangle.</returns>
    /// <exception cref="InvalidDataException">The rectangle has too many cells.</exception>
    internal ExcelRectangle Stored() => (End.Column - Start.Column + 1L) * (End.Row - Start.Row + 1L) <= MaximumStoredCells
        ? this
        : throw new InvalidDataException("The workbook declares a range with more than 16,777,216 cells. Read a smaller range.");
}
